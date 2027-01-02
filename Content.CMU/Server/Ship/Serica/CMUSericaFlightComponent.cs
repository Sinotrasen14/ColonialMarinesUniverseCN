using Robust.Shared.Map;

namespace Content.Server.CMU14.Ship.Serica;

[RegisterComponent]
public sealed partial class CMUSericaRampComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaReactorComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaLightComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaSensorComponent : Component
{
    [DataField]
    public string Alert = "cmu-serica-sensor-core";
}

/// <summary>The flight belongs to the well deck, independent of the operator or CIC console.</summary>
[RegisterComponent]
public sealed partial class CMUSericaFlightComponent : Component
{
    // Server VV command. Consume once, even when the map or current phase refuses it.
    [ViewVariables(VVAccess.ReadWrite)]
    public bool ForceLanding;

    // Skip charging. The normal post-launch hive decision still applies.
    [ViewVariables(VVAccess.ReadWrite)]
    public bool ForceRelaunch;

    public bool SearchingForForcedLanding;
    public readonly List<EntityUid> Decks = new();
    public readonly Dictionary<EntityUid, EntityCoordinates> Orbit = new();
    public readonly HashSet<Vector2i> Footprint = new();
    public readonly Dictionary<EntityUid, (EntityCoordinates Position, Angle Rotation, bool Anchored)> CoveredFixtures = new();
    public readonly List<EntityUid> RampCatwalks = new();
    public readonly HashSet<Vector2i> Exits = new();
    public readonly HashSet<Vector2i> ClearanceTiles = new();
    // In level order, with the lower deck and its ramp exits first.
    public readonly List<HashSet<Vector2i>> LandingMasks = new();
    public Box2i[] ClearanceRows = [];
    public int Obstacles;
    public Vector2i? BestSite;
    public int BestCost = int.MaxValue;
    public int Surveyed;
    public int Salvos;
    public int FinalSalvos;
    public bool Armed;
    public TimeSpan? ImpactAt;
    public readonly List<Vector2i> ImpactPoints = new();
    public readonly List<EntityUid> FallingRounds = new();
    public readonly Dictionary<EntityUid, Vector2i> PendingHits = new();
    public bool ReportedBlocked;
    public readonly List<EntityUid> EngineSounds = new();
    public readonly List<EntityUid> Plumes = new();
    public readonly Dictionary<EntityUid, List<Vector2i>> Vents = new();
    public TimeSpan NextLighting;
    public float TargetPower = 1f;
    public readonly List<EntityUid> Sentries = new();
    public readonly List<EntityUid> Warnings = new();
    public IEnumerator<Vector2i>? Candidates;
    public readonly Dictionary<string, TimeSpan> SensorCooldowns = new();
    public readonly Dictionary<EntityUid, (Color Color, float Energy, int Circuit, int Row)> CabinLights = new();
    public bool DescentLighting;
    public float CabinPower = 1f;
    public EntityUid Surface;
    public Vector2i[] Zones = [];
    public Vector2i? Site;
    public TimeSpan Deadline;
    public TimeSpan NextUpdate;
    public TimeSpan NextAttempt;
    public TimeSpan LastTick;
    public TimeSpan SentryDeadline;
    public TimeSpan EvacuationUnlock;
    public bool PursuitPending;
    public bool Resolved;
    public int Disabled;
    public int LastWarning;
    public bool ClearanceWarning;
    public bool Cleared;
    public bool EvacuationReady;
    public bool AutomaticWarning;
    public bool Emergency;
    public bool Sealed;
}
