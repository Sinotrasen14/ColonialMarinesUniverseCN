using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Xenonids.Acid;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     The weather cycle, on top of the status-effect weather.
///     A cycle runs idle -> warning -> running -> cooldown. It lives on the ground map of a z-network
///     (see <c>CMUZLevelWeatherSystem</c>) and its weather, warnings, sirens and effects cover every floor.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    private static readonly TimeSpan WeatherEffectInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WeatherCleanInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WeatherEffectMessageMinDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WeatherEffectMessageMaxDelay = TimeSpan.FromSeconds(120);

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private void InitializeCycle()
    {
        SubscribeLocalEvent<CMUWeatherCycleComponent, ComponentShutdown>(OnCycleShutdown);
        SubscribeLocalEvent<DropshipLandedOnPlanetEvent>(OnDropshipLandedOnPlanet);
        SubscribeLocalEvent<TimedCorrodingComponent, ComponentShutdown>(OnAcidRemoved);
        SubscribeLocalEvent<DamageableCorrodingComponent, ComponentShutdown>(OnAcidRemoved);
    }

    private void OnDropshipLandedOnPlanet(ref DropshipLandedOnPlanetEvent ev)
    {
        var mapId = Transform(ev.Dropship.Owner).MapID;
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (_zLevels.IsSameZNetwork(mapId, Transform(uid).MapID))
                cycle.FirstDropComplete = true;
        }
    }

    private void UpdateCycles(float frameTime)
    {
        var delta = TimeSpan.FromSeconds(frameTime);
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            switch (cycle.State)
            {
                case CMUWeatherCycleState.Idle:
                    UpdateIdle((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Warning:
                    UpdateWarning((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Running:
                    UpdateRunning((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Cooldown:
                    UpdateCooldown((uid, cycle), delta);
                    break;
            }
        }
    }

    private void UpdateIdle(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // A held cycle, or one with nothing to roll, waits for an admin.
        if (ent.Comp.CyclePaused || ent.Comp.WeatherEvents.Count == 0)
            return;

        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        if (!_random.Prob(Math.Clamp(ent.Comp.StartChance, 0, 1)))
        {
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            return;
        }

        StartWarning(ent, _random.Next(ent.Comp.WeatherEvents.Count), null, false, false);
    }

    private void UpdateWarning(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // The warning gives sirens and announcements time to play before the weather starts.
        ent.Comp.WarningRemaining -= delta;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero)
            return;

        StartWeather(ent);
    }

    private void UpdateRunning(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            EndWeather(ent);
            return;
        }

        if (weatherEvent.Duration > TimeSpan.Zero)
        {
            ent.Comp.EventRemaining -= delta;
            if (ent.Comp.EventRemaining <= TimeSpan.Zero)
            {
                EndWeather(ent);
                return;
            }
        }

        ent.Comp.EventElapsed += delta;
        var phase = weatherEvent.GetPhase(ent.Comp.EventElapsed);
        if (phase != ent.Comp.Phase)
            SetPhase(ent, weatherEvent, phase);

        ent.Comp.LightningCooldown -= delta;
        if (phase == CMUWeatherPhase.Full && ent.Comp.LightningCooldown <= TimeSpan.Zero)
        {
            HandleLightning(ent, weatherEvent);
            ent.Comp.LightningCooldown = weatherEvent.LightningCooldownDuration;
        }

        UpdateWeatherWork(ent, weatherEvent, delta);
    }

    private void UpdateCooldown(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Cooldown keeps random weather from restarting right after an event ends.
        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        ent.Comp.State = CMUWeatherCycleState.Idle;
        ent.Comp.CheckCooldown = TimeSpan.Zero;
    }

    private void StartWarning(
        Entity<CMUWeatherCycleComponent> ent,
        int? eventIndex,
        CMUWeatherEvent? forcedEvent,
        bool skipWarning,
        bool adminForced)
    {
        ent.Comp.CurrentEventIndex = eventIndex;
        ent.Comp.ForcedEvent = forcedEvent;
        ent.Comp.AdminForcedEvent = adminForced;
        ent.Comp.WarningRemaining = skipWarning ? TimeSpan.Zero : ent.Comp.WarnTime;
        ent.Comp.State = CMUWeatherCycleState.Warning;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero && TryGetCurrentEvent(ent.Comp, out var weatherEvent))
            SendWeatherWarning(ent, weatherEvent);

        if (ent.Comp.WarningRemaining <= TimeSpan.Zero)
            StartWeather(ent);
    }

    /// <summary>
    ///     Puts the phase's weather on the network. Weather fades in and out by itself, so the phases blend.
    /// </summary>
    private void SetPhase(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent, CMUWeatherPhase phase)
    {
        ent.Comp.Phase = phase;
        EntProtoId? weather = phase switch
        {
            CMUWeatherPhase.BuildUp or CMUWeatherPhase.Fade when weatherEvent.BuildUpWeather is { } light => light.Id,
            _ => weatherEvent.WeatherType.Id,
        };

        // Only the event's last weather is given its end, so it fades out on time. The next phase ends the others.
        var last = weatherEvent.Duration > TimeSpan.Zero &&
                   weatherEvent.GetPhase(weatherEvent.Duration - TimeSpan.FromTicks(1)) == phase;
        SetNetworkWeather(ent, weather, last ? weatherEvent.Duration - ent.Comp.EventElapsed : null);
    }

    private void StartWeather(Entity<CMUWeatherCycleComponent> ent)
    {
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent) ||
            !IsWeather(weatherEvent.WeatherType) ||
            weatherEvent.BuildUpWeather is { } buildUp && !IsWeather(buildUp))
        {
            if (weatherEvent != null)
                Log.Error($"{weatherEvent.WeatherType} or its build-up {weatherEvent.BuildUpWeather} is not a weather prototype, on {ToPrettyString(ent)}.");

            ent.Comp.State = CMUWeatherCycleState.Idle;
            ent.Comp.CurrentEventIndex = null;
            ent.Comp.ForcedEvent = null;
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            return;
        }

        var duration = weatherEvent.Duration > TimeSpan.Zero ? weatherEvent.Duration : (TimeSpan?) null;
        ent.Comp.State = CMUWeatherCycleState.Running;
        ent.Comp.EventRemaining = weatherEvent.Duration;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        // One-shot interactions such as acid dilution key off this so they don't shrink every tick.
        ent.Comp.EventSequence++;
        ent.Comp.EventElapsed = TimeSpan.Zero;
        SetPhase(ent, weatherEvent, weatherEvent.GetPhase(TimeSpan.Zero));

        var ev = new CMUWeatherStartedEvent(ent,
            Transform(ent).MapID,
            GetEventDisplayName(weatherEvent),
            duration,
            ent.Comp.AdminForcedEvent);
        RaiseLocalEvent(ref ev);
    }

    private void EndWeather(Entity<CMUWeatherCycleComponent> ent)
    {
        _weatherWork.Remove(ent);
        var hasEvent = TryGetCurrentEvent(ent.Comp, out var weatherEvent);
        var running = ent.Comp.State == CMUWeatherCycleState.Running;
        var adminForced = ent.Comp.AdminForcedEvent;

        // A warning that never started its weather has nothing to clear.
        if (running)
            SetNetworkWeather(ent, null, null);

        ent.Comp.State = CMUWeatherCycleState.Cooldown;
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents;
        ent.Comp.WarningRemaining = TimeSpan.Zero;
        ent.Comp.EventRemaining = TimeSpan.Zero;

        if (hasEvent && running)
        {
            var ev = new CMUWeatherEndedEvent(ent, Transform(ent).MapID, GetEventDisplayName(weatherEvent!), ent.Comp.EventElapsed, adminForced);
            RaiseLocalEvent(ref ev);
        }
    }

    private TimeSpan GetCheckDelay(CMUWeatherCycleComponent cycle)
    {
        var delay = cycle.MinTimeBetweenChecks;
        if (cycle.MinCheckVariance > TimeSpan.Zero)
            delay += _random.Next(cycle.MinCheckVariance) - TimeSpan.FromTicks(cycle.MinCheckVariance.Ticks / 2);

        return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
    }

    /// <summary>
    ///     The cycle that runs this map, from any floor of its z-network.
    /// </summary>
    public bool TryGetCycle(MapId mapId, out Entity<CMUWeatherCycleComponent> cycle)
    {
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var comp))
        {
            if (!_zLevels.IsSameZNetwork(mapId, Transform(uid).MapID))
                continue;

            cycle = (uid, comp);
            return true;
        }

        cycle = default;
        return false;
    }

    public bool TryGetCurrentEvent(CMUWeatherCycleComponent cycle, [NotNullWhen(true)] out CMUWeatherEvent? weatherEvent)
    {
        weatherEvent = null;
        if (cycle.ForcedEvent != null)
        {
            weatherEvent = cycle.ForcedEvent;
            return true;
        }

        if (cycle.CurrentEventIndex is not { } index || index < 0 || index >= cycle.WeatherEvents.Count)
            return false;

        weatherEvent = cycle.WeatherEvents[index];
        return true;
    }

    public string GetEventDisplayName(CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.DisplayName == null)
            return weatherEvent.Name;

        return Loc.TryGetString(weatherEvent.DisplayName, out var localized)
            ? localized
            : weatherEvent.DisplayName;
    }
}
