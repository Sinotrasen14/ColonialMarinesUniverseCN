using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared.Foldable;
using Content.Shared.CMU14.Fighter;
using Content.Shared.CMU14.Particles;
using Content.Shared._RMC14.SupplyDrop;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion;
using Content.Shared.ParaDrop;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Content.Shared.Inventory;
using Content.Shared.Radio.Components;
using Content.Server._RMC14.Language.Systems;
using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Weapons.Ranged.Ammo.BulletBox;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Content.Shared.Physics;
using Content.Shared.Stacks;
using Robust.Shared.Physics;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUInboxEquipmentTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("CMUMobWorkingJoeHostile")]
    [TestCase("CMUMobWorkingJoeHostileLasalle")]
    public async Task CharonHostileJoeHitEffectsUseSyntheticBlood(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var joe = SEntMan.SpawnEntity(prototype, map.GridCoords);
            var blood = Server.System<ParticleBloodColorSystem>();
            Assert.That(blood.TryGetHitBloodColor(joe, out var color), Is.True);
            Assert.That(color, Is.EqualTo(Color.FromHex("#EEEEEE")));
        });
    }

    [Test]
    public void CoveredLaserAndGroundTargetsStayProtected()
    {
        var aircraft = new FighterAircraftComponent { GroundState = FighterGroundState.Airborne };
        var weapons = new FighterWeaponsComponent();
        var seat = new FighterSeatComponent { Pilot = true };
        var weapon = new FighterWeaponStatus(0, FighterWeaponKind.Missile, "Missile", 1, 1, default);
        var target = new FighterTarget(default, "Mark", default, false, true, TimeSpan.FromSeconds(10));
        Assert.That(FighterWeapons.Status(aircraft, weapons, seat, weapon, target, default),
            Is.EqualTo(FighterFireStatus.Protected));
        Assert.That(FighterWeapons.Status(aircraft, weapons, seat, weapon, target with { Laser = false }, default),
            Is.EqualTo(FighterFireStatus.Protected));
    }

    [Test]
    public async Task LandingSparesNestedCargoButDamagesAnOutsideTarget()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var cargo = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            var bag = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            var inside = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var outside = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(inside, containers.EnsureContainer<Container>(bag, "inner")), Is.True);
            Assert.That(containers.Insert(bag, containers.EnsureContainer<Container>(cargo, "outer")), Is.True);
            var drop = SEntMan.EnsureComponent<BeingSupplyDroppedComponent>(cargo);
#pragma warning disable RA0002 // Configure the landing without ordering a supply drop.
            drop.LandingDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
