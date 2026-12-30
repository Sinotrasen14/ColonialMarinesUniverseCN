using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.CMU14.Weather;
using Content.Shared.Database;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     Admin chat notices and admin logs for every weather warning, and every weather event that starts or ends,
///     whether the cycle rolled it or an admin forced it.
/// </summary>
public sealed partial class CMUWeatherAdminSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CMUWeatherStartedEvent>(OnWeatherStarted);
        SubscribeLocalEvent<CMUWeatherEndedEvent>(OnWeatherEnded);
        SubscribeLocalEvent<CMUWeatherWarningEvent>(OnWeatherWarning);
    }

    private void OnWeatherWarning(ref CMUWeatherWarningEvent ev)
    {
        _adminLog.Add(LogType.CMUWeather, LogImpact.Low,
            $"Weather warning for {ev.WeatherName} sent on map {ev.MapId}");
    }

    private void OnWeatherStarted(ref CMUWeatherStartedEvent ev)
    {
        var length = CMUWeatherSystem.FormatWeatherDuration(ev.Duration ?? TimeSpan.Zero);
        _chat.SendAdminAnnouncement(Loc.GetString("cmu-weather-admin-started",
            ("forced", ev.AdminForced ? "yes" : "no"),
            ("weather", ev.Name),
            ("map", ev.MapId),
            ("duration", length)));
        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium,
            $"{(ev.AdminForced ? "Admin-forced weather" : "Weather")} {ev.Name} started on map {ev.MapId} ({ToPrettyString(ev.Cycle):cycle}), lasting {length}");
    }

    private void OnWeatherEnded(ref CMUWeatherEndedEvent ev)
    {
        _chat.SendAdminAnnouncement(Loc.GetString("cmu-weather-admin-ended",
            ("forced", ev.AdminForced ? "yes" : "no"),
            ("weather", ev.Name),
            ("map", ev.MapId),
            ("seconds", (int) ev.Elapsed.TotalSeconds)));

        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium,
            $"{(ev.AdminForced ? "Admin-forced weather" : "Weather")} {ev.Name} ended on map {ev.MapId} ({ToPrettyString(ev.Cycle):cycle})");
    }
}
