using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Pair;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.NPC.Pathfinding;
using Content.Shared._RMC14.Gibbing;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.AiNuclearWar;

/// <summary>What the AI hive goes around on a ring of floor, one long side of which is the short way.</summary>
[TestFixture]
public sealed class CMUAiHiveDeathCostTest : GameTest
{
    private const int Length = 20;

    [Test]
    public async Task RoutesAvoidRecentDeaths()
    {
        const int far = 5;
        var map = await Pair.CreateTestMap();
        var swarm = Server.System<CMUQueenSwarmSystem>();
        var walker = await LayRing(map, far);
        Assert.That(await TakesFarSide(map, walker, far), Is.False, "Nobody has died yet.");

        await Server.WaitAssertion(() =>
        {
            var hive = Server.System<CMUAiHiveRuleSystem>();
            for (var i = 0; i < 3; i++)
            {
                var xeno = SEntMan.SpawnEntity("CMXenoRunner", At(map, Length / 2, 0));
                hive.MarkAiXeno(xeno);
                SEntMan.RemoveComponent<RMCGibOnDeathComponent>(xeno);
                Server.System<MobStateSystem>().ChangeMobState(xeno, MobState.Dead);
            }

            swarm.DeathCost = 0;
            Assert.That(swarm.DeathCosts(), Is.Null);
            swarm.DeathCost = 6;
            Assert.That(CostAt(map, 0), Is.EqualTo(18).Within(0.01f));
            Assert.That(CostAt(map, 3), Is.EqualTo(9).Within(0.01f));
            Assert.That(CostAt(map, 6), Is.Zero);
        });
        Assert.That(await TakesFarSide(map, walker, far), Is.True);
    }

    [Test]
    public async Task RoutesAvoidPlacesUnderFireForAWhile()
    {
        const int far = 5;
        var map = await Pair.CreateTestMap();
        var swarm = Server.System<CMUQueenSwarmSystem>();
        var walker = await LayRing(map, far);
        await Server.WaitAssertion(() =>
        {
            swarm.DeathCost = 15;
            var xeno = SEntMan.SpawnEntity(null, At(map, Length / 2, 0));
            swarm.NoteFire(xeno, SEntMan.SpawnEntity("CMMobHuman", At(map, Length / 2 + 1, 0)));
            Assert.That(CostAt(map, 0), Is.Zero, "That was up close.");

            swarm.NoteFire(xeno, SEntMan.SpawnEntity("CMMobHuman", At(map, Length, 0)));
            Assert.That(CostAt(map, 0), Is.EqualTo(15).Within(0.01f));
            Assert.That(CostAt(map, 4), Is.Zero);
        });
        Assert.That(await TakesFarSide(map, walker, far), Is.True);

        await Pair.RunSeconds((float) CMUQueenSwarmSystem.FireTime.TotalSeconds + 2);
        await Server.WaitAssertion(() => Assert.That(CostAt(map, 0), Is.Zero));
    }

