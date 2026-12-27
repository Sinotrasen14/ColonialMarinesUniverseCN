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
    bool AutoBalance)
{
    public static readonly CMUDynamicBalanceValues Default = new(1f, 1f, 1f, true, 10, false, 15, 5, true);

    public const int MaxRespawnMinutes = 120;
    public const int MaxGovforPerSlot = 100;

    public bool IsValid => IsMultiplier(DamageReceived) && IsMultiplier(Speed) && IsMultiplier(DamageDealt) &&
        RespawnMinutes is >= 0 and <= MaxRespawnMinutes &&
        GovforPerTierThree is >= 0 and <= MaxGovforPerSlot && GovforPerXeno is >= 0 and <= MaxGovforPerSlot;

    private static bool IsMultiplier(float value) => float.IsFinite(value) && value is >= 0f and <= 10f;
}

[Serializable, NetSerializable]
public readonly record struct CMUDynamicBalanceHive(NetEntity Id, string Name, int Larva, bool PoolEnabled);

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceState(CMUDynamicBalanceValues values, List<CMUDynamicBalanceHive> hives,
    CMUBalanceScore? score, float shift) : EuiStateBase
{
    public readonly CMUDynamicBalanceValues Values = values;
    public readonly List<CMUDynamicBalanceHive> Hives = hives;
    /// <summary>Null outside Nuclear War and Crash.</summary>
    public readonly CMUBalanceScore? Score = score;
    /// <summary>The automatic balance shift now applied, from 1, weakening xenos, to -1.</summary>
    public readonly float Shift = shift;
}

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceSetMsg(CMUDynamicBalanceValues values) : EuiMessageBase
{
    public readonly CMUDynamicBalanceValues Values = values;
}

[Serializable, NetSerializable]
public sealed class CMUDynamicBalanceLarvaMsg(NetEntity hive, int delta) : EuiMessageBase
{
    public readonly NetEntity Hive = hive;
    public readonly int Delta = delta;
}
