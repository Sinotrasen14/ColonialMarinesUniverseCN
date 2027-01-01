using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

public sealed class CMUXenoSurroundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task PackCanFightThroughNarrowEntrance()
    {
        var map = await Pair.CreateTestMap();
        EntityUid marine = default;
        var pack = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -8; x <= 4; x++)
            for (var y = -4; y <= 4; y++)
            {
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                if (y != 0 && x >= -2 && x <= 1)
                    SSpawnAtPosition("CMWallSolaris", new EntityCoordinates(map.Grid, x + .5f, y + .5f));
            }
            var ai = Server.System<CMUXenoPackSystem>();
            AdminXenoPack? group = null;
            foreach (var caste in new[] { "Defender", "Warrior", "Ravager", "Runner" })
                Assert.That(ai.DeployPack(map.Grid, new Vector2i(-4, 0), caste, 1, ref group), Is.EqualTo(1));
            var query = SEntMan.EntityQueryEnumerator<CMUAdminXenoComponent>();
            while (query.MoveNext(out var uid, out var member))
                if (member.Pack == group) pack.Add(uid);
            marine = SSpawnAtPosition("CMMobHuman", new EntityCoordinates(map.Grid, .5f, .5f));
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
        });
        var damaged = false;
        var entered = new HashSet<EntityUid>();
        for (var step = 0; step < 40; step++)
        {
            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                var xform = Server.System<SharedTransformSystem>();
                var damage = Server.System<DamageableSystem>();
                if (damage.GetTotalDamage(marine).Float() > 0)
                {
                    damaged = true;
                    damage.SetAllDamage(marine, FixedPoint2.Zero);
                }
                foreach (var unit in pack)
                {
                    if (xform.GetMoverCoordinates(unit).Position.X > -2) entered.Add(unit);
                    var brain = SEntMan.GetComponent<CMURunnerCombatComponent>(unit);
                    if (brain.SurroundTarget == marine &&
                        SEntMan.TryGetComponent<NPCSteeringComponent>(unit, out var steering) &&
                        steering.Coordinates.EntityId == map.Grid.Owner &&
                        steering.Coordinates.Position.X is >= -2 and < 2)
                        Assert.That(steering.Coordinates.Position.Y, Is.InRange(0f, 1f));
                }
            });
        }
        Assert.That(damaged, Is.True);
        Assert.That(entered.Count, Is.AtLeast(2));
    }

    [TestCase(1)]
    [TestCase(-1)]
    public async Task MixedPackSurroundsTurningMarine(int turn)
    {
        var map = await Pair.CreateTestMap();
        EntityUid marine = default;
        var pack = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = -8; x <= 12; x++)
            for (var y = -7; y <= 12; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            var hive = SSpawnAtPosition("CMXenoHive", map.GridCoords);
            var actions = Server.System<SharedActionsSystem>();
            foreach (var caste in new[] { "Runner", "Defender", "Warrior", "Ravager" })
            {
                var uid = SSpawnAtPosition($"CMUXeno{caste}NPC", new EntityCoordinates(map.Grid, -3.5f, .5f));
                Server.System<SharedXenoHiveSystem>().SetHive(uid, hive);
                // Test pursuit on foot without a pounce or knockback moving the target.
                foreach (var action in actions.GetActions(uid).ToArray())
                    actions.SetCooldown(action.AsNullable(), TimeSpan.FromSeconds(15));
                pack.Add(uid);
            }
            marine = SSpawnAtPosition("CMMobHuman", new EntityCoordinates(map.Grid, .5f, .5f));
            SEntMan.EnsureComponent<MarineComponent>(marine).Faction = "govfor";
        });

        var approach = 0;
        var spread = 0;
        var separated = 0;
        var opposite = 0;
        var hits = 0;
        var samples = 0;
        for (var tick = 1; tick <= 120; tick++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                var xform = Server.System<SharedTransformSystem>();
                var damage = Server.System<DamageableSystem>();
                if (damage.GetTotalDamage(marine).Float() > 0)
                {
                    hits++;
                    damage.SetAllDamage(marine, FixedPoint2.Zero);
                }
                if (tick >= 28 && tick % 4 == 0)
                {
                    var center = xform.GetMoverCoordinates(marine).Position;
                    var offsets = pack.Select(id => xform.GetMoverCoordinates(id).Position - center).ToArray();
                    var closest = float.PositiveInfinity;
                    var dot = 1f;
                    for (var i = 0; i < offsets.Length; i++)
                    for (var j = 0; j < i; j++)
                    {
                        closest = Math.Min(closest, Vector2.Distance(offsets[i], offsets[j]));
                        if (offsets[i].Length() is > .3f and < 1.85f && offsets[j].Length() is > .3f and < 1.85f)
                            dot = Math.Min(dot, Vector2.Dot(Vector2.Normalize(offsets[i]), Vector2.Normalize(offsets[j])));
                    }
                    // A Runner may peel away after a slash. Require three attackers
                    // at contact and no overlapping pair, including the returning Runner.
                    if (tick < 68 && closest > .35f) approach++;
                    if (tick >= 48)
                    {
                        samples++;
                        if (closest > .45f && offsets.Count(v => v.Length() < 2.2f) >= 3) separated++;
                        if (closest > .45f && offsets.All(v => v.Length() < 2.2f)) spread++;
                        if (dot < -.6f) opposite++;
                    }
                    if (tick % 16 == 0)
                        TestContext.Progress.WriteLine($"Chase {tick}: " + string.Join(" ", pack.Select((id, i) =>
                            $"{SEntMan.GetComponent<CMURunnerCombatComponent>(id).Decision}({offsets[i].X:F2},{offsets[i].Y:F2})")));
                }
                xform.SetCoordinates(marine, new EntityCoordinates(map.Grid,
                    .5f + Math.Min(tick, 68) * .05f, .5f + turn * Math.Max(0, tick - 68) * .05f));
            });
        }
        TestContext.Progress.WriteLine($"Surround: approach={approach}/10, all four={spread}/{samples}, separated={separated}/{samples}, opposite={opposite}/{samples}, damage ticks={hits}");
        Assert.Multiple(() =>
        {
            Assert.That(approach, Is.AtLeast(5));
            Assert.That(separated, Is.AtLeast(samples / 2));
            Assert.That(opposite, Is.AtLeast(samples / 2));
            Assert.That(hits, Is.AtLeast(4));
        });
    }
}
