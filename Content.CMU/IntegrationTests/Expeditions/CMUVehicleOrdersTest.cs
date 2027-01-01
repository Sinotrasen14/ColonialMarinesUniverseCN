using System.Linq;
using System.Numerics;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Expeditions;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.Vehicle.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.Expeditions;

[TestFixture]
public sealed class CMUVehicleOrdersTest : GameTest
{
    [TestCase(5f)]
    [TestCase(-5f)]
    public async Task DodgeIncomingVehicleAndKeepAssault(float speed)
    {
        var map = await Pair.CreateTestMap();
        EntityUid guard = default;
        await Server.WaitAssertion(() =>
        {
            Floor(map.Grid, map.Tile.Tile);
            var ai = Server.System<CMUExpeditionAgentSystem>();
            var center = new EntityCoordinates(map.Grid, 10.5f, 10.5f);
            var apc = SSpawnAtPosition("VehicleAPC", center);
            var mover = SEntMan.GetComponent<GridVehicleMoverComponent>(apc);
            var forward = Server.System<SharedTransformSystem>().GetWorldRotation(apc).ToWorldVec() * MathF.Sign(speed);
            var start = center.Offset(forward * 5);
            guard = SSpawnAtPosition("CMUExpeditionScavenger", start);
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(guard);
            agent.DarkSightRange = 20;
            var goal = start.Offset(forward * 3);
            Assert.That(ai.OrderAssault(guard, goal), Is.True);
            foreach (var signedSpeed in new[] { 0, -speed, speed })
            {
                mover.CurrentSpeed = signedSpeed;
                agent.NextThink = SGameTiming.CurTime;
                ai.Update(0);
                if (signedSpeed != speed)
                    Assert.That(agent.DodgePoint, Is.Null, "A parked or receding APC must not displace the squad.");
            }
            Assert.That(agent.DodgePoint, Is.Not.Null, agent.DecisionReason);
            Assert.That(agent.DodgeVehicle, Is.EqualTo(apc));
            Assert.That(agent.AssaultDestination, Is.EqualTo(goal));
            var side = new Vector2(-forward.Y, forward.X);
            Assert.That(Math.Abs(Vector2.Dot(agent.DodgePoint!.Value.Position - start.Position, side)), Is.GreaterThan(1.35f));
            mover.CurrentSpeed = 0;
        });
        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(guard);
            Assert.That(agent.DodgePoint, Is.Null);
            Assert.That(agent.AssaultObjectiveSecured, Is.True, agent.DecisionReason);
        });
    }

    [Test]
    public async Task CabinSquadUsesNativeExitsThenContinuesOutside()
    {
        var map = await Pair.CreateTestMap();
        var other = await Pair.CreateTestMap();
        var squad = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            Floor(map.Grid, map.Tile.Tile);
            var apc = SSpawnAtPosition("VehicleAPC", new EntityCoordinates(map.Grid, 10.5f, 10.5f));
            var vehicles = Server.System<VehicleSystem>();
            var ai = Server.System<CMUExpeditionAgentSystem>();
            var reserved = new List<EntityCoordinates>();
            Assert.That(ai.SpawnSquad(new EntityCoordinates(map.Grid, 2.5f, 2.5f), 1, "regular", out var ground), Is.EqualTo(1));
            Assert.That(vehicles.TryGetInteriorEntryCoordinates(apc, 0, out var entry), Is.True);
            Assert.That(ai.SpawnSquad(entry, 2, "regular", out var number), Is.EqualTo(2));
            Assert.That(number, Is.Not.EqualTo(ground), "One console squad number cannot address both groups.");
            var query = SEntMan.EntityQueryEnumerator<CMUExpeditionAgentComponent>();
            while (query.MoveNext(out var uid, out var agent))
            {
                if (agent.Squad != number)
                    continue;
                squad.Add(uid);
                Assert.That(ai.OrderSquadPoint(uid, other.GridCoords, "assault", reserved), Is.False);
                Assert.That(ai.OrderSquadPoint(uid, new EntityCoordinates(map.Grid, 17.5f, 10.5f), "assault", reserved), Is.True);
                Assert.That(agent.AssaultTransport, Is.EqualTo(apc));
                Assert.That(agent.OrderedDestination, Is.Null);
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).MapID, Is.Not.EqualTo(map.MapId));
            }
            Assert.That(squad, Has.Count.EqualTo(2));
            Assert.That(reserved, Has.Count.EqualTo(2));
        });
        await Pair.RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            foreach (var uid in squad)
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).MapID, Is.Not.EqualTo(map.MapId),
                    "An AI must wait for the same exit do-after as a player.");
        });
        await Pair.RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            foreach (var uid in squad)
            {
                var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(uid);
                var transform = SEntMan.GetComponent<TransformComponent>(uid);
                var why = $"{agent.DecisionReason}, {agent.AssaultDecision}, {agent.TrafficDecision}, {transform.Coordinates}, {agent.AssaultDestination}";
                Assert.That(transform.MapID, Is.EqualTo(map.MapId), why);
                Assert.That(agent.AssaultTransport, Is.Null, why);
                Assert.That(agent.AssaultObjectiveSecured, Is.True, why);
            }
        });
    }

    [Test]
    public async Task MovingTransportWaitsAndRevokedAssaultCancelsNativeExit()
    {
        var map = await Pair.CreateTestMap();
        EntityUid guard = default;
        await Server.WaitAssertion(() =>
        {
            Floor(map.Grid, map.Tile.Tile);
            var apc = SSpawnAtPosition("VehicleAPC", new EntityCoordinates(map.Grid, 10.5f, 10.5f));
            Assert.That(Server.System<VehicleSystem>().TryGetInteriorEntryCoordinates(apc, 0, out var entry), Is.True);
            guard = SSpawnAtPosition("CMUExpeditionScavenger", entry);
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(guard);
            var ai = Server.System<CMUExpeditionAgentSystem>();
            Assert.That(ai.OrderAssault(guard, new EntityCoordinates(map.Grid, 16.5f, 10.5f)), Is.True);
            var mover = SEntMan.GetComponent<GridVehicleMoverComponent>(apc);
            mover.CurrentSpeed = 4;
            ai.Update(0);
            Assert.That(agent.AssaultDecision, Is.EqualTo("transport-moving"));
            Assert.That(agent.ExitAction, Is.Null);
            mover.CurrentSpeed = 0;
        });
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(guard);
            Assert.That(agent.ExitAction, Is.Not.Null, agent.AssaultDecision);
            Server.System<CMUExpeditionAgentSystem>().ResetOrders(guard, agent);
            Assert.That(agent.AssaultTransport, Is.Null);
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(guard).MapID, Is.Not.EqualTo(map.MapId)));
    }

    private void Floor(EntityUid grid, Tile tile)
    {
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 22; x++)
        for (var y = 0; y < 22; y++)
            tiles.Add((new Vector2i(x, y), tile));
        Server.System<SharedMapSystem>().SetTiles(grid, SEntMan.GetComponent<MapGridComponent>(grid), tiles);
    }
}

