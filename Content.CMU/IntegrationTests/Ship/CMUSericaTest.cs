using System;
using System.Linq;
using System.Numerics;
using Content.Client.Paper;
using Content.Client.Storage.Visualizers;
using SpriteComponent = Robust.Client.GameObjects.SpriteComponent;
using SpriteSystem = Robust.Client.GameObjects.SpriteSystem;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Monitor.Systems;
using Content.Server.CMU14.Radio;
using Content.Server.CMU14.Dropship.MultiDeck;
using Content.Server.CMU14.Ops.ThirdParty;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.Explosion.Components;
using Content.Server.CMU14.TacticalMap.Reconstruction;
using Content.Shared.CMU14.TacticalMap.Reconstruction;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared._RMC14.Marines.Access;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Server.CMU14.Ship.Serica;
using Content.Server.CMU14.WithdrawConsole;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Preferences;
using Content.Server.Nuke;
using Content.Server.Power.Components;
using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.AlertLevel;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Deploy;
using Content.Shared._RMC14.Synth;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Forensics.Components;
using Content.Shared.Paper;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DragDrop;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.DoAfter;
using Content.Shared.Storage;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Cmd = Content.Shared.CMU14.Ship.Serica.SericaCommand;
using Kind = Content.Shared.CMU14.Ship.Serica.SericaDeviceKind;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Xenonids.Burrow;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared._RMC14.Evacuation;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared.CMU14.MedVendorLock;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.CMU14.Medical.Treatment.Surgery;
using Content.Shared.Kitchen.Components;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Light;
using Content.Shared.Maps;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaOrder;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaPhase;

namespace Content.IntegrationTests.CMU.Ship;

public abstract class CMUSericaMapTest : GameTest
{
    protected static readonly ProtoId<GameMapPrototype> Serica = "CMUSerica";
    protected static readonly ProtoId<Content.Shared.CMU14.util.PlatoonPrototype> Marines = "USCM";
    protected static readonly Vector2i Target = new(4, -3);
    protected CMUSericaSystem Flight => Server.System<CMUSericaSystem>();
    protected SharedMapSystem Maps => Server.System<SharedMapSystem>();

    protected Entity<CMUSericaFlightComponent> Load(string faction = "govfor", int zoneX = 0)
    {
        var surface = Maps.CreateMap(runMapInit: true);
        var terrain = SEntMan.EnsureComponent<MapGridComponent>(surface);
        SEntMan.EnsureComponent<RMCPlanetComponent>(surface);
        var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -40; x <= 40; x++)
        for (var y = -50; y <= 50; y++)
            tiles.Add((new Vector2i(x, y), floor));
        Maps.SetTiles(surface, terrain, tiles);
        if (zoneX is < -40 or > 40)
            Maps.SetTile(surface, terrain, new Vector2i(zoneX, 0), floor);
        SEntMan.SpawnAttachedTo("CMDropshipDestination", new EntityCoordinates(surface, new Vector2(zoneX + 0.5f, 0.5f)));
        return LoadShip(surface, faction);
    }

    protected Entity<CMUSericaFlightComponent> LoadShip(EntityUid surface, string faction = "govfor")
    {
        var deck = Server.System<GameTicker>().LoadGameMap(SProtoMan.Index(Serica),
            out _, DeserializationOptions.Default with { InitializeMaps = true }).Single();
        Entity<CMUSericaFlightComponent> ship = (deck, SEntMan.GetComponent<CMUSericaFlightComponent>(deck));
        foreach (var level in SEntMan.QueryEntities<CMUSericaDeckComponent>())
        {
            SEntMan.EnsureComponent<Content.Shared.CMU14.ShipFactionComponent>(level.Owner).Faction = faction;
            Flight.ConfigureDeck(level.Owner, faction);
        }
        Assert.That(Flight.Prepare(ship), Is.True);
        Assert.That(ship.Comp.Surface, Is.EqualTo(surface));
        Assert.That(ship.Comp.Decks, Has.Count.EqualTo(4));
        Assert.That(ship.Comp.Exits, Is.Not.Empty);
        Assert.That(ship.Comp.Zones, Is.Not.Empty);
        Assert.That(SEntMan.QueryEntities<CMUSericaConsoleComponent>().Count(), Is.EqualTo(1));
        Assert.That(SEntMan.QueryEntities<CMUSericaReactorComponent>().Count(), Is.EqualTo(12));
        return ship;
    }

    protected CMUSericaPhase Phase(EntityUid uid) => SEntMan.GetComponent<CMUSericaDeckComponent>(uid).Phase;
    protected EntityUid? Map(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).MapUid;

}

