using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>The way a hunting swarm member takes to a target too far off for ordinary steering.</summary>
[RegisterComponent]
public sealed partial class CMUSwarmRouteComponent : Component
{
    public readonly Queue<EntityCoordinates> Points = new();

    /// <summary>Where the target was when the route was planned.</summary>
    public MapCoordinates Target;
    public bool Pending;
    public TimeSpan NextRequest;

    /// <summary>The plan its points come from, and how far along that it has got.</summary>
    public CMUSwarmSharedRoute? Way;
    public int Step;
    public TimeSpan NextLook;

    /// <summary>Its way got worse, so it takes another as soon as there is one.</summary>
    public bool Replan;

    /// <summary>Searches in a row that found no way.</summary>
    public int Failures;

    /// <summary>What it has to break at the end of the way, and whether it looks for ways like that.</summary>
    public EntityCoordinates? Obstacle;
    public bool Breach;
}
