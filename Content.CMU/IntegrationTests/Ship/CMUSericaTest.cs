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
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.Explosion.Components;
using Content.Server.CMU14.TacticalMap.Reconstruction;
using Content.Shared.CMU14.TacticalMap.Reconstruction;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Server.CMU14.Ship.Serica;
using Content.Server.CMU14.WithdrawConsole;
using Content.Server.GameTicking;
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
using Content.Shared.Storage;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Cmd = Content.Shared.CMU14.Ship.Serica.SericaCommand;
using Kind = Content.Shared.CMU14.Ship.Serica.SericaDeviceKind;
using Content.Shared._RMC14.Dropship;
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

[TestFixture]
public sealed class CMUSericaTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly ProtoId<GameMapPrototype> Serica = "CMUSerica";
    private static readonly ProtoId<GameMapPrototype> Solaris = "SolarisRidge";
    private static readonly Vector2i Target = new(4, -3);
    private CMUSericaSystem Flight => Server.System<CMUSericaSystem>();
    private SharedMapSystem Maps => Server.System<SharedMapSystem>();

    private Entity<CMUSericaFlightComponent> Load(string faction = "govfor")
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
        SEntMan.SpawnAttachedTo("CMDropshipDestination", new EntityCoordinates(surface, new Vector2(0.5f)));
        return LoadShip(surface, faction);
    }

    private Entity<CMUSericaFlightComponent> LoadShip(EntityUid surface, string faction = "govfor")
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

    private CMUSericaPhase Phase(EntityUid uid) => SEntMan.GetComponent<CMUSericaDeckComponent>(uid).Phase;
    private EntityUid? Map(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).MapUid;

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
                SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMLockerStaff"), Is.True);
            Flight.ConfigureDeck(ship.Comp.Decks[2], faction);
            var storage = SEntMan.GetComponent<Content.Shared.Storage.Components.EntityStorageComponent>(cabinet);
            var tablet = storage.Contents.ContainedEntities.Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(tablet).EntityPrototype!.ID, Is.EqualTo($"AU14Tablet{side}"));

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
    public async Task FinalClearanceChecksNewConstructionAndWavesOffForProtectedSites()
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
            SEntMan.SpawnAttachedTo("AU14SensorTower", pos.Offset(Vector2.One));
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(159.25));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.PendingHits, Is.Empty);
            Assert.That(ship.Comp.EngineSounds, Is.Empty);
            Assert.That(SEntMan.EntityExists(wall), Is.True);
        });
    }

    [Test]
    public async Task ClearanceAbortsIfLandingBecomesProtectedDuringFlight()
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
            SEntMan.SpawnAttachedTo("AU14SensorTower", pos.Offset(Vector2.One));
            Flight.ResolveVolley(ship, now + TimeSpan.FromSeconds(CMUSericaState.FirstVolley + 5));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.PendingHits, Is.Empty);
            Assert.That(ship.Comp.Warnings, Is.Empty);
            Assert.That(SEntMan.EntityExists(wall), Is.True);
        });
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
                if (id is not ("CMWindowReinforcedAlmayer" or "CMWindowReinforcedAlmayerHull" or
                    "RMCWindowReinforcedAlmayerHullHijackBustable" or "CMWindowReinforcedWhite" or
                    "RMCWindowReinforcedAIHull" or "RMCWindowReinforcedAIHullBlack"))
                    continue;
                Assert.That(entry.Comp.LocalRotation, Is.EqualTo(Angle.Zero), $"{id} at {entry.Comp.Coordinates}");
                windows[id] = windows.GetValueOrDefault(id) + 1;
            }
            Assert.That(windows, Is.EquivalentTo(new Dictionary<string, int>
            {
                ["CMWindowReinforcedAlmayer"] = 85,
                ["CMWindowReinforcedAlmayerHull"] = 80,
                ["RMCWindowReinforcedAlmayerHullHijackBustable"] = 10,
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
                .Where(e => SEntMan.GetComponent<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "CMUMultiZStairsNoPreview")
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

    [Test]
    public async Task SolarisHasUsableLandingSites()
    {
        await Server.WaitAssertion(() =>
        {
            // Use the round loader so both authored upper levels are present.
            Server.System<GameTicker>().LoadGameMap(SProtoMan.Index(Solaris), out var mapId,
                DeserializationOptions.Default with { InitializeMaps = true });
            var surface = Maps.GetMap(mapId);
            var levels = Server.System<Content.Server.CMU14.ZLevels.Core.CMUZLevelsSystem>();
            Assert.That(levels.TryMapOffset(surface, 2, out _), Is.True);
            SEntMan.EnsureComponent<RMCPlanetComponent>(surface);
            var ship = LoadShip(surface);
            var rejected = new Dictionary<string, int>();
            var now = TimeSpan.FromMinutes(15);
            foreach (var zone in ship.Comp.Zones)
            for (var y = -CMUSericaState.ZoneRadius; y <= CMUSericaState.ZoneRadius; y += 2)
            for (var x = -CMUSericaState.ZoneRadius; x <= CMUSericaState.ZoneRadius; x += 2)
            {
                var target = zone + new Vector2i(x, y);
                if (Flight.Order(ship, Designate, target, now) is { } reason)
                {
                    rejected[reason] = rejected.GetValueOrDefault(reason) + 1;
                    continue;
                }
                Assert.That(Flight.Order(ship, Descend, target, now), Is.Null);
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
                return;
            }
            Assert.Fail($"No safe sites on Solaris Ridge: {string.Join(", ", rejected)}");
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
            var platoon = SProtoMan.Index<Content.Shared.CMU14.util.PlatoonPrototype>("USCM");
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
            Assert.That(round.ShipOptions(platoon.PossibleShips, "Insurgency").Select(o => o.data),
                Is.EqualTo(standard));
            Assert.That(round.ShipOptions(platoon.PossibleShips, null).Select(o => o.data), Is.EqualTo(standard));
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
            var tower = SEntMan.SpawnAttachedTo("AU14SensorTower", new EntityCoordinates(data.Surface, shifted));
            data.ForceLanding = true;
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(data.Site, Is.EqualTo(shifted));
            Assert.That(data.ForceLanding, Is.False);
            SEntMan.DeleteEntity(tower);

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
    public async Task ProtectedSiteWavesOffAndOrbitCancelsAutomaticDescent()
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
            var tower = SEntMan.SpawnAttachedTo("AU14SensorTower", new EntityCoordinates(surface, Target));
            Assert.That(Flight.ValidateSite(ship, Target), Is.EqualTo("cmu-serica-tower"));
            SEntMan.DeleteEntity(tower);
            Flight.Advance(ship, now);
            Assert.That(Phase(ship), Is.EqualTo(Descending));
            var core = SEntMan.SpawnAttachedTo(null, new EntityCoordinates(surface, Vector2.One));
            SEntMan.EnsureComponent<HiveCoreComponent>(core);
            Flight.Advance(ship, now += TimeSpan.FromMinutes(3));
            Assert.That(Phase(ship), Is.EqualTo(Selecting));
            Assert.That(ship.Comp.Warnings, Is.Empty);
            Assert.That(SEntMan.EntityExists(core), Is.True);
            Assert.That(Flight.Order(ship, CMUSericaOrder.Orbit, null, now), Is.Null);
            SEntMan.DeleteEntity(core);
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