[TestFixture]
public sealed class CMUSericaTest : CMUSericaMapTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private Entity<CMUSericaDeviceComponent> Device(Kind kind, string? circuit = null)
    {
        var device = SEntMan.QueryEntities<CMUSericaDeviceComponent>()
            .First(c => c.Comp.Kind == kind && (circuit == null || c.Comp.Circuit == circuit));
        return device;
    }

    [Test]
    public async Task MedicalCircuitFailureEjectsOccupantAndLeavesResearchPowered()
    {
        EntityCoordinates wall = default;
        string controller = string.Empty;
        EntityUid patient = default;
        await Server.WaitAssertion(() => Load());
        await Server.WaitRunTicks(40);
        await Server.WaitAssertion(() =>
        {
            var areas = Server.System<AreaSystem>();
            var power = Server.System<SharedRMCPowerSystem>();
            var system = Server.System<CMUSericaEquipmentSystem>();
            var cryo = Device(Kind.Cryo);
            Assert.That(power.IsPowered(cryo), Is.True, "Medical power at round start");
            Assert.That(power.IsPowered(Device(Kind.Biomass)), Is.True, "Research power at round start");
            Assert.That(areas.TryGetArea(cryo.Owner, out var med, out _), Is.True);
            var apc = SEntMan.QueryEntities<RMCApcComponent>().Single(a =>
                areas.TryGetArea(a.Owner, out var room, out _) && room.Value.Owner == med!.Value.Owner);
            wall = SEntMan.GetComponent<TransformComponent>(apc.Owner).Coordinates;
            controller = SEntMan.GetComponent<MetaDataComponent>(apc.Owner).EntityPrototype!.ID;
            var position = SEntMan.GetComponent<TransformComponent>(cryo.Owner).Coordinates;
            patient = SEntMan.SpawnAttachedTo("MobHuman", position);
            Assert.That(system.Admit(cryo, patient), Is.True);
            Assert.That(system.Execute(cryo, patient, Cmd.Start), Is.True);
            SEntMan.DeleteEntity(apc.Owner);
            power.RecalculatePower();
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var power = Server.System<SharedRMCPowerSystem>();
            var cryo = Device(Kind.Cryo);
            Assert.That(power.IsPowered(cryo), Is.False, "APC disconnected");
            Assert.That(power.IsPowered(Device(Kind.Biomass)), Is.True, "Separate research circuit");
            Server.System<CMUSericaEquipmentSystem>().Tick(cryo);
            Assert.That(Server.System<SharedContainerSystem>().IsEntityInContainer(patient), Is.False);
            SEntMan.SpawnAttachedTo(controller, wall);
            power.RecalculatePower();
        });
        await Server.WaitRunTicks(40);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedRMCPowerSystem>().IsPowered(Device(Kind.Cryo)), Is.True, "APC replaced"));
    }

    [Test]
    public async Task SourceMachinesAndEquipmentLoadWithWorkingInventories()
    {
        await Server.WaitAssertion(() =>
        {
            Load();
            Assert.That(SEntMan.QueryEntities<RMCAlertLevelDisplayComponent>().Count(), Is.GreaterThanOrEqualTo(30));
            Assert.That(SEntMan.QueryEntities<RMCSyntheticMaintenanceStationComponent>().Count(), Is.EqualTo(4));
            Assert.That(SEntMan.QueryEntities<RMCDeployableComponent>()
                .Count(c => SEntMan.GetComponent<MetaDataComponent>(c.Owner).EntityPrototype!.ID is
                    "CMUSericaReqTent" or "CMUSericaMedicalTent" or "CMUSericaCommandTent" or "CMUSericaMessTent"),
                Is.GreaterThanOrEqualTo(4));
            var juicer = SEntMan.QueryEntities<MetaDataComponent>().Single(d => d.Comp.EntityPrototype?.ID
                .StartsWith("CMUSericaJuicer") == true);
            var slot = Server.System<SharedContainerSystem>().GetContainer(juicer.Owner, "beakerSlot");
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(slot.ContainedEntities.Single()).EntityPrototype?.ID,
                Is.EqualTo("CMBeakerLarge"));
            var cases = SEntMan.QueryEntities<StorageComponent>().ToArray();
            void Check(string id, int number, int contents)
            {
                var group = cases.Where(c => SEntMan.GetComponent<MetaDataComponent>(c.Owner).EntityPrototype?.ID
                    .StartsWith("CMUSerica" + id) == true).ToArray();
                Assert.That(group, Has.Length.EqualTo(number), id);
                foreach (var storage in group)
                    Assert.That(storage.Comp.StoredItems, Has.Count.EqualTo(contents), id);
            }

            Check("BoxOfBloodBags", 3, 7);
            Check("BoxOfSpareIDs", 3, 7);
            Check("EvidenceBagBox", 2, 6);
            Check("FloraDiskBox", 1, 14);
            Check("BoxOfCompanyBaseballCaps", 1, 7);
            Check("XenomorphTagCase", 1, 8);
            Check("WeyYuEquipmentLockbox", 1, 3);
            Assert.That(SEntMan.QueryEntities<CMUSericaTrackerComponent>().Count(), Is.EqualTo(7));
            var oxygen = Device(Kind.Oxygen);
            var tankStore = Server.System<SharedContainerSystem>().GetContainer(oxygen, "serica-feed");
            Assert.That(tankStore.ContainedEntities, Has.Count.EqualTo(10));
            var user = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(oxygen).Coordinates);
            Assert.That(Server.System<CMUSericaEquipmentSystem>().Execute(oxygen, user, Cmd.Tank), Is.True);
            Assert.That(tankStore.ContainedEntities, Has.Count.EqualTo(9));
            Assert.That(Server.System<SharedHandsSystem>().TryGetActiveItem(user, out var tank), Is.True);
            var use = new InteractUsingEvent(user, tank!.Value, oxygen, SEntMan.GetComponent<TransformComponent>(oxygen).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(oxygen, use);
            Assert.That(use.Handled, Is.True);
            Assert.That(tankStore.ContainedEntities, Has.Count.EqualTo(10));
        });
    }

    [Test]
    public async Task CellTimersAndResearchLockdownAreIsolatedByTheirSourceCircuits()
    {
        await Server.WaitAssertion(() =>
        {
            Load();
            var system = Server.System<CMUSericaEquipmentSystem>();
            var doorSystem = Server.System<SharedDoorSystem>();
            var links = SEntMan.QueryEntities<CMUSericaInterlockComponent>().ToArray();
            var devices = SEntMan.QueryEntities<CMUSericaDeviceComponent>().ToArray();
            Assert.That(devices.Count(d => d.Comp.Kind == Kind.Brig), Is.EqualTo(4));
            Assert.That(devices.Count(d => d.Comp.Kind == Kind.Flash), Is.EqualTo(7));
            Assert.That(devices.Count(d => d.Comp.Kind == Kind.Containment), Is.EqualTo(2));
            var panel = Device(Kind.Brig, "Cell 1");
            var user = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(panel).Coordinates);
            var door = links.Single(l => l.Comp.Circuit == "Cell 1");
            Assert.That(system.Execute(panel, user, Cmd.Start, -1), Is.False);
            Assert.That(system.Execute(panel, user, Cmd.Start, 7, "test"), Is.True);
            Assert.That(door.Comp.Locked, Is.True);
            Assert.That(doorSystem.CanOpen(door.Owner), Is.False);
            Assert.That(links.Where(l => l.Comp.Circuit != "Cell 1").All(l => !l.Comp.Locked), Is.True);
            Assert.That(system.Execute(panel, user, Cmd.Pause), Is.True);
            Assert.That(system.Execute(panel, user, Cmd.Start), Is.True);
            Assert.That(system.Execute(panel, user, Cmd.Reset), Is.True);
            Assert.That(panel.Comp.Remaining, Is.EqualTo(TimeSpan.FromMinutes(7)));
            panel.Comp.Deadline = TimeSpan.Zero;
            system.Tick(panel);
            Assert.That(door.Comp.Locked, Is.False);
            Assert.That(panel.Comp.Operating, Is.False);

            var perma = Device(Kind.Brig, "Perma 1");
            Assert.That(system.Execute(perma, user, Cmd.Start), Is.True);
            system.Tick(perma);
            Assert.That(links.Count(l => l.Comp.Circuit == "Perma 1" && l.Comp.Locked), Is.EqualTo(2));
            Assert.That(system.Execute(perma, user, Cmd.Release), Is.True);
            var shutdown = Device(Kind.Shutdown);
            Assert.That(system.Lockdown(shutdown), Is.True);
            Assert.That(system.Lockdown(shutdown), Is.False);
            Assert.That(links.Count(l => l.Comp.Part == SericaDoorPart.Lockdown && l.Comp.Locked), Is.EqualTo(6));
            Assert.That(links.Count(l => l.Comp.Locked), Is.EqualTo(6));
            Assert.That(links.Count(l => l.Comp.Circuit is "Biohazard Storage" or "Containment Cell 1"), Is.EqualTo(7));
            shutdown.Comp.Cooldown = TimeSpan.Zero;
            system.Tick(shutdown);
            Assert.That(links.Count(l => l.Comp.Locked), Is.EqualTo(6));
            var other = devices.Single(d => d.Comp.Kind == Kind.Shutdown && d.Owner != shutdown.Owner);
            Assert.That(system.Lockdown(other), Is.True);
            Assert.That(links.Any(l => l.Comp.Locked), Is.False);
            Assert.That(door.Comp.Locked, Is.False);
        });
    }

    [Test]
    public async Task CryoAdmitsOnlyOnePatientAndEjectsAfterTreatment()
    {
        await Server.WaitAssertion(() =>
        {
            Load();
            var system = Server.System<CMUSericaEquipmentSystem>();
            var cryo = Device(Kind.Cryo);
            // This fixture drives treatment synchronously, before the first area power tick.
            var receiver = SEntMan.GetComponent<ApcPowerReceiverComponent>(cryo);
            receiver.Powered = true;
            var position = SEntMan.GetComponent<TransformComponent>(cryo).Coordinates;
            var staff = SEntMan.SpawnAttachedTo("MobHuman", position);
            var patient = SEntMan.SpawnAttachedTo("MobHuman", position);
            var damage = Server.System<DamageableSystem>();
            damage.TryChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Heat"] = 5 } }, true);
            var health = SEntMan.GetComponent<DamageableComponent>(patient);
            Assert.That(damage.GetTotalDamage((patient, health)).Float(), Is.GreaterThan(0));
            var drag = new CanDropTargetEvent(staff, patient);
            SEntMan.EventBus.RaiseLocalEvent(cryo.Owner, ref drag);
            Assert.That(drag.CanDrop, Is.True);
            Assert.That(system.Admit(cryo, patient), Is.True);
            Assert.That(system.Admit(cryo, staff), Is.False);
            Assert.That(system.Execute(cryo, staff, Cmd.Start), Is.True);
            var containers = Server.System<SharedContainerSystem>();
            var beaker = SEntMan.SpawnAttachedTo("CMBeaker", position);
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solution, out var meds), Is.True);
            Assert.That(solutions.TryAddReagent(solution!.Value, "CMCryoxadone", 1), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(staff, beaker), Is.True);
            var insert = new InteractUsingEvent(staff, beaker, cryo.Owner, position);
            SEntMan.EventBus.RaiseLocalEvent(cryo.Owner, insert);
            Assert.That(insert.Handled, Is.True);
            system.Tick(cryo);
            Assert.That(meds!.Volume.Float(), Is.Zero);
            Assert.That(damage.GetTotalDamage(patient).Float(), Is.LessThan(4));
            for (var i = 0; i < 15 && cryo.Comp.Operating; i++)
                system.Tick(cryo);
            Assert.That(damage.GetTotalDamage((patient, health)).Float(), Is.Zero);
            Assert.That(containers.IsEntityInContainer(patient), Is.False);
            Assert.That(cryo.Comp.Operating, Is.False);
            Assert.That(system.Admit(cryo, patient), Is.True);
            Assert.That(system.Execute(cryo, staff, Cmd.Start), Is.True);
            receiver.Powered = false;
            system.Tick(cryo);
            Assert.That(containers.IsEntityInContainer(patient), Is.False);
            Assert.That(cryo.Comp.Operating, Is.False);
        });
    }

    [Test]
    public async Task ResearchConsumesOneHeartPerCycleAndRequiresPaidPrints()
    {
        await Server.WaitAssertion(() =>
        {
            Load();
            var system = Server.System<CMUSericaEquipmentSystem>();
            var lab = Device(Kind.Biomass);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(lab).Powered = true;
            var position = SEntMan.GetComponent<TransformComponent>(lab).Coordinates;
            var staff = SEntMan.SpawnAttachedTo("MobHuman", position);
            Assert.That(lab.Comp.Biomass, Is.EqualTo(1000));
            var heart = SEntMan.SpawnAttachedTo("RMCOrganXenoHeart", position);
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(staff, heart), Is.True);
            var insert = new InteractUsingEvent(staff, heart, lab.Owner, position);
            SEntMan.EventBus.RaiseLocalEvent(lab.Owner, insert);
            Assert.That(insert.Handled, Is.True);
            Assert.That(system.Execute(lab, staff, Cmd.Process), Is.True);
            Assert.That(system.Execute(lab, staff, Cmd.Process), Is.False);
            Assert.That(system.Execute(lab, staff, Cmd.Eject), Is.False);
            lab.Comp.Deadline = TimeSpan.Zero;
            system.Tick(lab);
            Assert.That(lab.Comp.Biomass, Is.EqualTo(2000));
            Assert.That(system.Execute(lab, staff, Cmd.Process), Is.False);
            Assert.That(system.Execute(lab, staff, Cmd.Laser), Is.False);
            Assert.That(system.Execute(lab, staff, Cmd.Extractor), Is.True);
            Assert.That(system.Execute(lab, staff, Cmd.Sleeper), Is.True);
            Assert.That(system.Execute(lab, staff, Cmd.Grinder), Is.True);
            Assert.That(system.Execute(lab, staff, Cmd.Extractor), Is.False);
            for (var i = 0; i < 2; i++)
            {
                lab.Comp.Deadline = TimeSpan.Zero;
                system.Tick(lab);
            }
            lab.Comp.Deadline = TimeSpan.Zero;
            system.Tick(lab);
            Assert.That(lab.Comp.Biomass, Is.Zero);
            Assert.That(lab.Comp.Queue, Is.Empty);
            Assert.That(SEntMan.QueryEntities<CMUSericaDeviceComponent>().Count(d => d.Comp.Kind == Kind.Extractor), Is.EqualTo(4));

            var disks = SEntMan.QueryEntities<CMUSericaUpgradeDiskComponent>().ToArray();
            Assert.That(disks, Has.Length.EqualTo(2));
            var slots = SEntMan.QueryEntities<CMUSericaUpgradeSlotComponent>().ToArray();
            var sleeper = slots.First(s => SEntMan.HasComponent<CMUAutodocPodComponent>(s.Owner));
            var grinder = slots.First(s => SEntMan.HasComponent<ReagentGrinderComponent>(s.Owner));
            var pod = SEntMan.GetComponent<CMUAutodocPodComponent>(sleeper.Owner);
            Assert.That(pod.AvailableChemicals, Has.Count.EqualTo(5));
            foreach (var disk in disks)
            {
                var machine = disk.Comp.Grinder ? grinder : sleeper;
                Assert.That(hands.TryPickupAnyHand(staff, disk.Owner), Is.True);
                var upgrade = new InteractUsingEvent(staff, disk.Owner, machine.Owner, position);
                SEntMan.EventBus.RaiseLocalEvent(machine.Owner, upgrade);
                Assert.That(upgrade.Handled, Is.True);
                Assert.That(machine.Comp.Upgraded, Is.True);
            }
            Assert.That(pod.AvailableChemicals, Has.Count.EqualTo(7));
            Assert.That(pod.DialysisRatePerSecond.Float(), Is.EqualTo(8));
            var gel = Device(Kind.Gel);
            staff = SEntMan.SpawnAttachedTo("MobHuman", position);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(gel).Powered = true;
            var tube = SEntMan.SpawnAttachedTo("CMUSericaEmptyBoneGel", position);
            Assert.That(hands.TryPickupAnyHand(staff, tube), Is.True);
            var refill = new InteractUsingEvent(staff, tube, gel.Owner, position);
            SEntMan.EventBus.RaiseLocalEvent(gel.Owner, refill);
            Assert.That(refill.Handled, Is.True);
            Assert.That(hands.EnumerateHeld(staff).Any(t => SEntMan.GetComponent<MetaDataComponent>(t)
                .EntityPrototype?.ID == "CMBoneGel"), Is.True);
        });
    }

    [Test]
    public async Task CorporateCodesAreSharedAndForensicSolutionRevealsTraces()
    {
        await Server.WaitAssertion(() =>
        {
            Load();
            var book = SEntMan.QueryEntities<CMUSericaCodesComponent>().Single().Owner;
            var position = SEntMan.GetComponent<TransformComponent>(book).Coordinates;
            var copy = SEntMan.SpawnAttachedTo(SEntMan.GetComponent<MetaDataComponent>(book).EntityPrototype!.ID, position);
            var codes = SEntMan.GetComponent<PaperComponent>(book).Content;
            Assert.That(codes.Count(c => c == '—'), Is.EqualTo(10));
            Assert.That(SEntMan.GetComponent<PaperComponent>(copy).Content, Is.EqualTo(codes));
            var traces = SEntMan.EnsureComponent<ForensicsComponent>(book);
            traces.Fingerprints.Add("Sample");
            var chemistry = Server.System<ReactiveSystem>();
            chemistry.ReactionEntity(book, ReactionMethod.Touch, new ReagentQuantity("Water", 1));
            Assert.That(SEntMan.HasComponent<CMUSericaPrintsComponent>(book), Is.False);
            chemistry.ReactionEntity(book, ReactionMethod.Touch, new ReagentQuantity("CMUSericaForensic", 1));
            Assert.That(SEntMan.GetComponent<CMUSericaPrintsComponent>(book).VisibleUntil, Is.GreaterThan(TimeSpan.Zero));
        });
    }

    [TestCase("govfor", "USCM")]
    [TestCase("govfor", "LACN")]
    [TestCase("opfor", "UPP")]
    public async Task MarinePrepLoadoutVendorIsPoweredBesideTheGrates(string faction, string platoon)
    {
        EntityUid vendor = default;
        await Server.WaitAssertion(() =>
        {
            var hangar = Load(faction).Comp.Decks[1];
            var prep = new EntityCoordinates(hangar, -14.5f, -23.5f);
            Assert.That(Server.System<Content.Server.CMU14.Round.AuRoundSystem>().SetPlanet("AUPlanetShepherdsPride"), Is.True);
            var platoons = Server.System<Content.Server.CMU14.Round.PlatoonSpawnRuleSystem>();
            var originalGovfor = platoons.SelectedGovforPlatoon;
            var originalOpfor = platoons.SelectedOpforPlatoon;
            try
            {
                var selected = SProtoMan.Index<Content.Shared.CMU14.util.PlatoonPrototype>(platoon);
                platoons.SelectedGovforPlatoon = faction == "govfor" ? selected : null;
                platoons.SelectedOpforPlatoon = faction == "opfor" ? selected : null;
                EntProtoId spawn = "PlatoonSpawn";
                Assert.That(Server.System<GameTicker>().StartGameRule(spawn), Is.True);
                var machine = SEntMan.QueryEntities<Content.Shared.CMU14.Vendors.Loadouts.CMULoadoutVendorComponent>()
                    .Single(v => SEntMan.GetComponent<TransformComponent>(v.Owner).GridUid == hangar);
                vendor = machine.Owner;
                var spawnMarine = new PlayerSpawningEvent($"AU14Job{faction.ToUpperInvariant()}SquadRifleman", null, null);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, spawnMarine);
                Assert.That(spawnMarine.SpawnResult, Is.Not.Null);
                var rifleman = spawnMarine.SpawnResult!.Value;
                Assert.That(Server.System<Content.Shared.Access.Systems.AccessReaderSystem>().IsAllowed(rifleman, vendor), Is.True);
                Assert.That(Server.System<Content.Server.CMU14.Vendors.Loadouts.CMULoadoutBuilderSystem>()
                    .CountLinkedVendors(rifleman, vendor, machine.Comp), Is.Positive);
                Assert.That(SEntMan.GetComponent<TransformComponent>(vendor).Coordinates, Is.EqualTo(prep));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(vendor).EntityPrototype!.ID, Is.EqualTo($"CMULoadoutVendor{faction.ToUpperInvariant()}"));
                // LACN also uses requisitions markers in prep. Keep those machines off the loadout tile.
                if (platoon == "LACN")
                {
                    var requisitions = SEntMan.QueryEntities<TransformComponent>()
                        .Where(e => e.Comp.GridUid == hangar &&
                            SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMULACNRequisitionsEquipmentVendor")
                        .Select(e => e.Comp.Coordinates).ToHashSet();
                    Assert.That(requisitions, Has.Count.EqualTo(3));
                    Assert.That(requisitions, Does.Not.Contain(prep));
                }
            }
            finally
            {
                // The selected platoons survive the test pool's map reset.
                platoons.SelectedGovforPlatoon = originalGovfor;
                platoons.SelectedOpforPlatoon = originalOpfor;
            }
            Server.System<SharedRMCPowerSystem>().RecalculatePower();
        });
        await Server.WaitRunTicks(40);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedRMCPowerSystem>().IsPowered(vendor), Is.True));
    }

    [TestCase("govfor", "Govfor", "Opfor")]
    [TestCase("opfor", "Opfor", "Govfor")]
    public async Task EquipmentAndTabletBelongToTheAssignedSide(string faction, string side, string enemy)
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load(faction);
            var cabinet = SEntMan.QueryEntities<CMUSericaTabletCabinetComponent>().Single().Owner;
            var pose = SEntMan.GetComponent<TransformComponent>(cabinet);
            Assert.That(pose.GridUid, Is.EqualTo(ship.Comp.Decks[2]));
            Assert.That(pose.LocalPosition, Is.EqualTo(new Vector2(-4.5f, 24.5f)));
            Assert.That(SEntMan.QueryEntities<TransformComponent>().Any(e =>
                e.Comp.GridUid == pose.GridUid && e.Comp.LocalPosition == pose.LocalPosition - Vector2.UnitX &&
                SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMUSericaStaffWall"), Is.True);
            Flight.ConfigureDeck(ship.Comp.Decks[2], faction);
            var storage = SEntMan.GetComponent<Content.Shared.Storage.Components.EntityStorageComponent>(cabinet);
            var tablet = storage.Contents.ContainedEntities.Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(tablet).EntityPrototype!.ID, Is.EqualTo($"AU14Tablet{side}"));

            var iff = SEntMan.QueryEntities<IdModificationConsoleComponent>().Single(c =>
                SEntMan.GetComponent<TransformComponent>(c.Owner).GridUid == ship.Comp.Decks[2] &&
                SEntMan.GetComponent<MetaDataComponent>(c.Owner).EntityPrototype?.ID == "CMUSericaIdentification" &&
                SEntMan.GetComponent<TransformComponent>(c.Owner).LocalPosition.Floored() == new Vector2i(4, 22));
            var desk = SEntMan.GetComponent<TransformComponent>(iff.Owner).Coordinates;
            var user = SEntMan.SpawnAttachedTo("CMMobHuman", desk.Offset(new Vector2(1, -1)));
            var auth = SEntMan.SpawnAttachedTo($"AU14IDCard{side.ToUpperInvariant()}PlatCo", desk);
            var card = SEntMan.SpawnAttachedTo("CMUReplacementColonyID", desk);
            var hands = Server.System<SharedHandsSystem>();
            void Send<T>(T msg) where T : BoundUserInterfaceMessage
            {
                msg.Actor = user;
                msg.UiKey = IdModificationConsoleUIKey.Key;
                SEntMan.EventBus.RaiseLocalEvent(iff.Owner, msg);
            }

            Assert.That(hands.TryPickup(user, auth), Is.True);
            Send(new IdModificationConsoleSignInBuiMsg());
            Assert.That(iff.Comp.Authenticated, Is.True);
            Assert.That(hands.TryPickup(user, card), Is.True);
            Send(new IdModificationConsoleSignInTargetBuiMsg());
            Send(new IdModificationConsoleIFFChangeBuiMsg(false));
            var weapons = Server.System<GunIFFSystem>();
            Assert.That(weapons.HasFaction(card, side.ToUpperInvariant()), Is.True);
            Assert.That(weapons.HasFaction(card, enemy.ToUpperInvariant()), Is.False);
            Send(new IdModificationConsoleIFFChangeBuiMsg(true));
            Assert.That(weapons.HasFaction(card, side.ToUpperInvariant()), Is.False);

            bool OnBoard(EntityUid id) => SEntMan.GetComponent<TransformComponent>(id).GridUid is { } deck &&
                ship.Comp.Decks.Contains(deck);
            var readers = SEntMan.QueryEntities<Content.Shared.Access.Components.AccessReaderComponent>()
                .Where(r => OnBoard(r.Owner)).ToArray();
            Assert.That(readers.Length, Is.GreaterThan(80));
            foreach (var reader in readers)
            {
                var ids = reader.Comp.AccessLists.SelectMany(list => list).Select(level => level.Id).ToArray();
                Assert.That(ids.Any(id => id.Contains($"Access{enemy}")), Is.False,
                    $"{SEntMan.GetComponent<MetaDataComponent>(reader.Owner).EntityPrototype?.ID} {string.Join(",", ids)}");
                if (reader.Owner == cabinet || SEntMan.HasComponent<CMUSericaConsoleComponent>(reader.Owner))
                    Assert.That(ids, Is.EqualTo(new[] { $"AU14Access{side}Command" }));
            }
            var vendors = SEntMan.QueryEntities<Content.Shared._RMC14.Vendors.CMAutomatedVendorComponent>()
                .Where(v => OnBoard(v.Owner)).ToArray();
            Assert.That(vendors, Is.Not.Empty);
            Assert.That(vendors.All(v => v.Comp.Faction == faction), Is.True);
            var supply = SEntMan.QueryEntities<RequisitionsComputerComponent>().Where(e =>
                OnBoard(e.Owner) && SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMUSericaASRS").ToArray();
            Assert.That(supply, Is.Not.Empty);
            Assert.That(supply.All(entry => entry.Comp.Faction == faction), Is.True);
        });
    }

    [Test]
    public async Task ClearanceRoundsOnlyHitTheLowerDeckAndRamps()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        var targets = new List<EntityUid>();
        EntityUid outside = default;
        var start = TimeSpan.FromMinutes(16);
        await Server.WaitAssertion(() =>
        {
            ship = Load();
            var data = ship.Comp;
            Assert.That(data.ClearanceRows.Sum(r => r.Width), Is.EqualTo(data.ClearanceTiles.Count));
            Assert.That(data.ClearanceTiles.Contains(new Vector2i(20, 10)), Is.False);
            EntityUid Wall(Vector2i delta) => SEntMan.SpawnAttachedTo("WallSolid",
                new EntityCoordinates(data.Surface, Target + delta + new Vector2(0.5f)));
            outside = Wall(new Vector2i(20, 10));
            targets.Add(Wall(Vector2i.Zero));
            targets.Add(Wall(new Vector2i(-4, -5)));
            targets.Add(Wall(data.Exits.First(p => !data.Footprint.Contains(p))));
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(data.Obstacles, Is.EqualTo(3));
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Assert.That(data.EngineSounds, Has.Count.EqualTo(6));
        });
        for (var i = 0; i < 3; i++)
        {
            var time = start + TimeSpan.FromSeconds(CMUSericaState.FirstVolley + i * CMUSericaState.VolleyInterval);
            await Server.WaitAssertion(() =>
            {
                Flight.Advance(ship, time);
                Assert.That(ship.Comp.Salvos, Is.EqualTo(i + 1));
                Assert.That(ship.Comp.PendingHits.Count, Is.EqualTo(1));
                Flight.ResolveVolley(ship, time + TimeSpan.FromSeconds(0.5));
                Assert.That(ship.Comp.PendingHits.Count, Is.EqualTo(1));
                Flight.ResolveVolley(ship, time + TimeSpan.FromSeconds(CMUSericaState.FlightSeconds));
            });
            await Server.WaitRunTicks(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(targets.Count(t => SEntMan.EntityExists(t)), Is.EqualTo(2 - i));
                Assert.That(SEntMan.EntityExists(outside), Is.True);
            });
        }
        await Server.WaitAssertion(() =>
        {
            Flight.Advance(ship, start + TimeSpan.FromSeconds(150));
            Flight.Advance(ship, start + TimeSpan.FromSeconds(158));
            Assert.That(ship.Comp.FinalSalvos, Is.Zero);
            Assert.That(ship.Comp.PendingHits, Is.Empty);
            Flight.Advance(ship, start + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(ship.Comp.EngineSounds, Is.Empty);
            Assert.That(SEntMan.EntityExists(outside), Is.True);
        });
    }

    [Test]
    public async Task ClearanceHitsUnanchoredTreesAndOverhangingCrownsWithoutWideningTheSite()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            EntityUid Place(string id, Vector2 offset) => SEntMan.SpawnAttachedTo(id,
                new EntityCoordinates(data.Surface, Target + offset));

            // Shepherd's Pride places its trees freely, including on tile borders.
            var tree = Place("CMUShepTreeLarge", new Vector2(0.2f, 0));
            Assert.That(SEntMan.GetComponent<TransformComponent>(tree).Anchored, Is.False);
            var edge = data.ClearanceTiles.OrderByDescending(v => v.X).First();
            var outside = edge + new Vector2(1.5f, 0.5f);
            var wall = Place("WallSolid", outside);
            var clearTree = Place("CMUShepTreeLarge", outside + Vector2.UnitX * 2);
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(data.Obstacles, Is.EqualTo(1));
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Assert.That(data.Armed, Is.True);
            now += TimeSpan.FromSeconds(CMUSericaState.FirstVolley);
            Flight.Advance(ship, now);
            Assert.That(data.PendingHits[tree], Is.EqualTo(Target));
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(CMUSericaState.FlightSeconds));
            Assert.That(SEntMan.IsQueuedForDeletion(tree), Is.True);

            var canopy = Place("CMUShepTreeLarge", outside);
            now += TimeSpan.FromSeconds(CMUSericaState.VolleyInterval);
            Flight.Advance(ship, now);
            Assert.That(data.PendingHits.Keys, Is.EquivalentTo(new[] { canopy }));
            Assert.That(data.ClearanceTiles.Contains(data.PendingHits[canopy] - Target), Is.True);
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(CMUSericaState.FlightSeconds));
            Assert.That(SEntMan.IsQueuedForDeletion(canopy), Is.True);

            var late = Place("RMCTreeJoshua", data.Exits.First() + new Vector2(0.5f));
            var large = Place("FloraTreeLarge", new Vector2(-4.5f, 1.5f));
            var huge = Place("RMCAtmosTree", new Vector2(4.5f, 1.5f));
            Flight.Advance(ship, data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            foreach (var trunk in new[] { late, large, huge })
                Assert.That(SEntMan.IsQueuedForDeletion(trunk), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(wall), Is.False);
            Assert.That(SEntMan.IsQueuedForDeletion(clearTree), Is.False);
        });
    }

    [Test]
    public async Task FinalClearanceUsesShortFlightAndSeparateHullAndGroundAudio()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        var start = TimeSpan.FromMinutes(17);
        var targets = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            ship = Load();
            foreach (var cell in ship.Comp.Footprint.OrderBy(p => p.X * p.X + p.Y * p.Y).Take(6))
                targets.Add(SEntMan.SpawnAttachedTo("WallSolid",
                    new EntityCoordinates(ship.Comp.Surface, Target + cell + new Vector2(0.5f))));
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
        });

        int[] launches = [30, 37, 44, 158, 160, 163];
        for (var i = 0; i < launches.Length; i++)
        {
            var now = start + TimeSpan.FromSeconds(launches[i]);
            var final = i >= 3;
            await Server.WaitAssertion(() =>
            {
                var data = ship.Comp;
                if (i == 3)
                {
                    Flight.Advance(ship, start + TimeSpan.FromSeconds(65));
                    Flight.Advance(ship, start + TimeSpan.FromSeconds(150));
                    Assert.That(data.Obstacles, Is.EqualTo(3));
                }

                void CheckAudio(string aboard, string surface)
                {
                    var cues = data.EngineSounds.TakeLast(5).ToArray();
                    Assert.That(cues.Select(Map), Is.EquivalentTo(data.Decks.Select(Map).Append(data.Surface)));
                    foreach (var id in cues)
                    {
                        var name = Map(id) == data.Surface ? surface : aboard;
                        Assert.That(SEntMan.GetComponent<AudioComponent>(id).FileName,
                            Is.EqualTo($"/Audio/CMU14/Serica/serica_{name}.ogg"));
                    }
                }

                Flight.Advance(ship, now - TimeSpan.FromMilliseconds(100));
                Assert.That(data.Salvos, Is.EqualTo(i));
                Flight.Advance(ship, now);
                Assert.That(data.Salvos, Is.EqualTo(i + 1));
                Assert.That(data.FinalSalvos, Is.EqualTo(Math.Max(0, i - 2)));
                Assert.That(data.PendingHits, Has.Count.EqualTo(1));
                CheckAudio(final ? "final_launch" : "clearance_launch", final ? "final_incoming" : "incoming");

                var hit = now + TimeSpan.FromSeconds(final ? 1.25 : 4.25);
                Assert.That(data.ImpactAt, Is.EqualTo(hit));
                Flight.ResolveVolley(ship, hit - TimeSpan.FromMilliseconds(1001));
                Assert.That(data.FallingRounds, Is.Empty);
                Flight.ResolveVolley(ship, hit - TimeSpan.FromSeconds(1));
                Assert.That(data.FallingRounds, Has.Count.EqualTo(1));
                var round = data.FallingRounds.Single();
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(round).EntityPrototype!.ID,
                    Is.EqualTo("CMUOrbitalCannonWarheadFallingExplosive"));
                var target = data.PendingHits.Values.Single();
                Assert.That(SEntMan.GetComponent<TransformComponent>(round).LocalPosition.Floored(), Is.EqualTo(target));
                Flight.ResolveVolley(ship, hit - TimeSpan.FromMilliseconds(1));
                Assert.That(data.FallingRounds, Has.Count.EqualTo(1));
                Assert.That(data.PendingHits, Has.Count.EqualTo(1));
                Flight.ResolveVolley(ship, hit);
                Assert.That(data.PendingHits, Is.Empty);
                Assert.That(data.FallingRounds, Is.Empty);
                var visuals = SEntMan.QueryEntities<ExplosionVisualsComponent>().Single(v =>
                    v.Comp.Epicenter.Position.Floored() == target && v.Comp.ExplosionType == "RMCOBXenoTunnel").Comp;
                Assert.That(visuals.Intensity[0], Is.GreaterThan(30f));
                Assert.That(visuals.Tiles[data.Surface].Values.SelectMany(cells => cells)
                    .All(cell => data.ClearanceTiles.Contains(cell - Target)), Is.True);
                CheckAudio(final ? "final_impact_cabin" : "clearance_impact", final ? "final_impact" : "clearance_impact");
            });
            await Server.WaitRunTicks(2);
            await Server.WaitAssertion(() => Assert.That(targets.Count(t => SEntMan.EntityExists(t)), Is.EqualTo(5 - i)));
        }

        await Server.WaitAssertion(() =>
        {
            Flight.Advance(ship, start + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(ship.Comp.EngineSounds, Is.Empty);
        });
    }

    [Test]
    public async Task FinalClearanceWavesOffWhenGroundDisappearsUnderTheRamp()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var now = TimeSpan.FromMinutes(17);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(65));
            var pos = new EntityCoordinates(ship.Comp.Surface, Target + new Vector2(0.5f));
            var wall = SEntMan.SpawnAttachedTo("WallSolid", pos);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(150));
            Assert.That(ship.Comp.Obstacles, Is.EqualTo(1));
            Flight.Advance(ship, now + TimeSpan.FromSeconds(158));
            Assert.That(ship.Comp.PendingHits.ContainsKey(wall), Is.True);
            var surface = ship.Comp.Surface;
            Maps.SetTile(surface, SEntMan.GetComponent<MapGridComponent>(surface), Target + ship.Comp.Exits.First(), Tile.Empty);
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(159.25));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.PendingHits, Is.Empty);
            Assert.That(ship.Comp.EngineSounds, Is.Empty);
            Assert.That(SEntMan.EntityExists(wall), Is.True);
        });
    }

    [Test]
    public async Task ClearanceAbortsIfADropshipReservesTheSiteDuringFlight()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var now = TimeSpan.FromMinutes(17);
            var pos = new EntityCoordinates(ship.Comp.Surface, Target + new Vector2(0.5f));
            var wall = SEntMan.SpawnAttachedTo("WallSolid", pos);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(CMUSericaState.FirstVolley));
            Assert.That(ship.Comp.PendingHits, Has.Count.EqualTo(1));
            var pad = SEntMan.SpawnAttachedTo("CMDropshipDestination", pos.Offset(Vector2.One));
            Server.System<SharedDropshipSystem>().SetDestinationShip(pad, ship.Owner);
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(CMUSericaState.FirstVolley + 5));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.PendingHits, Is.Empty);
            Assert.That(ship.Comp.Warnings, Is.Empty);
            Assert.That(SEntMan.EntityExists(wall), Is.True);
        });
    }

    [TestCase("govfor")]
    [TestCase("opfor")]
    public async Task CrewSpawnInTheirDepartmentsWithWorkingPrepIds(string faction)
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load(faction);
            Assert.That(Server.System<Content.Server.CMU14.Round.AuRoundSystem>()
                .SetPlanet("CMUPlanetSolarisRidge"), Is.True);
            var berths = SEntMan.QueryEntities<CMUSericaCrewSpawnComponent>().ToArray();
            Assert.That(berths, Has.Length.EqualTo(105));
            Assert.That(berths.Count(b => b.Comp.LateJoin) +
                berths.Count(b => b.Comp.LateJoinSquad != SericaSquad.None), Is.EqualTo(80));
            var profiles = Server.System<Content.Server.CMU14.Roles.RoundJobProfileSystem>();
            var jobs = SProtoMan.EnumeratePrototypes<Content.Shared.Roles.JobPrototype>()
                .Where(j => (j.ID.StartsWith("AU14Job") || j.ID.StartsWith("CMUJob")) &&
                            profiles.GetRoundSide(j).ToString().Equals(faction, StringComparison.OrdinalIgnoreCase));
            foreach (var job in jobs.Where(j => j.RoundRole != null))
            {
                var role = CMUSericaSystem.CrewRole(job, new PlayerSpawningEvent(job.ID, null, null));
                Assert.That(berths.Any(b => b.Comp.Role == role), Is.True, job.ID);
            }

            var access = Server.System<Content.Shared.Access.Systems.AccessReaderSystem>();
            EntityUid SpawnCrew(string suffix, int deck, string role)
            {
                var id = $"AU14Job{faction.ToUpperInvariant()}{suffix}";
                var ev = new PlayerSpawningEvent(id, null, null);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ev);
                Assert.That(ev.SpawnResult, Is.Not.Null, id);
                var mob = ev.SpawnResult!.Value;
                var xform = SEntMan.GetComponent<TransformComponent>(mob);
                Assert.That(xform.GridUid, Is.EqualTo(ship.Comp.Decks[deck - 1]), id);
                var berth = berths.Single(b =>
                    SEntMan.GetComponent<TransformComponent>(b.Owner).Coordinates == xform.Coordinates);
                Assert.That(berth.Comp.Role, Is.EqualTo(role), id);
                if (berth.Comp.Squad != SericaSquad.None)
                {
                    var squads = Server.System<Content.Shared._RMC14.Marines.Squads.SquadSystem>();
                    Assert.That(squads.TryGetMemberSquad((mob, null), out var team), Is.True, id);
                    var assigned = SEntMan.GetComponent<MetaDataComponent>(team.Owner).EntityPrototype!.ID;
                    Assert.That((int) berth.Comp.Squad, Is.EqualTo(
                        Content.Shared.CMU14.Squads.Preference.CMUPlatoonSquads.GetSlot(assigned) + 1), id);
                }
                return mob;
            }

            SpawnCrew("PlatCo", 3, "PlatoonCommander");
            SpawnCrew("Adjutant", 3, "ExecutiveOfficer");
            SpawnCrew("OfficerIntel", 3, "IntelOfficer");
            SpawnCrew("MilitaryDoctor", 2, "MilitaryDoctor");
            SpawnCrew("OfficerMedical", 2, "CMO");
            SpawnCrew("AuxTech", 2, "AuxTech");
            SpawnCrew("VehicleCrewman", 1, "VehicleCrewman");
            SpawnCrew("MilitaryPoliceMan", 4, "MilitaryPolice");
            SpawnCrew("DSPilot", 3, "DropshipPilot");
            SpawnCrew("GunshipPilot", 3, "StrikePilot");
            SpawnCrew("EngineeringTech", 3, "EngineeringTech");
            SpawnCrew("AuxSupportSynth", 4, "AuxSupportSynth");

            var rifleman = SpawnCrew("SquadRifleman", 2, "SquadRifleman");
            var cryo = ship.Comp.Decks[1];

            // Drone operators belong to the auxiliary squad but deploy from infantry cryo.
            var droneJob = $"CMUJob{faction.ToUpperInvariant()}DroneOperator";
            var droneBerths = berths.Where(b => b.Comp.Role == "DroneOperator").ToArray();
            Assert.That(droneBerths, Has.Length.EqualTo(2));
            var available = droneBerths.Select(b =>
            {
                Assert.That(b.Comp.LateJoin, Is.True);
                Assert.That(b.Comp.Squad, Is.EqualTo(SericaSquad.None));
                return SEntMan.GetComponent<TransformComponent>(b.Owner).Coordinates;
            }).ToHashSet();
            foreach (var lateJoin in new[] { false, true })
            {
                var drone = new PlayerSpawningEvent(droneJob, null, null);
                Flight.SpawnCrewAtBerth(drone, lateJoin);
                Assert.That(drone.SpawnResult, Is.Not.Null, droneJob);
                var pose = SEntMan.GetComponent<TransformComponent>(drone.SpawnResult!.Value);
                Assert.That(pose.GridUid, Is.EqualTo(cryo), droneJob);
                Assert.That(available.Remove(pose.Coordinates), Is.True, droneJob);
            }

            var lateBerths = berths.Where(b => b.Comp.LateJoinSquad != SericaSquad.None).ToArray();
            Assert.That(lateBerths, Has.Length.EqualTo(37));
            foreach (var point in berths.Where(b => b.Comp.Role == "SquadRifleman" ||
                         b.Comp.LateJoinSquad != SericaSquad.None))
                Assert.That(SEntMan.GetComponent<TransformComponent>(point.Owner).GridUid, Is.EqualTo(cryo));

            var late = new PlayerSpawningEvent($"AU14Job{faction.ToUpperInvariant()}SquadRifleman", null, null);
            Flight.SpawnCrewAtBerth(late, late: true);
            Assert.That(late.SpawnResult, Is.Not.Null);
            var joined = late.SpawnResult!.Value;
            var position = SEntMan.GetComponent<TransformComponent>(joined);
            Assert.That(position.GridUid, Is.EqualTo(cryo));
            var latePoint = lateBerths.Single(b =>
                SEntMan.GetComponent<TransformComponent>(b.Owner).Coordinates == position.Coordinates);
            var lateSquads = Server.System<Content.Shared._RMC14.Marines.Squads.SquadSystem>();
            Assert.That(lateSquads.TryGetMemberSquad((joined, null), out var assignedTeam), Is.True);
            var teamId = SEntMan.GetComponent<MetaDataComponent>(assignedTeam.Owner).EntityPrototype!.ID;
            Assert.That((int) latePoint.Comp.LateJoinSquad, Is.EqualTo(
                Content.Shared.CMU14.Squads.Preference.CMUPlatoonSquads.GetSlot(teamId) + 1));

            var doors = SEntMan.QueryEntities<Content.Shared.Access.Components.AccessReaderComponent>()
                .Where(d => SEntMan.GetComponent<TransformComponent>(d.Owner).GridUid == ship.Comp.Decks[1]).ToArray();
            foreach (var (room, suffix) in new[]
                     {
                         ("Leader", "SquadSergeant"), ("FTL", "RadioTelephoneOperator"),
                         ("Smartgunner", "SquadAutomaticRifleman"), ("Specialist", "WeaponsSpecialist"),
                         ("Medical", "PlatoonCorpsman"), ("Engineering", "SquadCombatTech"),
                     })
            {
                var user = SpawnCrew(suffix, 2, suffix);
                var panels = doors.Where(d => SEntMan.GetComponent<MetaDataComponent>(d.Owner).EntityName ==
                    $"Squad {room} Preparations").ToArray();
                Assert.That(panels, Has.Length.EqualTo(2), room);
                foreach (var panel in panels)
                {
                    Assert.That(access.IsAllowed(user, panel.Owner), Is.True, $"{suffix} denied by {room}");
                    Assert.That(access.IsAllowed(rifleman, panel.Owner), Is.False, $"Rifleman entered {room}");
                }
            }
        });
    }

    [Test]
    public async Task LandedHullBlocksBurrowsAndWeedsOnTheUnderlyingPlanet()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var ground = ship.Comp.Surface;
            var terrain = SEntMan.GetComponent<MapGridComponent>(ground);
            var hull = Server.System<SharedCMUSericaHullSystem>();
            var weeds = Server.System<SharedXenoWeedsSystem>();
            var tile = Target + new Vector2i(-10, 3);
            var target = Maps.GridTileToLocal(ground, terrain, tile);
            var outside = new EntityCoordinates(ground, -32.5f, 2.5f);
            var burrower = SEntMan.SpawnAttachedTo("CMXenoBurrower", outside);
            var queen = SEntMan.SpawnAttachedTo("CMXenoQueen", outside);
            var dig = new XenoBurrowMoveDoAfter(SEntMan.GetNetCoordinates(target));
            dig.DoAfter = new DoAfter(0, new DoAfterArgs(SEntMan, burrower, TimeSpan.Zero, dig, burrower),
                SGameTiming.CurTime);
            Assert.That(hull.Covers(target), Is.False);
            Assert.That(weeds.CanPlaceWeedsPopup(queen, (ground, terrain), target, false), Is.True);
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(hull.Covers(outside), Is.False);
            Assert.That(hull.Covers(target), Is.True);
            Assert.That(weeds.CanSpreadWeedsPopup((ground, terrain), tile, null, null), Is.False);
            Assert.That(weeds.CanPlaceWeedsPopup(queen, (ground, terrain), target, false), Is.False);
            Assert.That(weeds.CanPlaceWeedsPopup(queen, (ground, terrain), outside, false), Is.True);

            // Digging began before touchdown. Completing it must not move the burrower under the wall.
            SEntMan.EventBus.RaiseLocalEvent(burrower, dig);
            Assert.That(SEntMan.GetComponent<TransformComponent>(burrower).Coordinates, Is.EqualTo(outside));
            var deck = SEntMan.GetComponent<MapGridComponent>(ship.Owner);
            var interior = Maps.GridTileToLocal(ship.Owner, deck, new Vector2i(-10, 3));
            Assert.That(weeds.CanPlaceWeedsPopup(queen, (ship.Owner, deck), interior, false), Is.False);
            ship.Comp.ForceRelaunch = true;
            Flight.Advance(ship, now);
            Flight.Advance(ship, ship.Comp.Deadline);
            Assert.That(hull.Covers(target), Is.False);
            Assert.That(weeds.CanPlaceWeedsPopup(queen, (ground, terrain), target, false), Is.True);
        });
    }

    [Test]
    public async Task WallLockersOpenOntoTheRoomAndCatwalksCoverTheWiring()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var storage = Server.System<Content.Shared.Storage.EntitySystems.SharedEntityStorageSystem>();
            var locks = Server.System<Content.Shared.Lock.LockSystem>();
            string? Id(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
            var mounted = SEntMan.QueryEntities<Content.Shared.Wall.WallMountComponent>()
                .Select(e => e.Owner).ToLookup(Id);

            Assert.That(mounted["CMUSericaFirstAidWall"].Count(), Is.EqualTo(8));
            Assert.That(mounted["CMUSericaSurgicalWall"].Count(), Is.EqualTo(5));
            Assert.That(mounted["CMUSericaEmergencySurgicalWall"].Count(), Is.EqualTo(1));
            Assert.That(mounted["CMUSericaCICShotgunGear"].Count(), Is.EqualTo(4));
            Assert.That(mounted["CMUSericaCICRifleGear"].Count(), Is.EqualTo(4));
            var packed = 0;
            foreach (var kind in new[] { "CMUSericaFirstAidWall", "CMUSericaSurgicalWall",
                         "CMUSericaEmergencySurgicalWall", "CMUSericaLiaisonComms", "CMUSericaPoliceComms" })
            {
                Assert.That(mounted[kind], Is.Not.Empty);
                foreach (var uid in mounted[kind])
                {
                    var pose = SEntMan.GetComponent<TransformComponent>(uid);
                    Assert.That(pose.Anchored, Is.True, kind);
                    var pos = pose.Coordinates.Offset(pose.LocalRotation.RotateVec(-Vector2.UnitY));
                    var actor = SEntMan.SpawnAttachedTo("CMMobHuman", pos);
                    var cabinet = SEntMan.GetComponent<Content.Shared.Storage.Components.EntityStorageComponent>(uid);
                    var items = cabinet.Contents.ContainedEntities.ToArray();
                    if (kind == "CMUSericaFirstAidWall")
                    {
                        packed += items.Length;
                        Assert.That(items, Is.Not.Empty);
                    }
                    else
                    {
                        Assert.That(items.Length, Is.EqualTo(kind switch
                        {
                            "CMUSericaSurgicalWall" => 2,
                            "CMUSericaEmergencySurgicalWall" => 12,
                            "CMUSericaLiaisonComms" => 4,
                            _ => 6,
                        }), kind);
                        Assert.That(locks.IsLocked(uid), Is.True);
                        Assert.That(storage.TryOpenStorage(actor, uid, silent: true), Is.False);
                        locks.Unlock(uid, null);
                    }
                    Assert.That(storage.TryOpenStorage(actor, uid), Is.True, kind);
                    foreach (var item in items)
                    {
                        var actual = SEntMan.GetComponent<TransformComponent>(item).Coordinates;
                        Assert.That(actual.EntityId, Is.EqualTo(pos.EntityId));
                        Assert.That(Vector2.Distance(actual.Position, pos.Position), Is.LessThan(0.01f), kind);
                    }
                    var edge = SEntMan.SpawnAttachedTo("RMCCoffeeCup", pos.Offset(new Vector2(0.45f, -0.45f)));
                    var nextTile = SEntMan.SpawnAttachedTo("RMCCoffeeCup", pos.Offset(new Vector2(0.55f, 0)));
                    Assert.That(storage.TryCloseStorage(uid, actor), Is.True);
                    Assert.That(cabinet.Contents.ContainedEntities, Is.SupersetOf(items.Append(edge)), kind);
                    Assert.That(cabinet.Contents.ContainedEntities, Does.Not.Contain(nextTile), kind);
                    Assert.That(cabinet.Contents.ContainedEntities, Does.Not.Contain(actor), kind);
                    SEntMan.DeleteEntity(nextTile);
                }
            }
            Assert.That(packed, Is.EqualTo(76));
            var all = SEntMan.QueryEntities<TransformComponent>()
                .Where(e => e.Comp.GridUid is { } grid && ship.Comp.Decks.Contains(grid)).ToArray();
            var grates = all.Where(e => Id(e.Owner) == "CMCatwalk").Select(e => e.Comp.Coordinates).ToHashSet();
            Assert.That(grates, Has.Count.EqualTo(435));
            var cables = all.Where(e => Id(e.Owner) is { } id &&
                (id.StartsWith("CMUSericaCable") || id.StartsWith("CMUSericaNode"))).ToArray();
            Assert.That(cables, Has.Length.EqualTo(83));
            foreach (var cable in cables)
                Assert.That(grates.Contains(cable.Comp.Coordinates), Is.True, Id(cable.Owner));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GrenadesUnlockAtTouchdownOrWhenHijacked(bool hijacked)
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var triggers = Server.System<Content.Shared.Trigger.Systems.TriggerSystem>();
            ProtoId<Content.Shared.Tag.TagPrototype> grenadeTag = "Grenade";
            var tags = Server.System<Content.Shared.Tag.TagSystem>();
            var crews = SEntMan.QueryEntities<CMUSericaCrewSpawnComponent>().ToArray();
            var users = ship.Comp.Decks.Select(deck =>
            {
                var berth = crews.First(b => SEntMan.GetComponent<TransformComponent>(b.Owner).GridUid == deck);
                var pos = SEntMan.GetComponent<TransformComponent>(berth.Owner).Coordinates;
                var user = SEntMan.SpawnAttachedTo("CMMobHuman", pos);
                var grenade = SEntMan.SpawnAttachedTo("CMGrenadeHighExplosive", pos);
                Assert.That(tags.HasTag(grenade, grenadeTag), Is.True, "grenade tag");
                return (deck, user, grenade);
            }).ToArray();
            void Check(bool blocked)
            {
                foreach (var (deck, user, grenade) in users)
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(user).GridUid, Is.EqualTo(deck));
                    triggers.Trigger(grenade, user, "startTimer");
                    Assert.That(SEntMan.HasComponent<Content.Shared.Trigger.Components.ActiveTimerTriggerComponent>(grenade),
                        Is.EqualTo(!blocked), $"grenade on deck {deck} during {Phase(ship)}");
                }
            }

            Check(true);
            var now = TimeSpan.FromMinutes(16);
            if (hijacked)
            {
                Assert.That(Flight.Order(ship, CMUSericaOrder.Orbit, null, now), Is.Null);
                Check(true);
                var marker = SEntMan.SpawnAttachedTo("CMDropshipHijackDestination",
                    new EntityCoordinates(ship.Comp.Decks[2], Vector2.One * 0.5f));
                var shuttle = Maps.CreateMap(runMapInit: true);
                SEntMan.EnsureComponent<DropshipComponent>(shuttle);
                var dropships = Server.System<SharedDropshipSystem>();
                var ev = new DropshipHijackStartEvent(shuttle, HijackerType: DropshipHijackerType.Human);
                // A hijack bound for another grid cannot release this carrier's safety.
                dropships.SetDropshipDestination(shuttle, ship.Comp.Surface);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
                Check(true);
                dropships.SetDropshipDestination(shuttle, marker);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            }
            else
            {
                Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
                Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
                Check(true);
                Flight.Advance(ship, now + TimeSpan.FromMinutes(3));
                Assert.That(Phase(ship), Is.EqualTo(Landed));
            }
            Check(false);
        });
    }

    [TestCase("CMUSericakitchen", 6)]
    [TestCase("CMUSericabot_uniforms", 3)]
    public async Task KitchenAndUniformShuttersHavePowerAndCycleTogether(string circuit, int count)
    {
        EntityUid[] doors = [];
        EntityUid button = default;
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var start = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Flight.Advance(ship, start + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            var buttons = SEntMan.QueryEntities<RMCDoorButtonComponent>().ToArray();
            var release = buttons.Single(b => b.Comp.Id == "CMUSericaext6").Owner;
            var kitchenSwitch = buttons.Single(b => b.Comp.Id == "CMUSericakitchen").Owner;
            var mount = SEntMan.GetComponent<TransformComponent>(kitchenSwitch);
            Assert.That(mount.LocalPosition, Is.EqualTo(new Vector2(-15.21875f, 9.25f)));
            Assert.That(SEntMan.GetComponent<TransformComponent>(release).LocalPosition,
                Is.EqualTo(mount.LocalPosition + Vector2.UnitY * 0.5f));
            var insideKitchen = new EntityCoordinates(mount.ParentUid, new Vector2(-14.5f, 9.5f));
            button = buttons.Single(b => b.Comp.Id == circuit).Owner;
            doors = SEntMan.QueryEntities<RMCPodDoorComponent>().Where(d => d.Comp.Id == circuit)
                .Select(d => d.Owner).ToArray();
            Assert.That(doors, Has.Length.EqualTo(count));
            var area = Server.System<AreaSystem>();
            // Both controls sit on the hull. Remove the APC serving the floor in front of them.
            Assert.That(area.TryGetArea(insideKitchen, out var kitchen, out var roomPrototype), Is.True);
            Assert.That(roomPrototype!.ID, Is.EqualTo("CMUAreaSericaLivingKitchen"));
            var apc = SEntMan.QueryEntities<RMCApcComponent>().Single(a =>
                area.TryGetArea(a.Owner, out var room, out _) && room.Value.Owner == kitchen!.Value.Owner);
            SEntMan.DeleteEntity(apc.Owner);
            Server.System<SharedRMCPowerSystem>().RecalculatePower();
            user = SEntMan.SpawnAttachedTo("CMMobHuman", button == kitchenSwitch
                ? insideKitchen
                : SEntMan.GetComponent<TransformComponent>(button).Coordinates);
        });
        await Server.WaitRunTicks(100);
        foreach (var state in new[] { DoorState.Open, DoorState.Closed })
        {
            await Server.WaitAssertion(() =>
            {
                var power = Server.System<SharedRMCPowerSystem>();
                Assert.That(power.IsPowered(button), Is.True, circuit);
                foreach (var door in doors)
                    Assert.That(power.IsPowered(door), Is.True, $"shutter {door}");
                var press = new ActivateInWorldEvent(user, button, true);
                SEntMan.EventBus.RaiseLocalEvent(button, press);
            });
            await Server.WaitRunTicks(100);
            await Server.WaitAssertion(() =>
            {
                foreach (var door in doors)
                    Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(state), $"shutter {door}");
            });
        }
    }

    [Test]
    public async Task BothHangarsSupportBoardingWithoutSharingTheUpperPadWithARoof()
    {
        await Server.WaitAssertion(() =>
        {
            var carrier = Load();
            var system = Server.System<MultiDeckDropshipSystem>();
            var dropships = Server.System<SharedDropshipSystem>();
            var gravity = Server.System<Content.Shared.Gravity.SharedGravitySystem>();
            var transform = Server.System<SharedTransformSystem>();
            var markers = SEntMan.QueryEntities<Content.Server.CMU14.VendorMarker.VendorMarkerComponent>()
                .Where(m => SEntMan.GetComponent<MetaDataComponent>(m.Owner).EntityPrototype?.ID == "dropshipdestshipmarker")
                .ToArray();
            Assert.That(markers, Has.Length.EqualTo(2));
            EntityUid Dock(int level, string name, int y)
            {
                var pad = carrier.Comp.Decks[level - 1];
                var marker = markers.Single(m => SEntMan.GetComponent<TransformComponent>(m.Owner).GridUid == pad);
                var location = SEntMan.GetComponent<TransformComponent>(marker.Owner).Coordinates;
                var home = SEntMan.SpawnAttachedTo("CMDropshipDestinationHome", location);
                dropships.SetLandingOffset(home, marker.Comp.LandingOffset);
                var cabin = carrier.Comp.Decks[level];
                Assert.That(Server.System<MapLoaderSystem>().TryLoadMap(
                    new Robust.Shared.Utility.ResPath($"/Maps/CMU14/Dropships/Mohawk/{name}_deployment.yml"),
                    out _, out var loaded), Is.True);
                var craft = loaded!.Single().Owner;
                Maps.InitializeMap(SEntMan.GetComponent<TransformComponent>(craft).MapID);
                var origin = system.GetLandingOrigin(craft, location, home);
                Assert.That(system.TryGetLandingCoordinates(craft, origin, out var destination), Is.True);
                destination = destination.Offset(SEntMan.GetComponent<DropshipDestinationComponent>(home).LandingOffset);
                Assert.That(destination.Position, Is.EqualTo(new Vector2(0, y)), name);
                Assert.That(destination.EntityId, Is.EqualTo(Map(cabin)));
                dropships.SetDropshipDestination(craft, home);
                transform.SetCoordinates(craft, destination);
                var assembly = SEntMan.GetComponent<MultiDeckDropshipComponent>(craft);
                Assert.That(system.Synchronize((craft, assembly)), Is.True);
                Assert.That(Map(assembly.Decks[-1]), Is.EqualTo(Map(pad)));
                foreach (var grid in new[] { pad, cabin, craft, assembly.Decks[-1] })
                    Assert.That(SEntMan.GetComponent<Content.Shared.Gravity.GravityComponent>(grid).Enabled,
                        Is.True, $"{name} gravity on {grid}");

                var boots = SEntMan.SpawnAttachedTo("CMMobHuman", new EntityCoordinates(pad, new Vector2(0.5f, y + 0.5f)));
                gravity.RefreshWeightless(boots);
                Assert.That(gravity.IsWeightless(boots), Is.False, name + " landing pad");
                SEntMan.DeleteEntity(boots);
                return craft;
            }

            var omaha = Dock(1, "omaha", -6);
            var midway = Dock(3, "midway", -7);
            var lower = SEntMan.GetComponent<MultiDeckDropshipComponent>(omaha);
            var upper = SEntMan.GetComponent<MultiDeckDropshipComponent>(midway);
            var roof = lower.Decks[1];
            Assert.That(Map(roof), Is.Not.EqualTo(Map(upper.Decks[-1])));
            Assert.That(Map(roof), Is.Not.EqualTo(Map(carrier.Comp.Decks[2])));
            Assert.That(Map(upper.Decks[1]), Is.Not.EqualTo(Map(roof)));
            var walkway = carrier.Comp.Decks[1];
            var floor = SEntMan.GetComponent<MapGridComponent>(walkway);
            var hull = SEntMan.GetComponent<MapGridComponent>(omaha);
            foreach (var x in new[] { -5, 5 })
            {
                Assert.That(Maps.GetTileRef(walkway, floor, new Vector2i(x, -6)).Tile.IsEmpty, Is.False);
                Assert.That(Maps.GetTileRef(omaha, hull, new Vector2i(x - Math.Sign(x), 0)).Tile.IsEmpty, Is.False);
            }

            var holding = Map(roof);
            dropships.SetDropshipDestination(omaha, null);
            var flightMap = Maps.CreateMap(runMapInit: true);
            transform.SetCoordinates(omaha, new EntityCoordinates(flightMap, Vector2.Zero));
            Assert.That(system.Synchronize((omaha, lower)), Is.True);
            Assert.That(system.TryGetOrCreateLevel(flightMap, 1, out var flightRoof), Is.True);
            Assert.That(Map(roof), Is.Not.EqualTo(holding));
            Assert.That(Map(roof), Is.EqualTo(flightRoof));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ResponseShuttleLandsInsideTheStripedSidePad(bool landed)
    {
        EntityUid craft = default;
        EntityUid operations = default;
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            operations = ship.Comp.Decks[2];
            Assert.That(Server.System<Content.Server.CMU14.Round.AuRoundSystem>()
                .SetPlanet("CMUPlanetSolarisRidge"), Is.True);
            if (landed)
            {
                var now = TimeSpan.FromMinutes(16);
                Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
                Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
                Flight.Advance(ship, now + TimeSpan.FromMinutes(3));
                Assert.That(Phase(ship), Is.EqualTo(Landed));
            }

            var pad = SEntMan.QueryEntities<Content.Shared.CMU14.Dropship.CMUSummonedThirdPartyDestinationComponent>()
                .Single(p => SEntMan.GetComponent<TransformComponent>(p.Owner).GridUid == operations).Owner;
            Maps.CreateMap(out var mapId, runMapInit: true);
            Assert.That(Server.System<MapLoaderSystem>().TryLoadGrid(mapId,
                new Robust.Shared.Utility.ResPath("/Maps/CMU14/Dropships/rmc_ert_response_shuttle.yml"),
                out var loaded), Is.True);
            craft = loaded!.Value.Owner;
            SEntMan.EnsureComponent<CMUSummonedThirdPartyShuttleComponent>(craft).Faction = "govfor";
            var nav = SEntMan.QueryEntities<DropshipNavigationComputerComponent>()
                .Single(c => SEntMan.GetComponent<TransformComponent>(c.Owner).GridUid == craft);
            Assert.That(Server.System<SharedDropshipSystem>().FlyTo((nav.Owner, nav.Comp), pad, null,
                startupTime: 0.1f, hyperspaceTime: 20f), Is.True);
        });

        foreach (var expected in new[] { FTLState.Starting, FTLState.Travelling, FTLState.Arriving })
        {
            await Server.WaitAssertion(() =>
            {
                var ftl = SEntMan.GetComponent<FTLComponent>(craft);
                Assert.That(ftl.State, Is.EqualTo(expected));
                if (expected == FTLState.Arriving)
                {
                    var signs = SEntMan.QueryEntities<MetaDataComponent>()
                        .Where(e => e.Comp.EntityPrototype?.ID == "CMUHolographicWarningSign")
                        .Select(e => SEntMan.GetComponent<TransformComponent>(e.Owner))
                        .Where(x => x.GridUid == operations).Select(x => x.LocalPosition.Floored()).ToArray();
                    Assert.That(signs, Is.Not.Empty);
                    AssertFootprint(signs);
                }
                ftl.StateTime = default;
            });
            await Server.WaitRunTicks(2);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Map(craft), Is.EqualTo(Map(operations)));
            Assert.That(SEntMan.HasComponent<CMUSummonedThirdPartyDepartureComponent>(craft), Is.True);
            var transform = Server.System<SharedTransformSystem>();
            var origin = transform.GetWorldPosition(craft) - transform.GetWorldPosition(operations);
            Assert.That(origin, Is.EqualTo(new Vector2(17, 8)));
            var grid = SEntMan.GetComponent<MapGridComponent>(craft);
            var footprint = new List<Vector2i>();
            foreach (var tile in Maps.GetAllTiles(craft, grid))
                footprint.Add(tile.GridIndices + origin.Floored());
            AssertFootprint(footprint.ToArray());
        });

        static void AssertFootprint(Vector2i[] tiles)
        {
            Assert.That(tiles.Min(t => t.X), Is.EqualTo(14));
            Assert.That(tiles.Max(t => t.X), Is.EqualTo(20));
            Assert.That(tiles.Min(t => t.Y), Is.EqualTo(1));
            Assert.That(tiles.Max(t => t.Y), Is.EqualTo(13));
        }
    }

    [Test]
    public async Task DockedMohawkResistsImpactsUntilDeparture()
    {
        EntityUid craft = default;
        EntityUid[] followers = [];
        Entity<CMUSericaFlightComponent> ship = default;
        var berth = new Vector2(0, -6);
        await Server.WaitAssertion(() =>
        {
            ship = Load();
            var marker = SEntMan.SpawnAttachedTo("CMDropshipDestinationHome",
                new EntityCoordinates(ship.Owner, berth + new Vector2(0.5f)));
            var map = SEntMan.GetComponent<TransformComponent>(ship.Comp.Decks[1]).MapID;
            Assert.That(Server.System<MapLoaderSystem>().TryLoadGrid(map,
                new Robust.Shared.Utility.ResPath("/Maps/CMU14/Dropships/Mohawk/midway.yml"),
                out var loaded, offset: berth), Is.True);
            craft = loaded!.Value.Owner;
            followers = SEntMan.GetComponent<MultiDeckDropshipComponent>(craft).Decks.Values.ToArray();
            Assert.That(followers, Is.Not.Empty);
            Server.System<SharedDropshipSystem>().SetDropshipDestination(craft, marker);
            Server.System<ShuttleSystem>().Enable(craft);
            var completed = new FTLCompletedEvent(craft, Map(craft)!.Value);
            SEntMan.EventBus.RaiseLocalEvent(craft, ref completed, true);
            var physics = Server.System<SharedPhysicsSystem>();
            physics.ApplyLinearImpulse(craft, new Vector2(8000, 5000));
            physics.ApplyAngularImpulse(craft, 100000);
        });
        await Server.WaitRunTicks(10);
        await Server.WaitAssertion(() =>
        {
            foreach (var deck in ship.Comp.Decks)
                Assert.That(SEntMan.GetComponent<TransformComponent>(deck).LocalPosition, Is.EqualTo(Vector2.Zero));
            foreach (var grid in followers.Append(craft))
            {
                var pose = SEntMan.GetComponent<TransformComponent>(grid);
                Assert.That(pose.LocalPosition, Is.EqualTo(berth));
                Assert.That(pose.LocalRotation, Is.EqualTo(Angle.Zero));
            }
            var body = SEntMan.GetComponent<PhysicsComponent>(craft);
            Assert.That(body.BodyType, Is.EqualTo(BodyType.Static));
            Assert.That(body.FixedRotation, Is.True);
            Server.System<ShuttleSystem>().Enable(craft);
            Assert.That(body.BodyType, Is.EqualTo(BodyType.Dynamic));
            Assert.That(body.FixedRotation, Is.False);
        });
    }

    [Test]
    public async Task UpperDecksRemoveOnlyOverlappingTerrainAndObjects()
    {
        var levels = new List<(EntityUid Map, Vector2i Edge, EntityUid Wall, EntityUid Loose, EntityUid Outside)>();
        var branches = new List<EntityUid>();
        Entity<CMUSericaFlightComponent> ship = default;
        await Server.WaitAssertion(() =>
        {
            ship = Load();
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var i = 1; i < ship.Comp.Decks.Count; i++)
            {
                Assert.That(Server.System<MultiDeckDropshipSystem>().TryGetOrCreateLevel(ship.Comp.Surface, i,
                    out var map), Is.True);
                var deck = ship.Comp.Decks[i];
                var edge = Target + Maps.GetAllTiles(deck, SEntMan.GetComponent<MapGridComponent>(deck))
                    .Select(t => t.GridIndices).OrderByDescending(v => v.X).First();
                var adjacent = edge + new Vector2i(1, 0);
                var terrain = SEntMan.EnsureComponent<MapGridComponent>(map);
                Maps.SetTiles(map, terrain, new List<(Vector2i, Tile)> { (edge, plating), (adjacent, plating) });
                var inside = new EntityCoordinates(map, edge + new Vector2(0.5f));
                branches.Add(SEntMan.SpawnAttachedTo("CMUShepTreeLarge", inside.Offset(Vector2.UnitX)));
                levels.Add((map, edge, SEntMan.SpawnAttachedTo("WallSolid", inside),
                    SEntMan.SpawnAttachedTo("Crowbar", inside),
                    SEntMan.SpawnAttachedTo("WallSolid", inside.Offset(Vector2.UnitX))));
            }

            var start = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Assert.That(levels.All(l => SEntMan.EntityExists(l.Wall)), Is.True);
            Flight.Advance(ship, start + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(branches.Any(tree => SEntMan.EntityExists(tree)), Is.False);
            foreach (var (map, edge, wall, loose, outside) in levels)
            {
                var terrain = SEntMan.GetComponent<MapGridComponent>(map);
                Assert.That(Maps.GetTileRef(map, terrain, edge).Tile.IsEmpty, Is.True);
                Assert.That(Maps.GetTileRef(map, terrain, edge + new Vector2i(1, 0)).Tile.IsEmpty, Is.False);
                Assert.That(SEntMan.EntityExists(wall), Is.False);
                Assert.That(SEntMan.EntityExists(loose), Is.False);
                Assert.That(SEntMan.EntityExists(outside), Is.True);
            }
            var surface = ship.Comp.Surface;
            Assert.That(Maps.GetTileRef(surface, SEntMan.GetComponent<MapGridComponent>(surface), Target)
                .Tile.IsEmpty, Is.False);
        });
    }

    [Test]
    public async Task SericaTouchdownCountsAsFirstMarineLandingWithoutADropship()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            var outside = new EntityCoordinates(data.Surface, new Vector2(35.5f, 34.5f));
            var gas = SEntMan.SpawnAttachedTo("RMCLandingZoneGas", outside.Offset(new Vector2(-2, 1)));
            var drone = SEntMan.SpawnAttachedTo("CMXenoDrone", outside);
            var evolution = SEntMan.GetComponent<XenoEvolutionComponent>(drone);
            var vendor = SEntMan.SpawnAttachedTo(null, outside.Offset(Vector2.UnitX));
            var medical = SEntMan.EnsureComponent<AU14MedVendorDistressLockComponent>(vendor);
            medical.Locked = true;
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Assert.That(evolution.MarinesLanded, Is.False);
            Assert.That(medical.Locked, Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(gas), Is.False);
            Flight.Advance(ship, data.Deadline);
            Assert.That(SEntMan.IsQueuedForDeletion(gas), Is.True);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(evolution.MarinesLanded, Is.True);
            Assert.That(Server.System<HiveBoonSystem>().HasEnoughAliveMarines(), Is.True);
            Assert.That(medical.Locked, Is.False);
            var late = SEntMan.SpawnAttachedTo("CMXenoDrone", outside.Offset(Vector2.UnitY));
            Assert.That(SEntMan.GetComponent<XenoEvolutionComponent>(late).MarinesLanded, Is.True);
        });
    }

    [Test]
    public async Task WaterUnderSericaStopsAffectingCrewAndReturnsWhenItLiftsOff()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        EntityUid crew = default, permanent = default, outside = default, shoreWalker = default, rampWalker = default;
        bool shoreWasWet = false;
        EntityUid[] temporary = [];
        var water = new Dictionary<EntityUid, (EntityCoordinates Position, Angle Rotation, bool Anchored)>();
        var start = TimeSpan.FromMinutes(16);
        await Server.WaitAssertion(() =>
        {
            ship = Load();
            var data = ship.Comp;
            var transforms = Server.System<SharedTransformSystem>();
            var surface = data.Surface;
            var exits = data.Exits.ToArray();
            EntityCoordinates At(Vector2i tile) => new(surface, Target + tile + new Vector2(0.5f));
            var river = SEntMan.SpawnAttachedTo("CMUEntityShepDesertWaterDeep", At(Vector2i.Zero));
            var riverPose = SEntMan.GetComponent<TransformComponent>(river);
            transforms.Unanchor(river, riverPose, false);
            transforms.SetCoordinates(river, At(Vector2i.Zero).Offset(new Vector2(0.15f, -0.1f)));
            var beach = SEntMan.SpawnAttachedTo("AUEntityShepBeachCorner", At(Vector2i.Right));
            transforms.SetLocalRotation(beach, Angle.FromDegrees(90));
            var overlay = SEntMan.SpawnAttachedTo("CMUOverlayWater", At(Vector2i.Zero));
            var ramp = SEntMan.SpawnAttachedTo("CMFloorDeepWaterEntity", At(exits[0]));
            var shallow = SEntMan.SpawnAttachedTo("CMFloorShallowWaterEntity", At(exits[1]));
            permanent = SEntMan.SpawnAttachedTo("CMCatwalk", At(exits[1]));
            var shore = Server.ResolveDependency<ITileDefinitionManager>()["RMCPlanetDesertWaterShore0"];
            Maps.SetTile(surface, SEntMan.GetComponent<MapGridComponent>(surface), Target + exits[2], new Tile(shore.TileId));
            outside = SEntMan.SpawnAttachedTo("CMFloorDeepWaterEntity", At(new Vector2i(20, 10)));
            shoreWasWet = Server.System<Content.Shared.Maps.TurfSystem>().GetContentTileDefinition(
                new Tile(shore.TileId)).RMCWaterDepth > 0;
            foreach (var uid in new[] { river, beach, overlay, ramp, shallow })
            {
                var pose = SEntMan.GetComponent<TransformComponent>(uid);
                water.Add(uid, (pose.Coordinates, pose.LocalRotation, pose.Anchored));
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.True);
            }

            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(data.Obstacles, Is.Zero);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Assert.That(data.RampCatwalks, Is.Empty);
            Assert.That(data.CoveredFixtures, Is.Empty);
            Flight.Advance(ship, data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            temporary = data.RampCatwalks.ToArray();
            Assert.That(temporary.Select(e => SEntMan.GetComponent<TransformComponent>(e).Coordinates),
                Is.EquivalentTo(new[] { At(exits[0]), At(exits[2]) }));
            crew = SEntMan.SpawnAttachedTo("CMMobHuman", new EntityCoordinates(ship.Owner, 0.5f, 0.5f));
            shoreWalker = SEntMan.SpawnAttachedTo("CMMobHuman", At(exits[2]));
            rampWalker = SEntMan.SpawnAttachedTo("CMMobHuman", At(exits[0]));
        });
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var containers = Server.System<SharedContainerSystem>();
            var waters = Server.System<Content.Shared._RMC14.Water.RMCWaterSystem>();
            foreach (var uid in water.Keys)
            {
                Assert.That(containers.IsEntityInContainer(uid), Is.True);
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.False);
            }
            Assert.That(waters.IsOnWater(crew), Is.False);
            Assert.That(waters.IsInWater(crew), Is.False);
            Assert.That(waters.IsOnWater(shoreWalker), Is.False);
            Assert.That(waters.IsOnWater(rampWalker), Is.False);
            Assert.That(containers.IsEntityInContainer(outside), Is.False);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(outside).CanCollide, Is.True);
            ship.Comp.ForceRelaunch = true;
            Flight.Advance(ship, start + TimeSpan.FromMinutes(4));
            Assert.That(Phase(ship), Is.EqualTo(Liftoff));
            Assert.That(water.Keys.All(uid => containers.IsEntityInContainer(uid)), Is.True);
            Flight.Advance(ship, ship.Comp.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));
        });
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(temporary.Any(uid => SEntMan.EntityExists(uid)), Is.False);
            Assert.That(SEntMan.EntityExists(permanent), Is.True);
            Assert.That(ship.Comp.CoveredFixtures, Is.Empty);
            foreach (var (uid, original) in water)
            {
                var pose = SEntMan.GetComponent<TransformComponent>(uid);
                Assert.That(pose.Coordinates, Is.EqualTo(original.Position), uid.ToString());
                Assert.That(pose.LocalRotation, Is.EqualTo(original.Rotation));
                Assert.That(pose.Anchored, Is.EqualTo(original.Anchored));
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(uid).CanCollide, Is.True);
            }
            var waters = Server.System<Content.Shared._RMC14.Water.RMCWaterSystem>();
            Assert.That(waters.IsOnWater(shoreWalker), Is.EqualTo(shoreWasWet));
            Assert.That(waters.IsOnWater(rampWalker), Is.True);
        });
    }

    [Test]
    public async Task WellDeckHidesLandingLightsUntilItLiftsOff()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            var center = new EntityCoordinates(data.Surface, Target + new Vector2(0.5f));
            var stripe = SEntMan.SpawnAttachedTo("LandingZoneLightFour", center);
            var lamp = SEntMan.SpawnAttachedTo("CMUBlackfootLandingPadLightOn", center.Offset(Vector2.UnitX));
            var outside = SEntMan.SpawnAttachedTo("LandingZoneLightOne", center.Offset(new Vector2(20, 10)));
            var pose = SEntMan.GetComponent<TransformComponent>(stripe);
            Server.System<SharedTransformSystem>().SetLocalRotation(stripe, Angle.FromDegrees(90));
            var containers = Server.System<SharedContainerSystem>();
            var start = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Assert.That(containers.IsEntityInContainer(stripe), Is.False);
            Flight.Advance(ship, data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            foreach (var light in new[] { stripe, lamp })
            {
                Assert.That(containers.TryGetContainingContainer(light, out var cover), Is.True);
                Assert.That(cover!.ShowContents, Is.False);
                Assert.That(cover.OccludesLight, Is.True);
            }
            Assert.That(containers.IsEntityInContainer(outside), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(outside).Anchored, Is.True);

            data.ForceRelaunch = true;
            Flight.Advance(ship, start + TimeSpan.FromMinutes(4));
            Assert.That(containers.IsEntityInContainer(stripe), Is.True);
            Flight.Advance(ship, data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));
            Assert.That(containers.IsEntityInContainer(stripe), Is.False);
            Assert.That(pose.Anchored, Is.True);
            Assert.That(pose.Coordinates, Is.EqualTo(center));
            Assert.That(pose.LocalRotation, Is.EqualTo(Angle.FromDegrees(90)));
            Assert.That(SEntMan.GetComponent<TransformComponent>(lamp).Coordinates,
                Is.EqualTo(center.Offset(Vector2.UnitX)));
        });
    }

    [Test]
    public async Task EmptyLandingPadGapsClearColonyClutterButLeaveExteriorCutoutsIntact()
    {
        var gaps = new List<(EntityUid Map, Vector2i Tile, EntityUid Wall, EntityUid Item)>();
        var outside = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            foreach (var index in new[] { 1, 3 })
            {
                var deck = ship.Comp.Decks[index];
                var hull = SEntMan.GetComponent<MapGridComponent>(deck);
                Assert.That(Server.System<MultiDeckDropshipSystem>().TryGetOrCreateLevel(ship.Comp.Surface, index,
                    out var map), Is.True);
                var terrain = SEntMan.EnsureComponent<MapGridComponent>(map);
                // The two unoccupied corners of the berth and a notch outside
                // the hull are all empty tiles inside the ship's bounding box.
                var notch = new Vector2i(-19, 13);
                foreach (var offset in new[] { new Vector2i(-6, 3), new Vector2i(6, -17), notch })
                {
                    Assert.That(Maps.GetTileRef(deck, hull, offset).Tile.IsEmpty, Is.True);
                    var cell = Target + offset;
                    Maps.SetTile(map, terrain, cell, plating);
                    var position = new EntityCoordinates(map, cell + new Vector2(0.5f));
                    var wall = SEntMan.SpawnAttachedTo("WallSolid", position);
                    if (offset == notch)
                        outside.Add(wall);
                    else
                        gaps.Add((map, cell, wall, SEntMan.SpawnAttachedTo("Crowbar", position)));
                }
            }

            var start = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, start), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, start), Is.Null);
            Assert.That(gaps.All(g => SEntMan.EntityExists(g.Wall)), Is.True);
            Flight.Advance(ship, start + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            foreach (var (map, cell, wall, item) in gaps)
            {
                var terrain = SEntMan.GetComponent<MapGridComponent>(map);
                Assert.That(Maps.GetTileRef(map, terrain, cell).Tile.IsEmpty, Is.True,
                    $"Colony terrain remains at {cell} on map {map} after touchdown");
                Assert.That(SEntMan.EntityExists(wall), Is.False);
                Assert.That(SEntMan.EntityExists(item), Is.False);
            }
            Assert.That(outside.All(uid => SEntMan.EntityExists(uid)), Is.True);
        });
    }

    [Test]
    public void CabinLightingStaggersWarningBanksAndRecoversAfterOutages()
    {
        static (Color Color, float Power) Cue(float time, int circuit, int row) =>
            CMUSericaSystem.CabinCue(time, circuit, row, 0.4f, Color.White);
        Assert.That(Cue(0.45f, 0, 0).Color, Is.EqualTo(Color.FromHex("#FFCC33")));
        Assert.That(Cue(0.45f, 0, 0).Power, Is.GreaterThan(Cue(0.45f, 0, 1).Power));
        Assert.That(Cue(64.1f, 2, 2).Power, Is.Zero);
        Assert.That(Cue(64.4f, 2, 2).Power, Is.Positive);
        Assert.That(Cue(65f, 2, 2).Power, Is.Zero);
        Assert.That(Cue(65f, 0, 0).Power, Is.Positive);
        Assert.That(Cue(68f, 2, 2).Power, Is.EqualTo(0.4f));
        Assert.That(Cue(79.2f, 1, 13).Power, Is.LessThan(Cue(79.2f, 1, 1).Power));
        Assert.That(Cue(150.45f, 0, 0).Power, Is.GreaterThan(Cue(150.45f, 0, 4).Power));
        Assert.That(Cue(177.5f, 1, 0).Power, Is.LessThan(Cue(179.9f, 1, 0).Power));
    }

    [Test]
    public async Task DecksStayAlignedUnderImpactsInOrbitAndAfterLanding()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        await Server.WaitAssertion(() => ship = Load());
        await CheckDecks(Vector2.Zero);
        await Server.WaitAssertion(() =>
        {
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
        });
        await CheckDecks(Target);

        async Task CheckDecks(Vector2 origin)
        {
            await Server.WaitAssertion(() =>
            {
                var physics = Server.System<SharedPhysicsSystem>();
                foreach (var deck in ship.Comp.Decks)
                {
                    physics.ApplyLinearImpulse(deck, new Vector2(5000, -2000));
                    physics.ApplyAngularImpulse(deck, 50000);
                    var transform = Server.System<SharedTransformSystem>();
                    transform.SetLocalPosition(deck, origin + new Vector2(2, 3));
                    transform.SetLocalRotation(deck, Angle.FromDegrees(90));
                }
            });
            await Server.WaitRunTicks(30);
            await Server.WaitAssertion(() =>
            {
                foreach (var deck in ship.Comp.Decks)
                {
                    var pose = SEntMan.GetComponent<TransformComponent>(deck);
                    var body = SEntMan.GetComponent<PhysicsComponent>(deck);
                    var context = $"Deck {ship.Comp.Decks.IndexOf(deck) + 1} in {Phase(ship)}, body {body.BodyType}";
                    Assert.That(pose.NoLocalRotation, Is.True, context);
                    Assert.That(SEntMan.HasComponent<Content.Server.Shuttles.Components.ShuttleComponent>(deck), Is.False, context);
                    Assert.That(pose.LocalRotation, Is.EqualTo(Angle.Zero), context);
                    Assert.That(pose.LocalPosition, Is.EqualTo(origin), context);
                    Assert.That(body.BodyType, Is.EqualTo(BodyType.Static), context);
                    Assert.That(body.FixedRotation, Is.True, context);
                }
            });
        }
    }

    [Test]
    public async Task RetractableHangarRailingsChangeCollisionWithLiftMode()
    {
        await Server.WaitAssertion(() =>
        {
            var decks = Load().Comp.Decks;
            var lift = Server.System<Content.Shared._RMC14.Requisitions.SharedRequisitionsSystem>();
            var rails = SEntMan.QueryEntities<RequisitionsRailingComponent>()
                .Where(r => decks.Contains(SEntMan.GetComponent<TransformComponent>(r.Owner).ParentUid)).ToArray();
            Assert.That(rails, Has.Length.EqualTo(40));
            foreach (var rail in rails)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(rail.Owner).Anchored, Is.True);
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(rail.Owner).CanCollide, Is.True);
                var fixture = SEntMan.GetComponent<FixturesComponent>(rail.Owner).Fixtures[rail.Comp.Fixture];
                Assert.That(fixture.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.MobMask, Is.Not.Zero);
                lift.SetRailingMode(rail, RequisitionsRailingMode.Lowered);
                Assert.That(fixture.Hard, Is.False);
                lift.SetRailingMode(rail, RequisitionsRailingMode.Raised);
                Assert.That(fixture.Hard, Is.True);
            }
        });
    }

    [Test]
    public async Task CameraMonitorsAndReconstructionUseTheMovingDeckGrids()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        await Server.WaitAssertion(() => ship = Load());
        await Server.WaitRunTicks(5);
        await Server.WaitAssertion(() =>
        {
            EntityUid Find(string id) => SEntMan.QueryEntities<MetaDataComponent>()
                .First(e => e.Comp.EntityPrototype?.ID == id).Owner;
            var cameras = Server.System<Content.Server.Camera.CameraNetworkSystem>().BuildMapState(Find("CMUSericaMonitor"));
            Assert.That(cameras.Grids, Has.Count.EqualTo(3));
            foreach (var grid in cameras.Grids)
                Assert.That(grid.Markers, Is.Not.Empty);
            foreach (var deck in ship.Comp.Decks)
                Assert.That(SEntMan.GetComponent<Content.Shared.Pinpointer.NavMapComponent>(deck).Chunks, Is.Not.Empty);

            var table = Find("CMUSericaPropAlmayerCICmapMidwaybcef5836");
            SEntMan.RemoveComponent<Content.Shared.Access.Components.AccessReaderComponent>(table);
            var pos = SEntMan.GetComponent<TransformComponent>(table);
            var actor = SEntMan.SpawnEntity("MobHuman", new EntityCoordinates(pos.ParentUid, pos.LocalPosition - Vector2.UnitY));
            var key = Content.Shared._RMC14.TacticalMap.TacticalMapComputerUi.Key;
            var ui = Server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(table, key, actor), Is.True);
            var request = new CMUReconViewMessage(Vector2i.Zero) { Actor = actor, UiKey = key, MapChoice = CMUReconMapChoice.Ship };
            SEntMan.EventBus.RaiseLocalEvent(table, (object) request);
            var recon = Server.System<CMUTacticalReconstructionSystem>();
            // Surveys stream their geometry in small, time-limited batches.
            var survey = recon.BuildSnapshot(table, actor);
            Assert.That(survey, Is.Not.Null);
            Assert.That(survey!.Levels, Is.EqualTo(4));
            for (var i = 0; i < 200 && survey.LoadedChunks < survey.TotalChunks; i++)
            {
                recon.Update(1f / 30f);
                survey = recon.BuildSnapshot(table, actor)!;
            }
            Assert.That(survey.LoadedChunks, Is.EqualTo(survey.TotalChunks));
            foreach (var level in survey.Cells.Chunk(survey.Width * survey.Height))
                Assert.That(level.Any(cell => cell != 0), Is.True);
            ui.CloseUi(table, key, actor);
        });
    }

    [Test]
    public async Task ImportedSpritesKeepTheirTintsAndInteractiveLayers()
    {
        await Pair.Connect();
        await Client.WaitAssertion(() =>
        {
            var sprites = Client.System<SpriteSystem>();
            var map = CEntMan.System<SharedMapSystem>().CreateMap(runMapInit: true);
            var coords = new EntityCoordinates(map, Vector2.Zero);

            EntityUid Place(string id) => CEntMan.SpawnEntity(id, coords);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(Place("CMUSericaLightBtube1")).Offset, Is.EqualTo(Vector2.Zero));
            foreach (var squad in new[] { "Delta", "Echo", "Alpha", "Charlie", "Bravo" })
            {
                var pad = Place("CMUSericaSupplyDropPad" + squad);
                Assert.That(CEntMan.HasComponent<Content.Client.Markers.MarkerComponent>(pad), Is.False);
                Assert.That(CEntMan.GetComponent<SpriteComponent>(pad).Visible, Is.True);
            }
            void CheckScreen(string id, string state)
            {
                Assert.That(sprites.TryGetLayer(Place(id), 0, out var screen, false), Is.True, id);
                Assert.That(screen!.State.Name, Is.EqualTo(state), id);
            }
            CheckScreen("CMUSericaLandingComputer", "shuttle");
            CheckScreen("CMUSericaStockConsole", "request");
            CheckScreen("CMUSericaCrewMonitor", "cmonitor");
            CheckScreen("CMUSericaCryopodMonitor", "cellconsole");
            CheckScreen("CMUSericaPersonnelRecords", "security");
            CheckScreen("CMUSericaIdentification", "id");

            void CheckLayers(string id, params string[] expected)
            {
                var uid = Place(id);
                for (var i = 0; i < expected.Length; i++)
                {
                    Assert.That(sprites.TryGetLayer(uid, i, out var part, false), Is.True, id);
                    Assert.That(part!.State.Name, Is.EqualTo(expected[i]), id);
                    Assert.That(part.ActualRsi?.TryGetState(part.State, out _), Is.True, $"{id} layer {i}");
                }
                Assert.That(sprites.TryGetLayer(uid, expected.Length, out _, false), Is.False, id);
            }
            CheckLayers("CMUSericaStairUp", "rampbottom");
            CheckLayers("CMUSericaStairDown", "ramptop");
            CheckLayers("CMUSericaComputerSupplyAsrsVehiclec0ab69fb", "supply", "serica_c0ab69fba4b5");
            CheckLayers("CMUSericaComputerArcade11cd84d2", "arcade", "serica_11cd84d22975");
            CheckLayers("CMUSericaComputerTelecommsMonitor9b639f60", "comm_monitor", "serica_9b639f609ca5");
            CheckLayers("CMUSericaComputerTelecommsServer36830f78", "comm_logs", "serica_36830f7874a8");
            CheckLayers("CMUSericaComputerTelecommsTraffic45b23fc9", "comm_traffic", "serica_45b23fc99906");
            CheckLayers("CMUSericaDropshipEquipmentParadropSystem207053e5", "serica_207053e55cdf");
            CheckLayers("CMUSericaItemDeviceRadioIntercomMidwaycb4e2985", "intercom", "serica_cb4e298513d6", "broadcasting", "speaker");
            CheckLayers("CMUSericaItemDeviceRadioIntercomOmahac8496705", "intercom", "serica_c84967050dd6", "broadcasting", "speaker");
            CheckLayers("CMUSericaComputerAaConsoleSerica7bfeed50", "cmonitor", "serica_7bfeed50010f");
            CheckLayers("CMUSericaComputerCamerasWoodenTvBroadcastWhfd824c38", "serica_fd824c388972");
            using var shader = Client.ResolveDependency<IPrototypeManager>()
                .Index<Robust.Client.Graphics.ShaderPrototype>("CMUSericaReentry").InstanceUnique();
            shader.SetParameter("elapsed", 65f);
            shader.SetParameter("span", new Vector2(64f));
            shader.SetParameter("origin", new Vector2(-32f));

            void CheckTint(string id, string color)
            {
                var sprite = CEntMan.GetComponent<SpriteComponent>(Place(id));
                Assert.That(sprite.Color, Is.EqualTo(Color.FromHex(color)), id);
            }
            CheckTint("CMUSericaOilFloorTilesabc7f09c2Tint030303", "#030303");
            CheckTint("CMUSericaGenericFloorTiles5d1572961Tint5D524B9B", "#5D524B9B");
            CheckTint("CMUSericaRMCCurtainGreenTintACD1E9C8", "#ACD1E9C8");
            CheckTint("CMUSericaCMPlushieTherapyTintFC5274", "#FC5274");
            CheckTint("CMUSericaCellFlashCLSecurity1ec94a5TintFFFFFF32", "#FFFFFF32");

            string[] books =
            [
                "CMUSericaOrientationcad4ae9", "CMUSericaEVAGearAndYouNotSpendingAllDayInb5c6fe8",
                "CMUSericaUSCMOrbitalBombardmentSystemManu73996cc", "CMUSericaAPLURipleyConstructionAndOperati921f2b8",
                "CMUSericaCorporateAuthenticationCodesb71cc3d",
            ];
            foreach (var id in books)
            {
                var book = Place(id);
                Assert.That(sprites.LayerMapTryGet(book, PaperVisualLayers.Writing, out _, false), Is.True, id);
                Assert.That(sprites.LayerMapTryGet(book, PaperVisualLayers.Stamp, out _, false), Is.True, id);
            }
            var locker = Place("CMUSericaWallLocker641d664");
            Assert.That(sprites.LayerMapTryGet(locker, StorageVisualLayers.Base, out _, false), Is.True);
            Assert.That(sprites.LayerMapTryGet(locker, StorageVisualLayers.Door, out _, false), Is.True);
            Assert.That(sprites.LayerMapTryGet(Place("CMUSericaSilver74534eb"), "base", out _, false), Is.True);
            var door = Place("CMUSericaFirelock");
            Assert.That(sprites.LayerMapTryGet(door, DoorVisualLayers.Base, out var layer, false), Is.True);
            Assert.That(sprites.TryGetLayer(door, layer, out var shutter, false), Is.True);
            Assert.That(shutter!.State.Name, Is.EqualTo("open"));
        });
    }

    [Test]
    public async Task EmergencyShuttersStartOpenOnTheirMappedAxesAndSealOnAlarm()
    {
        Entity<CMUSericaFlightComponent> ship = default;
        await Server.WaitAssertion(() => ship = Load());
        // Give the atmosphere time to drain through any unsealed inter-deck holes.
        // Check both sides of the chemistry airlock as the atmosphere starts up.
        // Air serialized inside walls gets pushed into the lobby and can trip the shutters.
        foreach (var ticks in new[] { 45, 90, 315 })
        {
            await Server.WaitRunTicks(ticks);
            await Server.WaitAssertion(() =>
            {
                var atmosphere = Server.System<AtmosphereSystem>();
                var hangar = ship.Comp.Decks[1];
                var map = SEntMan.GetComponent<TransformComponent>(hangar).MapUid;
                foreach (var x in new[] { 38, 40 })
                {
                    var tile = new Vector2i(x - 23, 9 - 34);
                    var mixture = atmosphere.GetTileMixture(hangar, map, tile);
                    Assert.That(mixture?.Pressure, Is.InRange(95f, 108f), $"Pressure at ({x},9,2)");
                }

                foreach (var door in SEntMan.QueryEntities<DoorComponent>())
                {
                    if (SEntMan.GetComponent<MetaDataComponent>(door.Owner).EntityPrototype?.ID == "CMUSericaFirelock")
                        Assert.That(door.Comp.State, Is.EqualTo(DoorState.Open),
                            $"Firelock at {SEntMan.GetComponent<TransformComponent>(door.Owner).Coordinates}");
                }
            });
        }
        var sample = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var axes = new Dictionary<(int, Direction), int>();
            var initial = new Dictionary<string, int>();
            foreach (var entry in SEntMan.QueryEntities<DoorComponent>())
            {
                var pos = SEntMan.GetComponent<TransformComponent>(entry.Owner);
                var level = ship.Comp.Decks.IndexOf(pos.ParentUid) + 1;
                if (level == 0)
                    continue;

                var id = SEntMan.GetComponent<MetaDataComponent>(entry.Owner).EntityPrototype?.ID;
                if (id is not ("CMUSericaFirelock" or "RMCShutterAlmayerOpen" or "RMCPodDoorAlmayerOpen" or
                    "CMUSericaBiohazardShutter" or "RMCPodDoorAILockdown" or "RMCPodDoorAIBlackLockdown"))
                    continue;
                var context = $"{id} on deck {level} at {pos.LocalPosition}";
                Assert.That(entry.Comp.State, Is.EqualTo(DoorState.Open), context);
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(entry.Owner).CanCollide, Is.False, context);
                Assert.That(SEntMan.GetComponent<AirtightComponent>(entry.Owner).AirBlocked, Is.False, context);
                initial[id] = initial.GetValueOrDefault(id) + 1;
                if (id != "CMUSericaFirelock")
                    continue;

                var key = (level, pos.LocalRotation.GetCardinalDir());
                axes[key] = axes.GetValueOrDefault(key) + 1;
                if (level == 2 && pos.LocalPosition == new Vector2(-10.5f, -0.5f))
                {
                    Assert.That(key.Item2, Is.EqualTo(Direction.East));
                    sample = entry.Owner;
                }
            }
            Assert.That(axes, Is.EquivalentTo(new Dictionary<(int, Direction), int>
            {
                [(2, Direction.East)] = 41, [(2, Direction.South)] = 35,
                [(3, Direction.East)] = 17, [(3, Direction.South)] = 4,
            }));
            Assert.That(initial, Is.EquivalentTo(new Dictionary<string, int>
            {
                ["CMUSericaFirelock"] = 97, ["RMCShutterAlmayerOpen"] = 67, ["RMCPodDoorAlmayerOpen"] = 8,
                ["CMUSericaBiohazardShutter"] = 6, ["RMCPodDoorAILockdown"] = 8, ["RMCPodDoorAIBlackLockdown"] = 3,
            }));
            Assert.That(sample, Is.Not.EqualTo(EntityUid.Invalid));
            SEntMan.EventBus.RaiseLocalEvent(sample, new AtmosAlarmEvent(AtmosAlarmType.Danger));
        });
        await Server.WaitRunTicks(40);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DoorComponent>(sample).State, Is.EqualTo(DoorState.Closed));
            Assert.That(SEntMan.GetComponent<AirtightComponent>(sample).AirBlocked, Is.True);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(sample).CanCollide, Is.True);
            SEntMan.EventBus.RaiseLocalEvent(sample, new AtmosAlarmEvent(AtmosAlarmType.Normal));
        });
        await Server.WaitRunTicks(40);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DoorComponent>(sample).State, Is.EqualTo(DoorState.Open));
            Assert.That(SEntMan.GetComponent<AirtightComponent>(sample).AirBlocked, Is.False);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(sample).CanCollide, Is.False);
        });
    }

    [Test]
    public async Task FloorDirectionsAndCicEmblemUseTheSourceFrames()
    {
        await Server.WaitAssertion(() =>
        {
            var decks = Load().Comp.Decks;
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            string TileAt(EntityUid deck, int x, int y)
            {
                var grid = SEntMan.GetComponent<MapGridComponent>(deck);
                return tiles[Maps.GetTileRef(deck, grid, new Vector2i(x, y)).Tile.TypeId].ID;
            }

            string SourceTile(int z, int x, int y) => TileAt(decks[z - 1], x - 23, y - 34);
            Assert.That(SourceTile(1, 7, 33), Is.EqualTo("CMFloorStriped3"));
            Assert.That(SourceTile(1, 14, 42), Is.EqualTo("CMFloorCargoArrowUp"));
            Assert.That(SourceTile(2, 13, 12), Is.EqualTo("CMFloorSteelGreen5"));
            Assert.That(SourceTile(3, 15, 28), Is.EqualTo("CMFloorCargoArrowRight"));
            Assert.That(SourceTile(4, 1, 31), Is.EqualTo("CMFloorOuterHullNorthWest"));

            // The south-facing insignia remaps the eight compass points in floor_types.dm.
            // Check its actual frames from top left to bottom right, including the center.
            string[] frames =
            [
                "Directional14806e822", "Directional16048a10c", "Directional13d98d08f",
                "Directional104b6eaf6", "Ca8883fa6",          "Directional1c0ec9178",
                "Directional11fed2a5c", "Directional17f80ec77", "Directional1cc4c9cee",
            ];
            for (var i = 0; i < frames.Length; i++)
                Assert.That(SourceTile(3, 22 + i % 3, 55 - i / 3), Is.EqualTo("CMUSericaFloorLogo" + frames[i]));

            var console = SEntMan.QueryEntities<LifeboatComputerComponent>().Single().Owner;
            var boat = SEntMan.GetComponent<TransformComponent>(console).GridUid!.Value;
            for (var x = 4; x <= 6; x++)
                Assert.That(TileAt(boat, x, 3), Is.EqualTo("CMUSericaFloorFloor344d805a4"));
        });
    }

    [Test]
    public async Task ImportedBridgeAndAirlocksKeepTheirSourcePositions()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var decks = ship.Comp.Decks;
            var console = SEntMan.QueryEntities<CMUSericaConsoleComponent>().Single().Owner;
            var control = SEntMan.GetComponent<TransformComponent>(console);
            Assert.That(control.GridUid, Is.EqualTo(decks[2]));
            // DMM (24, 63, 3) relative to the original (23, 34) docking origin.
            Assert.That(control.LocalPosition, Is.EqualTo(new Vector2(1.5f, 29.5f)));
            var lights = SEntMan.QueryEntities<CMUSericaLightComponent>()
                .GroupBy(l => SEntMan.GetComponent<PointLightComponent>(l.Owner).Color)
                .ToDictionary(g => g.Key, g => g.Count());
            Assert.That(lights, Is.EquivalentTo(new Dictionary<Color, int>
            {
                [Color.FromHex("#D2E3EC")] = 212, [Color.FromHex("#FFEFD2")] = 11,
                [Color.FromHex("#BB3F3F")] = 28, [Color.FromHex("#FF3B3B")] = 26,
                [Color.FromHex("#A7DBC7")] = 2,
            }));
            Assert.That(ship.Comp.Footprint.Count, Is.EqualTo(953));

            // CMSS13 uses NORTHEAST for full-tile windows. Only edge panes have a facing.
            var windows = new Dictionary<string, int>();
            foreach (var entry in SEntMan.QueryEntities<TransformComponent>())
            {
                if (!decks.Contains(entry.Comp.ParentUid))
                    continue;
                var id = SEntMan.GetComponent<MetaDataComponent>(entry.Owner).EntityPrototype?.ID;
                if (id is not ("CMWindowReinforcedAlmayer" or "CMUSericaHullWindow" or
                    "CMUSericaHullWindowHijackBustable" or "CMWindowReinforcedWhite" or
                    "RMCWindowReinforcedAIHull" or "RMCWindowReinforcedAIHullBlack"))
                    continue;
                Assert.That(entry.Comp.LocalRotation, Is.EqualTo(Angle.Zero), $"{id} at {entry.Comp.Coordinates}");
                windows[id] = windows.GetValueOrDefault(id) + 1;
            }
            Assert.That(windows, Is.EquivalentTo(new Dictionary<string, int>
            {
                ["CMWindowReinforcedAlmayer"] = 85,
                ["CMUSericaHullWindow"] = 80,
                ["CMUSericaHullWindowHijackBustable"] = 10,
                ["CMWindowReinforcedWhite"] = 27,
                ["RMCWindowReinforcedAIHull"] = 2,
                ["RMCWindowReinforcedAIHullBlack"] = 3,
            }));

            var directions = new Dictionary<(EntityUid Deck, Vector2i Tile), Direction>();
            foreach (var entry in SEntMan.QueryEntities<CMDoubleDoorComponent>())
            {
                var pos = SEntMan.GetComponent<TransformComponent>(entry.Owner);
                if (pos.GridUid is not { } grid || !decks.Contains(grid))
                    continue;
                var type = SEntMan.GetComponent<MetaDataComponent>(entry.Owner).EntityPrototype!.ID;
                Assert.That(SEntMan.GetComponent<DoorComponent>(entry.Owner).Occludes, Is.EqualTo(!type.Contains("Glass")), type);
                directions.Add((grid, pos.LocalPosition.Floored()), pos.LocalRotation.GetCardinalDir());
            }
            Assert.That(directions, Has.Count.EqualTo(78));
            foreach (var (key, dir) in directions)
            {
                var other = (key.Deck, key.Tile + dir.ToIntVec());
                Assert.That(directions.GetValueOrDefault(other), Is.EqualTo(dir.GetOpposite()),
                    $"Missing or misaligned second leaf at {other}");
            }
        });
    }

    [Test]
    public async Task AllStairLandingsConnectInOrbitAndOnTheSurface()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var decks = ship.Comp.Decks;
            var transform = Server.System<SharedTransformSystem>();
            // All 112 crossings below take place synchronously in one test tick.
            Server.CfgMan.SetCVar(Content.Shared.CMU14.ZLevels.CMUZLevelsCVars.TransitionBudgetMs, 0f);
            Server.CfgMan.SetCVar(Content.Shared.CMU14.ZLevels.CMUZLevelsCVars.MaxFallsPerTick, 128);
            var stairs = SEntMan.QueryEntities<CMUZLevelHighGroundComponent>()
                .Where(e => SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMUSericaStairUp")
                .ToArray();
            Assert.That(stairs, Has.Length.EqualTo(28));
            Assert.That(SEntMan.QueryEntities<CMUZLevelStairsComponent>().Any(e =>
                decks.Contains(SEntMan.GetComponent<TransformComponent>(e.Owner).ParentUid)), Is.False);
            Assert.That(SEntMan.QueryEntities<CMUSericaSensorComponent>().Count(), Is.EqualTo(5));
            Assert.That(SEntMan.QueryEntities<CMUSericaRampComponent>().Count(), Is.EqualTo(18));
            Walk();
            var now = TimeSpan.FromMinutes(25);
            Flight.Advance(ship, now);
            Flight.Advance(ship, now + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Walk();

            void Walk()
            {
                foreach (var stair in stairs)
                {
                    var floor = SEntMan.GetComponent<TransformComponent>(stair.Owner);
                    var from = decks.IndexOf(floor.GridUid!.Value);
                    Assert.That(stair.Comp.PreviewUpLevel, Is.False);
                    Assert.That(stair.Comp.AllowVehicles, Is.EqualTo(from != 0));
                    var to = from + 1;
                    var ascent = -floor.LocalRotation.GetCardinalDir().ToVec();
                    var landing = floor.LocalPosition + ascent;
                    var description = $"Stair from {from + 1} at {floor.LocalPosition} during {Phase(ship)}";
                    var upper = SEntMan.GetComponent<MapGridComponent>(decks[to]);
                    Assert.That(Maps.GetAnchoredEntities(decks[to], upper, landing.Floored()).Any(uid =>
                        SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "CMUSericaStairDown"), Is.True, description);

                    // Walk off center to catch snapping to the other tile's midpoint.
                    var side = new Vector2(-ascent.Y, ascent.X) * 0.14f;
                    var start = new EntityCoordinates(decks[from], floor.LocalPosition - ascent + side);
                    var player = SEntMan.SpawnAttachedTo("CMMobHuman", start);
                    var position = SEntMan.GetComponent<TransformComponent>(player);
                    var height = SEntMan.EnsureComponent<CMUZPhysicsComponent>(player);
                    var center = transform.GetWorldPosition(stair.Owner) + side;

                    void Step(float distance, int level)
                    {
                        var point = center + ascent * distance;
                        transform.SetMapCoordinates(player, new MapCoordinates(point, position.MapID));
                        var message = $"{description}, step {distance}";
                        Assert.That(position.MapUid, Is.EqualTo(Map(decks[level])), message);
                        Assert.That(Vector2.Distance(transform.GetWorldPosition(player), point), Is.LessThan(0.01f), message);
                    }

                    Step(-0.4f, from);
                    var foot = height.LocalPosition;
                    Step(0f, from);
                    Assert.That(height.LocalPosition, Is.InRange(0.2f, 0.94f), description);
                    Assert.That(height.LocalPosition, Is.GreaterThan(foot), description);
                    Step(0.4f, to);
                    Step(0.75f, to);
                    Assert.That(position.GridUid, Is.EqualTo(decks[to]), description);
                    Step(0.4f, to);
                    Step(0f, from);
                    Assert.That(height.LocalPosition, Is.InRange(0.2f, 0.94f), description);
                    Step(-0.4f, from);
                    Step(-0.75f, from);
                    Assert.That(position.GridUid, Is.EqualTo(decks[from]), description);
                    SEntMan.DeleteEntity(player);
                }
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SericaOnlyRemovesItsOwnFighterCrew(bool opfor)
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<Content.Server.CMU14.Round.AuRoundSystem>();
            Assert.That(round.SetPlanet("CMUPlanetSolarisRidge"), Is.True);
            round.SetGovforShip(opfor ? "USSBushRedux" : "CMUSerica");
            round.SetOpforShip(opfor ? "CMUSerica" : "USSBushRedux");
            var map = SProtoMan.Index(Serica);
            var station = Server.System<StationSystem>()
                .InitializeNewStation(map.Stations["CMUSerica"], null, "USS Serica", map);
            var jobs = Server.System<StationJobsSystem>();
            string[] roles = ["FighterPilot", "FighterSystemsOfficer", "GunshipPilot", "DSPilot"];
            string[] sides = ["AU14JobGOVFOR", "AU14JobOPFOR"];
            var side = sides[opfor ? 1 : 0];
            foreach (var prefix in sides)
            foreach (var role in roles)
            {
                var id = prefix + role;
                Assert.That(jobs.TrySetJobSlot(station, id, 2, true), Is.True);
                jobs.SetRoundStartJobSlot(station, id, 2);
            }

            SEntMan.EventBus.RaiseEvent(EventSource.Local, new Content.Server.CMU14.Lobby.CMURoundJobsReadyEvent());
            foreach (var prefix in sides)
            foreach (var role in roles)
            {
                var id = prefix + role;
                var count = prefix == side && role.StartsWith("Fighter", StringComparison.Ordinal) ? 0 : 2;
                Assert.That(jobs.GetJobs(station)[id], Is.EqualTo(count), id);
                Assert.That(jobs.GetRoundStartJobs(station)[id], Is.EqualTo(count), id);
                var profile = HumanoidCharacterProfile.DefaultWithSpecies()
                    .WithGamemodeJobPriority("DistressSignal", id, JobPriority.High);
                Assert.That(round.HighSericaFighterPreferences(profile, "DistressSignal").Any(j => j.Id == id),
                    Is.EqualTo(count == 0), id);
                profile = profile.WithGamemodeJobPriority("DistressSignal", id, JobPriority.Medium);
                Assert.That(round.HighSericaFighterPreferences(profile, "DistressSignal"), Is.Empty, id);
            }
        });
    }

    [Test]
    public async Task ManualSericaPlacementReportsTheBlockingTileAndKeepsThePreviousPlan()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load(zoneX: -82);
            var data = ship.Comp;
            var ground = SEntMan.GetComponent<MapGridComponent>(data.Surface);
            var now = TimeSpan.FromMinutes(16);
            var corner = Target + new Vector2i(20, 30);
            Maps.SetTile(data.Surface, ground, corner, Tile.Empty);
            Assert.That(data.ClearanceTiles.Count, Is.LessThan(1000));
            Assert.That(data.Exits, Has.Count.EqualTo(18));
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            var next = Target + new Vector2i(3, 0);
            var tile = next + Vector2i.Up;
            var pos = new EntityCoordinates(data.Surface, tile + new Vector2(0.5f));
            var pad = SEntMan.SpawnAttachedTo("CMUDropshipDestinationSummonedThirdParty", pos);
            Assert.That(Flight.ValidateSite(ship, next), Is.Null);
            var dropships = Server.System<SharedDropshipSystem>();
            dropships.SetDestinationShip(pad, ship.Owner);
            Assert.That(Flight.IssueOrder(ship, Designate, next, now),
                Is.EqualTo(new CMUSericaSystem.LandingIssue("cmu-serica-pad-busy", tile)));
            dropships.SetDestinationShip(pad, null);

            var barrier = SEntMan.SpawnAttachedTo("WallSolid", pos);
            SEntMan.EnsureComponent<FTLSmashImmuneComponent>(barrier);
            Assert.That(Flight.IssueOrder(ship, Designate, next, now),
                Is.EqualTo(new CMUSericaSystem.LandingIssue("cmu-serica-obstruction", tile)));
            SEntMan.DeleteEntity(barrier);
            Maps.SetTile(data.Surface, ground, tile, Tile.Empty);
            Assert.That(Flight.IssueOrder(ship, Designate, next, now),
                Is.EqualTo(new CMUSericaSystem.LandingIssue("cmu-serica-bounds", tile)));
            Assert.That(Flight.ValidateSite(ship, new Vector2i(39, 0)), Is.EqualTo("cmu-serica-bounds"));
            Assert.That(data.Site, Is.EqualTo(Target));
        });
    }

    [Test]
    public async Task SericaCrushesDirectHitsOnHiveCoresAndTowersButSparesNearbyStructures()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var now = TimeSpan.FromMinutes(16);
            var center = new EntityCoordinates(ship.Comp.Surface, Target + new Vector2(0.5f));
            var tower = SEntMan.SpawnAttachedTo("AU14SensorTower", center);
            var core = SEntMan.SpawnAttachedTo("HiveCoreXeno", center.Offset(new Vector2(3, 2)));
            var outside = SEntMan.SpawnAttachedTo("AU14SensorTower", center.Offset(new Vector2(20, 8)));
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(ship.Comp.Obstacles, Is.GreaterThanOrEqualTo(2));
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(CMUSericaState.FirstVolley));
            Assert.That(ship.Comp.PendingHits.ContainsKey(core), Is.True);
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(CMUSericaState.FirstVolley + 5));
            Assert.That(SEntMan.IsQueuedForDeletion(core), Is.True);
            Flight.Advance(ship, ship.Comp.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(SEntMan.IsQueuedForDeletion(tower), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(outside), Is.False);
        });
    }

    [Test]
    public async Task AutomaticSurveyCanReachBeyondTheOldLandingWindow()
    {
        await Server.WaitAssertion(() =>
        {
            // Leave the only suitable ground far east of the landing marker.
            var ship = Load(zoneX: -72);
            Assert.That(Flight.ValidateSite(ship, Vector2i.Zero), Is.Null);
            // A manual selection beyond the autopilot search area is still legal.
            Assert.That(Flight.ValidateSite(ship, new Vector2i(9, 0)), Is.Null);
            var now = TimeSpan.FromMinutes(25);
            for (var i = 0; i < 40 && Phase(ship) == Selecting; i++)
            {
                Flight.Advance(ship, now);
                now += TimeSpan.FromMilliseconds(100);
            }
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            Assert.That(ship.Comp.Site!.Value.X + 72, Is.GreaterThan(24));
        });
    }

    [Test]
    public async Task WellDeckPlasteelFoldsAndCloses()
    {
        EntityUid[] gates = [];
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            gates = SEntMan.QueryEntities<Content.Shared._RMC14.Entrenching.RMCFoldingBarricadeLinkingComponent>()
                .Where(e => SEntMan.GetComponent<TransformComponent>(e.Owner).GridUid == ship.Owner &&
                    SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMBarricadePlasteelDoor")
                .Select(e => e.Owner).ToArray();
            Assert.That(gates, Has.Length.EqualTo(18));
            Assert.That(Server.System<SharedDoorSystem>().TryOpen(gates[0]), Is.True);
        });
        await Server.WaitRunTicks(75);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DoorComponent>(gates[0]).State, Is.EqualTo(DoorState.Open));
            Assert.That(Server.System<SharedDoorSystem>().TryClose(gates[0]), Is.True);
        });
        await Server.WaitRunTicks(75);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<DoorComponent>(gates[0]).State, Is.EqualTo(DoorState.Closed)));
    }

    [TestCase("CMUPlanetSolarisRidge", "DistressSignal")]
    [TestCase("AUPlanetShepherdsPride", "Insurgency")]
    public async Task VotedCarrierAutomaticallyLandsOnTheSelectedPlanet(string planet, string mode)
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<Content.Server.CMU14.Round.AuRoundSystem>();
            round.SetPreset(SProtoMan.Index<Content.Server.GameTicking.Presets.GamePresetPrototype>(mode));
            Assert.That(round.SetPlanet(planet), Is.True);
            var platoon = SProtoMan.Index(Marines);
            var options = round.ShipOptions(platoon.PossibleShips, mode);
            Assert.That(options, Has.Count.GreaterThan(1), "A single option would skip the ship vote");
            round.SetGovforShip((string) options.Single(o => o.text == "USS Serica").data);
            Assert.That(round.ResolveGovforShip(null), Is.EqualTo(Serica.Id));
            var map = SProtoMan.Index<GameMapPrototype>(round.GetSelectedPlanet()!.MapId);
            Server.System<GameTicker>().LoadGameMap(map, out var mapId,
                DeserializationOptions.Default with { InitializeMaps = true });
            var surface = Maps.GetMap(mapId);
            var levels = Server.System<Content.Server.CMU14.ZLevels.Core.CMUZLevelsSystem>();
            Assert.That(levels.TryMapOffset(surface, 2, out _), Is.True);
            SEntMan.EnsureComponent<RMCPlanetComponent>(surface);
            var ship = LoadShip(surface);
            var now = TimeSpan.FromMinutes(25);
            for (var tick = 0; tick < 200 && Phase(ship) == Selecting; tick++)
            {
                Flight.Advance(ship, now);
                now += TimeSpan.FromMilliseconds(100);
            }
            Assert.That(Phase(ship), Is.EqualTo(Descending), "automatic landing without an admin order");
            Assert.That(ship.Comp.Site, Is.Not.Null);
            var target = ship.Comp.Site!.Value;
            Assert.That(Flight.ValidateSite(ship, target), Is.Null);
            Flight.Advance(ship, now + TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            foreach (var deck in ship.Comp.Decks.Skip(1).Take(2))
            {
                var upper = Map(deck)!.Value;
                var terrain = SEntMan.GetComponent<MapGridComponent>(upper);
                var occupied = Maps.GetAllTiles(deck, SEntMan.GetComponent<MapGridComponent>(deck));
                Assert.That(occupied.Any(t => !Maps.GetTileRef(upper, terrain, target + t.GridIndices)
                    .Tile.IsEmpty), Is.False, $"Overlapping terrain under deck {deck}");
            }
        });
    }

    [Test]
    public async Task OccupiedShipReturnsToOriginalOrbitAfterInterruptedCharge()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            Assert.That(SEntMan.QueryEntities<EvacuationComputerComponent>().Count(), Is.EqualTo(3));
            var lifeboat = SEntMan.QueryEntities<LifeboatComputerComponent>().Single().Owner;
            var ramp = SEntMan.QueryEntities<CMUSericaRampComponent>().First().Owner;
            var doors = Server.System<SharedDoorSystem>();
            var hive = Server.System<HiveBoonSystem>();
            var normalTakeover = hive.CommunicationTowerXenoTakeoverTime;
            Assert.That(doors.CanOpen(ramp), Is.False);
            int[] aisle = [0, 10, 0, 7];
            var passengers = data.Decks.Select((deck, i) =>
                SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(deck, new Vector2(-2.5f, aisle[i] + 0.5f)))).ToArray();
            string PassengerPosition(int i)
            {
                var xform = SEntMan.GetComponent<TransformComponent>(passengers[i]);
                return $"Deck {i + 1} ({data.Decks[i]}) passenger {passengers[i]}, grid {xform.GridUid}, map {xform.MapUid}, at {xform.Coordinates}";
            }
            for (var i = 0; i < passengers.Length; i++)
                Assert.That(SEntMan.GetComponent<TransformComponent>(passengers[i]).GridUid, Is.EqualTo(data.Decks[i]), PassengerPosition(i));
            var now = TimeSpan.FromMinutes(22);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, TimeSpan.Zero), Is.Not.Null);
            Assert.That(Flight.Order(ship, Descend, Vector2i.Zero, now), Is.Not.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            Assert.That(data.Warnings, Is.Not.Empty);
            Assert.That(data.CabinLights, Is.Not.Empty);
            var initial = data.CabinLights.ToDictionary(l => l.Key, l => l.Value);
            Assert.That(initial.Keys.Any(uid => SEntMan.GetComponent<PointLightComponent>(uid).Color ==
                Color.FromHex("#FFCC33")), Is.True);
            Assert.That(data.Decks.Select(uid => SEntMan.GetComponent<CMUSericaDeckComponent>(uid)
                .ApproachStarted).Distinct().Count(), Is.EqualTo(1));
            Assert.That(data.CabinPower, Is.InRange(0.9f, 0.999f));
            for (var i = 1; i <= 30; i++)
                Flight.UpdateLighting(data, now + TimeSpan.FromMilliseconds(i * 100));
            Assert.That(data.CabinPower, Is.EqualTo(0.4f).Within(0.001));
            Assert.That(data.Deadline - now, Is.EqualTo(TimeSpan.FromMinutes(3)));
            var fixture = initial.First(pair => pair.Value.Circuit != 0 &&
                (pair.Value.Row + pair.Value.Circuit) % 4 == 0).Key;
            var appearance = Server.System<SharedAppearanceSystem>();
            Flight.UpdateLighting(data, now + TimeSpan.FromSeconds(8.15));
            Assert.That(SEntMan.GetComponent<PointLightComponent>(fixture).Energy, Is.Zero);
            Assert.That(appearance.TryGetData<PoweredLightState>(fixture, PoweredLightVisuals.BulbState,
                out var dark), Is.True);
            Assert.That(dark, Is.EqualTo(PoweredLightState.Off));
            Flight.UpdateLighting(data, now + TimeSpan.FromSeconds(8.4));
            Assert.That(SEntMan.GetComponent<PointLightComponent>(fixture).Energy, Is.Positive);
            Assert.That(appearance.TryGetData<PoweredLightState>(fixture, PoweredLightVisuals.BulbState,
                out var flash), Is.True);
            Assert.That(flash, Is.EqualTo(PoweredLightState.On));
            Flight.Advance(ship, now += TimeSpan.FromSeconds(20));
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            Assert.That(data.Plumes, Is.Empty);
            Flight.Advance(ship, now += TimeSpan.FromSeconds(130));
            Assert.That(data.Salvos, Is.Zero);
            Assert.That(data.Warnings.Count, Is.GreaterThan(100));
            var shadows = data.Warnings.Count;
            Flight.Advance(ship, now += TimeSpan.FromSeconds(27));
            Assert.That(data.Warnings, Has.Count.EqualTo(shadows + 10));
            Flight.Advance(ship, now += TimeSpan.FromSeconds(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(data.Sentries, Has.Count.EqualTo(4));
            Assert.That(data.Warnings, Is.Empty);
            Assert.That(data.CabinPower, Is.LessThan(1));
            for (var i = 1; i <= 30; i++)
                Flight.UpdateLighting(data, now + TimeSpan.FromMilliseconds(i * 100));
            Assert.That(data.CabinLights, Is.Empty);
            foreach (var (uid, saved) in initial)
            {
                var restored = SEntMan.GetComponent<PointLightComponent>(uid);
                Assert.That(restored.Color, Is.EqualTo(saved.Color));
                Assert.That(restored.Energy, Is.EqualTo(saved.Energy).Within(0.001f));
            }
            Assert.That(data.CabinPower, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<CMUSericaGroundAssaultComponent>(data.Surface), Is.True);
            Assert.That(hive.HasEnoughAliveMarines(), Is.True);
            Assert.That(hive.CommunicationTowerXenoTakeoverTime, Is.LessThanOrEqualTo(TimeSpan.FromMinutes(40)));
            Assert.That(Server.System<WithdrawConsoleSystem>().IsProtectedWithdrawalAllowed(), Is.False);
            Assert.That(Map(passengers[0]), Is.EqualTo(data.Surface));
            foreach (var pod in SEntMan.QueryEntities<EvacuationComputerComponent>())
                Assert.That(data.Decks.Select(Map), Does.Contain(Map(pod.Owner)));
            Assert.That(Map(lifeboat), Is.EqualTo(Map(data.Decks[1])));
            var radio = Server.System<ANPRCRangeSystem>();
            var scout = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(data.Surface, Target + new Vector2(-37, 0)));
            Assert.That(radio.GetRangeTier(scout, "radioGovforCommand", out _), Is.EqualTo(ANPRCRangeTier.Full));
            Server.System<SharedTransformSystem>().SetCoordinates(scout, new EntityCoordinates(data.Surface, Target + new Vector2(-42, 0)));
            Assert.That(radio.GetRangeTier(scout, "radioGovforCommand", out _), Is.EqualTo(ANPRCRangeTier.Partial));
            for (var i = 0; i < passengers.Length; i++)
            {
                Assert.That(Map(passengers[i]), Is.EqualTo(Map(data.Decks[i])), PassengerPosition(i));
                Assert.That(Map(passengers[i]), Is.Not.EqualTo(data.Orbit[data.Decks[i]].EntityId));
                Assert.That(SEntMan.GetComponent<CMUSericaDeckComponent>(data.Decks[i]).Grounded, Is.True);
            }

            Assert.That(Flight.Order(ship, Evacuate, null, now), Is.Not.Null);
            now += TimeSpan.FromMinutes(30);
            Assert.That(Flight.Order(ship, Evacuate, null, now), Is.Null);
            Assert.That(Flight.Order(ship, Abort, null, now), Is.Null);
            Assert.That(Flight.Order(ship, Evacuate, null, now), Is.Null);
            var power = Server.System<SharedRMCPowerSystem>();
            var drives = SEntMan.QueryEntities<CMUSericaReactorComponent>().ToArray();
            var first = drives[0].Owner;
            var original = SEntMan.GetComponent<TransformComponent>(first).Coordinates;
            foreach (var drive in drives.Take(6))
                SEntMan.DeleteEntity(drive.Owner);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(data.Disabled, Is.EqualTo(6));
            Assert.That(data.Sentries, Is.Empty);
            Assert.That(data.Deadline - now, Is.EqualTo(TimeSpan.FromMinutes(20)));
            var replacement = SEntMan.SpawnAttachedTo("CMUSericaReactor", original);
            Assert.That(power.IsDriveReactorWorking((replacement, SEntMan.GetComponent<RMCFusionReactorComponent>(replacement))), Is.True);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(10));
            Assert.That(Flight.Order(ship, Abort, null, now), Is.Not.Null);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(10));
            Assert.That(Phase(ship), Is.EqualTo(Liftoff));
            Flight.Advance(ship, now += TimeSpan.FromSeconds(20));
            Assert.That(data.Sealed, Is.True);
            Assert.That(doors.CanOpen(ramp), Is.False);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(10));
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));
            Assert.That(data.Warnings, Is.Empty);
            Assert.That(hive.CommunicationTowerXenoTakeoverTime, Is.EqualTo(normalTakeover));
            Assert.That(SEntMan.HasComponent<CMUSericaGroundAssaultComponent>(data.Surface), Is.False);
            Assert.That(radio.GetRangeTier(scout, "radioGovforCommand", out _), Is.EqualTo(ANPRCRangeTier.OutOfRange));
            Assert.That(Map(lifeboat), Is.EqualTo(Map(data.Decks[1])));
            for (var i = 0; i < passengers.Length; i++)
                Assert.That(Map(passengers[i]), Is.EqualTo(data.Orbit[data.Decks[i]].EntityId));
        });
    }

    [Test]
    public async Task DistressShipBallotUsesMapNamesAndPreservesTheSelectedId()
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<Content.Server.CMU14.Round.AuRoundSystem>();
            var platoon = SProtoMan.Index(Marines);
            var standard = platoon.PossibleShips.ToArray();
            var ballot = round.ShipOptions(platoon.PossibleShips, "DistressSignal");
            Assert.That(ballot, Has.Count.GreaterThan(1), "Single options skip the ship vote");
            Assert.That(ballot.Any(o => o.text == "USS George Bush"), Is.True);
            var choice = ballot.Single(o => o.text == "USS Serica");
            Assert.That(choice.data, Is.EqualTo(Serica.Id));
            round.SetGovforShip((string) choice.data);
            Assert.That(round.ResolveGovforShip(null), Is.EqualTo(Serica.Id));
            Assert.That(round.ShipDisplayName(round.GetSelectedGovforShip()), Is.EqualTo(choice.text));
            Assert.That(platoon.PossibleShips, Is.EqualTo(standard));
            Assert.That(round.SetPlanet("CMUPlanetSolarisRidge"), Is.True);
            Assert.That(round.ShipOptions(platoon.PossibleShips, "Insurgency").Select(o => o.data),
                Is.EqualTo(standard));
            Assert.That(round.SetPlanet("AUPlanetShepherdsPride"), Is.True);
            Assert.That(round.ShipOptions(platoon.PossibleShips, "Insurgency")
                .Count(o => (string) o.data == Serica.Id), Is.EqualTo(1));
            Assert.That(round.ShipOptions(platoon.PossibleShips, "ForceOnForce").Select(o => o.data),
                Is.EqualTo(standard));
            Assert.That(round.ShipOptions(platoon.PossibleShips, null).Select(o => o.data), Is.EqualTo(standard));
            // CNCMU: both Nuclear War modes offer it, Crash does not.
            foreach (var preset in new[] { "NuclearWar", "NuclearWarAI" })
            {
                Assert.That(round.ShipOptions(platoon.PossibleShips, preset).Count(o => (string) o.data == Serica.Id),
                    Is.EqualTo(1), preset);
            }
            Assert.That(round.ShipOptions(platoon.PossibleShips, "Crash").Select(o => o.data), Is.EqualTo(standard));
        });
    }

    [Test]
    public async Task AdminOrdersKeepTheChosenTileAndUseTheNormalFlightSequence()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            var now = TimeSpan.FromSeconds(20);
            var shifted = Target + new Vector2i(-1, 0);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Designate, shifted, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, shifted, now), Is.Not.Null);
            Assert.That(Flight.Order(ship, Descend, Target, TimeSpan.FromMinutes(16)), Is.EqualTo("cmu-serica-stale"));

            data.ForceRelaunch = true;
            Flight.Advance(ship, now);
            Assert.That(data.ForceRelaunch, Is.False);
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            var barrier = SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(data.Surface, shifted + new Vector2(0.5f)));
            SEntMan.EnsureComponent<FTLSmashImmuneComponent>(barrier);
            data.ForceLanding = true;
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(data.Site, Is.EqualTo(shifted));
            Assert.That(data.ForceLanding, Is.False);
            SEntMan.DeleteEntity(barrier);

            data.ForceLanding = true;
            Flight.Advance(ship, now);
            Assert.That(data.ForceLanding, Is.False);
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            Assert.That(data.Site, Is.EqualTo(shifted));
            Assert.That(data.Warnings, Is.Not.Empty);
            Flight.Advance(ship, now = data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(SEntMan.GetComponent<TransformComponent>(ship).LocalPosition, Is.EqualTo((Vector2) shifted));
            Assert.That(Flight.Order(ship, Evacuate, null, now), Is.Not.Null);
            data.ForceRelaunch = true;
            Flight.Advance(ship, now);
            Assert.That(data.ForceRelaunch, Is.False);
            Assert.That(Phase(ship), Is.EqualTo(Liftoff));
            Assert.That(data.Sealed, Is.False);
            Flight.Advance(ship, data.Deadline - TimeSpan.FromSeconds(5));
            Assert.That(data.Sealed, Is.True);
            Flight.Advance(ship, data.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));
            foreach (var deck in data.Decks)
                Assert.That(Map(deck), Is.EqualTo(data.Orbit[deck].EntityId));
        });
    }

    [Test]
    public async Task AdminCanOverrideOrbitalHoldButCannotLandWithoutAnEligiblePad()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var data = ship.Comp;
            var now = TimeSpan.FromSeconds(30);
            Assert.That(Flight.Order(ship, CMUSericaOrder.Orbit, null, now), Is.Null);
            var zones = data.Zones;
            data.Zones = [];
            data.ForceLanding = true;
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(CMUSericaPhase.Orbit));
            Assert.That(data.ForceLanding, Is.False);
            data.Zones = zones;
            data.ForceLanding = true;
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            Assert.That(data.Site, Is.Not.Null);
            Assert.That(Flight.ValidateSite(ship, data.Site!.Value), Is.Null);
        });
    }

    [Test]
    public async Task OccupiedPadWavesOffAndOrbitCancelsAutomaticDescent()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var now = TimeSpan.FromMinutes(25);
            Assert.That(Flight.ValidateSite(ship, new Vector2i(int.MaxValue, 0)), Is.Not.Null);
            var surface = ship.Comp.Surface;
            var destination = SEntMan.QueryEntities<DropshipDestinationComponent>().First(p => Map(p.Owner) == surface).Owner;
            var console = SEntMan.QueryEntities<CMUSericaConsoleComponent>().Single().Owner;
            Assert.That(Flight.BlocksFlight(console, destination, false), Is.True);
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            var dropships = Server.System<SharedDropshipSystem>();
            dropships.SetDestinationShip(destination, ship.Owner);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.Warnings, Is.Empty);
            Assert.That(Flight.Order(ship, CMUSericaOrder.Orbit, null, now), Is.Null);
            dropships.SetDestinationShip(destination, null);
            Flight.Advance(ship, now + TimeSpan.FromMinutes(2));
            Assert.That(Phase(ship), Is.EqualTo(CMUSericaPhase.Orbit));
            Assert.That(Flight.BlocksFlight(console, destination, false), Is.False);
            Assert.That(Server.System<WithdrawConsoleSystem>().IsProtectedWithdrawalAllowed(), Is.True);
        });
    }

    [Test]
    public async Task SurfaceNukeBypassesChargeButDisarmingBeforeSealCancelsLaunch()
    {
        await Server.WaitAssertion(() =>
        {
            var ship = Load();
            var now = TimeSpan.FromMinutes(25);
            Flight.Advance(ship, now);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            var bomb = SEntMan.SpawnAttachedTo("NuclearBomb", new EntityCoordinates(ship.Comp.Surface, new Vector2(35, 0)));
            var nukes = Server.System<NukeSystem>();
            nukes.ArmBomb(bomb);
            nukes.SetRemainingTime(bomb, 46);
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            nukes.SetRemainingTime(bomb, 45);
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Liftoff));
            Assert.That(ship.Comp.Deadline - now, Is.EqualTo(TimeSpan.FromSeconds(30)));
            nukes.DisarmBomb(bomb);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(1));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
        });
    }
}

