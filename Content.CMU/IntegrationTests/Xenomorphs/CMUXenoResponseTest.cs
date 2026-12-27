using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

public sealed class CMUXenoResponseTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private async Task<int> Until(Func<bool> ready)
    {
        for (var tick = 1; tick <= 80; tick++)
        {
            await Pair.RunTicksSync(1);
            var done = false;
            await Server.WaitAssertion(() => done = ready());
            if (done) return tick;
        }
        return 81;
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task InterruptMarch(bool blocked)
    {
        var map = await Pair.CreateTestMap();
        AdminXenoPack? pack = null;
        EntityUid unit = default, marine = default;
        var east = new Vector2i(15, 0);
        var west = new Vector2i(-15, 0);
        CMUXenoMarchComponent March() => SEntMan.GetComponent<CMUXenoMarchComponent>(unit);
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -18; x <= 18; x++)
            for (var y = -5; y <= 5; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var ai = Server.System<CMUXenoPackSystem>();
            Assert.That(ai.DeployPack(map.Grid, default, "Warrior", 1, ref pack), Is.EqualTo(1));
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var uid, out var member))
                if (member.Pack == pack) unit = uid;
            Assert.That(ai.OrderPack(pack!, [unit], CMUXenoOrder.Assault, east, "Auto", 40), Is.True);
        });
        Assert.That(await Until(() => March().Route.LastOrDefault() == east), Is.LessThan(81));
        if (blocked)
        {
            var doorway = new Vector2i(1, 0);
            await Server.WaitAssertion(() =>
            {
                Assert.That(March().Route, Does.Contain(doorway));
                var door = SSpawnAtPosition("CMAirlockRequisitionsLocked", new EntityCoordinates(map.Grid, 1.5f, .5f));
                SEntMan.GetComponent<DoorComponent>(door).CanPry = false;
            });
            Assert.That(await Until(() => pack!.AssaultTerrain!.DeniedUntil.ContainsKey(doorway)), Is.AtMost(10));
            var detour = await Until(() => March().Route.Count > 1 && !March().Route.Contains(doorway) &&
                March().Route.Last() == east && SEntMan.HasComponent<NPCSteeringComponent>(unit));
            TestContext.Progress.WriteLine($"Response ticks: detour after rejection={detour}");
            Assert.That(detour, Is.AtMost(2));
            return;
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<CMUXenoPackSystem>().OrderPack(pack!, [unit], CMUXenoOrder.Assault, west, "Auto", 40), Is.True);
        });
        var redirect = await Until(() => March().Route.LastOrDefault() == west &&
            SEntMan.TryGetComponent<NPCSteeringComponent>(unit, out var steering) && steering.Coordinates.Position.X < 0);
        await Server.WaitAssertion(() =>
        {
            marine = SSpawnAtPosition("CMMobHuman", new EntityCoordinates(map.Grid.Owner, -5.5f, 0.5f));
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
        });
        var sight = await Until(() => SEntMan.GetComponent<CMURunnerCombatComponent>(unit).Target == marine);
        TestContext.Progress.WriteLine($"Response ticks: redirect={redirect}, contact={sight}");
        Assert.That(redirect, Is.AtMost(3));
        Assert.That(sight, Is.AtMost(4));
    }

    [Test]
    public async Task MarineStepsIntoClawRange()
    {
        var map = await Pair.CreateTestMap();
        EntityUid marine = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -3; x <= 6; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var runner = SSpawnAtPosition("CMUXenoRunnerNPC", new EntityCoordinates(map.Grid, .5f, .5f));
            var previous = new EntityCoordinates(map.Grid, 3.5f, .5f);
            marine = SSpawnAtPosition("CMMobHuman", previous);
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
            var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(runner);
            brain.Target = marine;
            brain.LastSeen = previous;
            brain.SeenAt = Server.Resolve<IGameTiming>().CurTime;
            brain.NextThink = brain.SeenAt + TimeSpan.FromMilliseconds(150);
            Server.System<SharedTransformSystem>().SetCoordinates(marine, new EntityCoordinates(map.Grid, 1.5f, .5f));
        });
        var strike = await Until(() => Server.System<DamageableSystem>().GetTotalDamage(marine).Float() > 0);
        TestContext.Progress.WriteLine($"Response ticks: claw damage={strike}");
        Assert.That(strike, Is.AtMost(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task IncomingFireInterruptsIdleWait(bool lesser)
    {
        var map = await Pair.CreateTestMap();
        EntityUid unit = default, marine = default;
        var hit = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -4; x <= 8; x++)
            for (var y = -4; y <= 4; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var hive = SSpawnAtPosition("CMXenoHive", map.GridCoords);
            unit = SSpawnAtPosition(lesser ? "CMUSwarmLesser" : "CMUXenoWarriorNPC", map.GridCoords);
            Server.System<SharedXenoHiveSystem>().SetHive(unit, hive);
            if (!lesser) return;
            var swarm = SEntMan.AddComponent<CMUSwarmControllerComponent>(hive);
            swarm.Anchor = SSpawnAtPosition("CMUSwarmGuardMarker", map.GridCoords);
            swarm.Members.Add(unit);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            marine = SSpawnAtPosition("CMMobHuman", new EntityCoordinates(map.Grid.Owner, 4.5f, 0.5f));
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
            Server.System<NpcFactionSystem>().AddFaction(marine, "GOVFOR");
            hit = Server.Resolve<IGameTiming>().CurTime;
            if (!lesser)
            {
                var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(unit);
                brain.Target = marine;
                brain.NextThink = hit + TimeSpan.FromSeconds(0.5);
            }
            Server.System<DamageableSystem>().TryChangeDamage(unit,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, ignoreResistances: true, origin: marine);
        });
        var delay = await Until(() => lesser
            ? SEntMan.TryGetComponent<NPCMeleeCombatComponent>(unit, out var combat) && combat.Target == marine
            : SEntMan.GetComponent<CMURunnerCombatComponent>(unit).SeenAt >= hit);
        TestContext.Progress.WriteLine($"Response ticks: lesser={lesser}, under fire={delay}");
        Assert.That(delay, Is.AtMost(2));
    }
}
