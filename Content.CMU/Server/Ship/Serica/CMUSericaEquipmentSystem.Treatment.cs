using System.Linq;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Organs;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.FixedPoint;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Robust.Shared.Containers;
using static Content.Shared.CMU14.Ship.Serica.SericaDeviceKind;
using Cmd = Content.Shared.CMU14.Ship.Serica.SericaCommand;
using Device = Robust.Shared.GameObjects.Entity<Content.Shared.CMU14.Ship.Serica.CMUSericaDeviceComponent>;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaEquipmentSystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedDoAfterSystem _delays = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private GibbingSystem _gib = default!;

    [Dependency] private InventorySystem _inventory = default!;

    private const string Feed = "serica-feed";
    private const string Bed = "serica-patient";

    private void InitTreatment()
    {
        SubscribeLocalEvent<CMUSericaDeviceComponent, DragDropTargetEvent>(Drag);
        SubscribeLocalEvent<CMUSericaDeviceComponent, CMUSericaInsertEvent>(Inserted);
        SubscribeLocalEvent<CMUSericaDeviceComponent, ContainerRelayMovementEntityEvent>(Escape);
        SubscribeLocalEvent<CMUSericaDeviceComponent, EntityTerminatingEvent>(Evacuate);
    }

    private void Setup(Device ent, ref MapInitEvent args)
    {
        if (ent.Comp.Kind is not (Oxygen or Cryo or Biomass or Gibber))
            return;

        var supply = _containers.EnsureContainer<Container>(ent, Feed);
        _containers.EnsureContainer<ContainerSlot>(ent, Bed);
        if (ent.Comp.Kind == Biomass)
            ent.Comp.Biomass = 1000;
        if (ent.Comp.Kind == Oxygen)
        {
            for (var i = 0; i < 10; i++)
                _containers.Insert(SpawnAtPosition("RMCGasTankOxygenFilled", Transform(ent).Coordinates), supply);
        }
    }

    private EntityUid? First(EntityUid device, string slot = Feed)
        => _containers.TryGetContainer(device, slot, out var container) &&
           container.ContainedEntities.Count > 0 ? container.ContainedEntities[0] : null;

    private void Insert(Device ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Allowed(ent, args.User))
            return;

        var item = args.Used;
        if (ent.Comp.Kind is not (Oxygen or Cryo or Biomass))
        {
            args.Handled = ApplySupply(ent, args.User, item);
            return;
        }

        if (!_containers.TryGetContainer(ent, Feed, out var feed))
            return;

        var accepted = ent.Comp.Kind switch
        {
            Oxygen => feed.ContainedEntities.Count < 10 && HasComp<GasTankComponent>(item) &&
                MetaData(item).EntityPrototype?.ID.Contains("Oxygen", StringComparison.OrdinalIgnoreCase) == true,
            Cryo => feed.ContainedEntities.Count == 0 && _solutions.TryGetSolution(item, "beaker", out _, out _),
            Biomass => feed.ContainedEntities.Count == 0 && HasComp<XenoHeartComponent>(item),
            _ => false,
        };
        if (!accepted || !_hands.TryDropIntoContainer(args.User, item, feed))
            return;

        args.Handled = true;
        Refresh(ent);
    }

    private void Drag(Device ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || ent.Comp.Kind is not (Cryo or Gibber) || !Allowed(ent, args.User) ||
            !CanAdmit(ent, args.Dragged))
            return;

        var ev = new CMUSericaInsertEvent(GetNetEntity(args.Dragged));
        args.Handled = _delays.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User,
            TimeSpan.FromSeconds(ent.Comp.Kind == Cryo ? 2 : HasComp<HumanoidProfileComponent>(args.Dragged) ? 30 : 3), ev, ent.Owner, args.Dragged)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2,
        });
    }

    private bool CanAdmit(Device ent, EntityUid patient)
    {
        if (!Exists(patient) || !HasComp<MobStateComponent>(patient))
            return false;
        if (ent.Comp.Kind == Gibber)
        {
            if (HasComp<SynthComponent>(patient) || _hands.EnumerateHeld(patient).Any())
                return false;
            if (TryComp<InventoryComponent>(patient, out var inventory))
            {
                var slots = _inventory.GetSlotEnumerator((patient, inventory));
                if (slots.NextItem(out _))
                    return false;
            }
        }
        else if (HasComp<XenoComponent>(patient))
            return false;

        return First(ent, Bed) == null && !_containers.IsEntityInContainer(patient) &&
               Transform(ent).Coordinates.TryDistance(EntityManager, Transform(patient).Coordinates, out var distance)
               && distance < 2.25f;
    }

    private void Inserted(Device ent, ref CMUSericaInsertEvent args)
    {
        if (!args.Cancelled && !args.Handled && Allowed(ent, args.User))
            args.Handled = Admit(ent, GetEntity(args.Patient));
    }

    internal bool Admit(Device ent, EntityUid patient)
    {
        if (ent.Comp.Kind is not (Cryo or Gibber) || !CanAdmit(ent, patient) ||
            !_containers.TryGetContainer(ent, Bed, out var bed) || !_containers.Insert(patient, bed))
            return false;
        ent.Comp.Temperature = 293;
        Refresh(ent);
        return true;
    }

    private void Escape(Device ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.Kind is Cryo or Gibber)
            Eject(ent, Bed);
    }

    private void Evacuate(Device ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Kind is Cryo or Gibber && First(ent, Bed) is { } patient && !TerminatingOrDeleted(patient))
            Eject(ent, Bed);
    }

    private bool Eject(Device ent, string slot, EntityUid? user = null)
    {
        if (First(ent, slot) is not { } item || !_containers.TryGetContainer(ent, slot, out var container) ||
            !_containers.Remove(item, container))
            return false;

        if (slot == Bed)
        {
            ent.Comp.Operating = false;
            ent.Comp.Temperature = 293;
        }
        else if (user != null)
            _hands.TryPickupAnyHand(user.Value, item);
        return true;
    }

    private string TreatmentStatus(Device ent)
    {
        var d = ent.Comp;
        var passenger = First(ent, Bed);
        var supply = First(ent);
        var empty = Loc.GetString("cmu-serica-empty");
        var patient = passenger is { } uid ? Name(uid) : empty;
        var device = supply is { } unit ? Name(unit) : empty;
        switch (d.Kind)
        {
            case Cryo:
                var damage = passenger is { } occupant && HasComp<DamageableComponent>(occupant)
                    ? _damage.GetTotalDamage(occupant).Float() : 0;
                var volume = supply is { } beaker && _solutions.TryGetSolution(beaker, "beaker", out _, out var sol)
                    ? sol.Volume.Float() : 0;
                return Loc.GetString("cmu-serica-cryo", ("patient", patient), ("temp", d.Temperature),
                    ("damage", Math.Round(damage, 1)), ("beaker", device), ("units", volume),
                    ("auto", Switch(d.Automatic)), ("active", Switch(d.Operating)));
            case Gibber:
                return Loc.GetString("cmu-serica-gibber", ("patient", patient), ("active", Switch(d.Operating)));
            case Oxygen:
                return Loc.GetString("cmu-serica-oxygen", ("count", _containers.GetContainer(ent, Feed).ContainedEntities.Count));
            case Biomass:
                return Loc.GetString("cmu-serica-biomass", ("count", d.Biomass), ("organ", device),
                    ("pending", d.Queue.Count), ("price", TankPrice(d)), ("splints", SplintPrice(d)));
            default:
                return string.Empty;
        }

        string Switch(bool on) => Loc.GetString(on ? "cmu-serica-on" : "cmu-serica-off");
    }

    private static int SplintPrice(CMUSericaDeviceComponent d) => Math.Max(100, 800 - 100 * d.SplintsPrinted);

    private static int TankPrice(CMUSericaDeviceComponent d) => Math.Min(1000, 300 + 100 * d.TanksPrinted);

    private bool Treat(Device ent, EntityUid user, Cmd cmd)
    {
        var d = ent.Comp;
        switch (d.Kind)
        {
            case Oxygen:
                return cmd == Cmd.Tank && Eject(ent, Feed, user);
            case Cryo:
                switch (cmd)
                {
                    case Cmd.Start when First(ent, Bed) != null:
                        d.Operating = true;
                        return true;
                    case Cmd.Pause:
                        d.Operating = false;
                        return true;
                    case Cmd.Auto:
                        d.Automatic = !d.Automatic;
                        return true;
                    case Cmd.Eject:
                        return Eject(ent, Feed, user);
                    case Cmd.Release:
                        return Eject(ent, Bed);
                }
                return false;
            case Gibber:
                if (cmd == Cmd.Release)
                    return Eject(ent, Bed);
                if (cmd != Cmd.Process || d.Operating || First(ent, Bed) == null)
                    return false;
                d.Deadline = _time.CurTime + TimeSpan.FromSeconds(4);
                d.Operator = user;
                d.Operating = true;
                return true;
            case Biomass:
                if (cmd == Cmd.Eject && !d.Operating)
                    return Eject(ent, Feed, user);
                if (cmd == Cmd.Process && !d.Operating && First(ent) is { } input && !TerminatingOrDeleted(input))
                {
                    d.ProcessingOrgan = true;
                    d.Operating = true;
                    d.Deadline = _time.CurTime + TimeSpan.FromSeconds(2);
                    return true;
                }
                if (d.Queue.Count >= 10 || cmd is not (Cmd.Laser or Cmd.Incision or Cmd.Incinerator or Cmd.Extractor
                    or Cmd.Sleeper or Cmd.Grinder or Cmd.Splints))
                    return false;
                var price = cmd switch
                {
                    Cmd.Sleeper or Cmd.Grinder => 500,
                    Cmd.Splints => SplintPrice(d),
                    Cmd.Laser => 3000,
                    Cmd.Incision => 1500,
                    Cmd.Incinerator => TankPrice(d),
                    _ => 1000,
                };
                if (price > d.Biomass)
                    return false;
                if (cmd == Cmd.Incinerator)
                    d.TanksPrinted++;
                if (cmd == Cmd.Splints)
                    d.SplintsPrinted++;
                d.Biomass -= price;
                d.Queue.Enqueue(cmd);
                if (!d.Operating)
                {
                    d.Deadline = _time.CurTime + TimeSpan.FromSeconds(2);
                    d.Operating = true;
                }
                return true;
        }
        return false;
    }

    private void ProcessTreatment(Device ent)
    {
        var d = ent.Comp;
        if (!Powered(ent))
        {
            if (d.Kind is Cryo or Gibber)
                Eject(ent, Bed);
            return;
        }
        if (d.Kind == Cryo)
        {
            Chill(ent);
            return;
        }
        if (_time.CurTime < d.Deadline)
            return;

        d.Operating = false;
        if (d.Kind == Gibber)
        {
            if (First(ent, Bed) is { } mob && Eject(ent, Bed))
            {
                Log.Info($"{ToPrettyString(d.Operator)} processed {ToPrettyString(mob)} in {ToPrettyString(ent)}");
                var xeno = TryComp<XenoComponent>(mob, out var alien);
                var human = HasComp<HumanoidProfileComponent>(mob);
                var count = xeno ? 1 + Math.Clamp(alien!.Tier, 0, 5) : human ? 3 : 2;
                var meat = xeno ? "FoodMeatXeno" : human ? "FoodMeatHuman" : "FoodMeat";
                _gib.Gib(mob, user: d.Operator);
                for (var i = 0; i < count; i++)
                    SpawnAtPosition(meat, Transform(ent).Coordinates);
            }
            return;
        }

        if (d.Kind != Biomass)
            return;
        if (d.ProcessingOrgan && First(ent) is { } organ && HasComp<XenoHeartComponent>(organ))
        {
            d.ProcessingOrgan = false;
            // Remove it from the feed slot now. QueueDel alone leaves it usable until the end of the tick.
            if (Eject(ent, Feed))
            {
                // CM14 preserves heart tier on extraction. The donor caste is no longer available here.
                d.Biomass += MetaData(organ).EntityPrototype?.ID switch
                {
                    "RMCOrganXenoHeartT1" => 800,
                    "RMCOrganXenoHeartT2" => 2000,
                    "RMCOrganXenoHeartT3" => 3000,
                    "RMCOrganXenoHeartTQ" => 8000,
                    _ => 1000,
                };
                QueueDel(organ);
            }
        }
        else if (d.Queue.TryDequeue(out var cmd))
        {
            var prototype = cmd switch
            {
                Cmd.Grinder => "CMUSericaGrinderDisk",
                Cmd.Sleeper => "CMUSericaSleeperDisk",
                Cmd.Splints => "CMUSericaFiberSplints",
                Cmd.Laser => "CMScalpelLaser",
                Cmd.Incision => "CMScalpelManager",
                Cmd.Incinerator => "RMCTankFlamerUpgraded",
                _ => Folded,
            };
            SpawnAtPosition(prototype, Transform(ent).Coordinates);
        }

        if (d.Queue.Count > 0)
        {
            d.Operating = true;
            d.Deadline = _time.CurTime + TimeSpan.FromSeconds(2);
        }
    }

    private void Chill(Device ent)
    {
        var d = ent.Comp;
        if (First(ent, Bed) is not { } patient || _mob.IsDead(patient) ||
            !TryComp<DamageableComponent>(patient, out var body))
        {
            Eject(ent, Bed);
            d.Operating = false;
            return;
        }

        d.Temperature = Math.Max(80, d.Temperature - 40);
        var healing = new DamageSpecifier();
        var active = false;
        if (First(ent) is { } beaker && _solutions.TryGetSolution(beaker, "beaker", out var sol, out var meds))
        {
            foreach (var reagent in new[] { "CMCryoxadone", "CMUCryoxadone", "CMClonexadone" })
            {
                if (meds.GetTotalPrototypeQuantity(reagent) < 1)
                    continue;
                _solutions.RemoveReagent(sol.Value, reagent, 1);
                active = true;
                break;
            }
        }

        foreach (var (kind, value) in _damage.GetAllDamage((patient, body)).DamageDict)
        {
            if (value <= 0 || kind.Id is not ("Blunt" or "Slash" or "Piercing" or "Heat" or "Asphyxiation" or "Poison"))
                continue;
            if (!active && d.Temperature > 210 && kind != "Asphyxiation")
                continue;
            var rate = kind == "Asphyxiation" ? 1 : Math.Min(1, 20 / value.Float());
            healing.DamageDict[kind] = -FixedPoint2.New(active ? rate + 2 : rate);
        }
        if (healing.DamageDict.Count > 0)
            _damage.TryChangeDamage(patient, healing, ignoreResistances: true, interruptsDoAfters: false, origin: ent.Owner);
        else if (d.Automatic && d.Temperature <= 210)
            Eject(ent, Bed);
    }
}