[TestFixture]
public sealed class CMUSericaCameraSessionTest : CMUSericaMapTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ShipSecurityMonitorShowsAllThreeCameraDecksWithGeneralMapsOff()
    {
        EntityUid console = default, viewer = default;
        var key = Content.Shared._RMC14.Camera.RMCCameraUiKey.Key;
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, true);
            Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.CMUCameraMapEnabled, false);
            Load();
            console = SEntMan.QueryEntities<MetaDataComponent>()
                .First(e => e.Comp.EntityPrototype?.ID == "CMUSericaMonitor").Owner;
            SEntMan.RemoveComponent<Content.Shared.Access.Components.AccessReaderComponent>(console);
            var pos = SEntMan.GetComponent<TransformComponent>(console);
            viewer = SEntMan.SpawnAttachedTo("CMMobHuman",
                new EntityCoordinates(pos.ParentUid, pos.LocalPosition - Vector2.UnitY));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, viewer);
        });
        await Pair.RunTicksSync(12);
        await Server.WaitAssertion(() =>
        {
            var ui = Server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(console, key, viewer), Is.True);
            var sessions = Server.System<Content.Server.Camera.CameraSessionSystem>();
            Assert.That(sessions.TryGetSession(ServerSession!, console, out var session), Is.True);
            Assert.That(session.ActiveNetwork, Is.Not.Null);
            Assert.That(session.LastSentGeometryNetwork, Is.EqualTo(session.ActiveNetwork));
            Assert.That(session.SelectedCamera, Is.Null);
        });
        await Pair.RunTicksSync(12);
        await Client.WaitAssertion(() =>
        {
            var windows = Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>().WindowRoot;
            var window = windows.Children.OfType<Content.Client._RMC14.Camera.RMCCameraWindow>().Single();
            var selector = window.FindControl<Robust.Client.UserInterface.Controls.OptionButton>("GridSelector");
            var map = window.FindControl<Content.Client.Camera.CameraNavMapControl>("CameraMap");
            Assert.That(selector.ItemCount, Is.EqualTo(3));
            for (var i = 0; i < selector.ItemCount; i++)
            {
                var grid = (NetEntity) selector.GetItemMetadata(i)!;
                map.SelectGrid(grid);
                Assert.That(map.MapUid, Is.EqualTo(CEntMan.GetEntity(grid)));
                Assert.That(map.TrackedEntities, Is.Not.Empty);
                Assert.That(CEntMan.GetComponent<Content.Shared.Pinpointer.NavMapComponent>(
                    CEntMan.GetEntity(grid)).Chunks, Is.Not.Empty);
            }
        });
    }
}

