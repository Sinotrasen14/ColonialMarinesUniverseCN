using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     A map the weather panel can work on. Floors of a z-network are listed once, by their ground map.
/// </summary>
[Serializable, NetSerializable]
public sealed record CMUWeatherPanelMap(NetEntity Map, int MapId, string Name, int Floors, bool HasCycle);

[Serializable, NetSerializable]
public sealed record CMUWeatherPanelEvent(
    string Name,
    string Weather,
    int DurationSeconds,
    CMUWeatherWarningMode WarningMode,
    bool Damaging);

[Serializable, NetSerializable]
public sealed record CMUWeatherPanelActiveWeather(string Weather, int? SecondsLeft);

[Serializable, NetSerializable]
public sealed record CMUWeatherPanelCycle(
    CMUWeatherCycleState State,
    string? CurrentEvent,
    int SecondsLeft,
    bool FirstDropComplete,
    bool Paused,
    int WarnSeconds,
    int MinSecondsBetweenEvents,
    int MinSecondsBetweenChecks,
    int CheckVarianceSeconds,
    float StartChance,
    List<CMUWeatherPanelEvent> Events,
    int Sirens);

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelState(
    List<CMUWeatherPanelMap> maps,
    NetEntity? selected,
    CMUWeatherPanelCycle? cycle,
    List<CMUWeatherPanelActiveWeather> activeWeather,
    string feedback) : EuiStateBase
{
    public List<CMUWeatherPanelMap> Maps { get; } = maps;
    public NetEntity? Selected { get; } = selected;
    public CMUWeatherPanelCycle? Cycle { get; } = cycle;
    public List<CMUWeatherPanelActiveWeather> ActiveWeather { get; } = activeWeather;
    public string Feedback { get; } = feedback;
}

/// <summary>
///     An admin-built weather event, started through the selected map's cycle.
/// </summary>
[Serializable, NetSerializable]
public sealed record CMUWeatherPanelCustomEvent(
    string Weather,
    string Name,
    int DurationSeconds,
    CMUWeatherWarningMode WarningMode,
    float LightningChance,
    int FireSmothering,
    bool CleansDecals,
    string? DamageType,
    float DamagePerSecond,
    float XenoDamageMultiplier,
    string? EffectMessage,
    string? BuildUpWeather,
    int BuildUpSeconds,
    float StrikeChance);

[Serializable, NetSerializable]
public abstract class CMUWeatherPanelMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelSelectMap(NetEntity map) : CMUWeatherPanelMessage
{
    public NetEntity Map { get; } = map;
}

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelRefresh : CMUWeatherPanelMessage;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelAddCycle : CMUWeatherPanelMessage;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelStartEvent(int index, bool skipWarning) : CMUWeatherPanelMessage
{
    public int Index { get; } = index;
    public bool SkipWarning { get; } = skipWarning;
}

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelStartCustom(CMUWeatherPanelCustomEvent weatherEvent, bool skipWarning) : CMUWeatherPanelMessage
{
    public CMUWeatherPanelCustomEvent Event { get; } = weatherEvent;
    public bool SkipWarning { get; } = skipWarning;
}

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelEnd : CMUWeatherPanelMessage;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelRollNow : CMUWeatherPanelMessage;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelSetFirstDrop(bool complete) : CMUWeatherPanelMessage
{
    public bool Complete { get; } = complete;
}

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelTestSirens : CMUWeatherPanelMessage;

[Serializable, NetSerializable]
public sealed class CMUWeatherPanelSaveSettings(
    bool paused,
    int warnSeconds,
    int minSecondsBetweenEvents,
    int minSecondsBetweenChecks,
    int checkVarianceSeconds,
    float startChance) : CMUWeatherPanelMessage
{
    public bool Paused { get; } = paused;
    public int WarnSeconds { get; } = warnSeconds;
    public int MinSecondsBetweenEvents { get; } = minSecondsBetweenEvents;
    public int MinSecondsBetweenChecks { get; } = minSecondsBetweenChecks;
    public int CheckVarianceSeconds { get; } = checkVarianceSeconds;
    public float StartChance { get; } = startChance;
}

/// <summary>
///     Sets plain weather on the whole z-network, outside the cycle.
///     A null weather clears it.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUWeatherPanelSetDirect(string? weather, int? durationSeconds) : CMUWeatherPanelMessage
{
    public string? Weather { get; } = weather;
    public int? DurationSeconds { get; } = durationSeconds;
}
