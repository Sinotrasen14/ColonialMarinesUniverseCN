using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     What the weather panel and the <c>cmuweather</c> command can do to a cycle.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    /// <summary>
    ///     Queues one of the cycle's own events. <paramref name="skipWarning"/> starts it straight away.
    /// </summary>
    public bool TryStartWeatherEvent(Entity<CMUWeatherCycleComponent> ent, int eventIndex, bool skipWarning, out string message)
    {
        if (eventIndex < 0 || eventIndex >= ent.Comp.WeatherEvents.Count)
        {
            message = Loc.GetString("cmu-weather-command-index-out-of-range", ("index", eventIndex));
            return false;
        }

        return TryStartWeatherEvent(ent, ent.Comp.WeatherEvents[eventIndex].Clone(), skipWarning, out message);
    }

    /// <summary>
    ///     Queues an event that does not need to be in the cycle's list, such as one built in the admin panel.
    /// </summary>
    public bool TryStartWeatherEvent(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent, bool skipWarning, out string message)
    {
        if (IsActive(ent, out message))
            return false;

        if (!IsWeather(weatherEvent.WeatherType))
        {
            message = Loc.GetString("cmu-weather-admin-unknown-weather", ("weather", weatherEvent.WeatherType.Id));
            return false;
        }

        StartWarning(ent, null, weatherEvent, skipWarning, true);
        message = Loc.GetString("cmu-weather-command-started", ("weather", GetEventDisplayName(weatherEvent)), ("map", Transform(ent).MapID));
        return true;
    }

    public bool TryEndWeather(Entity<CMUWeatherCycleComponent> ent, out string message)
    {
        var mapId = Transform(ent).MapID;
        if (!IsActive(ent, out _))
        {
            message = Loc.GetString("cmu-weather-command-no-active", ("map", mapId));
            return false;
        }

        EndWeather(ent);
        message = Loc.GetString("cmu-weather-command-ended", ("map", mapId));
        return true;
    }

    /// <summary>
    ///     Makes the cycle roll on its next tick, skipping any cooldown.
    ///     Fails while weather is active, or when the cycle is paused or has nothing to roll.
    /// </summary>
    public bool TryRollNow(Entity<CMUWeatherCycleComponent> ent, out string message)
    {
        if (IsActive(ent, out message))
            return false;

        if (ent.Comp.CyclePaused || ent.Comp.WeatherEvents.Count == 0)
        {
            message = Loc.GetString("cmu-weather-panel-roll-blocked");
            return false;
        }

        ent.Comp.State = CMUWeatherCycleState.Idle;
        ent.Comp.CheckCooldown = TimeSpan.Zero;
        message = Loc.GetString("cmu-weather-panel-rolled");
        return true;
    }

    /// <summary>
    ///     Whether weather is running or on its way, with the message that says so.
    /// </summary>
    private bool IsActive(Entity<CMUWeatherCycleComponent> ent, out string message)
    {
        message = Loc.GetString("cmu-weather-command-already-active", ("state", ent.Comp.State), ("map", Transform(ent).MapID));
        return ent.Comp.State is CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running;
    }

    /// <summary>
    ///     Sets plain weather on a map's whole z-network, outside the cycle. A null weather clears it.
    /// </summary>
    public bool TrySetPlainWeather(EntityUid map, string? weather, TimeSpan? duration, out string message)
    {
        if (weather == null)
        {
            SetNetworkWeather(map, null, null);
            message = Loc.GetString("cmu-weather-panel-direct-cleared");
            return true;
        }

        if (!IsWeather(weather))
        {
            message = Loc.GetString("cmu-weather-admin-unknown-weather", ("weather", weather));
            return false;
        }

        if (!SetNetworkWeather(map, new EntProtoId(weather), duration))
        {
            message = Loc.GetString("cmd-cmuweather-set-failed", ("map", Transform(map).MapID));
            return false;
        }

        message = Loc.GetString("cmu-weather-panel-direct-set", ("weather", weather));
        return true;
    }

    public void SetPaused(Entity<CMUWeatherCycleComponent> ent, bool paused)
    {
        ent.Comp.CyclePaused = paused;
    }

    public void SetCycleSettings(
        Entity<CMUWeatherCycleComponent> ent,
        bool paused,
        TimeSpan warnTime,
        TimeSpan minTimeBetweenEvents,
        TimeSpan minTimeBetweenChecks,
        TimeSpan minCheckVariance,
        float startChance)
    {
        ent.Comp.CyclePaused = paused;
        ent.Comp.WarnTime = Max(warnTime, TimeSpan.Zero);
        ent.Comp.MinTimeBetweenEvents = Max(minTimeBetweenEvents, TimeSpan.Zero);
        ent.Comp.MinTimeBetweenChecks = Max(minTimeBetweenChecks, TimeSpan.Zero);
        ent.Comp.MinCheckVariance = Max(minCheckVariance, TimeSpan.Zero);
        ent.Comp.StartChance = float.IsNaN(startChance) ? 0 : Math.Clamp(startChance, 0, 1);

        // Shorten a pending wait that is now longer than the new settings allow.
        if (ent.Comp.State == CMUWeatherCycleState.Cooldown && ent.Comp.CheckCooldown > ent.Comp.MinTimeBetweenEvents)
            ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents;

        static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
    }

    public void SetFirstDropComplete(Entity<CMUWeatherCycleComponent> ent, bool complete)
    {
        ent.Comp.FirstDropComplete = complete;
    }

    /// <summary>
    ///     Sounds every siren on the cycle's z-network. Returns how many sounded.
    /// </summary>
    public int TestSirens(Entity<CMUWeatherCycleComponent> ent)
    {
        return PlayWeatherSirens(GetCycleMapIds(ent));
    }

    /// <summary>
    ///     Adds an empty cycle to a map, so admins can run weather on maps that shipped without one.
    ///     Floors of a z-network share their ground map's cycle.
    /// </summary>
    public Entity<CMUWeatherCycleComponent> EnsureCycle(EntityUid mapUid)
    {
        if (TryGetCycle(Transform(mapUid).MapID, out var existing))
            return existing;

        var cycle = EnsureComp<CMUWeatherCycleComponent>(mapUid);
        // An empty cycle must not roll on its own; admins start its weather.
        cycle.CyclePaused = cycle.WeatherEvents.Count == 0;
        return (mapUid, cycle);
    }

    public string GetWeatherStatus(Entity<CMUWeatherCycleComponent> ent)
    {
        var status = Loc.GetString("cmu-weather-command-status",
            ("map", Transform(ent).MapID),
            ("state", ent.Comp.State));

        if (TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            var left = ent.Comp.State == CMUWeatherCycleState.Warning
                ? ent.Comp.WarningRemaining
                : ent.Comp.EventRemaining;
            status = Loc.GetString("cmu-weather-command-status-event",
                ("status", status),
                ("weather", GetEventDisplayName(weatherEvent)),
                ("time", FormatWeatherDuration(left)));
        }

        return Loc.GetString(ent.Comp.FirstDropComplete
                ? "cmu-weather-command-status-first-drop-complete"
                : "cmu-weather-command-status-waiting-first-drop",
            ("status", status));
    }

    public static string FormatWeatherDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
            return Robust.Shared.Localization.Loc.GetString("cmu-weather-admin-permanent");

        var totalSeconds = (int) Math.Ceiling(duration.TotalSeconds);
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;

        if (minutes > 0 && seconds > 0)
            return $"{minutes}m {seconds}s";

        return minutes > 0 ? $"{minutes}m" : $"{seconds}s";
    }
}
