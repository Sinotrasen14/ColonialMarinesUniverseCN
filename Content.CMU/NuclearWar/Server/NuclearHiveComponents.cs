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

/// <summary>Grows a queen-swarm lesser every <see cref="Interval"/> while the swarm has room.</summary>
[RegisterComponent]
public sealed partial class CMUHiveSpawnerComponent : Component
{
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(90);

    public TimeSpan NextSpawn;
}

/// <summary>Counts as a hive structure for larva production and collapse, like TGMC's silos.</summary>
[RegisterComponent]
public sealed partial class CMUHiveSiloComponent : Component;

[RegisterComponent]
public sealed partial class CMUHivePheromoneTowerComponent : Component;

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
