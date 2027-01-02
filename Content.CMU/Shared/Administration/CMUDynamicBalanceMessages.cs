using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Administration;

[Serializable, NetSerializable]
public readonly record struct CMUDynamicBalanceValues(
    float DamageReceived,
    float Speed,
    float DamageDealt,
    bool RespawnEnabled,
    int RespawnMinutes,
    bool EordEnabled,
    int GovforPerTierThree,
    int GovforPerXeno,
    int GovforForQueen,
    int QueenSeverChance,
    bool AutoBalance,
    int BalanceArmor,
    float ShiftStep,
    CMUBalanceWeights Weights)
{
    public static readonly CMUDynamicBalanceValues Default = new(1f, 1f, 1f, true, 10, false, 15, 5, 18, 0, true, 5, 0.2f,
        CMUBalanceWeights.Default);

    public const int MaxRespawnMinutes = 120;
    public const int MaxGovforPerSlot = 100;
    public const int MaxBalanceArmor = 50;
    /// <summary>Enough to go from one end of the shift to the other at once.</summary>
    public const float MaxShiftStep = 2f;

    public bool IsValid => IsMultiplier(DamageReceived) && IsMultiplier(Speed) && IsMultiplier(DamageDealt) &&
        RespawnMinutes is >= 0 and <= MaxRespawnMinutes &&
        GovforPerTierThree is >= 0 and <= MaxGovforPerSlot && GovforPerXeno is >= 0 and <= MaxGovforPerSlot &&
        GovforForQueen is >= 0 and <= MaxGovforPerSlot && QueenSeverChance is >= 0 and <= 100 &&
        BalanceArmor is >= 0 and <= MaxBalanceArmor &&
        float.IsFinite(ShiftStep) && ShiftStep is >= 0f and <= MaxShiftStep && Weights.IsValid;

    private static bool IsMultiplier(float value) => float.IsFinite(value) && value is >= 0f and <= 10f;
}

[Serializable, NetSerializable]
public readonly record struct CMUDynamicBalanceHive(NetEntity Id, string Name, int Larva, bool PoolEnabled);

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceState(CMUDynamicBalanceValues values, List<CMUDynamicBalanceHive> hives,
    CMUBalanceScore? score, float shift, List<CMUBalanceSample> history) : EuiStateBase
{
    public readonly CMUDynamicBalanceValues Values = values;
    public readonly List<CMUDynamicBalanceHive> Hives = hives;
    /// <summary>Null outside Nuclear War and Crash.</summary>
    public readonly CMUBalanceScore? Score = score;
    /// <summary>The automatic balance shift now applied, from 1, weakening xenos, to -1.</summary>
    public readonly float Shift = shift;
    public readonly List<CMUBalanceSample> History = history;
}

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceSetMsg(CMUDynamicBalanceValues values) : EuiMessageBase
{
    public readonly CMUDynamicBalanceValues Values = values;
}

/// <summary>Sets the balance shift at once.</summary>
[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceShiftMsg(float shift) : EuiMessageBase
{
    public readonly float Shift = shift;
}

/// <summary>Sends everyone to the EORD arena.</summary>
[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceEordDraftMsg : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceLarvaMsg(NetEntity hive, int delta) : EuiMessageBase
{
    public readonly NetEntity Hive = hive;
    public readonly int Delta = delta;
}
