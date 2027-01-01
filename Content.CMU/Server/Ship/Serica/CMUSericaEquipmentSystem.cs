using System.Linq;
using Content.Server._RMC14.Marines;
using Content.Shared._RMC14.AlertLevel;
using Content.Server.Power.EntitySystems;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.Flash;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Shared.Timing;
using static Content.Shared.CMU14.Ship.Serica.SericaDeviceKind;
using Cmd = Content.Shared.CMU14.Ship.Serica.SericaCommand;
using Device = Robust.Shared.GameObjects.Entity<Content.Shared.CMU14.Ship.Serica.CMUSericaDeviceComponent>;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaEquipmentSystem : EntitySystem
{
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    [Dependency] private MarineAnnounceSystem _announce = default!;
    [Dependency] private RMCAlertLevelSystem _alerts = default!;

    private const CMUSericaDeviceUiKey Key = CMUSericaDeviceUiKey.Key;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUSericaInterlockComponent, BeforeDoorOpenedEvent>(OnDoor);
        SubscribeLocalEvent<CMUSericaChairStackComponent, ActivateInWorldEvent>(TakeChair);
        SubscribeLocalEvent<CMUSericaDeviceComponent, BoundUIOpenedEvent>(Opened);
        SubscribeLocalEvent<CMUSericaDeviceComponent, CMUSericaDeviceMessage>(Command);
        SubscribeLocalEvent<CMUSericaDeviceComponent, ActivateInWorldEvent>(Activate);
        SubscribeLocalEvent<CMUSericaDeviceComponent, ExaminedEvent>(Examine);
        SubscribeLocalEvent<CMUSericaDeviceComponent, InteractUsingEvent>(Insert);
        SubscribeLocalEvent<CMUSericaDeviceComponent, MapInitEvent>(Setup, after: [typeof(PaperSystem)]);
        InitTreatment();
        InitSupplies();
        InitEvidence();
    }

    private void TakeChair(Entity<CMUSericaChairStackComponent> stack, ref ActivateInWorldEvent args)
    {
        if (args.Handled || stack.Comp.Empty)
            return;

        var position = Transform(stack);
        var chair = SpawnAttachedTo("CMChairFolded", position.Coordinates);
        if (!_hands.TryPickupAnyHand(args.User, chair))
        {
            QueueDel(chair);
            return;
        }

        args.Handled = true;
        stack.Comp.Empty = true;
        SpawnAttachedTo(stack.Comp.Next, position.Coordinates, rotation: position.LocalRotation);
        QueueDel(stack);
    }

    private void OnDoor(Entity<CMUSericaInterlockComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (ent.Comp.Locked)
            args.Cancel();
    }

    private static bool HasPanel(SericaDeviceKind kind)
        => kind is Brig or Containment or Oxygen or Cryo or Checkout or Biomass or Gibber;

    private bool Powered(Device ent)
        => ent.Comp.Kind is not (Brig or Containment or SericaDeviceKind.Flash or Cryo or Gel or Biomass or Gibber)
            || this.IsPowered(ent.Owner, EntityManager);

    private bool Allowed(Device ent, EntityUid user)
        => !HasComp<XenoComponent>(user) && Powered(ent) &&
           (ent.Comp.Kind is not (Brig or Containment) || _access.IsAllowed(user, ent));

    private void Opened(Device ent, ref BoundUIOpenedEvent args)
    {
        if (!Allowed(ent, args.Actor))
        {
            _ui.CloseUi(ent.Owner, Key, args.Actor);
            return;
        }
        Refresh(ent);
    }

    private void Command(Device ent, ref CMUSericaDeviceMessage args)
    {
        if (args.Note is not { Length: <= 80 } || !HasPanel(ent.Comp.Kind) ||
            !_ui.IsUiOpen(ent.Owner, Key, args.Actor) || !Allowed(ent, args.Actor))
            return;

        if (Execute(ent, args.Actor, args.Command, args.Number, args.Note))
            Log.Info($"{ToPrettyString(args.Actor)} used {args.Command} on {ToPrettyString(ent)}");
        else
            _popup.PopupEntity(Loc.GetString("cmu-serica-not-ready"), ent, args.Actor);
        Refresh(ent);
    }

    internal bool Execute(Device ent, EntityUid user, Cmd command, int number = 0, string note = "")
    {
        var d = ent.Comp;
        switch (d.Kind)
        {
            case Brig:
                switch (command)
                {
                    case Cmd.Start when !d.Operating:
                        if (d.Remaining == TimeSpan.Zero)
                        {
                            if (!d.Permanent && number is not (>= 1 and <= 180))
                                return false;
                            d.Duration = d.Permanent ? TimeSpan.Zero : TimeSpan.FromMinutes(number);
                            d.Remaining = d.Duration;
                            d.Report = new string(note.Where(c => !char.IsControl(c)).Take(80).ToArray());
                        }
                        if (!SetDoors(ent, SericaDoorPart.Door, false, true))
                            return false;
                        d.Operating = true;
                        d.Deadline = _time.CurTime + d.Remaining;
                        return true;
                    case Cmd.Pause when d.Operating && !d.Permanent:
                        d.Remaining = d.Deadline > _time.CurTime ? d.Deadline - _time.CurTime : TimeSpan.Zero;
                        d.Operating = false;
                        return true;
                    case Cmd.Reset when d.Duration > TimeSpan.Zero:
                        d.Remaining = d.Duration;
                        d.Deadline = _time.CurTime + d.Duration;
                        return true;
                    case Cmd.Release:
                        return Release(ent);
                    case Cmd.Door when !d.Operating:
                        return Toggle(ent, SericaDoorPart.Door);
                    case Cmd.Flash:
                        return FireFlash(ent);
                }
                return false;
            case Containment:
                if (command == Cmd.Flash)
                    return FireFlash(ent);
                return command switch
                {
                    Cmd.Door => Toggle(ent, SericaDoorPart.Door),
                    Cmd.Shutter => Toggle(ent, SericaDoorPart.Shutter),
                    Cmd.Window => Toggle(ent, SericaDoorPart.Window),
                    _ => false,
                };
            case Checkout:
                return SetPrice(ent, user, command, number, note);
            default:
                return Treat(ent, user, command);
        }
    }

    private bool SameDeck(EntityUid first, EntityUid second)
    {
        var a = Transform(first);
        var b = Transform(second);
        return a.MapUid == b.MapUid && a.GridUid == b.GridUid;
    }

    private bool Toggle(Device ent, SericaDoorPart part)
    {
        var links = EntityQueryEnumerator<CMUSericaInterlockComponent, DoorComponent>();
        while (links.MoveNext(out var uid, out var link, out var door))
        {
            if (link.Circuit != ent.Comp.Circuit || link.Part != part || !SameDeck(ent, uid) || link.Locked)
                continue;
            return SetDoors(ent, part, door.State is DoorState.Closed or DoorState.Closing, false);
        }
        return false;
    }

    private bool SetDoors(Device ent, SericaDoorPart part, bool open, bool locked)
    {
        var found = false;
        var links = EntityQueryEnumerator<CMUSericaInterlockComponent, DoorComponent>();
        while (links.MoveNext(out var uid, out var link, out var door))
        {
            if (link.Part != part || !SameDeck(ent, uid) ||
                part != SericaDoorPart.Lockdown && link.Circuit != ent.Comp.Circuit)
                continue;
            found = true;
            link.Locked = locked;
            if (open && door.State is DoorState.Closed or DoorState.Closing)
                _doors.StartOpening(uid, door);
            if (!open && door.State is DoorState.Open or DoorState.Opening)
            {
                if (part == SericaDoorPart.Lockdown)
                    _doors.StartClosing(uid, door);
                else
                    _doors.TryClose(uid, door);
            }
        }
        return found;
    }

    private bool Release(Device ent)
    {
        var d = ent.Comp;
        d.Operating = false;
        d.Report = string.Empty;
        d.Deadline = d.Duration = d.Remaining = TimeSpan.Zero;
        return SetDoors(ent, SericaDoorPart.Door, true, false);
    }

    private bool FireFlash(Device control)
    {
        var devices = EntityQueryEnumerator<CMUSericaDeviceComponent>();
        var fired = false;
        while (devices.MoveNext(out var uid, out var bulb))
        {
            if (bulb.Kind != SericaDeviceKind.Flash || bulb.Circuit != control.Comp.Circuit || bulb.Disabled ||
                !SameDeck(control, uid) || bulb.Cooldown > _time.CurTime || !Powered((uid, bulb)))
                continue;
            bulb.Cooldown = _time.CurTime + TimeSpan.FromSeconds(15);
            UpdateVisual((uid, bulb));
            _flash.FlashArea(uid, null, 3f, TimeSpan.FromSeconds(5));
            _popup.PopupEntity(Loc.GetString("cmu-serica-flashed"), uid);
            fired = true;
        }
        return fired;
    }

    private void Activate(Device ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || HasPanel(ent.Comp.Kind) || !Allowed(ent, args.User))
            return;
        if (ent.Comp.Kind == SericaDeviceKind.Shutdown)
        {
            args.Handled = true;
            if (!Lockdown(ent))
                _popup.PopupEntity(Loc.GetString("cmu-serica-not-ready"), ent, args.User);
            return;
        }
        if (ent.Comp.Kind == SericaDeviceKind.Flash && ent.Comp.Circuit == "CL_Security" && _access.IsAllowed(args.User, ent))
            args.Handled = FireFlash(ent);
        else if (ent.Comp.Kind is Collector or Extractor or Facepaint)
            args.Handled = UseSupply(ent, args.User);
    }

    internal bool Lockdown(Device ent)
    {
        if (ent.Comp.Kind != SericaDeviceKind.Shutdown || ent.Comp.Cooldown > _time.CurTime)
            return false;

        // Both buttons read the same bank of shutters, but cool down independently.
        var links = EntityQueryEnumerator<CMUSericaInterlockComponent>();
        while (links.MoveNext(out var uid, out var link))
        {
            if (link.Part != SericaDoorPart.Lockdown || !SameDeck(ent, uid))
                continue;
            var active = !link.Locked;
            if (!SetDoors(ent, SericaDoorPart.Lockdown, !active, active))
                return false;
            ent.Comp.Cooldown = _time.CurTime + TimeSpan.FromMinutes(5);
            var current = _alerts.Get(ent) ?? RMCAlertLevels.Green;
            if (active && current < RMCAlertLevels.Red || !active && current > RMCAlertLevels.Green)
                _alerts.Set(active ? RMCAlertLevels.Red : RMCAlertLevels.Blue, null, false, false, ent);
            _announce.AnnounceARESStaging(null, Loc.GetString(active ? "cmu-serica-quarantine" : "cmu-serica-quarantine-lifted"));
            return true;
        }
        return false;
    }

    private void Examine(Device ent, ref ExaminedEvent args)
    {
        if (HasPanel(ent.Comp.Kind) && args.IsInDetailsRange)
            args.PushText(Describe(ent));
    }

    private string Describe(Device ent)
    {
        var data = ent.Comp;
        var left = data.Operating ? data.Deadline - _time.CurTime : data.Remaining;
        var seconds = Math.Max(0, (int) Math.Ceiling(left.TotalSeconds));
        return data.Kind switch
        {
            Brig => Loc.GetString(data.Permanent ? "cmu-serica-perma" : "cmu-serica-sentence",
                        ("minutes", seconds / 60), ("seconds", seconds % 60)) + "\n" +
                    Loc.GetString(data.Operating ? "cmu-serica-in-custody" :
                        data.Remaining > TimeSpan.Zero ? "cmu-serica-timer-paused" : "cmu-serica-vacant") + "\n" +
                    data.Report,
            Containment => Loc.GetString("cmu-serica-lab-ready"),
            Checkout => Loc.GetString("cmu-serica-checkout", ("amount", data.Price)) + "\n" + data.Report,
            _ => TreatmentStatus(ent),
        };
    }

    private void Refresh(Device ent)
    {
        var data = ent.Comp;
        UpdateVisual(ent);
        Cmd[] actions = data.Kind switch
        {
            Brig when data.Permanent => [Cmd.Start, Cmd.Release, Cmd.Door, Cmd.Flash],
            Brig => [Cmd.Start, Cmd.Pause, Cmd.Reset, Cmd.Release, Cmd.Door, Cmd.Flash],
            Containment => [Cmd.Door, Cmd.Shutter, Cmd.Window, Cmd.Flash],
            Checkout => [Cmd.Price, Cmd.Cancel],
            Oxygen => [Cmd.Tank],
            Gibber => [Cmd.Process, Cmd.Release],
            Cryo => [Cmd.Start, Cmd.Pause, Cmd.Auto, Cmd.Release, Cmd.Eject],
            Biomass => [Cmd.Process, Cmd.Eject, Cmd.Laser, Cmd.Incision, Cmd.Incinerator, Cmd.Extractor,
                Cmd.Grinder, Cmd.Sleeper, Cmd.Splints],
            _ => [],
        };
        var field = data.Kind switch
        {
            Brig when !data.Permanent => Loc.GetString("cmu-serica-minutes"),
            Checkout => Loc.GetString("cmu-serica-amount"),
            _ => null,
        };
        _ui.SetUiState(ent.Owner, Key, new CMUSericaDeviceState(Name(ent), Describe(ent),
            actions, field, data.Kind == Brig ? 5 : data.Price, data.Kind is Brig or Checkout));
    }

    private void UpdateVisual(Device ent)
    {
        var d = ent.Comp;
        if (d.Kind is not (Cryo or SericaDeviceKind.Flash or Gibber or Biomass))
            return;
        var active = d.Operating || d.Kind == SericaDeviceKind.Flash && d.Cooldown > _time.CurTime + TimeSpan.FromSeconds(14);
        var loaded = d.Disabled || First(ent, d.Kind == Biomass ? Feed : Bed) != null;
        _appearance.SetData(ent.Owner, CMUSericaDeviceVisuals.State, active ? "Active" : loaded ? "Loaded" : "Idle");
    }

    public override void Update(float frameTime)
    {
        var devices = EntityQueryEnumerator<CMUSericaDeviceComponent>();
        while (devices.MoveNext(out var uid, out var device))
        {
            if (device.NextTick > _time.CurTime)
                continue;
            device.NextTick = _time.CurTime + TimeSpan.FromSeconds(1);
            Tick((uid, device));
            UpdateVisual((uid, device));
            if (HasPanel(device.Kind) && _ui.IsUiOpen(uid, Key))
                Refresh((uid, device));
        }
    }

    internal void Tick(Device ent)
    {
        var d = ent.Comp;
        if (d.Kind == Brig && d.Operating && !d.Permanent && _time.CurTime >= d.Deadline)
        {
            Release(ent);
            _popup.PopupEntity(Loc.GetString("cmu-serica-served"), ent);
        }
        if (d.Kind is Cryo or Gibber or Biomass && d.Operating)
            ProcessTreatment(ent);
    }
}
