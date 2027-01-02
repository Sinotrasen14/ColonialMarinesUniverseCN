using System.Linq;
using System.Numerics;
using Content.Server.CMU14.ColonyEconomy;
using Content.Server.Humanoid;
using Content.Shared._RMC14.Chemistry;
using Content.Shared._RMC14.Tools;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Access.Components;
using Content.Shared.CMU14.ColonyEconomy;
using Content.Shared.CMU14.Photocopier;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Paper;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using static Content.Shared.CMU14.Ship.Serica.SericaDeviceKind;
using Cmd = Content.Shared.CMU14.Ship.Serica.SericaCommand;
using Device = Robust.Shared.GameObjects.Entity<Content.Shared.CMU14.Ship.Serica.CMUSericaDeviceComponent>;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaEquipmentSystem
{
    [Dependency] private ColonyBankSystem _bank = default!;
    [Dependency] private GunIFFSystem _iff = default!;
    [Dependency] private HumanoidOrganAppearanceSystem _humanoid = default!;
    [Dependency] private SharedRMCChemistrySystem _chem = default!;

    [Dependency] private TurfSystem _turf = default!;

    private const string Paint = "CMUSericaBrownStripes";
    private const string Folded = "CMUSericaFoldedExtractor";

    private void InitSupplies()
    {
        SubscribeLocalEvent<CMUSericaDeviceComponent, AfterInteractEvent>(AfterUse);
        SubscribeLocalEvent<CMUSericaDeviceComponent, UseInHandEvent>(InHand);
        SubscribeLocalEvent<CMUSericaDeviceComponent, CMUSericaDeployEvent>(Deployed);
        SubscribeLocalEvent<CMUSericaTrackerComponent, AfterInteractEvent>(AfterTag);
        SubscribeLocalEvent<CMUSericaTrackerComponent, CMUSericaTagEvent>(TagComplete);
        SubscribeLocalEvent<CMUSericaTrackerComponent, InteractUsingEvent>(Program);
        SubscribeLocalEvent<CMUSericaTaggedComponent, InteractUsingEvent>(Unlink);
        SubscribeLocalEvent<CMUSericaFacepaintComponent, InteractUsingEvent>(Wipe);
        SubscribeLocalEvent<CMUSericaTurnstileComponent, ActivateInWorldEvent>(AdvanceLine);
        SubscribeLocalEvent<CMUSericaDeviceComponent, GetVerbsEvent<AlternativeVerb>>(Alternate);
    }

    private void Alternate(Device ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Kind != SericaDeviceKind.Flash ||
            !HasComp<MultitoolComponent>(args.Using))
            return;
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Disabled ? "cmu-serica-enable" : "cmu-serica-disable"),
            Act = () =>
            {
                if (_hands.TryGetActiveItem(user, out var tool) && HasComp<MultitoolComponent>(tool))
                    ent.Comp.Disabled = !ent.Comp.Disabled;
            },
        });
    }

    private void AdvanceLine(Entity<CMUSericaTurnstileComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || HasComp<XenoComponent>(args.User))
            return;
        var xform = Transform(ent);
        var step = xform.LocalRotation.GetCardinalDir().ToIntVec();
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var person, out _, out var pos))
        {
            if (pos.ParentUid != xform.ParentUid || pos.LocalPosition.Floored() != xform.LocalPosition.Floored() ||
                HasComp<XenoComponent>(person) || _mob.IsDead(person))
                continue;

            var next = new EntityCoordinates(pos.ParentUid, pos.LocalPosition + step);
            if (!_turf.TryGetTileRef(next, out var turf) || turf.Value.Tile.IsEmpty ||
                _turf.IsTileBlocked(turf.Value, CollisionGroup.MobMask | CollisionGroup.BarricadeImpassable))
                return;
            _transform.SetLocalPosition(person, next.Position);
            args.Handled = true;
            break;
        }
    }

    private void InHand(Device ent, ref UseInHandEvent args)
    {
        if (!args.Handled && ent.Comp.Kind is Extractor or Facepaint && Allowed(ent, args.User))
            args.Handled = UseSupply(ent, args.User);
    }

    private bool UseSupply(Device ent, EntityUid user)
    {
        if (ent.Comp.Kind == Facepaint)
            return PaintFace(user);
        if (ent.Comp.Kind == Collector)
        {
            Replace(ent, user, Folded);
            return true;
        }
        if (ent.Comp.Kind != Extractor || !HeldBy(ent, user))
            return false;

        return _delays.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3),
            new CMUSericaDeployEvent(), ent.Owner, user, ent.Owner)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private bool HeldBy(EntityUid item, EntityUid user)
        => _hands.TryGetActiveItem(user, out var held) && held == item;

    private void Deployed(Device ent, ref CMUSericaDeployEvent args)
    {
        if (args.Handled || args.Cancelled || ent.Comp.Kind != Extractor || !HeldBy(ent, args.User))
            return;
        var pos = Transform(args.User);
        if (pos.GridUid is not { } grid || pos.ParentUid != grid)
            return;

        var tile = pos.LocalPosition.Floored();
        var query = EntityQueryEnumerator<CMUSericaDeviceComponent, TransformComponent>();
        while (query.MoveNext(out _, out var machine, out var transform))
        {
            if (machine.Kind == Collector && transform.GridUid == grid && transform.LocalPosition.Floored() == tile)
                return;
        }
        SpawnAtPosition("CMUSericaDeployedExtractor", new EntityCoordinates(grid, tile + new Vector2(0.5f)));
        QueueDel(ent);
        args.Handled = true;
    }

    private void Replace(EntityUid source, EntityUid user, EntProtoId replacement)
    {
        var item = SpawnAtPosition(replacement, Transform(user).Coordinates);
        Del(source);
        _hands.TryPickupAnyHand(user, item);
    }

    private void AfterUse(Device ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !Allowed(ent, args.User))
            return;
        switch (ent.Comp.Kind)
        {
            case Facepaint:
                args.Handled = PaintFace(target);
                break;
            case Toner when TryComp<CMUPhotocopierComponent>(target, out var copier) && copier.Toner < copier.TonerMax:
                copier.Toner = copier.TonerMax;
                _popup.PopupEntity(Loc.GetString("cmu-serica-toner"), target, args.User);
                QueueDel(ent);
                args.Handled = true;
                break;
            case Checkout when HasComp<IdCardComponent>(target):
                args.Handled = TakePayment(ent, args.User, target);
                break;
        }
    }

    private bool ApplySupply(Device ent, EntityUid user, EntityUid item)
    {
        switch (ent.Comp.Kind)
        {
            case Gel when HasComp<CMUSericaEmptyGelComponent>(item):
                Replace(item, user, "CMBoneGel");
                _popup.PopupEntity(Loc.GetString("cmu-serica-refilled"), ent, user);
                return true;
            case Checkout:
                return TakePayment(ent, user, item);
            case Collector:
                if (!_solutions.TryGetSolution(item, "beaker", out var beaker, out var contents) || contents.Volume <= 0)
                    return false;
                var amount = _chem.ReceiveSericaSample(contents.Volume);
                if (amount <= 0)
                    return false;
                _solutions.SplitSolution(beaker.Value, amount);
                _popup.PopupEntity(Loc.GetString("cmu-serica-received", ("amount", amount.Float())), ent, user);
                return true;
            default:
                return false;
        }
    }

    private bool PaintFace(EntityUid target)
    {
        if (HasComp<CMUSericaFacepaintComponent>(target) || !_humanoid.TryAddMarking(target, Paint, Color.White, true))
            return false;
        EnsureComp<CMUSericaFacepaintComponent>(target);
        return true;
    }

    private void Wipe(Entity<CMUSericaFacepaintComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<PaperComponent>(args.Used) ||
            !_humanoid.TryGetMarkings(ent, HumanoidVisualLayers.Head, out var organ, out _, out var marks))
            return;
        _humanoid.SetMarkings(ent, organ, HumanoidVisualLayers.Head, marks.Where(m => m.MarkingId != Paint));
        RemCompDeferred<CMUSericaFacepaintComponent>(ent);
        args.Handled = true;
    }

    private void Program(Entity<CMUSericaTrackerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<MultitoolComponent>(args.Used) ||
            !_iff.TryGetFaction(args.User, out var faction))
            return;
        ent.Comp.Faction = faction.Id;
        _popup.PopupEntity(Loc.GetString("cmu-serica-program", ("faction", faction.Id)), ent, args.User);
        args.Handled = true;
    }

    private void AfterTag(Entity<CMUSericaTrackerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } mob || !HasComp<XenoComponent>(mob) ||
            HasComp<XenoComponent>(args.User) || HasComp<CMUSericaTaggedComponent>(mob) ||
            _mob.IsDead(mob) || !HeldBy(ent, args.User))
            return;
        args.Handled = _delays.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(5),
            new CMUSericaTagEvent(), ent.Owner, mob, ent.Owner)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
            DistanceThreshold = 2,
        });
    }

    private void TagComplete(Entity<CMUSericaTrackerComponent> ent, ref CMUSericaTagEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } mob || !HasComp<XenoComponent>(mob) ||
            HasComp<CMUSericaTaggedComponent>(mob) || _mob.IsDead(mob) || !HeldBy(ent, args.User))
            return;
        var tag = EnsureComp<CMUSericaTaggedComponent>(mob);
        tag.Faction = ent.Comp.Faction ?? "FactionMarine";
        tag.Added = !_iff.IsInFaction(mob, tag.Faction);
        if (tag.Added)
            _iff.AddUserFaction(mob, tag.Faction);
        QueueDel(ent);
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("cmu-serica-tagged"), mob);
    }

    private void Unlink(Entity<CMUSericaTaggedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<MultitoolComponent>(args.Used))
            return;
        if (ent.Comp.Added)
            _iff.RemoveUserFaction(ent.Owner, ent.Comp.Faction);
        var tag = SpawnAtPosition("CMUSericaTracker", Transform(ent).Coordinates);
        Comp<CMUSericaTrackerComponent>(tag).Faction = ent.Comp.Faction;
        RemCompDeferred<CMUSericaTaggedComponent>(ent);
        _hands.TryPickupAnyHand(args.User, tag);
        args.Handled = true;
    }

    private bool SetPrice(Device ent, EntityUid user, Cmd cmd, int value, string note)
    {
        var d = ent.Comp;
        if (d.Operator is { } other && other != user && Exists(other))
            return false;
        if (cmd == Cmd.Cancel)
        {
            ClearSale(d);
            return true;
        }
        if (cmd != Cmd.Price || value is not (>= 1 and <= 999999) || _bank.FindOwnedCard(user) is not { } account)
            return false;
        d.Price = value;
        d.Operator = user;
        d.Merchant = account.uid;
        d.Report = new string(note.Where(c => !char.IsControl(c)).Take(80).ToArray());
        return true;
    }

    private static void ClearSale(CMUSericaDeviceComponent d)
    {
        d.Price = 0;
        d.Operator = d.Merchant = null;
        d.Report = string.Empty;
    }

    internal bool TakePayment(Device ent, EntityUid user, EntityUid card)
    {
        var d = ent.Comp;
        if (d.Kind != Checkout || d.Price <= 0 || !HeldBy(card, user) || d.Merchant is not { } merchant ||
            card == merchant || !TryComp<IdCardComponent>(card, out var from) ||
            !TryComp<IdCardComponent>(merchant, out var to) || to.OriginalOwner != d.Operator ||
            from.OriginalOwner != user || from.AccountBalance < d.Price || to.AccountBalance > int.MaxValue - d.Price ||
            _bank.IsLocked(from, out _) || _bank.IsLocked(to, out _))
            return false;

        from.AccountBalance -= d.Price;
        to.AccountBalance += d.Price;
        Dirty(card, from);
        Dirty(merchant, to);
        _bank.RecordTransaction(card, AtmHistoryKind.TransferOut, d.Price, to.AccountNumber);
        _bank.RecordTransaction(merchant, AtmHistoryKind.TransferIn, d.Price, from.AccountNumber);
        _popup.PopupEntity(Loc.GetString("cmu-serica-paid", ("amount", d.Price)), ent, user);
        ClearSale(d);
        Refresh(ent);
        return true;
    }
}
