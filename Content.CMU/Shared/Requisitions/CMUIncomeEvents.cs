using Robust.Shared.GameObjects;

namespace Content.Shared.CMU14.Requisitions;

/// <summary>Broadcast when requisitions funds come in. A null faction means every account was paid.</summary>
/// <param name="Source">Where the money came from, or null when the payer did not say.</param>
[ByRefEvent]
public readonly record struct CMUFundsEarnedEvent(string? Faction, int Amount, string? Source);

/// <summary>Broadcast when a pylon adds royal resin to its hive.</summary>
[ByRefEvent]
public readonly record struct CMUPylonResinEvent(EntityUid Hive, int Amount);