#pragma warning restore RA0002
            var damage = Server.System<DamageableSystem>();
            var before = damage.GetTotalDamage(inside);
            var landing = new ParaDropFinishedEvent();
            SEntMan.EventBus.RaiseLocalEvent(cargo, ref landing);
            Assert.That(damage.GetTotalDamage(inside), Is.EqualTo(before));
            Assert.That(damage.GetTotalDamage(outside), Is.GreaterThan(before));
        });
    }

    [Test]
    public async Task BlastsDoNotPropagateIntoTheConstructionRobotMaterialBay()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var robot = SSpawnAtPosition("CMUConstructionRobot", map.GridCoords);
            var sheet = SSpawnAtPosition("CMSheetMetal", map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            var bay = containers.GetContainer(robot, StorageComponent.ContainerId);
            Assert.That(containers.Insert(sheet, bay), Is.True);
            var blast = new BeforeExplodeEvent(new DamageSpecifier(), "Default", []);
            SEntMan.EventBus.RaiseLocalEvent(robot, ref blast);
            Assert.That(blast.Contents, Does.Not.Contain(sheet));
            Assert.That(bay.Contains(sheet), Is.True);
        });
    }

    [TestCase("RUMCJobUPPMedic")]
    [TestCase("RUMCJobUPPEngineer")]
    public async Task AmbassadorTeamSpeaksAndReceivesOrdersWithoutReequipping(string job)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var member = SSpawnAtPosition(job, map.GridCoords);
            var languages = Server.System<LanguageSystem>();
            Assert.That(languages.CanSpeak(member, "Russian"), Is.True);
            Assert.That(languages.CanSpeak(member, "Mandarin"), Is.True);
            Assert.That(languages.CanSpeak(member, "English"), Is.True);
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(member, "ears", out var radio), Is.True);
            Assert.That(SComp<ActiveRadioComponent>(radio!.Value).Channels.Contains("UPPSOF"), Is.True);
        });
    }

    [Test]
    public async Task HumveeLoaderPreservesGrenadeTypesAndCounts()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var launcher = SSpawnAtPosition("VehicleHumveeLauncher", map.GridCoords);
            var ammo = SComp<BallisticAmmoProviderComponent>(launcher);
            var storage = SComp<VehicleHardpointAmmoComponent>(launcher);
            var loader = Server.System<VehicleHardpointAmmoSystem>();
            var boxes = Server.System<BulletBoxSystem>();
            Assert.That(ammo.Proto?.Id, Is.EqualTo("CMGrenadeHighExplosive"));
            Assert.That(boxes.GetBoxForAmmo(ammo.Proto, "VehicleAmmoBoxGrenadeLauncher")?.Id,
                Is.EqualTo("VehicleAmmoBoxGrenadeLauncher"));
            Assert.That(loader.TryLoadIntoSlot((launcher, storage), ammo, 1, 4, "CMGrenadeFrag"), Is.True);
            Assert.That(loader.TryLoadIntoSlot((launcher, storage), ammo, 1, 1, "CMGrenadeHighExplosive"), Is.False);
            Assert.That(loader.TryUnloadFromSlot((launcher, storage), ammo, 0, 10), Is.EqualTo(6));
            Assert.That(ammo.Proto?.Id, Is.EqualTo("CMGrenadeFrag"));
            Assert.That(boxes.GetBoxForAmmo(ammo.Proto, "VehicleAmmoBoxGrenadeLauncher")?.Id,
                Is.EqualTo("CMUAmmoBoxGrenadeLauncherHEFA"));
            Assert.That(loader.TryUnloadFromSlot((launcher, storage), ammo, 0, 10), Is.EqualTo(4));
            Assert.That(loader.TryUnloadFromSlot((launcher, storage), ammo, 1, 10), Is.Zero);
            Assert.That(loader.TryUnloadFromSlot((launcher, storage), ammo, 0, 10), Is.Zero);
        });
    }

    [TestCase("CMMagazineRifleM54C")]
    [TestCase("AU14MagazineRifleM20A")]
    [TestCase("AU14MagazineRifleM75AMAS")]
    public async Task StandardRifleMagazinesShareBallButNotArmorPiercingCartridges(string magazine)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mag = SSpawnAtPosition(magazine, map.GridCoords);
            var filter = SComp<BallisticAmmoProviderComponent>(mag).Whitelist;
            var whitelist = Server.System<EntityWhitelistSystem>();
            foreach (var id in new[] { "CMCartridgeRifle10x24mm", "AU14CartridgeRifleM20A", "AU14CartridgeRifleM75AMAS" })
                Assert.That(whitelist.IsWhitelistPass(filter, SSpawnAtPosition(id, map.GridCoords)), Is.True, id);
            Assert.That(whitelist.IsWhitelistPass(filter, SSpawnAtPosition("CMCartridgeRifle10x24mmAP", map.GridCoords)), Is.False);
        });
    }

    [Test]
    public async Task SplitAndMergeSplintsConservesFourUses()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var stacks = Server.System<SharedStackSystem>();
            var original = SSpawnAtPosition("CMUSplintItem", map.GridCoords);
            var single = stacks.Split(original, 1, map.GridCoords);
            Assert.That(single, Is.Not.Null);
            Assert.That(stacks.GetCount(original), Is.EqualTo(3));
            Assert.That(stacks.GetCount(single!.Value), Is.EqualTo(1));
            Assert.That(stacks.TryMergeStacks(single.Value, original, out var moved), Is.True);
            Assert.That(moved, Is.EqualTo(1));
            Assert.That(stacks.GetCount(original), Is.EqualTo(4));
        });
    }

    [TestCase("CMRollerBedSpawnFolded")]
    [TestCase("CMPortableSurgicalBedSpawnFolded")]
    [TestCase("AU14IVFoldableFolded")]
    public async Task FoldedEquipmentClearsTablesUntilDeployed(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var item = SSpawnAtPosition(prototype, map.GridCoords);
            var fixture = SComp<FixturesComponent>(item).Fixtures["fix1"];
            Assert.That(fixture.CollisionMask & (int) CollisionGroup.TableLayer, Is.Zero);
            Server.System<FoldableSystem>().SetFolded(item, SComp<FoldableComponent>(item), false);
            Assert.That(fixture.CollisionMask & (int) CollisionGroup.TableLayer, Is.Not.Zero);
        });
    }

    [TestCase("RMCWeaponRifleL24B", true)]
    [TestCase("RMCWeaponPistolHG45Aguila", false)]
    [TestCase("RMCWeaponPistolHG45Marina", false)]
    public async Task SlingFitsBreacherButNotSidearms(string prototype, bool fits)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var gun = SSpawnAtPosition(prototype, map.GridCoords);
            var sling = SSpawnAtPosition("AU14AttachmentTwoPointSling", map.GridCoords);
            var holder = SComp<AttachableHolderComponent>(gun);
            Assert.That(Server.System<AttachableHolderSystem>().Attach((gun, holder), sling, user), Is.EqualTo(fits));
        });
    }
}
