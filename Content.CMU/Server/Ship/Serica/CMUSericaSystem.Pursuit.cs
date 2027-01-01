using Content.Server._RMC14.Dropship;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared.ActionBlocker;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedXenoAnnounceSystem _hiveAnnounce = default!;

    // A round with no living hive must still be able to finish. A surviving hive
    // can replace a dead queen and use any of the carrier's ground terminals.
    private bool OfferPursuitToHive()
    {
        var players = EntityQueryEnumerator<XenoComponent, ActorComponent>();
        while (players.MoveNext(out var uid, out var xeno, out _))
        {
            if (!xeno.ContributesToVictory || !_mobState.IsAlive(uid))
                continue;

            _hiveAnnounce.AnnounceSameHiveDefaultSound(uid, Loc.GetString("cmu-serica-pursuit-hive"));
            return true;
        }
        return false;
    }

    private bool CanDecide(EntityUid user, EntityUid terminal, EntityUid carrier)
    {
        return _ticker.RunLevel == GameRunLevel.InRound &&
               TryComp<CMUSericaFlightComponent>(carrier, out var flight) && flight.PursuitPending &&
               Comp<CMUSericaDeckComponent>(carrier).Phase == CMUSericaPhase.Withdrawn &&
               TryComp<DropshipTerminalComponent>(terminal, out var control) &&
               Transform(terminal).GridUid == flight.Surface && Transform(user).MapUid == Transform(terminal).MapUid &&
               _dropships.CanChooseSericaPursuit(control, user, ShipSide(carrier)) &&
               _mobState.IsAlive(user) && _blocker.CanInteract(user, terminal) &&
               _interaction.InRangeUnobstructed(user, terminal) && !EntityManager.System<DropshipSystem>().AnyHijacked();
    }

    private void OnPursuitOffer(Entity<DropshipTerminalComponent> terminal, ref CMUSericaPursuitOffer args)
    {
        var ships = EntityQueryEnumerator<CMUSericaFlightComponent>();
        while (ships.MoveNext(out var carrier, out var data))
        {
            if (!data.PursuitPending || !CanDecide(args.User, terminal, carrier))
                continue;

            args.Handled = true;
            var console = GetNetEntity(terminal.Owner);
            var target = GetNetEntity(carrier);
            _dialog.OpenOptions(args.User, Loc.GetString("cmu-serica-pursuit-title"),
            [
                new DialogOption(Loc.GetString("cmu-serica-pursuit-call"), new CMUSericaPursuitChoice(console, target, true)),
                new DialogOption(Loc.GetString("cmu-serica-pursuit-end"), new CMUSericaPursuitChoice(console, target, false)),
            ], Loc.GetString("cmu-serica-pursuit-prompt"));
            return;
        }
    }

    private void OnPursuitChoice(Entity<XenoComponent> user, ref CMUSericaPursuitChoice args)
    {
        var terminal = GetEntity(args.Terminal);
        if (!CanDecide(user, terminal, GetEntity(args.Carrier)))
            return;

        if (args.CallDropship)
        {
            // A busy pad or unavailable transport leaves the decision available.
            _dropships.SummonHijackTransport((terminal, Comp<DropshipTerminalComponent>(terminal)), user);
            return;
        }

        _dialog.OpenConfirmation(user, Loc.GetString("cmu-serica-pursuit-title"),
            Loc.GetString("cmu-serica-pursuit-confirm"), new CMUSericaEndConfirmed(args.Terminal, args.Carrier));
    }

    private void OnEndConfirmed(Entity<XenoComponent> user, ref CMUSericaEndConfirmed args)
    {
        var carrier = GetEntity(args.Carrier);
        if (!CanDecide(user, GetEntity(args.Terminal), carrier))
            return;

        // Reuse the same result, statistics and rule handling as declining aboard a dropship.
        var decline = new DropshipHijackDeclinedEvent(user);
        RaiseLocalEvent(ref decline);
        if (decline.Handled && TryComp<CMUSericaFlightComponent>(carrier, out var flight))
        {
            flight.Resolved = true;
            flight.PursuitPending = false;
        }
    }
}
