using System.Globalization;
using System.Linq;
using Content.Client.Eui;
using Content.Shared.CMU14.Weather;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Eui;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Weather;

public sealed class CMUWeatherPanelEui : BaseEui
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly CMUWeatherPanelWindow _window = new();
    private readonly List<string> _weatherIds = new();
    private readonly List<string> _damageTypes = new();

    private CMUWeatherPanelState? _state;
    private NetEntity? _settingsLoadedFor;
    private bool _applying;
    private int? _selectedEvent;

    public CMUWeatherPanelEui()
    {
        IoCManager.InjectDependencies(this);

        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnRefreshTick += () => SendMessage(new CMUWeatherPanelRefresh());
        _window.Refresh.OnPressed += _ => SendMessage(new CMUWeatherPanelRefresh());
        _window.AddCycle.OnPressed += _ => SendMessage(new CMUWeatherPanelAddCycle());

        _window.Maps.OnItemSelected += args =>
        {
            if (!_applying && _window.Maps[args.ItemIndex].Metadata is NetEntity map)
                SendMessage(new CMUWeatherPanelSelectMap(map));
        };

        _window.End.OnPressed += _ => SendMessage(new CMUWeatherPanelEnd());
        _window.RollNow.OnPressed += _ => SendMessage(new CMUWeatherPanelRollNow());
        _window.FirstDrop.OnToggled += args =>
        {
            if (!_applying)
                SendMessage(new CMUWeatherPanelSetFirstDrop(args.Pressed));
        };
        _window.TestSirens.OnPressed += _ => SendMessage(new CMUWeatherPanelTestSirens());

        _window.Events.OnItemSelected += args =>
        {
            if (_applying)
                return;

            _selectedEvent = _window.Events[args.ItemIndex].Metadata as int?;
            UpdateEventButtons();
        };
        _window.Events.OnItemDeselected += _ =>
        {
            if (_applying)
                return;

            _selectedEvent = null;
            UpdateEventButtons();
        };
        _window.StartEvent.OnPressed += _ => StartSelectedEvent(false);
        _window.StartEventNow.OnPressed += _ => StartSelectedEvent(true);

        _window.StartCustom.OnPressed += _ => StartCustom(false);
        _window.StartCustomNow.OnPressed += _ => StartCustom(true);

        _window.SaveSettings.OnPressed += _ => SaveSettings();

        _window.SetDirect.OnPressed += _ =>
        {
            if (SelectedWeather(_window.DirectWeather) is { } weather)
                SendMessage(new CMUWeatherPanelSetDirect(weather, ParseInt(_window.DirectDuration.Text, 0)));
        };
        _window.ClearDirect.OnPressed += _ => SendMessage(new CMUWeatherPanelSetDirect(null, null));

        FillPrototypeLists();
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
        base.Closed();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not CMUWeatherPanelState snapshot)
            return;

        var previous = _state;
        var newMap = previous?.Selected != snapshot.Selected;
        _state = snapshot;
        _applying = true;

        // The state refreshes every couple of seconds. Rebuilding an unchanged list would only flicker it.
        if (newMap || previous == null || !previous.Maps.SequenceEqual(snapshot.Maps))
            RenderMaps(snapshot);

        var cycle = snapshot.Cycle;
        var hasMap = snapshot.Selected != null;
        _window.AddCycle.Disabled = !hasMap || cycle != null;
        foreach (var button in new[] { _window.End, _window.RollNow, _window.TestSirens, _window.StartCustom, _window.StartCustomNow, _window.SaveSettings })
            button.Disabled = cycle == null;
        _window.FirstDrop.Disabled = cycle == null;
        _window.SetDirect.Disabled = !hasMap;
        _window.ClearDirect.Disabled = !hasMap;

        _window.SetView(DescribeView(snapshot));
        _window.FirstDrop.Pressed = cycle?.FirstDropComplete ?? false;

        if (newMap)
            _selectedEvent = null;
        if (newMap || previous?.Cycle == null || cycle == null || !previous.Cycle.Events.SequenceEqual(cycle.Events))
            RenderEvents(cycle);
        RenderActiveWeather(snapshot);

        // Settings only load when the map changes, so a refresh never wipes what an admin is typing.
        if (cycle != null && _settingsLoadedFor != snapshot.Selected)
        {
            _settingsLoadedFor = snapshot.Selected;
            _window.Paused.Pressed = cycle.Paused;
            _window.WarnSeconds.Text = cycle.WarnSeconds.ToString();
            _window.BetweenEvents.Text = cycle.MinSecondsBetweenEvents.ToString();
            _window.BetweenChecks.Text = cycle.MinSecondsBetweenChecks.ToString();
            _window.CheckVariance.Text = cycle.CheckVarianceSeconds.ToString();
            _window.StartChance.Text = cycle.StartChance.ToString(CultureInfo.InvariantCulture);
        }
        else if (cycle == null)
        {
            _settingsLoadedFor = null;
        }

        _window.Log(snapshot.Feedback);
        _applying = false;
        UpdateEventButtons();
    }

    private CMUWeatherPanelWindow.PanelView DescribeView(CMUWeatherPanelState state)
    {
        if (state.Selected is not { } selected)
            return CMUWeatherPanelWindow.PanelView.Empty with { Notice = Loc.GetString("cmu-weather-panel-no-map") };

        var map = state.Maps.FirstOrDefault(m => m.Map == selected);
        var subheading = map == null
            ? string.Empty
            : Loc.GetString("cmu-weather-panel-subheading", ("id", map.MapId), ("name", map.Name), ("floors", map.Floors));

        if (state.Cycle is not { } cycle)
        {
            return CMUWeatherPanelWindow.PanelView.Empty with
            {
                Subheading = subheading,
                Notice = Loc.GetString("cmu-weather-panel-no-cycle"),
            };
        }

        var timed = cycle.State is CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running;
        return new CMUWeatherPanelWindow.PanelView(
            subheading,
            cycle.State,
            cycle.CurrentEvent ?? Loc.GetString("cmu-weather-panel-none"),
            timed ? CMUWeatherSystem.FormatWeatherDuration(TimeSpan.FromSeconds(cycle.SecondsLeft)) : "-",
            cycle.Sirens.ToString(),
            cycle.Paused,
            cycle.FirstDropComplete,
            Loc.GetString("cmu-weather-panel-events-count", ("count", cycle.Events.Count)));
    }

    private void RenderMaps(CMUWeatherPanelState state)
    {
        _window.Maps.Clear();
        foreach (var map in state.Maps)
        {
            var text = Loc.GetString("cmu-weather-panel-map-entry",
                ("id", map.MapId),
                ("name", map.Name),
                ("floors", map.Floors),
                ("cycle", map.HasCycle ? "yes" : "no"));
            var item = _window.Maps.AddItem(text, metadata: map.Map);
            // Admin-named maps can still be longer than the list is wide.
            item.TooltipText = text;
            item.Selected = map.Map == state.Selected;
        }
    }

    private void RenderEvents(CMUWeatherPanelCycle? cycle)
    {
        _window.Events.Clear();
        if (cycle == null)
        {
            _selectedEvent = null;
            return;
        }

        if (_selectedEvent >= cycle.Events.Count)
            _selectedEvent = null;

        for (var i = 0; i < cycle.Events.Count; i++)
        {
            var e = cycle.Events[i];
            var text = Loc.GetString("cmu-weather-panel-event-entry",
                ("index", i),
                ("name", e.Name),
                ("weather", e.Weather),
                ("duration", CMUWeatherSystem.FormatWeatherDuration(TimeSpan.FromSeconds(e.DurationSeconds))),
                ("warning", e.WarningMode.ToString()),
                ("damaging", e.Damaging ? "yes" : "no"));
            var item = _window.Events.AddItem(text, metadata: i);
            item.Selected = i == _selectedEvent;
        }
    }

    private void RenderActiveWeather(CMUWeatherPanelState state)
    {
        if (state.ActiveWeather.Count == 0)
        {
            _window.ActiveWeather.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("cmu-weather-panel-none")));
            return;
        }

        var lines = state.ActiveWeather.Select(w => w.SecondsLeft is { } seconds
            ? $"{w.Weather} ({CMUWeatherSystem.FormatWeatherDuration(TimeSpan.FromSeconds(seconds))})"
            : $"{w.Weather} ({Loc.GetString("cmu-weather-admin-permanent")})");
        _window.ActiveWeather.SetMessage(FormattedMessage.FromUnformatted(string.Join('\n', lines)));
    }

    private void UpdateEventButtons()
    {
        var disabled = _state?.Cycle == null || _selectedEvent == null;
        _window.StartEvent.Disabled = disabled;
        _window.StartEventNow.Disabled = disabled;
    }

    private void StartSelectedEvent(bool now)
    {
        if (_selectedEvent is { } index)
            SendMessage(new CMUWeatherPanelStartEvent(index, now));
    }

    private void StartCustom(bool now)
    {
        if (SelectedWeather(_window.CustomWeather) is not { } weather)
            return;

        var damageType = _window.CustomDamageType.SelectedId is var id && id >= 0 && id < _damageTypes.Count
            ? _damageTypes[id]
            : null;

        SendMessage(new CMUWeatherPanelStartCustom(new CMUWeatherPanelCustomEvent(
                weather,
                _window.CustomName.Text,
                ParseInt(_window.CustomDuration.Text, 0),
                (CMUWeatherWarningMode) _window.CustomWarning.SelectedId,
                ParseFloat(_window.CustomLightning.Text, 0),
                ParseInt(_window.CustomSmothering.Text, 0),
                _window.CustomCleans.Pressed,
                damageType,
                ParseFloat(_window.CustomDamage.Text, 0),
                ParseFloat(_window.CustomXenoMultiplier.Text, 3),
                string.IsNullOrWhiteSpace(_window.CustomMessage.Text) ? null : _window.CustomMessage.Text,
                SelectedWeather(_window.CustomBuildUp),
                ParseInt(_window.CustomBuildUpTime.Text, 0),
                ParseFloat(_window.CustomStrikes.Text, 0)),
            now));
    }

    private void SaveSettings()
    {
        if (_state?.Cycle is not { } cycle)
            return;

        SendMessage(new CMUWeatherPanelSaveSettings(
            _window.Paused.Pressed,
            ParseInt(_window.WarnSeconds.Text, cycle.WarnSeconds),
            ParseInt(_window.BetweenEvents.Text, cycle.MinSecondsBetweenEvents),
            ParseInt(_window.BetweenChecks.Text, cycle.MinSecondsBetweenChecks),
            ParseInt(_window.CheckVariance.Text, cycle.CheckVarianceSeconds),
            ParseFloat(_window.StartChance.Text, cycle.StartChance)));
    }

    private string? SelectedWeather(OptionButton option)
    {
        var id = option.SelectedId;
        return id >= 0 && id < _weatherIds.Count ? _weatherIds[id] : null;
    }

    private void FillPrototypeLists()
    {
        _window.CustomBuildUp.AddItem(Loc.GetString("cmu-weather-panel-none"), -1);
        _weatherIds.AddRange(_entities.System<CMUWeatherSystem>().GetWeatherPrototypes().Select(p => p.ID));
        for (var i = 0; i < _weatherIds.Count; i++)
        {
            _window.CustomWeather.AddItem(_weatherIds[i], i);
            _window.CustomBuildUp.AddItem(_weatherIds[i], i);
            _window.DirectWeather.AddItem(_weatherIds[i], i);
        }

        _window.CustomDamageType.AddItem(Loc.GetString("cmu-weather-panel-none"), -1);
        foreach (var type in _prototypes.EnumeratePrototypes<DamageTypePrototype>().OrderBy(t => t.ID))
        {
            _window.CustomDamageType.AddItem(type.ID, _damageTypes.Count);
            _damageTypes.Add(type.ID);
        }

        _window.CustomBuildUp.SelectId(-1);
        _window.CustomDamageType.SelectId(-1);
    }

    private static int ParseInt(string text, int fallback)
    {
        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;
    }

    private static float ParseFloat(string text, float fallback)
    {
        return float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;
    }
}
