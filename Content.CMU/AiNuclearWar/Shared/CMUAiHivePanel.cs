using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.AiNuclearWar;

public enum CMUAiHiveStage : byte
{
    /// <summary>Only drones, builders included.</summary>
    Drones,
    TierOne,
    TierTwo,
    TierThree,
    MoreTierThree,
}

/// <summary>How far the AI hive has grown, from 0 to 100, which decides the castes it sends.</summary>
public static class CMUAiHiveProgress
{
    public const float Max = 100;

    /// <summary>The progress at which each stage starts, in order.</summary>
    public static readonly float[] Starts = [0, 5, 20, 50, 80];

    public static CMUAiHiveStage Stage(float progress)
    {
        var stage = Starts.Length - 1;
        while (stage > 0 && progress < Starts[stage])
            stage--;
        return (CMUAiHiveStage) stage;
    }
}

/// <summary>Tells everyone how far the AI hive has grown, from the first death of one of its xenos.</summary>
[Serializable, NetSerializable]
public sealed class CMUAiHiveProgressEvent(float progress) : EntityEventArgs
{
    public readonly float Progress = progress;
}

/// <summary>In the order the panel shows them.</summary>
[Serializable, NetSerializable]
public enum CMUAiHiveSetting : byte
{
    Progress,
    ProgressRate,
    ProgressPerStage,
    TierTwoChance,
    TierThreeChance,
    LateTierThreeChance,
    TotalXenos,
    Builders,
    DiskBuilderShare,
    RaidersPerHuman,
    GuardsPerHuman,
    PatrolsPerHuman,
    Health,
    WaveShare,
    WaveSwing,
    MaxSquads,
    SquadWait,
    BuildSpeed,
    MeltItems,
    RetreatHealth,
    DeathCost,
}

public static class CMUAiHiveSettings
{
    public static readonly CMUAiHiveSetting[] All = Enum.GetValues<CMUAiHiveSetting>();

    public static (float Min, float Max) Range(CMUAiHiveSetting setting) => setting switch
    {
        CMUAiHiveSetting.Progress or CMUAiHiveSetting.ProgressRate or CMUAiHiveSetting.ProgressPerStage =>
            (0, CMUAiHiveProgress.Max),
        // Forty humans count at most, so this is up to 120 xenos of each role.
        CMUAiHiveSetting.RaidersPerHuman or CMUAiHiveSetting.GuardsPerHuman or CMUAiHiveSetting.PatrolsPerHuman => (0, 3),
        CMUAiHiveSetting.TotalXenos => (0, 200),
        CMUAiHiveSetting.Builders => (0, 20),
        CMUAiHiveSetting.MaxSquads => (1, 6),
        CMUAiHiveSetting.SquadWait => (0, 120),
        CMUAiHiveSetting.Health => (0.05f, 5),
        CMUAiHiveSetting.BuildSpeed => (0.1f, 10),
        // They return with 80%.
        CMUAiHiveSetting.RetreatHealth => (0, 0.7f),
        CMUAiHiveSetting.DeathCost => (0, 20),
        _ => (0, 1),
    };

    public static bool IsValid(CMUAiHiveSetting setting, float value)
    {
        var (min, max) = Range(setting);
        return (int) setting < All.Length && float.IsFinite(value) && value >= min && value <= max;
    }
}

/// <summary>How many xenos of each kind come in so many seconds.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUAiHiveWave(int Seconds, int TierOne, int TierTwo, int TierThree, int Builders, int Weeders);

[Serializable, NetSerializable]
public sealed class CMUAiHiveState(bool active, bool growing, bool fallen, CMUAiHiveWave? wave, float[] values) : EuiStateBase
{
    /// <summary>An AI hive is in this round, so there is progress to change.</summary>
    public readonly bool Active = active;

    /// <summary>An AI xeno has died, so progress grows with time.</summary>
    public readonly bool Growing = growing;

    /// <summary>The core is gone, so the hive can grow a new one.</summary>
    public readonly bool Fallen = fallen;

    /// <summary>The next wave as things stand. Null while the hive has no core to send one from.</summary>
    public readonly CMUAiHiveWave? Wave = wave;

    /// <summary>One for each <see cref="CMUAiHiveSetting"/>, in order.</summary>
    public readonly float[] Values = values;
}

[Serializable, NetSerializable]
public sealed class CMUAiHiveRegrowMsg : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class CMUAiHiveSetMsg(CMUAiHiveSetting setting, float value) : EuiMessageBase
{
    public readonly CMUAiHiveSetting Setting = setting;
    public readonly float Value = value;
}
