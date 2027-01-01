using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.Shuttles.Components;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Dropship;
using Content.Shared.Actions;
using Content.Shared.CMU14.Dropship.Integrity;
using Content.Shared.CMU14.Threats.Mobs.Xeno.ZJump;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.CMU14.Dropship;

[TestFixture]
public sealed class CMUXenoGunshipHullTest : GameTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ClawsHitIntactHullOnceAndReplicateIntegrity(bool wide)
    {
        var map = await Pair.CreateTestMap();
        var ship = map.Grid.Owner;
        NetEntity attacker = default, wall = default, adjacent = default;
        NetCoordinates aim = default;
        float expected = 0;
        var original = ServerSession!.AttachedEntity;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            maps.SetTile(map.Grid, new Vector2i(1, 0), map.Tile.Tile);
            maps.SetTile(map.Grid, new Vector2i(1, 1), map.Tile.Tile);
            var target = SEntMan.SpawnAttachedTo("CMNormandyWall1", new EntityCoordinates(ship, 1.5f, 0.5f));
            var neighbor = SEntMan.SpawnAttachedTo("CMNormandyWall2", new EntityCoordinates(ship, 1.5f, 1.5f));
            var hull = StartGunship(map);
            Assert.That(SEntMan.HasComponent<DamageableComponent>(target), Is.False);
            wall = SEntMan.GetNetEntity(target);
            adjacent = SEntMan.GetNetEntity(neighbor);
            aim = SEntMan.GetNetCoordinates(Server.Transform(target).Coordinates);
            var xeno = SEntMan.SpawnAttachedTo("CMXenoRunner", new EntityCoordinates(ship, 0.5f, 0.9f));
            Server.PlayerMan.SetAttachedEntity(ServerSession, xeno);
            Server.System<SharedCombatModeSystem>().SetInCombatMode(xeno, true);
            attacker = SEntMan.GetNetEntity(xeno);
            var melee = Server.System<SharedMeleeWeaponSystem>();
            var damage = melee.GetDamage(xeno, xeno);
            if (!wide)
                damage *= melee.GetHeavyDamageModifier(xeno, xeno);
            expected = hull.Integrity - damage.GetTotal().Float();
            Assert.That(expected, Is.LessThan(hull.Integrity));
        });

        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<DropshipHullComponent>(CEntMan.GetEntity(wall)), Is.True);
            if (wide)
                CEntMan.RaisePredictiveEvent(new HeavyAttackEvent(attacker, [wall, adjacent], aim));
            else
                CEntMan.RaisePredictiveEvent(new LightAttackEvent(wall, attacker, aim));
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(ServerSession, original);
            Assert.That(SComp<DropshipIntegrityComponent>(ship).Integrity, Is.EqualTo(expected).Within(0.01f));
            Assert.That(SEntMan.HasComponent<DamageableComponent>(SEntMan.GetEntity(wall)), Is.False);
        });
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<DropshipIntegrityComponent>(map.CGridUid).Integrity,
                Is.EqualTo(expected).Within(0.01f)));
    }

    [Test]
    public async Task BoltedHatchForwardsOnlyItsOwnDamage()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var door = SEntMan.SpawnAttachedTo("CMNormandyDoorSinglePort", map.GridCoords.Offset(new Vector2(0.5f)));
            var hull = StartGunship(map);
            var bolts = SComp<DoorBoltComponent>(door);
            Server.System<SharedDoorSystem>().SetBoltsDown((door, bolts), true);
            var xeno = SEntMan.SpawnAttachedTo("CMXenoWarrior", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            Strike(xeno, door);
            var applied = Server.System<DamageableSystem>().GetTotalDamage(door).Float();
            Assert.That(applied, Is.Positive);
            Assert.That(hull.MaxIntegrity - hull.Integrity, Is.EqualTo(applied).Within(0.01f));
        });
    }

    [Test]
    public async Task IntactWallRejectsHumanPunchesAndDistantClaws()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wall = SEntMan.SpawnAttachedTo("CMNormandyWall1", map.GridCoords.Offset(new Vector2(0.5f)));
            var hull = StartGunship(map);
            Strike(SEntMan.SpawnAttachedTo("CMMobHuman", map.GridCoords.Offset(new Vector2(1.5f, 0.5f))), wall);
            Strike(SEntMan.SpawnAttachedTo("CMXenoRunner", map.GridCoords.Offset(new Vector2(9.5f, 0.5f))), wall);
            Assert.That(hull.Integrity, Is.EqualTo(hull.MaxIntegrity));
        });
    }

    private DropshipIntegrityComponent StartGunship(TestMapData map)
    {
        Server.System<SharedMapSystem>().SetTile(map.Grid, new Vector2i(-1, 0), map.Tile.Tile);
        SEntMan.EnsureComponent<ShuttleComponent>(map.Grid);
        SEntMan.EnsureComponent<DropshipComponent>(map.Grid);
        Assert.That(SEntMan.HasComponent<DropshipIntegrityComponent>(map.Grid), Is.False);

        // A pilot seat opts this shuttle into integrity and discovers the already anchored hull parts.
        SEntMan.SpawnAttachedTo("CMUGunshipPilotSeat", map.GridCoords.Offset(new Vector2(-0.5f, 0.5f)));
        return SComp<DropshipIntegrityComponent>(map.Grid);
    }

    private EntityUid SpawnHull(EntityUid grid, string prototype, int x, int y)
    {
        var target = SEntMan.SpawnAttachedTo(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
        SEntMan.EnsureComponent<DropshipHullComponent>(target);
        return target;
    }

    private void Strike(EntityUid attacker, EntityUid target)
    {
        var melee = Server.System<SharedMeleeWeaponSystem>();
        Assert.That(melee.TryGetWeapon(attacker, out var weapon, out var comp), Is.True);
        Assert.That(melee.AttemptLightAttack(attacker, weapon, comp, target, requireCombatMode: false), Is.True);
    }

    [TestCase("CMXenoRunner", 1, false)]
    [TestCase("CMXenoRunner", 1, true)]
    [TestCase("CMXenoWarrior", 2, false)]
    [TestCase("RMCXenoCrusher", 3, false)]
    public async Task JumpHitsTheUndersideWithoutBoarding(string caste, int tier, bool onLadder)
    {
        await WithSky(async (ground, ship) =>
        {
            EntityUid xeno = default;
            DropshipIntegrityComponent hull = null!;
            await Server.WaitAssertion(() =>
            {
                hull = SEntMan.EnsureComponent<DropshipIntegrityComponent>(ship);
                var position = new EntityCoordinates(ground, 0.25f, 0.5f);
                if (onLadder)
                    SEntMan.SpawnAttachedTo("RUMCPitLadderUp", new EntityCoordinates(ground, 0.5f, 0.5f));

                xeno = SEntMan.SpawnAttachedTo(caste, position);
                Assert.That(Jump(xeno, ground), Is.True, "An intact gunship can be struck from below.");
                Assert.That(hull.Integrity, Is.EqualTo(hull.MaxIntegrity), "Windup alone must not deal damage.");
            });
            await RunSeconds(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Server.Transform(xeno).MapUid, Is.EqualTo(ground), "The deck must block boarding.");
                Assert.That(hull.MaxIntegrity - hull.Integrity, Is.EqualTo(hull.XenoJumpDamage[tier]).And.Positive);
            });
        });
    }

    [Test]
    public async Task AShipThatMovesOutOfTheJumpPathTakesNoDamage()
    {
        await WithSky(async (ground, ship) =>
        {
            DropshipIntegrityComponent hull = null!;
            await Server.WaitAssertion(() =>
            {
                hull = SEntMan.EnsureComponent<DropshipIntegrityComponent>(ship);
                var xeno = SEntMan.SpawnAttachedTo("CMXenoRunner", new EntityCoordinates(ground, 0.5f, 0.5f));
                Assert.That(Jump(xeno, ground), Is.True);
                Server.System<SharedTransformSystem>().SetLocalPosition(ship, new Vector2(8, 0));
            });
            await RunSeconds(2);
            await Server.WaitAssertion(() => Assert.That(hull.Integrity, Is.EqualTo(hull.MaxIntegrity)));
        });
    }

    [Test]
    public async Task OrdinaryCeilingsStillPreventTakeoff()
    {
        await WithSky(async (ground, _) =>
        {
            await Server.WaitAssertion(() =>
            {
                var xeno = SEntMan.SpawnAttachedTo("CMXenoRunner", new EntityCoordinates(ground, 0.5f, 0.5f));
                Assert.That(Jump(xeno, ground), Is.False);
            });
        });
    }

    [TestCase("CMNormandyWall1", false)]
    [TestCase("CMNormandyWall1", true)]
    [TestCase("CMNormandyDoorSinglePort", false)]
    public async Task SideImpactDamagesTheHullOnce(string prototype, bool atSeam)
    {
        await WithSky(async (ground, ship) =>
        {
            DropshipIntegrityComponent hull = null!;
            await Server.WaitAssertion(() =>
            {
                // Leave the launch column open. The dash crosses the edge of the ship one level up.
                Server.System<SharedTransformSystem>().SetLocalPosition(ship, new Vector2(2, 0));
                hull = SEntMan.EnsureComponent<DropshipIntegrityComponent>(ship);
                var part = SpawnHull(ship, prototype, -1, 0);
                if (SEntMan.TryGetComponent<DoorBoltComponent>(part, out var bolts))
                    Server.System<SharedDoorSystem>().SetBoltsDown((part, bolts), true);
                if (atSeam)
                    SpawnHull(ship, "CMNormandyWall2", -1, 1);

                var position = new EntityCoordinates(ground, 0.5f, atSeam ? 1f : 0.5f);
                var xeno = SEntMan.SpawnAttachedTo("CMXenoRunner", position);
                Assert.That(Jump(xeno, ground), Is.True);
            });
            await RunSeconds(2);
            await Server.WaitAssertion(() =>
                Assert.That(hull.MaxIntegrity - hull.Integrity, Is.EqualTo(hull.XenoJumpDamage[1])));
        });
    }

    [Test]
    public async Task InterruptedWindupDoesNotRamTheShip()
    {
        await WithSky(async (ground, ship) =>
        {
            DropshipIntegrityComponent hull = null!;
            await Server.WaitAssertion(() =>
            {
                hull = SEntMan.EnsureComponent<DropshipIntegrityComponent>(ship);
                var xeno = SEntMan.SpawnAttachedTo("CMXenoRunner", new EntityCoordinates(ground, 0.5f, 0.5f));
                Assert.That(Jump(xeno, ground), Is.True);
                Server.System<SharedTransformSystem>().SetLocalPosition(xeno, new Vector2(0.5f, 1.5f));
            });
            await RunSeconds(2);
            await Server.WaitAssertion(() => Assert.That(hull.Integrity, Is.EqualTo(hull.MaxIntegrity)));
        });
    }

    [Test]
    public async Task ASharedJumpActionDoesNotGiveTheApeHullDamage()
    {
        await WithSky(async (ground, ship) =>
        {
            await Server.WaitAssertion(() =>
            {
                SEntMan.EnsureComponent<DropshipIntegrityComponent>(ship);
                var ape = SEntMan.SpawnAttachedTo("CMUMobApe", new EntityCoordinates(ground, 0.5f, 0.5f));
                Assert.That(Jump(ape, ground), Is.False);
            });
        });
    }

    private bool Jump(EntityUid xeno, EntityUid ground)
    {
        var action = Server.System<SharedRMCActionsSystem>()
            .GetActionsWithEvent<CMUXenoZJumpActionEvent>(xeno).Single();
        var ev = new CMUXenoZJumpActionEvent { Target = new EntityCoordinates(ground, 3.5f, 0.5f) };
        Server.System<SharedActionsSystem>().PerformAction(xeno, action, ev);
        return ev.Handled;
    }

    private async Task WithSky(Func<EntityUid, EntityUid, Task> test)
    {
        EntityUid ground = default, sky = default, ship = default, network = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            ground = maps.CreateMap(runMapInit: true);
            sky = maps.CreateMap(out var skyId, runMapInit: true);
            var floor = SEntMan.EnsureComponent<MapGridComponent>(ground);
            var grid = maps.CreateGridEntity(skyId);
            ship = grid.Owner;
            var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 4; x++)
            for (var y = -1; y <= 1; y++)
            {
                maps.SetTile(ground, floor, new Vector2i(x, y), tile);
                maps.SetTile(grid, new Vector2i(x, y), tile);
            }

            var z = Server.System<CMUZLevelsSystem>();
            var levels = z.CreateZNetwork();
            network = levels.Owner;
            Assert.That(z.TryAddMapsIntoZNetwork(levels, new() { [ground] = 0, [sky] = 1 }), Is.True);
        });
        try
        {
            await test(ground, ship);
        }
        finally
        {
            await Pair.DeleteEntityTreeLeafFirst(sky);
            await Pair.DeleteEntityTreeLeafFirst(ground);
            await Pair.DeleteEntityTreeLeafFirst(network);
        }
    }
}
