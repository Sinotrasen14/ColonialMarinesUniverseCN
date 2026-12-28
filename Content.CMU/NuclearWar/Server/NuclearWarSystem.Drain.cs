using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Atmos.Components;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     TGMC's psychic drain, in Nuclear War only: any grown xeno can draw royal resin from a dead govfor, once for each
///     body. The body can still be revived.
/// </summary>
public sealed partial class NuclearWarSystem
{
    private const int DrainResin = 50; // CNCMU
    private static readonly TimeSpan DrainDelay = TimeSpan.FromSeconds(5);

    private void InitializeDrain()
    {
        SubscribeLocalEvent<PlayerAttachedEvent>(OnHostAttached);
        SubscribeLocalEvent<CMUDrainableComponent, GetVerbsEvent<AlternativeVerb>>(OnDrainVerbs);
        SubscribeLocalEvent<CMUDrainableComponent, CMUDrainDoAfterEvent>(OnDrained);
        SubscribeLocalEvent<CMUDrainableComponent, ExaminedEvent>(OnDrainExamined);
    }

    /// <summary>Only bodies someone has played count, so the corpses a map starts with are worth nothing.</summary>
    private void OnHostAttached(PlayerAttachedEvent args)
    {
        if (HasComp<InfectableComponent>(args.Entity) && !HasComp<SynthComponent>(args.Entity) &&
            !HasComp<XenoComponent>(args.Entity))
            EnsureComp<CMUDrainableComponent>(args.Entity);
    }

    /// <summary>Govfor only, and a burst body has already paid the hive.</summary>
    private bool CanDrain(Entity<CMUDrainableComponent> body, EntityUid xeno) =>
        !body.Comp.Drained && Active() is { Crash: false } && !HasComp<VictimBurstComponent>(body) && Marine(body) &&
        TryComp(body, out MobStateComponent? mob) && mob.CurrentState == MobState.Dead &&
        IsHiveFighter(xeno) && !HasComp<XenoParasiteComponent>(xeno) &&
        CompOrNull<XenoComponent>(xeno)?.Role.Id != "CMXenoLarva";

    private void OnDrainVerbs(Entity<CMUDrainableComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanDrain(ent, args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("cmu-nw-drain-verb"),
            Act = () => StartDrain(ent, user),
        });
    }

    private void StartDrain(Entity<CMUDrainableComponent> ent, EntityUid user)
    {
        if (TryComp(user, out FlammableComponent? flammable) && flammable.OnFire)
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-drain-on-fire"), user, user, PopupType.SmallCaution);
            return;
        }

        if (_work.TryStartDoAfter(new DoAfterArgs(EntityManager, user, DrainDelay, new CMUDrainDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                BlockDuplicate = true,
                NeedHand = false,
            }))
            _popup.PopupEntity(Loc.GetString("cmu-nw-drain-start"), ent, PopupType.MediumCaution);
    }

    private void OnDrained(Entity<CMUDrainableComponent> ent, ref CMUDrainDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanDrain(ent, args.User) || Active() is not { } rule ||
            MainHive() is not { } hive)
            return;

        args.Handled = true;
        ent.Comp.Drained = true;
        EarnResin(rule, hive, "drain", DrainResin);
        _popup.PopupEntity(Loc.GetString("cmu-nw-drain-done", ("amount", DrainResin)), args.User, args.User, PopupType.Medium);
    }

    private void OnDrainExamined(Entity<CMUDrainableComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Drained && HasComp<XenoComponent>(args.Examiner))
            args.PushMarkup(Loc.GetString("cmu-nw-drain-examine"));
    }
}
