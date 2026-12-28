using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.NuclearWar;

/// <summary>The queen's action that opens the hive structure shop.</summary>
public sealed partial class CMUHiveBuildActionEvent : InstantActionEvent;

[ByRefEvent]
[Serializable, NetSerializable]
public sealed record CMUHiveBuildChosenEvent(EntProtoId Building);

[ByRefEvent]
[Serializable, NetSerializable]
public sealed record CMUHivePheromoneChosenEvent(NetEntity Tower, XenoPheromones Pheromones);

[Serializable, NetSerializable]
public sealed partial class CMUReactorCorruptDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CMUDrainDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum CMUHivePheromoneTowerVisuals : byte
{
    Pheromones,
}

/// <summary>A structure the hive can buy with royal resin, at <see cref="Cost"/> hundredths.</summary>
[RegisterComponent]
public sealed partial class CMUHiveBuildingComponent : Component
{
    [DataField(required: true)]
    public int Cost;

    /// <summary>Minimum distance in tiles to another building of the same <see cref="SpacingGroup"/>.</summary>
    [DataField]
    public float Spacing;

    [DataField]
    public string? SpacingGroup;

    /// <summary>How many of this building a hive can have standing at once; 0 means no limit.</summary>
    [DataField]
    public int MaxPerHive;
}

/// <summary>Present on a reactor while the hive has it corrupted, so clients can tint it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUCorruptedReactorComponent : Component;
