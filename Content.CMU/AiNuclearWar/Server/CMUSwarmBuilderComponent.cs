using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>What a swarm member of the AI hive is building.</summary>
[RegisterComponent]
public sealed partial class CMUSwarmBuilderComponent : Component
{
    public bool Busy;

    /// <summary>Times as fast as usual. Above 1 it also regains more plasma on weeds, which it mostly waits for.</summary>
    public float Speed = 1;
    public EntityUid Grid;
    public Vector2i Tile;
    public Vector2i Stand;
    public CMUHiveBlock Block;

    /// <summary>It is on its way to plant a weed node at the tile. It is not busy building then.</summary>
    public bool Planting;

    /// <summary>It is secreting, not walking there.</summary>
    public bool Working;
    public TimeSpan Deadline;

    /// <summary>It could not pay, so it regains plasma until then.</summary>
    public TimeSpan RestUntil;

    /// <summary>The core or first node of what it builds, where it runs to.</summary>
    public EntityUid? Base;

    /// <summary>Where it last saw an enemy, and until when it stays away from there.</summary>
    public MapCoordinates Danger;
    public TimeSpan DangerUntil;
}

public enum CMUBuildResult : byte
{
    Busy,

    /// <summary>It lacks plasma, the hive is at its limit, or the search goes on next time.</summary>
    Waiting,

    /// <summary>Everything is built.</summary>
    Idle,
}

public enum CMUHiveBlock : byte
{
    /// <summary>A door wherever a wall would cut off xenos.</summary>
    Wall,
    Door,
    Sticky,
    Spikes,
}

/// <summary>What the AI hive has built, and where it should not try again yet.</summary>
public sealed class CMUHiveBuildings
{
    public readonly List<EntityUid> Blocks = new();
    public readonly List<EntityUid> Traps = new();

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LastRetry = TimeSpan.FromMinutes(12);
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), int> _failures = new();

    /// <summary>
    ///     Leaves a tile alone for a while, twice as long each time. Otherwise builders keep trying the same hopeless
    ///     tiles and never get to new ground.
    /// </summary>
    public void Postpone((EntityUid Grid, Vector2i Tile) plot, TimeSpan now)
    {
        var failures = _failures.GetValueOrDefault(plot);
        Retry[plot] = now + FirstRetry * (1 << failures);
        if (FirstRetry * (1 << (failures + 1)) <= LastRetry)
            _failures[plot] = failures + 1;
    }

    /// <summary>Doors beside something new have the support they waited for.</summary>
    public void Built((EntityUid Grid, Vector2i Tile) plot)
    {
        _failures.Remove(plot);
        foreach (var side in new Vector2i[] { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
        {
            var next = (plot.Grid, plot.Tile + side);
            Retry.Remove(next);
            _failures.Remove(next);
        }
    }
    public readonly Dictionary<(EntityUid Grid, Vector2i Tile), TimeSpan> Retry = new();

    /// <summary>Where a weed node could not go, until when.</summary>
    public readonly Dictionary<(EntityUid Grid, Vector2i Tile), TimeSpan> NoPlant = new();

    /// <summary>No further node before the last one has had time to spread, by the first node or core of the place.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> GrowUntil = new();

    /// <summary>What closes the narrow ways around each anchor, and the middles of those.</summary>
    public readonly Dictionary<EntityUid, (EntityUid Grid, List<Vector2i> Middles, List<(Vector2i Tile, CMUHiveBlock Block)> Plan)> Narrow = new();
}
