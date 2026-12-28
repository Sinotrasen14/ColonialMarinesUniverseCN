using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.Attachable.Systems;
using Content.Shared._RMC14.Emplacements;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared._RMC14.Weapons.Ranged.Whitelist;
using Content.Shared.CMU14.Weapons.Safety;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUInboxEquipmentFollowupTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task SingleSafetyVerbReleasesVendedRifle()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var gun = SSpawnAtPosition("RMCWeaponRifleAK4047", map.GridCoords);
            var safety = Server.System<CMUGunSafetySystem>();
            safety.SetSafety(gun, true, playSound: false);
            Assert.That(safety.IsOn(gun), Is.True);

            var verbs = Server.System<SharedVerbSystem>();
            var release = verbs.GetLocalVerbs(gun, user, typeof(Verb))
                .Single(v => v.Text == Loc.GetString("cmu-gun-safety-verb-off"));
            verbs.ExecuteVerb(release, user, gun);
            Assert.That(safety.IsOn(gun), Is.False);
        });
    }

    [TestCase("AU14MagazineMk86Frag", "RMCAirBurstProjectileFrag")]
    [TestCase("AU14MagazineMk86Hornet", "RMCAirBurstProjectileHornet")]
    public async Task Mk86UsesMagazinePayload(string magazine, string expected)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var mount = SSpawnAtPosition("AU14MK86Mount", map.GridCoords);
            var gun = SSpawnAtPosition("AU14AGLMK86", map.GridCoords);
            Server.System<SkillsSystem>().SetSkill(user, "RMCSkillEngineer", 1);
#pragma warning disable RA0002 // Isolate the firing path from tripod deployment.
            SComp<MountableWeaponComponent>(gun).MountedTo = SEntMan.GetNetEntity(mount);
#pragma warning restore RA0002
            var ammo = SSpawnAtPosition(magazine, map.GridCoords);
            Assert.That(Server.System<ItemSlotsSystem>().TryInsert(gun, SharedGunSystem.MagazineSlot, ammo, null), Is.True);
            var direction = Server.System<SharedTransformSystem>().GetWorldRotation(mount).ToWorldVec();
            var shots = Server.System<SharedGunSystem>().AttemptShoot(
                (gun, SComp<GunComponent>(gun)), user, map.GridCoords.Offset(direction * 5));
            Assert.That(shots, Has.Count.EqualTo(1));
            var shell = shots![0];
            Assert.That(SComp<MetaDataComponent>(shell).EntityPrototype?.ID, Is.EqualTo(expected));
            Assert.That(SComp<ProjectileFixedDistanceComponent>(shell).TargetCoordinates, Is.Not.Null);
        });
    }

    [TestCase("RMCWeaponLauncherM6HBrute")]
    [TestCase("RMCWeaponLauncherM5ATL")]
    public async Task ThrownLauncherSettlesOnFloor(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid gun = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -2; x <= 16; x++)
            for (var y = -2; y <= 2; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            gun = SSpawnAtPosition(prototype, map.GridCoords);
            Assert.That(Server.System<ThrowingSystem>().TryThrow(gun, Vector2.UnitX * 4), Is.True);
        });

        await RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(gun).GridUid, Is.EqualTo(map.Grid.Owner));
            Assert.That(SComp<PhysicsComponent>(gun).LinearVelocity.Length(), Is.LessThan(0.1f));
        });
    }

    [TestCase("RuMCUPPNavalInfantryHeavyHelmet")]
    [TestCase("RuMCUPPNavalInfantryHeavyHelmet2")]
    [TestCase("AU14Altyn")]
    [TestCase("AU14AltynCustom")]
    public async Task RaisedUppVisorLeavesMouthAvailable(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var helmet = SSpawnAtPosition(prototype, map.GridCoords);
            Assert.That(Server.System<InventorySystem>().TryEquip(user, helmet, "head", silent: true, force: true), Is.True);
            Assert.That(Server.System<ItemToggleSystem>().TryDeactivate(helmet, user, predicted: false), Is.True);
            Assert.That(Server.System<IngestionSystem>().HasMouthAvailable(user), Is.True);
        });
    }

    [TestCase("AU14WeaponPistolM48A5Officer")]
    [TestCase("AU14WeaponPistolM48A5CO")]
    public async Task ServicePistolsRejectOtherWeaponsAsMagazines(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var slots = Server.System<ItemSlotsSystem>();
            var gun = SSpawnAtPosition(prototype, map.GridCoords);
            Assert.That(slots.TryGetSlot(gun, SharedGunSystem.MagazineSlot, out var slot), Is.True);
            Assert.That(slots.TryEject(gun, slot!, null, out var original), Is.True);
            foreach (var id in new[] { "RMCWeaponFlamerSpec", "WeaponLauncherM83", "RMCTankFlamerLarge" })
            {
                var item = SSpawnAtPosition(id, map.GridCoords);
                Assert.That(slots.TryInsert(gun, SharedGunSystem.MagazineSlot, item, null), Is.False, id);
            }

            Assert.That(slots.TryInsert(gun, SharedGunSystem.MagazineSlot, original!.Value, null), Is.True);
        });
    }

    [TestCase("AU14WeaponRifleKramerLSW")]
    [TestCase("CMUWeaponRifleKramerLSWShort")]
    public async Task KramerSupportWeaponsTakeLacnBipod(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var rifle = SSpawnAtPosition(prototype, map.GridCoords);
            var bipod = SSpawnAtPosition("CMULACNAttachmentBipod", map.GridCoords);
            Assert.That(Server.System<AttachableHolderSystem>().Attach(
                (rifle, SComp<AttachableHolderComponent>(rifle)), bipod, user, "rmc-aslot-underbarrel"), Is.True);
        });
    }

    [Test]
    public async Task LoadedIncineratorRequiresPyro()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var gun = SSpawnAtPosition("RMCWeaponFlamerSpec", map.GridCoords);
            var tank = SSpawnAtPosition("RMCTankFlamerLarge", map.GridCoords);
            Assert.That(Server.System<ItemSlotsSystem>().TryInsert(gun, SharedGunSystem.MagazineSlot, tank, null), Is.True);
            bool CanFire()
            {
                var ev = new AttemptShootEvent(user, null, map.GridCoords, map.GridCoords.Offset(new Vector2(4, 0)));
                SEntMan.EventBus.RaiseLocalEvent(gun, ref ev);
                return !ev.Cancelled;
            }

            Assert.That(CanFire(), Is.False);
            SEntMan.EnsureComponent<PyroWhitelistComponent>(user);
            Assert.That(CanFire(), Is.True);
        });
    }
}
