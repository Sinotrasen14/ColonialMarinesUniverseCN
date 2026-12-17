using System.Linq;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private AnchorableSystem _anchorable = default!;
    [Dependency] private PullingSystem _pulling = default!;
    private static readonly SoundPathSpecifier DiskSound = new("/Audio/Machines/terminal_insert_disc.ogg");

    private void InitializeUi()
    {
        SubscribeLocalEvent<CMUNuclearTargetComponent, CMUNuclearDiskMsg>(OnDiskButton);
        SubscribeLocalEvent<CMUNuclearTargetComponent, CMUNuclearAnchorMsg>(OnAnchorButton);
        SubscribeLocalEvent<CMUNuclearTargetComponent, CMUNuclearSafetyMsg>(OnSafetyButton);
        SubscribeLocalEvent<CMUNuclearTargetComponent, CMUNuclearStartMsg>(OnStartButton);
        SubscribeLocalEvent<CMUNuclearPrinterComponent, CMUNuclearRunMsg>(OnRunButton);
        InitializeAdmin();
    }

    private static string DiskSlot(int index) => "cmu-nw-disk-" + NuclearRules.Channels[index];

    /// <summary>
    ///     The bomb slot a disk fits, by colour. Like TGMC, any disk of the right colour authorizes,
    ///     not only the copy a printer issued.
    /// </summary>
    private int DiskSlotOf(EntityUid disk)
    {
        const string prefix = "CMUNuclearDisk";
        return MetaData(disk).EntityPrototype?.ID is { } id && id.StartsWith(prefix)
            ? Array.IndexOf(NuclearRules.Channels, id[prefix.Length..])
            : -1;
    }

    private static bool CanRun(CMUNuclearPrinterComponent printer, bool diskExists) =>
        !printer.Broken && printer.StageEnd == null && !printer.Submitted && !diskExists;

    /// <summary>
    ///     The rule, when <paramref name="user"/> may press the bomb's controls. Like TGMC, everything except the disk
    ///     slots stays locked until all three disks are in.
    /// </summary>
    private CMUNuclearWarRuleComponent? BombOperator(Entity<CMUNuclearTargetComponent> ent, EntityUid user, bool needDisks)
    {
        if (Objective() is not { } rule || rule.Target != ent.Owner || !BombUser(user))
            return null;

        if (rule.Deadline != null)
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-ui-locked"), ent, user);
            return null;
        }

        if (needDisks && !rule.Printers.All(uid => Comp<CMUNuclearPrinterComponent>(uid).Submitted))
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-missing"), ent, user);
            return null;
        }

        return rule;
    }

    private void OnDiskButton(Entity<CMUNuclearTargetComponent> ent, ref CMUNuclearDiskMsg args)
    {
        if (BombOperator(ent, args.Actor, false) is not { } rule ||
            args.Slot < 0 || args.Slot >= rule.Printers.Count)
            return;

        var printer = Comp<CMUNuclearPrinterComponent>(rule.Printers[args.Slot]);
        var slot = _containers.EnsureContainer<ContainerSlot>(ent, DiskSlot(args.Slot));
        if (slot.ContainedEntity is { } inserted)
        {
            _containers.Remove(inserted, slot);
            _hands.PickupOrDrop(args.Actor, inserted);
            printer.Submitted = false;
            printer.Revision++;
            _audio.PlayPvs(DiskSound, ent);
            UpdateBombUi(ent, rule);
            return;
        }

        if (_hands.GetActiveItem(args.Actor) is not { } held || DiskSlotOf(held) != args.Slot)
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-ui-need-disk",
                ("color", Loc.GetString("cmu-nw-" + printer.Channel))), ent, args.Actor);
            return;
        }

        InsertDisk(ent, rule, args.Slot, held);
    }

    private void InsertDisk(Entity<CMUNuclearTargetComponent> ent, CMUNuclearWarRuleComponent rule, int index, EntityUid disk)
    {
        var printer = Comp<CMUNuclearPrinterComponent>(rule.Printers[index]);
        var slot = _containers.EnsureContainer<ContainerSlot>(ent, DiskSlot(index));
        if (slot.ContainedEntity != null || !_containers.Insert(disk, slot))
            return;

        printer.Submitted = true;
        printer.Revision++;
        _audio.PlayPvs(DiskSound, ent);
        _popup.PopupEntity(Loc.GetString("cmu-nw-inserted"), ent, ProgressViewers(ent.Owner), true);
        UpdateBombUi(ent, rule);
    }

    private void OnAnchorButton(Entity<CMUNuclearTargetComponent> ent, ref CMUNuclearAnchorMsg args)
    {
        if (BombOperator(ent, args.Actor, true) is not { } rule)
            return;

        var xform = Transform(ent);
        if (xform.Anchored)
        {
            _xforms.Unanchor(ent, xform);
            _popup.PopupEntity(Loc.GetString("cmu-nw-ui-unanchored"), ent, PopupType.Medium);
            UpdateBombUi(ent, rule);
            return;
        }

        // The bomb has to stay on the colony surface, not ride a dropship.
        if (xform.GridUid == null || xform.GridUid != _surface)
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-ui-bad-site"), ent, args.Actor);
            return;
        }

        var coordinates = xform.Coordinates.SnapToGrid(EntityManager);
        if (TryComp(ent, out PhysicsComponent? body) && !_anchorable.TileFree(coordinates, body, ent))
        {
            _popup.PopupEntity(Loc.GetString("anchorable-occupied"), ent, args.Actor);
            return;
        }

        if (TryComp(ent, out PullableComponent? pullable) && pullable.Puller != null)
            _pulling.TryStopPull(ent, pullable);

        _xforms.SetCoordinates(ent, xform, coordinates);
        _xforms.AnchorEntity(ent, xform);
        _popup.PopupEntity(Loc.GetString(xform.Anchored ? "cmu-nw-ui-anchored" : "cmu-nw-ui-bad-site"), ent,
            PopupType.Medium);
        UpdateBombUi(ent, rule);
    }

    private void OnSafetyButton(Entity<CMUNuclearTargetComponent> ent, ref CMUNuclearSafetyMsg args)
    {
        if (BombOperator(ent, args.Actor, true) is not { } rule)
            return;

        ent.Comp.Safety = !ent.Comp.Safety;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Safety ? "cmu-nw-ui-safety-on" : "cmu-nw-ui-safety-off"), ent,
            PopupType.MediumCaution);
        UpdateBombUi(ent, rule);
    }

    private void OnStartButton(Entity<CMUNuclearTargetComponent> ent, ref CMUNuclearStartMsg args)
    {
        if (BombOperator(ent, args.Actor, true) is not { } rule)
            return;

        if (!Transform(ent).Anchored || ent.Comp.Safety)
        {
            var reason = ent.Comp.Safety ? "cmu-nw-ui-need-safety" : "cmu-nw-ui-need-anchor";
            _popup.PopupEntity(Loc.GetString(reason), ent, args.Actor);
            return;
        }

        rule.Deadline = Timing.CurTime + TimeSpan.FromSeconds(NuclearRules.FinalSeconds);
        ShowBombArmed(rule);
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-final"));
        UpdateBombUi(ent, rule);
    }

    private void OnRunButton(Entity<CMUNuclearPrinterComponent> ent, ref CMUNuclearRunMsg args)
    {
        if (Objective() is not { Deadline: null } rule || !rule.Printers.Contains(ent.Owner))
            return;

        // Anyone but a xeno may run the program; xenos only disrupt it.
        var printer = ent.Comp;
        if (HasComp<XenoComponent>(args.Actor))
            return;

        if (!CanRun(printer, Exists(printer.Disk)))
        {
            _popup.PopupEntity(Status(printer), ent, args.Actor);
            return;
        }

        if (!_power.IsPowered(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-need-power"), ent, args.Actor);
            return;
        }

        StartPrinterWork(ent, args.Actor, printer.Printed ? 60 : 15);
    }

    private void UpdateBombUi(Entity<CMUNuclearTargetComponent> ent, CMUNuclearWarRuleComponent rule)
    {
        if (!_ui.IsUiOpen(ent.Owner, CMUNuclearUi.Bomb))
            return;

        var disks = rule.Printers.Select(uid => Comp<CMUNuclearPrinterComponent>(uid).Submitted).ToArray();
        _ui.SetUiState(ent.Owner, CMUNuclearUi.Bomb,
            new CMUNuclearBombBuiState(disks, Transform(ent).Anchored, ent.Comp.Safety, rule.Deadline));
    }

    private void UpdatePrinterUi(Entity<CMUNuclearPrinterComponent> ent, CMUNuclearWarRuleComponent rule)
    {
        if (!_ui.IsUiOpen(ent.Owner, CMUNuclearUi.Printer))
            return;

        var printer = ent.Comp;
        var powered = _power.IsPowered(ent.Owner);
        var action = printer.Completed < printer.Total ? "cmu-nw-ui-run"
            : printer.Printed ? "cmu-nw-ui-reprint" : "cmu-nw-ui-print";
        _ui.SetUiState(ent.Owner, CMUNuclearUi.Printer, new CMUNuclearPrinterBuiState(printer.Channel,
            Comp<CMUNuclearMarkerComponent>(ent).Tint, printer.Completed, printer.Total, printer.StageEnd,
            Status(printer, powered),
            Loc.GetString(action), powered && rule.Deadline == null && CanRun(printer, Exists(printer.Disk))));
    }

    private void UpdateOpenUis(CMUNuclearWarRuleComponent rule)
    {
        if (rule.Target is { } target && TryComp(target, out CMUNuclearTargetComponent? bomb))
            UpdateBombUi((target, bomb), rule);

        foreach (var uid in rule.Printers)
        {
            UpdatePrinterUi((uid, Comp<CMUNuclearPrinterComponent>(uid)), rule);
        }
    }
}
