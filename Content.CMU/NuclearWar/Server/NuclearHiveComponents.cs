using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>A hive turret that spits <see cref="Projectile"/> at the nearest standing enemy in sight.</summary>
[RegisterComponent]
public sealed partial class CMUHiveTurretComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Projectile;

    [DataField]
    public float Range = 7;

    [DataField]
    public TimeSpan FireDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public float Speed = 20;

    public TimeSpan NextFire;
}

/// <summary>
///     Keeps up to <see cref="TierOneMax"/> tier 1 and <see cref="TierTwoMax"/> tier 2 xenos of the listed castes
///     alive, growing at most <see cref="PerWave"/> every <see cref="Interval"/>. They join the queen's swarm as NPCs.
/// </summary>
[RegisterComponent]
public sealed partial class CMUHiveSpawnerComponent : Component
{
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(90);

    [DataField]
    public List<EntProtoId> TierOne = new();

    [DataField]
    public List<EntProtoId> TierTwo = new();

    [DataField]
    public int TierOneMax = 2;

    [DataField]
    public int TierTwoMax = 2;

    /// <summary>Most xenos one wave may add, across both tiers.</summary>
    [DataField]
    public int PerWave = 2;

    public TimeSpan NextSpawn;

    /// <summary>This spawner's living xenos per tier; each spawner keeps its own cap.</summary>
    public readonly List<EntityUid> TierOneAlive = new();

    public readonly List<EntityUid> TierTwoAlive = new();
}

/// <summary>Counts as a hive structure for larva production and collapse, like TGMC's silos.</summary>
[RegisterComponent]
public sealed partial class CMUHiveSiloComponent : Component;

[RegisterComponent]
public sealed partial class CMUHivePheromoneTowerComponent : Component;

/// <summary>A human body someone has played, whose life force the hive can drain once it is dead.</summary>
[RegisterComponent]
public sealed partial class CMUDrainableComponent : Component
{
    public bool Drained;
}

/// <summary>A colony reactor the hive can corrupt. Corrupted reactors feed the hive until repaired.</summary>
[RegisterComponent]
public sealed partial class CMUCorruptibleReactorComponent : Component
{
    public bool Corrupted;

    /// <summary>The tactical map state last shown for this reactor.</summary>
    public string? MapState;
}

/// <summary>Marks a queen that has been given the hive build action this round.</summary>
[RegisterComponent]
public sealed partial class CMUHiveBuilderComponent : Component
{
    public EntityUid? Action;
}

/// <summary>Castes this xeno can also evolve into while Nuclear War or Crash runs.</summary>
[RegisterComponent]
public sealed partial class CMUNuclearEvolutionComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> EvolvesTo = new();
}