    /// <summary>On its way along the short side, something happens further ahead.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TurnsToTheOtherSideOnTheWay(bool wall)
    {
        const int far = 5;
        var map = await Pair.CreateTestMap();
        var walker = await LayRing(map, far);
        var swarm = Server.System<CMUQueenSwarmSystem>();
        EntityUid xeno = default;
        CMUSwarmSharedRoute before = default!;
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(walker);
            swarm.DeathCost = 15;
            var hive = SEntMan.SpawnEntity("CMXenoHive", At(map, 0, 0));
            xeno = swarm.SpawnMember(hive, SEntMan.SpawnEntity(null, At(map, 0, 0)), "CMXenoRunner")!.Value;
            // So that it does not get past that place first.
            Server.System<SharedTransformSystem>().AnchorEntity(xeno);
            swarm.GiveHunt(xeno, swarm.HuntMob(SEntMan.SpawnEntity(null, At(map, Length, 0))));
        });
        await Pair.RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            before = SEntMan.GetComponent<CMUSwarmRouteComponent>(xeno).Way!;
            Assert.That(before, Is.Not.Null);
            Assert.That(before.Tiles.Any(tile => tile.Y == far), Is.False);

            var ahead = At(map, 8, 0);
            if (wall)
                SEntMan.SpawnEntity("WallSolid", ahead);
            else
                swarm.NoteFire(SEntMan.SpawnEntity(null, ahead), SEntMan.SpawnEntity(null, At(map, Length, 0)));
        });
        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var after = SEntMan.GetComponent<CMUSwarmRouteComponent>(xeno).Way;
            Assert.That(after, Is.Not.SameAs(before));
            Assert.That(after!.Tiles.Any(tile => tile.Y == far), Is.True);
        });
    }

    [Test]
    public async Task DeathsPileUpAndFadeOneByOne()
    {
        var map = await Pair.CreateTestMap();
        var swarm = Server.System<CMUQueenSwarmSystem>();
        await LayRing(map, 5);
        await Server.WaitAssertion(() =>
        {
            var xeno = SEntMan.SpawnEntity(null, At(map, Length / 2, 0));
            for (var i = 0; i < CMUQueenSwarmSystem.MostDeaths + 5; i++)
                swarm.NoteDeath(xeno);
            swarm.DeathCost = 6;
            Assert.That(CostAt(map, 0), Is.EqualTo(60).Within(0.01f));
            Assert.That(swarm.DeathPiles().Count(pile => pile.Grid == map.Grid.Owner), Is.EqualTo(1));
        });
        await Pair.RunSeconds((float) CMUQueenSwarmSystem.DeathTime.TotalSeconds + 3);
        await Server.WaitAssertion(() => Assert.That(CostAt(map, 0), Is.EqualTo(54).Within(0.01f)));
    }

    /// <summary>A window costs about as much as 16 more tiles.</summary>
    [TestCase(5, true)]
    [TestCase(15, false)]
    public async Task BreaksThroughOnlyToSaveALongWay(int far, bool around)
    {
        var map = await Pair.CreateTestMap();
        var walker = await LayRing(map, far);
        await Server.WaitPost(() =>
        {
            var window = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", At(map, Length / 2, 0));
            Server.System<SharedTransformSystem>().AnchorEntity(window);
        });
        await Pair.RunSeconds(2);
        Assert.That(await TakesFarSide(map, walker, far), Is.EqualTo(around));
    }

    private static EntityCoordinates At(TestMapData map, int x, int y) => new(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));

    private float CostAt(TestMapData map, int fromDeaths)
    {
        var costs = Server.System<CMUQueenSwarmSystem>().DeathCosts();
        return costs != null && costs.TryGetValue((map.Grid.Owner, new Vector2i(Length / 2 + fromDeaths, 0)), out var cost) ? cost : 0;
    }

    private async Task<EntityUid> LayRing(TestMapData map, int far)
    {
        EntityUid walker = default;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = 0; x <= Length; x++)
            {
                for (var y = 0; y <= far; y++)
                {
                    if (x is 0 or Length || y == 0 || y == far)
                        maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            walker = SEntMan.SpawnEntity("CMXenoRunner", At(map, 0, 0));
        });
        await Pair.RunSeconds(2);
        return walker;
    }

    private async Task<bool> TakesFarSide(TestMapData map, EntityUid walker, int far)
    {
        Task<PathResultEvent> search = default!;
        await Server.WaitPost(() => search = Server.System<PathfindingSystem>().GetLongPath(walker, At(map, 0, 0), At(map, Length, 0),
            PathFlags.Climbing | PathFlags.Prying | PathFlags.Interact | PathFlags.Breaching, 12000,
            Server.System<CMUQueenSwarmSystem>().DeathCosts()));
        await Pair.RunSeconds(2);
        Assert.That(search.IsCompletedSuccessfully, Is.True);
        var result = await search;
        Assert.That(result.Result, Is.EqualTo(PathResult.Path));
        return result.Path.Any(poly => poly.Box.Center.Y > far);
    }
}
