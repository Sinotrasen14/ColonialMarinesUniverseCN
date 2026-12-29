using System;
using System.Collections.Generic;
using Content.Server.CMU14.Xenomorphs.Swarm;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.CMU.Tests.AiNuclearWar;

[TestFixture]
public sealed class CMUWallSafetyTest
{
    private const int Size = 14;

    [Test]
    public void CorridorsStayOpen()
    {
        CMUBuildTile Corridor(Vector2i tile) => tile.Y == 0 ? CMUBuildTile.Open : CMUBuildTile.Closed;
        CMUBuildTile Room(Vector2i tile) => tile.Y >= 0 ? CMUBuildTile.Open : CMUBuildTile.Closed;
        Assert.That(CMUWallSafety.KeepsWaysOpen(Vector2i.Zero, Corridor), Is.False);
        Assert.That(CMUWallSafety.KeepsWaysOpen(Vector2i.Zero, Room), Is.True);
        Assert.That(CMUWallSafety.KeepsWaysOpen(Vector2i.Zero, _ => CMUBuildTile.Open), Is.True);
    }

    [Test]
    public void WallsNeverCutAnythingOff()
    {
        var random = new Random(14);
        for (var round = 0; round < 60; round++)
        {
            var map = new Dictionary<Vector2i, CMUBuildTile>();
            for (var x = 0; x < Size; x++)
            {
                for (var y = 0; y < Size; y++)
                {
                    var roll = random.NextDouble();
                    map[new Vector2i(x, y)] = roll < 0.2 ? CMUBuildTile.Closed : roll < 0.25 ? CMUBuildTile.Unsure : CMUBuildTile.Open;
                }
            }

            var before = Regions(map);
            var walls = 0;
            for (var i = 0; i < 600; i++)
            {
                var tile = new Vector2i(random.Next(Size), random.Next(Size));
                if (map[tile] != CMUBuildTile.Open ||
                    !CMUWallSafety.KeepsWaysOpen(tile, other => map.GetValueOrDefault(other, CMUBuildTile.Closed)))
                    continue;

                map[tile] = CMUBuildTile.Closed;
                walls++;
            }

            Assert.That(walls, Is.Positive);
            var after = Regions(map);
            var joined = new Dictionary<int, int>();
            foreach (var (tile, region) in after)
            {
                joined.TryAdd(before[tile], region);
                Assert.That(joined[before[tile]], Is.EqualTo(region), $"{tile} was cut off in round {round}.");
            }
        }
    }

    [Test]
    public void NarrowWaysAreFound()
    {
        // Two rooms with a way of three tiles between them.
        CMUBuildTile Rooms(Vector2i tile) => tile.X != 0 || Math.Abs(tile.Y) <= 1 ? CMUBuildTile.Open : CMUBuildTile.Closed;
        var ways = CMUChokePoints.Find(new Vector2i(2, 0), 4, Array.Empty<Vector2i>(), Rooms);
        Assert.That(ways, Has.Count.EqualTo(1));
        Assert.That(ways[0], Is.EquivalentTo(new Vector2i[] { new(0, -1), new(0, 0), new(0, 1) }));
        Assert.That(CMUChokePoints.Middle(ways[0]), Is.EqualTo(Vector2i.Zero));
        Assert.That(CMUChokePoints.Find(new Vector2i(2, 0), 4, new[] { new Vector2i(0, 1) }, Rooms), Is.Empty);

        // Open ground has none, and a long corridor is not filled up.
        Assert.That(CMUChokePoints.Find(Vector2i.Zero, 4, Array.Empty<Vector2i>(), _ => CMUBuildTile.Open), Is.Empty);
        CMUBuildTile Corridor(Vector2i tile) => Math.Abs(tile.Y) <= 1 ? CMUBuildTile.Open : CMUBuildTile.Closed;
        Assert.That(CMUChokePoints.Find(Vector2i.Zero, 4, Array.Empty<Vector2i>(), Corridor), Has.Count.EqualTo(2));
    }

    private static Dictionary<Vector2i, int> Regions(Dictionary<Vector2i, CMUBuildTile> map)
    {
        var regions = new Dictionary<Vector2i, int>();
        var next = 0;
        foreach (var (start, kind) in map)
        {
            if (kind == CMUBuildTile.Closed || regions.ContainsKey(start))
                continue;

            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            regions[start] = ++next;
            while (queue.TryDequeue(out var tile))
            {
                foreach (var side in new Vector2i[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
                {
                    if (map.GetValueOrDefault(tile + side, CMUBuildTile.Closed) != CMUBuildTile.Closed &&
                        regions.TryAdd(tile + side, next))
                        queue.Enqueue(tile + side);
                }
            }
        }

        return regions;
    }
}