[TestFixture]
public sealed class CMUSericaPursuitTest : CMUSericaMapTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task HiveLeaderCanCallATransportOrConfirmTheEndAfterLiftoff()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<GameTicker>();
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            var config = Server.ResolveDependency<Robust.Shared.Configuration.IConfigurationManager>();
            config.SetCVar(Content.Shared._RMC14.CCVar.RMCCVars.RMCDropshipInitialDelayMinutes, 0f);
            config.SetCVar(Content.Shared._RMC14.CCVar.RMCCVars.RMCDropshipHijackInitialDelayMinutes, 0);
            var ship = Load();
            var surface = ship.Comp.Surface;
            var position = new EntityCoordinates(surface, Target + new Vector2(-9.5f, 3.5f));
            var terminal = SEntMan.SpawnAttachedTo("CMComputerDropshipTerminalGovfor", position);
            var hives = Server.System<Content.Server._RMC14.Xenonids.Hive.XenoHiveSystem>();
            var queen = SEntMan.SpawnAttachedTo("CMXenoQueen", new EntityCoordinates(surface, -35.5f, 3.5f));
            hives.SetHive(queen, hives.CreateHive("Xenomorph"));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, queen);
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Landed));
            Assert.That(ship.Comp.CoveredFixtures.ContainsKey(terminal), Is.True);
            ship.Comp.ForceRelaunch = true;
            Flight.Advance(ship, now);
            Flight.Advance(ship, now = ship.Comp.Deadline);
            Flight.Advance(ship, now + TimeSpan.FromSeconds(15));
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));
            Assert.That(ship.Comp.PursuitPending, Is.True);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(SEntMan.GetComponent<TransformComponent>(terminal).Coordinates, Is.EqualTo(position));

            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(queen, position.Offset(-Vector2.UnitY));
            void Press(int index)
            {
                SEntMan.EventBus.RaiseLocalEvent(terminal, new ActivateInWorldEvent(queen, terminal, true));
                Assert.That(SEntMan.GetComponent<DialogComponent>(queen).Options, Has.Count.EqualTo(2));
                SEntMan.EventBus.RaiseLocalEvent(queen, new DialogOptionBuiMsg(index)
                    { Actor = queen, UiKey = DialogUiKey.Key });
            }
            void Confirm()
            {
                SEntMan.EventBus.RaiseLocalEvent(queen, new DialogConfirmBuiMsg
                    { Actor = queen, UiKey = DialogUiKey.Key });
            }
            Press(1);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            transform.SetCoordinates(queen, position.Offset(new Vector2(7, 0)));
            Confirm();
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            transform.SetCoordinates(queen, position.Offset(-Vector2.UnitY));
            Assert.That(Server.System<MapLoaderSystem>().TryLoadMap(new Robust.Shared.Utility.ResPath(
                "/Maps/CMU14/Dropships/Mohawk/omaha_deployment.yml"), out _, out var loaded), Is.True);
            var craft = loaded!.Single().Owner;
            Maps.InitializeMap(SEntMan.GetComponent<TransformComponent>(craft).MapID);
            foreach (var nav in SEntMan.QueryEntities<DropshipNavigationComputerComponent>())
            {
                if (SEntMan.GetComponent<TransformComponent>(nav.Owner).GridUid == craft)
                    SEntMan.EnsureComponent<Content.Shared.CMU14.Round.WhitelistedShuttleComponent>(nav.Owner).Faction = "govfor";
            }
            var crash = SEntMan.QueryEntities<DropshipHijackDestinationComponent>().First().Owner;
            Assert.That(Flight.BlocksFlight(craft, crash, true), Is.False);
            Press(0);
            var pad = SEntMan.QueryEntities<DropshipDestinationComponent>().Single(p =>
                SEntMan.GetComponent<TransformComponent>(p.Owner).GridUid == surface).Owner;
            Assert.That(SEntMan.GetComponent<DropshipComponent>(craft).Destination, Is.EqualTo(pad));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Press(1);
            Confirm();
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });
    }
}
