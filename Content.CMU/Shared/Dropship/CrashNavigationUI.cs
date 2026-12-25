using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Dropship;

[Serializable, NetSerializable]
public sealed class CrashNavigationBuiState(TimeSpan arrivalAt, bool landed, bool evacuating, bool canEvacuate, bool canShortenArrival) : BoundUserInterfaceState
{
    public readonly TimeSpan ArrivalAt = arrivalAt;
    public readonly bool Landed = landed;
    public readonly bool Evacuating = evacuating;
    public readonly bool CanEvacuate = canEvacuate;
    public readonly bool CanShortenArrival = canShortenArrival;
}

[Serializable, NetSerializable]
public sealed class CrashEvacuateMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CrashReduceArrivalMsg : BoundUserInterfaceMessage;
