using Content.Shared.Damage;
using Content.Shared.Weather;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     A map's weather cycle. It rolls events from <see cref="WeatherEvents"/>, warns before each one, runs it across
///     the map's z-network, then cools down: idle -> warning -> running -> cooldown.
///     Config fields are DataFields; the running state is not, so map saves don't pick up timers.
///     The server runs the cycle; clients only see the weather itself.
/// </summary>
[RegisterComponent, Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherCycleComponent : Component
{
    [DataField]
    public List<CMUWeatherEvent> WeatherEvents = new();

    /// <summary>
    ///     Cooldown after an event ends before random checks can resume.
    /// </summary>
    [DataField]
    public TimeSpan MinTimeBetweenEvents;

    /// <summary>
    ///     Warning window for sirens and faction announcements before the weather starts.
    /// </summary>
    [DataField]
    public TimeSpan WarnTime = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     Base delay between idle random weather rolls. Only used after a roll fails.
    /// </summary>
    [DataField]
    public TimeSpan MinTimeBetweenChecks = TimeSpan.FromMinutes(15);

    /// <summary>
    ///     Random jitter applied around the check delay so weather does not feel clockwork.
    /// </summary>
    [DataField]
    public TimeSpan MinCheckVariance = TimeSpan.FromMinutes(10);

    /// <summary>
    ///     Chance that an idle check starts a configured weather event.
    /// </summary>
    [DataField]
    public float StartChance = 1;

    /// <summary>
    ///     Admins can hold the random cycle. Running or forced weather still plays out.
    /// </summary>
    [DataField]
    public bool CyclePaused;

    /// <summary>
    ///     Current lifecycle stage: idle, warning, running, or cooldown.
    /// </summary>
    [ViewVariables]
    public CMUWeatherCycleState State = CMUWeatherCycleState.Idle;

    /// <summary>
    ///     Index into WeatherEvents for events the cycle rolled.
    /// </summary>
    [ViewVariables]
    public int? CurrentEventIndex;

    /// <summary>
    ///     Admin-started event, kept apart so admins can run events that aren't in the map's list.
    /// </summary>
    [ViewVariables]
    public CMUWeatherEvent? ForcedEvent;

    /// <summary>
    ///     Whether the queued or running event came from an admin, for the admin announcements.
    /// </summary>
    [ViewVariables]
    public bool AdminForcedEvent;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan CheckCooldown;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan WarningRemaining;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan EventRemaining;

    /// <summary>
    ///     How long the running event has lasted. Kept apart from the time left, which permanent weather has none of.
    /// </summary>
    [ViewVariables]
    public TimeSpan EventElapsed;

    /// <summary>
    ///     The running event's part of the storm. See <see cref="CMUWeatherEvent.GetPhase"/>.
    /// </summary>
    [ViewVariables]
    public CMUWeatherPhase Phase;

    [ViewVariables]
    public TimeSpan LightningCooldown;

    [ViewVariables]
    public TimeSpan EffectCooldown;

    [ViewVariables]
    public TimeSpan CleanCooldown;

    /// <summary>
    ///     Stops rain washing away decals and puddles before the first dropship lands.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool FirstDropComplete;

    /// <summary>
    ///     Goes up whenever an event starts, so one-shot effects can mark entities once per storm.
    /// </summary>
    [ViewVariables]
    public int EventSequence;
}

/// <summary>
///     One weather event a cycle can run: the weather, how long it lasts, its lightning, warning and effects.
/// </summary>
[DataDefinition]
public sealed partial class CMUWeatherEvent
{
    [DataField]
    public string Name = "weatherEvent";

    [DataField]
    public TimeSpan Duration;

    [DataField]
    public EntProtoId<WeatherStatusEffectComponent> WeatherType;

    [DataField]
    public float LightningChance = 0.0f;

    [DataField]
    public TimeSpan LightningDuration = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan LightningCooldownDuration = TimeSpan.FromSeconds(5);

    [DataField]
    public List<string> LightningEffects = new(){"RMCColorSequenceLightningSharpPeak", "RMCColorSequenceLightningFlicker"};

    [DataField]
    public SoundSpecifier LightningSound = new SoundCollectionSpecifier("RMCThunder");

    /// <summary>
    ///     Name shown in warnings and admin tools. A locale id or plain text; falls back to <see cref="Name"/>.
    /// </summary>
    [DataField]
    public string? DisplayName;

    /// <summary>
    ///     Per-effect-tick strength for smothering fire and diluting exposed acid. CM uses 0 to 10.
    /// </summary>
    [DataField]
    public int FireSmotheringStrength;

    /// <summary>
    ///     Acid lifetime and damage reduction applied per fire smothering strength point.
    /// </summary>
    [DataField]
    public float AcidDilutionPerFireSmotheringStrength = 0.1f;

    [DataField]
    public bool CleansDecals = true;

    /// <summary>
    ///     Damage applied every second to exposed living mobs. Weather prototypes can also carry
    ///     a <c>WeatherHazard</c>, which works for admin-set weather too; use one or the other.
    /// </summary>
    [DataField]
    public DamageSpecifier ExposureDamage = new();

    /// <summary>
    ///     Extra exposure damage multiplier for xenos.
    /// </summary>
    [DataField]
    public float XenoExposureDamageMultiplier = 3f;

    [DataField]
    public LocId? EffectMessage;

    /// <summary>
    ///     Chance per effect tick before the per-mob popup cooldown applies.
    /// </summary>
    [DataField]
    public float EffectMessageChance = 1f / 30f;

    [DataField]
    public CMUWeatherWarningMode WarningMode = CMUWeatherWarningMode.Default;

    /// <summary>
    ///     Sound played to the whole z-network when the warning goes out, or when siren-only weather finds no sirens.
    /// </summary>
    [DataField]
    public SoundSpecifier? WarningSound;

    /// <summary>
    ///     Lighter weather the storm grows out of, and fades back into, over <see cref="BuildUpTime"/> each.
    /// </summary>
    [DataField]
    public EntProtoId<WeatherStatusEffectComponent>? BuildUpWeather;

    [DataField]
    public TimeSpan BuildUpTime;

    /// <summary>
    ///     Chance each second that lightning strikes the ground near someone exposed.
    /// </summary>
    [DataField]
    public float StrikeChance;

    /// <summary>
    ///     Which part of the storm this far into the event is. A storm too short for its build-up and fade
    ///     is all build-up, then fade.
    /// </summary>
    public CMUWeatherPhase GetPhase(TimeSpan elapsed)
    {
        var buildUp = BuildUpWeather == null ? TimeSpan.Zero : BuildUpTime;
        if (Duration <= TimeSpan.Zero)
            return elapsed < buildUp ? CMUWeatherPhase.BuildUp : CMUWeatherPhase.Full;

        if (elapsed >= Duration - buildUp && buildUp > TimeSpan.Zero)
            return CMUWeatherPhase.Fade;

        return elapsed < buildUp ? CMUWeatherPhase.BuildUp : CMUWeatherPhase.Full;
    }

    /// <summary>
    ///     A copy for an admin-forced event, so admin edits never touch the map's own list.
    /// </summary>
    public CMUWeatherEvent Clone()
    {
        var copy = (CMUWeatherEvent) MemberwiseClone();
        copy.LightningEffects = new List<string>(LightningEffects);
        copy.ExposureDamage = new DamageSpecifier(ExposureDamage);
        return copy;
    }
}

[RegisterComponent]
[Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherDilutedAcidComponent : Component
{
    /// <summary>
    ///     Last event sequence that diluted this acid, so it is not scaled again every effect tick.
    /// </summary>
    [DataField]
    public int LastWeatherSequence;
}

/// <summary>
///     Per-mob cooldown for random weather flavour popups.
/// </summary>
[RegisterComponent]
[Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherEffectPopupCooldownComponent : Component
{
    [ViewVariables]
    public TimeSpan NextPopupAt;
}

[Serializable, NetSerializable]
public enum CMUWeatherCycleState : byte
{
    Idle,
    Warning,
    Running,
    Cooldown,
}

/// <summary>
///     The parts of a storm. Lightning, acid and damage only happen while it is <see cref="Full"/>.
/// </summary>
public enum CMUWeatherPhase : byte
{
    BuildUp,
    Full,
    Fade,
}

[Serializable, NetSerializable]
public enum CMUWeatherWarningMode : byte
{
    /// <summary>
    ///     Faction announcements (and the warning sound, if set).
    /// </summary>
    Default,

    /// <summary>
    ///     Only the map's sirens. Falls back to announcements on maps with no sirens.
    /// </summary>
    SirenOnly,

    /// <summary>
    ///     The map's sirens as well as the announcements.
    /// </summary>
    SirenAndAnnouncement,

    None,
}

/// <summary>
///     Raised when a cycle's weather starts. <see cref="AdminForced"/> marks events an admin started.
/// </summary>
[ByRefEvent]
public readonly record struct CMUWeatherStartedEvent(
    EntityUid Cycle,
    MapId MapId,
    string Name,
    TimeSpan? Duration,
    bool AdminForced);

[ByRefEvent]
public readonly record struct CMUWeatherEndedEvent(
    EntityUid Cycle,
    MapId MapId,
    string Name,
    TimeSpan Elapsed,
    bool AdminForced);

/// <summary>
///     Raised when a warning goes out, by siren or announcement.
/// </summary>
[ByRefEvent]
public readonly record struct CMUWeatherWarningEvent(MapId MapId, string WeatherName);