[TestFixture]
public sealed class CMUAgentJournalTest : GameTest
{
    public override PoolSettings PoolSettings => new() { DummyTicker = false, Dirty = true };

    [Test]
    public async Task StationaryOrderAndLastDecisionSurviveRoundRestart()
    {
        var map = await Pair.CreateTestMap();
        var ticker = Server.System<GameTicker>();
        var data = Server.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath($"/cmu-expedition-diagnostics/round-{ticker.RoundId}.jsonl");
        var actor = 0;
        await Server.WaitAssertion(() =>
        {
            var uid = SSpawnAtPosition("CMUExpeditionScavenger", map.GridCoords);
            actor = SEntMan.GetNetEntity(uid).Id;
            var ai = Server.System<CMUExpeditionAgentSystem>();
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(uid);
            Assert.That(ai.OrderSquadPoint(uid, map.GridCoords, "assault", new()), Is.True);
            agent.NextThink = TimeSpan.MaxValue; // Even starvation of the think budget must be visible.
            agent.OrderBlocked = true;
        });
        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(data.Exists(path), Is.True, "Flush during the round too.");
            ticker.EndRound();
            Assert.That(data.ReadAllText(path), Does.Contain("round-end"));
            ticker.RestartRound();
            var rows = data.ReadAllText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line))
                .Where(row => row.GetProperty("actor").GetInt32() == actor).ToArray();
            Assert.That(rows.Any(row => row.GetProperty("kind").GetString() == "order" &&
                row.GetProperty("clicked").GetProperty("map").GetInt32() == (int) map.MapId), Is.True);
            Assert.That(rows.Any(row => row.GetProperty("kind").GetString() == "stationary" &&
                row.GetProperty("reason").GetString() == "route-blocked" && row.GetProperty("still").GetDouble() >= 3), Is.True);
            Assert.That(rows.Last().GetProperty("kind").GetString(), Is.EqualTo("round-end"));
        });
    }
}
