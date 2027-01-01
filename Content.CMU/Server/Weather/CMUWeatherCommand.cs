using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.CMU14.Weather;
using Content.Shared.Database;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     The one weather admin command. With no arguments it opens the weather panel; otherwise it runs a subcommand
///     on a map. Weather always covers the map's whole z-network.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class CMUWeatherCommand : LocalizedEntityCommands
{
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private CMUWeatherSystem _weather = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly string[] Subcommands =
        ["panel", "status", "start", "end", "roll", "pause", "resume", "set", "clear", "siren", "addcycle"];

    public override string Command => "cmuweather";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var action = args.Length == 0 ? "panel" : args[0].ToLowerInvariant();
        if (action == "panel")
        {
            if (shell.Player is not { } player)
            {
                shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
                return;
            }

            _euis.OpenEui(new CMUWeatherPanelEui(), player);
            return;
        }

        if (!Subcommands.Contains(action))
        {
            shell.WriteError(Loc.GetString("cmd-cmuweather-unknown-action", ("action", args[0])));
            return;
        }

        if (args.Length < 2)
        {
            shell.WriteError(Loc.GetString("cmd-cmuweather-missing-map"));
            return;
        }

        if (!TryParseMap(shell, args[1], out var mapId, out var mapUid))
            return;

        switch (action)
        {
            case "set":
            case "clear":
                SetWeather(shell, action, mapId, mapUid, args);
                return;
            case "addcycle":
                var added = _weather.EnsureCycle(mapUid);
                Log(shell, $"made sure map {mapId} has a weather cycle ({EntityManager.ToPrettyString(added.Owner):cycle})");
                shell.WriteLine(Loc.GetString("cmu-weather-panel-cycle-added", ("map", mapId)));
                return;
        }

        if (!_weather.TryGetCycle(mapId, out var cycle))
        {
            shell.WriteError(Loc.GetString("cmu-weather-command-no-cycle", ("map", mapId)));
            return;
        }

        switch (action)
        {
            case "status":
                shell.WriteLine(_weather.GetWeatherStatus(cycle));
                return;
            case "start":
                StartEvent(shell, cycle, mapId, args);
                return;
            case "end":
                if (!_weather.TryEndWeather(cycle, out var endMessage))
                {
                    shell.WriteError(endMessage);
                    return;
                }

                Log(shell, $"ended the weather on map {mapId}");
                shell.WriteLine(endMessage);
                return;
            case "roll":
                if (!_weather.TryRollNow(cycle, out var rollMessage))
                {
                    shell.WriteError(rollMessage);
                    return;
                }

                Log(shell, $"rolled the weather cycle on map {mapId}");
                shell.WriteLine(rollMessage);
                return;
            case "pause":
            case "resume":
                var paused = action == "pause";
                _weather.SetPaused(cycle, paused);
                Log(shell, $"{(paused ? "paused" : "resumed")} the weather cycle on map {mapId}");
                shell.WriteLine(Loc.GetString(paused ? "cmd-cmuweather-paused" : "cmd-cmuweather-resumed", ("map", mapId)));
                return;
            case "siren":
                var count = _weather.TestSirens(cycle);
                Log(shell, $"tested the weather sirens on map {mapId} ({count} sounded)");
                shell.WriteLine(Loc.GetString("cmu-weather-panel-sirens-tested", ("count", count)));
                return;
        }
    }

    private void StartEvent(IConsoleShell shell, Entity<CMUWeatherCycleComponent> cycle, MapId mapId, string[] args)
    {
        if (args.Length < 3 || !int.TryParse(args[2], out var index))
        {
            shell.WriteError(Loc.GetString("cmu-weather-command-event-index-integer"));
            return;
        }

        // A trailing "now" skips the warning.
        var skipWarning = args.Length > 3 && string.Equals(args[3], "now", StringComparison.OrdinalIgnoreCase);
        if (!_weather.TryStartWeatherEvent(cycle, index, skipWarning, out var message))
        {
            shell.WriteError(message);
            return;
        }

        Log(shell, $"started weather event {index} ({cycle.Comp.WeatherEvents[index].Name}) on map {mapId}{(skipWarning ? " without a warning" : "")}");
        shell.WriteLine(message);
    }

    private void SetWeather(IConsoleShell shell, string action, MapId mapId, EntityUid mapUid, string[] args)
    {
        string? weather = null;
        TimeSpan? duration = null;
        if (action == "set")
        {
            if (args.Length < 3)
            {
                shell.WriteError(Loc.GetString("cmd-cmuweather-missing-weather"));
                return;
            }

            weather = args[2];
        }

        if (weather != null && args.Length > 3)
        {
            if (!int.TryParse(args[3], out var seconds) || seconds <= 0)
            {
                shell.WriteError(Loc.GetString("cmd-cmuweather-bad-duration"));
                return;
            }

            duration = TimeSpan.FromSeconds(seconds);
        }

        if (!_weather.TrySetPlainWeather(mapUid, weather, duration, out var message))
        {
            shell.WriteError(message);
            return;
        }

        var length = duration is { } time ? CMUWeatherSystem.FormatWeatherDuration(time) : "until cleared";
        Log(shell, weather != null
            ? $"set the weather on map {mapId} and its z-network to {weather} ({length})"
            : $"cleared the weather on map {mapId} and its z-network");
        shell.WriteLine(message);
    }

    private bool TryParseMap(IConsoleShell shell, string arg, out MapId mapId, out EntityUid mapUid)
    {
        mapId = default;
        mapUid = default;
        if (!int.TryParse(arg, out var mapInt))
        {
            shell.WriteError(Loc.GetString("cmu-weather-command-map-id-integer"));
            return false;
        }

        mapId = new MapId(mapInt);
        if (!_map.TryGetMap(mapId, out var uid))
        {
            shell.WriteError(Loc.GetString("cmu-weather-command-map-does-not-exist", ("map", mapId)));
            return false;
        }

        mapUid = uid.Value;
        return true;
    }

    private void Log(IConsoleShell shell, string action)
    {
        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium, $"{shell.Player:actor} {action} with cmuweather");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHintOptions(Subcommands, Loc.GetString("cmd-cmuweather-hint-action"));

        var action = args[0].ToLowerInvariant();
        if (args.Length == 2 && action != "panel")
            return CompletionResult.FromHintOptions(CompletionHelper.MapIds(EntityManager), Loc.GetString("cmd-cmuweather-hint-map"));

        if (args.Length == 3)
        {
            switch (action)
            {
                case "start":
                    if (!int.TryParse(args[1], out var mapInt) || !_weather.TryGetCycle(new MapId(mapInt), out var cycle))
                        return CompletionResult.FromHint(Loc.GetString("cmd-cmuweather-hint-event"));

                    // Each option shows the event behind the index.
                    var events = cycle.Comp.WeatherEvents.Select((weatherEvent, i) => new CompletionOption(i.ToString(),
                        $"{_weather.GetEventDisplayName(weatherEvent)} - {CMUWeatherSystem.FormatWeatherDuration(weatherEvent.Duration)}"));
                    return CompletionResult.FromHintOptions(events, Loc.GetString("cmd-cmuweather-hint-event"));
                case "set":
                    var weather = _weather.GetWeatherPrototypes().Select(p => new CompletionOption(p.ID, p.Name));
                    return CompletionResult.FromHintOptions(weather, Loc.GetString("cmd-cmuweather-hint-weather"));
            }
        }

        if (args.Length == 4)
        {
            if (action == "start")
                return CompletionResult.FromHint(Loc.GetString("cmd-cmuweather-hint-now"));
            if (action == "set")
                return CompletionResult.FromHint(Loc.GetString("cmd-cmuweather-hint-duration"));
        }

        return CompletionResult.Empty;
    }
}
