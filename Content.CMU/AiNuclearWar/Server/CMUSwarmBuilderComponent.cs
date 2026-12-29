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
    public readonly Dictionary<(EntityUid Grid, Vector2i Tile), TimeSpan> Retry = new();

    /// <summary>Where a weed node could not go, until when.</summary>
    public readonly Dictionary<(EntityUid Grid, Vector2i Tile), TimeSpan> NoPlant = new();

    /// <summary>No further node before the last one has had time to spread.</summary>
    public TimeSpan GrowUntil;
}
