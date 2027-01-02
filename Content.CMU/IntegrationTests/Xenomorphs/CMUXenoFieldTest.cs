using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Atmos.Components;
using Content.Shared.CMU14.Expeditions;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

public sealed class CMUXenoFieldTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public void InterceptAndExitGeometry()
    {
        var lateral = new Vector2(0, 5);
        Assert.That(CMURunnerCombatSystem.Intercept(new Vector2(6, 0), lateral, 30, 7, out var lead), Is.True);
        Assert.That(lead.Y, Is.GreaterThan(1));
        Assert.That(CMURunnerCombatSystem.Intercept(new Vector2(4.9f, 0), new Vector2(4, 0), 30, 5, out _), Is.False);
        Assert.That(CMURunnerCombatSystem.Intercept(new Vector2(5.1f, 0), new Vector2(-4, 0), 30, 5, out _), Is.True);
        Vector2[] exiting = [new(2, 0), new(2.5f, 0)];
        var direct = CMURunnerCombatSystem.ExitLaneCost(new Vector2(4, 0), new Vector2(1, 0), exiting);
        var shoulder = CMURunnerCombatSystem.ExitLaneCost(new Vector2(4, 0), new Vector2(1, 2), exiting);
        Assert.That(direct, Is.GreaterThan(shoulder + 4));
    }

    [Test]
    public async Task CheckActualProjectilesAndSharedObstructions()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var ai = Server.System<CMURunnerCombatSystem>();
            var hive = SSpawnAtPosition("CMXenoHive", new EntityCoordinates(map.Grid, .5f, .5f));
            var start = new EntityCoordinates(map.Grid, .5f, .5f);
            foreach (var (kind, action, expected) in new[] {
                ("Spitter", "ActionXenoSpit", 7), ("Praetorian", "ActionXenoSpitPraetorian", 7),
                ("Sentinel", "ActionXenoSlowingSpit", 5), ("Sentinel", "ActionXenoScatteredSpit", 4) })
            {
                var unit = SSpawnAtPosition($"CMUXeno{kind}NPC", start);
                Server.System<SharedXenoHiveSystem>().SetHive(unit, hive);
                Assert.That(ai.EffectiveReach(unit, action, 12), Is.EqualTo(expected));
                var now = Server.ResolveDependency<IGameTiming>().CurTime;
                ai.ReportFailure(unit, start, start.Offset(new Vector2(8, 0)), now);
                var reports = SEntMan.GetComponent<CMUHiveRoutesComponent>(hive);
                Assert.That(reports.Failures[(map.Grid.Owner, new Vector2i(1, 0))], Is.GreaterThan(now));
                Assert.That(reports.Failures.Count, Is.EqualTo(1));
            }
        });
    }

    [TestCase("Runner", 5)]
    [TestCase("Warrior", 10)]
    [TestCase("Defender", 5)]
    [TestCase("Drone", 5)]
    [TestCase("Ravager", 5)]
    [TestCase("Spitter", 5)]
    [TestCase("Boiler", 5)]
    [TestCase("Praetorian", 5)]
    [TestCase("Spitter", 30)]
    public async Task PatAdjacentHiveMateThroughNormalHandInteraction(string caste, int stacks)
    {
        var map = await Pair.CreateTestMap();
        EntityUid helper = default, patient = default, outsider = default, minor = default;
        await Server.WaitAssertion(() =>
        {
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                Server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var origin = new EntityCoordinates(map.Grid, .5f, .5f);
            var hive = SSpawnAtPosition("CMXenoHive", origin);
            var other = SSpawnAtPosition("CMXenoHive", origin);
            var hives = Server.System<SharedXenoHiveSystem>();
            helper = SSpawnAtPosition($"CMUXeno{caste}NPC", origin);
            hives.SetHive(helper, hive);
            // Ordinary playable bodies have no AI component and cannot roll by themselves.
            patient = SSpawnAtPosition("CMXenoWarrior", origin.Offset(Vector2.UnitX));
            outsider = SSpawnAtPosition("CMXenoWarrior", origin.Offset(-Vector2.UnitX));
            minor = SSpawnAtPosition("CMXenoWarrior", origin.Offset(Vector2.UnitY));
            hives.SetHive(patient, hive);
            hives.SetHive(outsider, other);
            hives.SetHive(minor, hive);
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var fire = Server.System<SharedRMCFlammableSystem>();
            Assert.That(fire.Ignite(outsider, 30, 30, 30), Is.True);
            Assert.That(fire.Ignite(minor, 2, 10, 10), Is.True);
            Assert.That(fire.Ignite(patient, 30, stacks, stacks), Is.True);
            Server.System<Content.Shared.CombatMode.SharedCombatModeSystem>().SetInCombatMode(helper, true);
        });
        await Pair.RunTicksSync(15);
        await Server.WaitAssertion(() =>
        {
            var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(helper);
            Assert.That(brain.AbilityUses.GetValueOrDefault("PatFire"), Is.EqualTo(1), brain.PlanReason);
            Assert.That(SEntMan.GetComponent<FirePatterComponent>(helper).LastPat, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(SEntMan.GetComponent<FlammableComponent>(patient).FireStacks, Is.LessThanOrEqualTo(stacks - 5));
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(helper);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(patient).OnFire, Is.False);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(outsider).OnFire, Is.True);
            Assert.That(brain.AbilityUses.GetValueOrDefault("PatFire"), Is.EqualTo(stacks == 10 ? 2 : 1));
            Assert.That(brain.AbilityUses.Keys.Any(id => id.StartsWith("ActionXenoSprayAcid")), Is.EqualTo(stacks == 30));
        });
    }

    [TestCase("Spitter")]
    [TestCase("Boiler")]
    [TestCase("Praetorian")]
    public async Task AidSevereBurnAndIgnoreMinorFire(string helper)
    {
        var map = await Pair.CreateTestMap();
        EntityUid rescuer = default, minor = default, severe = default;
        await Server.WaitAssertion(() =>
        {
            for (var x = -4; x <= 4; x++)
            for (var y = -3; y <= 3; y++)
                Server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var hive = SSpawnAtPosition("CMXenoHive", new EntityCoordinates(map.Grid, -3, -2));
            EntityUid Spawn(string caste, float x, float y)
            {
                var mob = SSpawnAtPosition($"CMUXeno{caste}NPC", new EntityCoordinates(map.Grid, x + .5f, y + .5f));
                Server.System<SharedXenoHiveSystem>().SetHive(mob, hive);
                return mob;
            }
            rescuer = Spawn(helper, -2, 0);
            minor = Spawn("Runner", 0, 2);
            severe = Spawn("Ravager", 0, 0);
        });
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var fire = Server.System<SharedRMCFlammableSystem>();
            Assert.That(fire.Ignite(severe, 30, 30, 30), Is.True);
            Assert.That(fire.Ignite(minor, 2, 3, null), Is.True);
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            CMURunnerCombatComponent Brain(EntityUid id) => SEntMan.GetComponent<CMURunnerCombatComponent>(id);
            Assert.That(Brain(minor).AbilityUses.ContainsKey("StopDropRoll"), Is.False);
            Assert.That(Brain(severe).AbilityUses.ContainsKey("StopDropRoll"), Is.True);
            Assert.That(Brain(rescuer).AbilityUses.Keys.Any(id => id.StartsWith("ActionXenoSprayAcid")), Is.True);
            Assert.That(SEntMan.GetComponent<FlammableComponent>(severe).OnFire, Is.False);
        });
    }

    [Test]
    public async Task AssaultWingsStageAndReleaseOnFullRoutes()
    {
        var map = await Pair.CreateTestMap();
        AdminXenoPack? pack = null;
        var members = new List<EntityUid>();
        var end = new Vector2i(20, 0);
        await Server.WaitAssertion(() =>
        {
            for (var x = -18; x <= 24; x++)
            for (var y = -9; y <= 9; y++)
                Server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var packs = Server.System<CMUXenoPackSystem>();
            Assert.That(packs.DeployPack(map.Grid, new Vector2i(-12, 0), "Warrior", 6, ref pack), Is.EqualTo(6));
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var id, out var member))
                if (member.Pack == pack) members.Add(id);
            Assert.That(packs.OrderPack(pack!, members, CMUXenoOrder.Assault, end, "Auto", 64), Is.True);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pack!.Assembly, Is.Not.Null);
            foreach (var uid in members)
            {
                var post = SEntMan.GetComponent<CMUAdminXenoComponent>(uid).AssemblyPost;
                Assert.That(post, Is.Not.Null);
                Assert.That((post!.Value - end).LengthSquared, Is.InRange(16, 169));
                Assert.That(SEntMan.GetComponent<CMUXenoMarchComponent>(uid).Route.Last(), Is.EqualTo(end));
            }
        });
        await Pair.RunSeconds(14);
        await Server.WaitAssertion(() =>
        {
            Assert.That(pack!.Launched, Is.True);
            Assert.That(pack.Assembly, Is.Null);
            Assert.That(members.Count(id => Server.System<SharedTransformSystem>().GetMoverCoordinates(id).Position.X > 14),
                Is.AtLeast(3));
        });
    }

    [Test]
    public async Task OutgoingRavagerGetsClearLaneWithoutSpendingAssaultOnASighting()
    {
        var map = await Pair.CreateTestMap();
        var here = new EntityCoordinates(map.Grid, .5f, .5f);
        EntityUid patient = default, incoming = default;
        await Server.WaitAssertion(() =>
        {
            for (var x = -5; x <= 10; x++)
            for (var y = -5; y <= 5; y++)
                Server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            for (var y = 0; y <= 4; y++)
                SSpawnAtPosition("WallXenoResin", here.Offset(new Vector2(4, y)));
        });
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var hive = SSpawnAtPosition("CMXenoHive", here);
            var rear = SSpawnAtPosition("XenoWeedsSource", here.Offset(new Vector2(7, 1)));
            patient = SSpawnAtPosition("CMUXenoRavagerNPC", here);
            incoming = SSpawnAtPosition("CMUXenoWarriorNPC", here.Offset(Vector2.UnitX));
            foreach (var id in new[] { patient, incoming, rear })
                Server.System<SharedXenoHiveSystem>().SetHive(id, hive);
            SEntMan.EnsureComponent<CMUCasteCoordinationComponent>(incoming);
            var marine = SSpawnAtPosition("CMMobHuman", here.Offset(new Vector2(-4, 0)));
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
            Server.System<DamageableSystem>().TryChangeDamage(patient,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 260 } }, ignoreResistances: true);
            var wounded = SEntMan.EnsureComponent<CMUCasteCoordinationComponent>(patient);
            var now = Server.Resolve<IGameTiming>().CurTime;
            wounded.Nest = rear;
            wounded.Withdrawing = true;
            wounded.Departed = wounded.LastProgress = wounded.LastMoved = now;
            wounded.RecoveryThreat = (Server.System<SharedTransformSystem>().GetMapCoordinates(marine), now);
            Server.System<CMURunnerCombatSystem>().ClearExitLane(patient, wounded, here, here.Offset(Vector2.UnitX), now);
            var step = SEntMan.GetComponent<NPCSteeringComponent>(incoming).Coordinates;
            Assert.That(Math.Abs(step.Position.Y - here.Position.Y), Is.GreaterThan(1));
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(patient);
            Assert.That(brain.AbilityUses.ContainsKey("ActionXenoAssault"), Is.False);
            Assert.That(Server.System<SharedTransformSystem>().GetMoverCoordinates(patient).Position.X, Is.GreaterThan(2));
        });
    }

    [Test]
    public async Task OtherPackResinAndFailureChangeAnExistingAssaultRoute()
    {
        var map = await Pair.CreateTestMap();
        AdminXenoPack? first = null, second = null;
        EntityUid fighter = default;
        var goal = new Vector2i(6, 0);
        await Server.WaitAssertion(() =>
        {
            for (var x = -5; x <= 8; x++)
            for (var y = -4; y <= 4; y++)
                Server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var ai = Server.System<CMUXenoPackSystem>();
            Assert.That(ai.DeployPack(map.Grid, default, "Warrior", 1, ref first), Is.EqualTo(1));
            Assert.That(ai.DeployPack(map.Grid, new Vector2i(-3, 0), "Drone", 1, ref second), Is.EqualTo(1));
            Assert.That(first!.Hive, Is.EqualTo(second!.Hive));
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var id, out var member))
                if (member.Pack == first) fighter = id;
            Assert.That(ai.OrderPack(first, [fighter], CMUXenoOrder.Assault, goal, "Auto", 22), Is.True);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var ai = Server.System<CMUXenoPackSystem>();
            var route = SEntMan.GetComponent<CMUXenoMarchComponent>(fighter);
            Assert.That(route.Route, Does.Contain(new Vector2i(3, 0)));
            var wall = SSpawnAtPosition("WallXenoResinThick", new EntityCoordinates(map.Grid, 3.5f, .5f));
            var gate = SSpawnAtPosition("DoorXenoResinThick", new EntityCoordinates(map.Grid, 3.5f, 1.5f));
            foreach (var piece in new[] { wall, gate })
                Server.System<SharedXenoHiveSystem>().SetHive(piece, second!.Hive);
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var id, out var member))
                if (member.Pack == second)
                    Server.System<CMURunnerCombatSystem>().ReportFailure(id,
                        new EntityCoordinates(map.Grid, 2.5f, -.5f), new EntityCoordinates(map.Grid, 3.5f, -.5f),
                        Server.Resolve<IGameTiming>().CurTime);
            ai.RequestPackUpdate(first!);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var nav = first!.AssaultTerrain!;
            Assert.That(nav.SolidResin, Does.Contain(new Vector2i(3, 0)));
            Assert.That(nav.Gates.ContainsKey(new Vector2i(3, 1)), Is.True);
            var updated = SEntMan.GetComponent<CMUXenoMarchComponent>(fighter).Route;
            Assert.That(updated, Does.Not.Contain(new Vector2i(3, 0)));
            Assert.That(updated, Does.Not.Contain(new Vector2i(3, -1)));
            Assert.That(updated.Last(), Is.EqualTo(goal));
        });
    }
}
