using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Crate;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Requisitions;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared._RMC14.SupplyDrop;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Requisitions;

public sealed partial class RequisitionsSystem
{
    [Dependency] private AreaSystem _airdropAreas = default!;
    [Dependency] private DialogSystem _airdropDialog = default!;
    [Dependency] private RMCMapSystem _airdropMap = default!;
    [Dependency] private SharedContainerSystem _airdropContainers = default!;
    [Dependency] private SharedHandsSystem _airdropHands = default!;
    [Dependency] private SharedPopupSystem _airdropPopup = default!;
    [Dependency] private SharedSupplyDropSystem _airdropSupply = default!;

    private const float AirdropConsoleRange = 3f;

    /// <summary>How far from the beacon cargo may land when closer tiles are taken.</summary>
    private const int AirdropScatter = 3;

    private void InitializeAirdrop()
    {
        SubscribeLocalEvent<CMUAirdropConsoleComponent, ComponentShutdown>(OnAirdropShutdown);
        SubscribeLocalEvent<CMUAirdropPrintBeaconEvent>(OnAirdropPrintBeacon);
        SubscribeLocalEvent<CMUAirdropLaunchEvent>(OnAirdropLaunch);
    }

    private void OnAirdropShutdown(Entity<CMUAirdropConsoleComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Hold is { } hold && !TerminatingOrDeleted(hold))
            QueueDel(hold);
    }

    // Made on first use rather than on map init, so maps never save one.
    private void EnsureAirdropHold(EntityUid console)
    {
        if (TryComp(console, out CMUAirdropConsoleComponent? airdrop) && !Exists(airdrop.Hold))
            airdrop.Hold = Spawn(airdrop.HoldPrototype, MapCoordinates.Nullspace);
    }

    private void OpenAirdropMenu(Entity<RequisitionsComputerComponent> computer, CMUAirdropConsoleComponent airdrop, EntityUid user)
    {
        var console = GetNetEntity(computer.Owner);
        var netUser = GetNetEntity(user);
        var options = new List<DialogOption>
        {
            new(Loc.GetString("cmu-airdrop-print-beacon", ("cost", airdrop.BeaconCost)),
                new CMUAirdropPrintBeaconEvent(console, netUser)),
        };

        var beacons = new List<Entity<CMUAirdropBeaconComponent>>();
        var query = EntityQueryEnumerator<CMUAirdropBeaconComponent>();
        while (query.MoveNext(out var uid, out var beacon))
        {
            if (AsrsFaction(beacon.Faction) == AsrsFaction(computer.Comp.Faction) && IsAirdropBeaconReady(uid))
                beacons.Add((uid, beacon));
        }

        foreach (var beacon in beacons.OrderBy(beacon => beacon.Comp.Number))
        {
            var area = _airdropAreas.TryGetArea(beacon.Owner, out _, out var areaPrototype)
                ? areaPrototype.Name
                : Loc.GetString("cmu-airdrop-unknown-area");
            options.Add(new DialogOption(
                Loc.GetString("cmu-airdrop-launch-option", ("beacon", Name(beacon)), ("area", area)),
                new CMUAirdropLaunchEvent(console, netUser, GetNetEntity(beacon.Owner))));
        }

        var orders = TryComp(airdrop.Hold, out RequisitionsElevatorComponent? hold) ? hold.Orders.Count : 0;
        _airdropDialog.OpenOptions(user,
            Loc.GetString("cmu-airdrop-title"),
            options,
            Loc.GetString(beacons.Count == 0 ? "cmu-airdrop-no-beacons" : "cmu-airdrop-choose", ("orders", orders)));
    }

    private bool IsAirdropBeaconReady(EntityUid beacon)
    {
        return TryComp(beacon, out ItemToggleComponent? toggle) &&
               toggle.Activated &&
               Transform(beacon).GridUid != null &&
               !HasComp<ThrownItemComponent>(beacon) &&
               !_airdropContainers.IsEntityInContainer(beacon);
    }

    // The menu stays open on the player, so check again that they are still at the console.
    private bool TryGetAirdropConsole(NetEntity netConsole, NetEntity netUser, out Entity<RequisitionsComputerComponent> computer,
        out CMUAirdropConsoleComponent airdrop, out EntityUid user)
    {
        computer = default;
        airdrop = default!;
        user = default;
        if (!TryGetEntity(netConsole, out var console) ||
            !TryGetEntity(netUser, out var actor) ||
            !TryComp(console, out RequisitionsComputerComponent? comp) ||
            !TryComp(console, out CMUAirdropConsoleComponent? airdropComp) ||
            !_transform.InRange(Transform(actor.Value).Coordinates, Transform(console.Value).Coordinates, AirdropConsoleRange))
        {
            return false;
        }

        computer = (console.Value, comp);
        airdrop = airdropComp;
        user = actor.Value;
        return true;
    }

    private void OnAirdropPrintBeacon(CMUAirdropPrintBeaconEvent ev)
    {
        if (!TryGetAirdropConsole(ev.Console, ev.User, out var computer, out var airdrop, out var user))
            return;

        if (!TrySpendFunds(computer.Comp.Faction, airdrop.BeaconCost))
        {
            _airdropPopup.PopupEntity(Loc.GetString("cmu-airdrop-no-funds", ("cost", airdrop.BeaconCost)),
                computer, user, PopupType.MediumCaution);
            return;
        }

        var number = 1;
        var query = EntityQueryEnumerator<CMUAirdropBeaconComponent>();
        while (query.MoveNext(out var existing))
            number = Math.Max(number, existing.Number + 1);

        var beacon = Spawn(airdrop.Beacon, Transform(user).Coordinates);
        var beaconComp = EnsureComp<CMUAirdropBeaconComponent>(beacon);
        beaconComp.Faction = computer.Comp.Faction;
        beaconComp.Number = number;
        _metaSystem.SetEntityName(beacon, Loc.GetString("cmu-airdrop-beacon-name", ("name", Name(beacon)), ("number", number)));
        _airdropHands.PickupOrDrop(user, beacon);
        _audio.PlayPvs(airdrop.PrintSound, computer);
        _adminLogs.Add(LogType.RMCRequisitionsBuy, $"{ToPrettyString(user):actor} printed airdrop beacon {number} for {airdrop.BeaconCost}");
    }

    private void OnAirdropLaunch(CMUAirdropLaunchEvent ev)
    {
        if (!TryGetAirdropConsole(ev.Console, ev.User, out var computer, out var airdrop, out var user))
            return;

        void Refuse(string message) =>
            _airdropPopup.PopupEntity(Loc.GetString(message), computer, user, PopupType.MediumCaution);

        if (!TryComp(airdrop.Hold, out RequisitionsElevatorComponent? hold) || hold.Orders.Count == 0)
        {
            Refuse("cmu-airdrop-empty");
            return;
        }

        if (airdrop.Target != null || _timing.CurTime < airdrop.NextLaunch)
        {
            Refuse("cmu-airdrop-cooldown");
            return;
        }

        if (!TryGetEntity(ev.Beacon, out var beacon) ||
            !TryComp(beacon, out CMUAirdropBeaconComponent? beaconComp) ||
            AsrsFaction(beaconComp.Faction) != AsrsFaction(computer.Comp.Faction) ||
            !IsAirdropBeaconReady(beacon.Value))
        {
            Refuse("cmu-airdrop-beacon-lost");
            return;
        }

        var target = AirdropTile(_transform.GetMapCoordinates(beacon.Value));
        if (_timing.CurTime < beaconComp.NextLaunch)
        {
            Refuse("cmu-airdrop-cooldown");
            return;
        }

        if (!_airdropAreas.CanSupplyDrop(target) || !GetAirdropLandings(target).Any())
        {
            Refuse("cmu-airdrop-covered");
            return;
        }

        airdrop.Target = target;
        airdrop.NextLaunch = _timing.CurTime + airdrop.LaunchCooldown;
        hold.Busy = true;
        beaconComp.NextLaunch = airdrop.NextLaunch;
        _airdropPopup.PopupEntity(Loc.GetString("cmu-airdrop-launched"), computer, user, PopupType.Medium);
        _adminLogs.Add(LogType.RMCRequisitionsBuy,
            $"{ToPrettyString(user):actor} airdropped {hold.Orders.Count} requisitions orders to {target}");
        _core.CreateARESLog(computer.Owner, LogCat,
            (string) $"{Name(user)} airdropped {hold.Orders.Count} ASRS orders to {target.X}, {target.Y}");
        SendUIStateAll();
    }

    private static MapCoordinates AirdropTile(MapCoordinates coordinates)
    {
        return new MapCoordinates(new Vector2(MathF.Floor(coordinates.X) + 0.5f, MathF.Floor(coordinates.Y) + 0.5f),
            coordinates.MapId);
    }

    private bool CanAirdropOn(MapCoordinates target)
    {
        return _airdropAreas.CanSupplyDrop(target) &&
               !_airdropMap.IsTileBlocked(target) &&
               _airdropMap.TryGetTileDef(target, out var tile) &&
               tile.ID != ContentTileDefinition.SpaceID &&
               _lookup.GetEntitiesInRange<CMUAirdropCargoComponent>(target, 0.45f).Count == 0 &&
               _lookup.GetEntitiesInRange<RequisitionsCrateComponent>(target, 0.45f).Count == 0;
    }

    /// <summary>Clear tiles around the beacon, nearest first. A landing crate crushes whatever is on its tile.</summary>
    private IEnumerable<MapCoordinates> GetAirdropLandings(MapCoordinates target)
    {
        var offsets = new List<Vector2>();
        for (var x = -AirdropScatter; x <= AirdropScatter; x++)
        for (var y = -AirdropScatter; y <= AirdropScatter; y++)
            offsets.Add(new Vector2(x, y));

        return offsets.OrderBy(offset => offset.LengthSquared())
            .Select(offset => target.Offset(offset))
            .Where(CanAirdropOn);
    }

    /// <summary>Spawns launched orders within the shared delivery budget, then drops them.</summary>
    private void UpdateAirdrops()
    {
        var query = EntityQueryEnumerator<CMUAirdropConsoleComponent>();
        while (query.MoveNext(out var uid, out var airdrop))
        {
            if (airdrop.Target is not { } target)
                continue;

            if (airdrop.Hold is not { } holdUid || !TryComp(holdUid, out RequisitionsElevatorComponent? hold))
            {
                airdrop.Target = null;
                continue;
            }

            if (!PrepareDelivery((holdUid, hold)))
                continue;

            airdrop.Target = null;
            hold.Busy = false;
            DropAirdrop(uid, airdrop, (holdUid, hold), target);
            SendUIStateAll();
        }
    }

    private void DropAirdrop(EntityUid console, CMUAirdropConsoleComponent airdrop, Entity<RequisitionsElevatorComponent> hold, MapCoordinates target)
    {
        var delivery = Comp<RequisitionsDeliveryComponent>(hold);
        var printAt = _transform.GetMoverCoordinates(console);
        var crate = Spawn(airdrop.Crate, MapCoordinates.Nullspace);
        var storage = Comp<EntityStorageComponent>(crate);
        var loose = new List<EntityUid>();
        var cost = 0;
        for (var i = 0; i < hold.Comp.Orders.Count; i++)
        {
            var order = hold.Comp.Orders[i];
            var root = delivery.Roots[i];
            // Before unpacking, so the firearm registry matches guns to the order they came in.
            var delivered = new Content.Server.CMU14.Requisitions.CMURequisitionsCrateDeliveredEvent(hold, i, root,
                order.Name ?? Name(root));
            RaiseLocalEvent(ref delivered);

            if (TryUnpackAirdrop(order, root, (crate, storage)))
            {
                cost += order.Cost;
                continue;
            }

            loose.Add(root);
            PrintInvoice(root, printAt, PaperRequisitionInvoice, order.Cost, order.PackedWeight);
        }

        hold.Comp.Orders.Clear();
        delivery.Roots.Clear();
        RemComp<RequisitionsDeliveryComponent>(hold);

        if (storage.Contents.ContainedEntities.Count > 0)
        {
            PrintInvoice(crate, printAt, PaperRequisitionInvoice, cost);
            loose.Insert(0, crate);
        }
        else
        {
            QueueDel(crate);
        }

        // One tile each. Without enough of them cargo has to share, and must not crush the rest of the shipment.
        var landing = new Queue<MapCoordinates>(GetAirdropLandings(target));
        var crush = landing.Count >= loose.Count;

        foreach (var cargo in loose)
        {
            LaunchAirdrop(cargo, landing.TryDequeue(out var tile) ? tile : target, crush);
        }
    }

    /// <summary>
    ///     Moves an order into the shared crate and discards its own packaging. False when it has to land by itself:
    ///     vehicles, machines, deployment crates and kits that must stay whole.
    /// </summary>
    private bool TryUnpackAirdrop(RequisitionsEntry order, EntityUid root, Entity<EntityStorageComponent> crate)
    {
        if (order.RoundLimit > 0 || order.Crate == IndustryOreShipment || order.Crate == IndustryOilShipment)
            return false;

        // An empty crate or a piece of furniture is the order itself.
        return PackAirdrop(root, crate, false);
    }

    /// <summary>
    ///     Puts cargo into the shared crate, opening crates and pry-open cases on the way so none end up nested.
    /// </summary>
    private bool PackAirdrop(EntityUid cargo, Entity<EntityStorageComponent> crate, bool wasPacked)
    {
        TryComp(cargo, out CrateOpenableComponent? openable);
        TryComp(cargo, out SpawnOnTerminateComponent? deployment);
        if (deployment != null && (openable != null || !IsItemPrototype(deployment.Spawn)))
        {
            // Prying this open leaves scrap and deploys a machine, so the crate itself is what was bought.
            return wasPacked && _entityStorage.Insert(cargo, crate, crate.Comp);
        }

        if (openable != null)
        {
            var spawns = EntitySpawnCollection.GetSpawns(openable.Spawn, _random);
            if (spawns.Count > 0 && spawns.All(spawn => IsItemPrototype(spawn)))
            {
                foreach (var spawn in spawns)
                    InsertAirdropSpawn(spawn, crate);

                QueueDel(cargo);
                return true;
            }
        }
        else if (deployment != null)
        {
            if (InsertAirdropSpawn(deployment.Spawn, crate))
            {
                // Already handed over; deleting the packaging must not spawn it again.
                RemComp<SpawnOnTerminateComponent>(cargo);
                QueueDel(cargo);
                return true;
            }
        }
        else if (HasComp<RequisitionsCrateComponent>(cargo) &&
                 TryComp(cargo, out EntityStorageComponent? packed) &&
                 packed.Contents.ContainedEntities.Count > 0)
        {
            foreach (var item in packed.Contents.ContainedEntities.ToArray())
                PackAirdrop(item, crate, true);

            // Never throw away something that was paid for.
            if (packed.Contents.ContainedEntities.Any(item => !EntityManager.IsQueuedForDeletion(item)))
                return false;

            QueueDel(cargo);
            return true;
        }

        // Whatever already came in a crate fits in this one; anything else has to be an item.
        return (wasPacked || HasComp<ItemComponent>(cargo) && _entityStorage.CanInsert(cargo, crate, crate.Comp)) &&
               _entityStorage.Insert(cargo, crate, crate.Comp);
    }

    private bool IsItemPrototype(EntProtoId id)
    {
        return _prototypeManager.TryIndex<EntityPrototype>(id, out var prototype) &&
               prototype.TryComp<ItemComponent>(CompName.Get<ItemComponent>(EntityManager.ComponentFactory), out _);
    }

    private bool InsertAirdropSpawn(EntProtoId prototype, Entity<EntityStorageComponent> crate)
    {
        var item = Spawn(prototype, MapCoordinates.Nullspace);
        if (_entityStorage.Insert(item, crate, crate.Comp))
            return true;

        Log.Error($"Airdrop item {prototype} did not fit in {ToPrettyString(crate)}.");
        QueueDel(item);
        return false;
    }

    private void LaunchAirdrop(EntityUid cargo, MapCoordinates target, bool crush)
    {
        var xform = Transform(cargo);
        if (xform.Anchored)
            _transform.Unanchor(cargo, xform);

        EnsureComp<CMUAirdropCargoComponent>(cargo);

        var fall = TimeSpan.FromSeconds(9);
        var drop = TimeSpan.FromSeconds(3);
        var open = TimeSpan.FromSeconds(2);
        EntProtoId effect = "RMCEffectAlert";
        TryComp(cargo, out CanBeSupplyDroppedComponent? settings);
        if (settings != null)
        {
            fall = settings.ArrivingSoundDelay;
            drop = settings.DropDuration;
            open = settings.OpenDelay;
            effect = settings.LandingEffectId;
        }

        _airdropSupply.LaunchSupplyDrop(cargo,
            target,
            (float) fall.TotalSeconds,
            (float) drop.TotalSeconds,
            fall + drop + open,
            crush ? settings?.LandingDamage : null,
            effect,
            settings?.ArrivingSound);
    }
}
