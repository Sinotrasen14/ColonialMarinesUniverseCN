namespace Content.Shared.CMU14.Xenomorphs.Hive;

/// <summary>Raised broadcast on the server once a host has finished bursting.</summary>
/// <param name="Hive">The hive the larva belongs to, if the infection recorded one.</param>
[ByRefEvent]
public readonly record struct CMULarvaBurstEvent(EntityUid Victim, EntityUid? Hive);

/// <summary>Raised broadcast on the server before a player takes a burrowed larva straight from the pool.</summary>
[ByRefEvent]
public record struct CMUJoinBurrowedLarvaAttemptEvent(EntityUid Hive, bool Cancelled = false);

/// <summary>Raised broadcast once a xeno has secured a host in a nest.</summary>
[ByRefEvent]
public readonly record struct CMUHostNestedEvent(EntityUid Xeno, EntityUid Victim);

/// <summary>Per-hive royal resin rates. Hives without it use the CMU defaults.</summary>
[RegisterComponent]
public sealed partial class CMUHiveResinRatesComponent : Component
{
    /// <summary>Resin each pylon grants per royal resin interval, in hundredths.</summary>
    [DataField]
    public int PylonGain = 20;
}

/// <summary>
///     Extra evolution slots a hive structure grants, keyed by tier. Counted for every structure in the hive,
///     on top of the hive's tier fractions.
/// </summary>
[RegisterComponent]
public sealed partial class CMUHiveTierSlotBonusComponent : Component
{
    [DataField]
    public Dictionary<int, int> Slots = new();
}
