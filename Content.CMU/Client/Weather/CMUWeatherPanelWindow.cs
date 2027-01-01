using Content.Client.CMU14.Interface;
using Content.Client.Stylesheets;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Weather;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Weather;

/// <summary>
///     Admin weather panel, drawn as a CRT weather-control terminal. Built in code; <see cref="CMUWeatherPanelEui"/>
///     fills it in and wires it up.
///     <list type="bullet">
///         <item>CRT UI theme: the terminal palette and tube when on, plain dark panels when off. Switching the theme
///         rebuilds the chrome around the same inputs, so nothing being typed is lost.</item>
///         <item>CRT texture on menus: the scanline pass over the whole screen.</item>
///         <item>CRT haze over chat: the same haze over the console log, the panel's own chat-like feed.</item>
///     </list>
/// </summary>
public sealed class CMUWeatherPanelWindow : DefaultWindow
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);
    private const int LogLines = 30;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IStylesheetManager _stylesheets = default!;

    public event Action? OnRefreshTick;

    // These outlive a theme rebuild: the EUI holds them, and they keep whatever an admin has typed.
    public readonly ItemList Maps = new() { VerticalExpand = true, MinWidth = 370 };
    public readonly Button Refresh = new() { Text = Loc.GetString("cmu-weather-panel-refresh") };
    public readonly Button AddCycle = new() { Text = Loc.GetString("cmu-weather-panel-add-cycle") };

    public readonly Button End = new() { Text = Loc.GetString("cmu-weather-panel-end") };
    public readonly Button RollNow = new() { Text = Loc.GetString("cmu-weather-panel-roll-now") };
    public readonly CheckBox FirstDrop = new() { Text = Loc.GetString("cmu-weather-panel-first-drop") };
    public readonly Button TestSirens = new() { Text = Loc.GetString("cmu-weather-panel-test-sirens") };

    public readonly ItemList Events = new() { VerticalExpand = true };
    public readonly Button StartEvent = new() { Text = Loc.GetString("cmu-weather-panel-start"), Disabled = true };
    public readonly Button StartEventNow = new() { Text = Loc.GetString("cmu-weather-panel-start-now"), Disabled = true };

    public readonly OptionButton CustomWeather = new() { HorizontalExpand = true };
    public readonly LineEdit CustomName = new() { HorizontalExpand = true };
    public readonly LineEdit CustomDuration = new() { HorizontalExpand = true, Text = "180" };
    public readonly OptionButton CustomWarning = new() { HorizontalExpand = true };
    public readonly LineEdit CustomLightning = new() { HorizontalExpand = true, Text = "0" };
    public readonly LineEdit CustomSmothering = new() { HorizontalExpand = true, Text = "0" };
    public readonly CheckBox CustomCleans = new() { Text = Loc.GetString("cmu-weather-panel-cleans-decals") };
    public readonly OptionButton CustomDamageType = new() { HorizontalExpand = true };
    public readonly LineEdit CustomDamage = new() { HorizontalExpand = true, Text = "0" };
    public readonly LineEdit CustomXenoMultiplier = new() { HorizontalExpand = true, Text = "3" };
    public readonly LineEdit CustomMessage = new() { HorizontalExpand = true };
    public readonly OptionButton CustomBuildUp = new() { HorizontalExpand = true };
    public readonly LineEdit CustomBuildUpTime = new() { HorizontalExpand = true, Text = "30" };
    public readonly LineEdit CustomStrikes = new() { HorizontalExpand = true, Text = "0" };
    public readonly Button StartCustom = new() { Text = Loc.GetString("cmu-weather-panel-start") };
    public readonly Button StartCustomNow = new() { Text = Loc.GetString("cmu-weather-panel-start-now") };

    public readonly CheckBox Paused = new() { Text = Loc.GetString("cmu-weather-panel-paused") };
    public readonly LineEdit WarnSeconds = new() { HorizontalExpand = true };
    public readonly LineEdit BetweenEvents = new() { HorizontalExpand = true };
    public readonly LineEdit BetweenChecks = new() { HorizontalExpand = true };
    public readonly LineEdit CheckVariance = new() { HorizontalExpand = true };
    public readonly LineEdit StartChance = new() { HorizontalExpand = true };
    public readonly Button SaveSettings = new() { Text = Loc.GetString("cmu-weather-panel-save") };

    public readonly OptionButton DirectWeather = new() { HorizontalExpand = true };
    public readonly LineEdit DirectDuration = new() { HorizontalExpand = true };
    public readonly Button SetDirect = new() { Text = Loc.GetString("cmu-weather-panel-direct-set-button") };
    public readonly Button ClearDirect = new() { Text = Loc.GetString("cmu-weather-panel-direct-clear-button") };
    public readonly RichTextLabel ActiveWeather = new();

    private readonly TabContainer _tabs = new() { HorizontalExpand = true, VerticalExpand = true };
    private readonly RichTextLabel _log = new() { HorizontalExpand = true };
    private readonly List<string> _logLines = new();
    private int _selectedTab;

    // Rebuilt with the chrome.
    private CrtConsoleKit _kit = default!;
    private Label _subheading = default!;
    private PanelContainer _stateTag = default!;
    private Label _stateText = default!;
    private Label _eventValue = default!;
    private Label _timeValue = default!;
    private Label _sirenValue = default!;
    private BoxContainer _flags = default!;
    private Label _footer = default!;
    private CrtScanlineOverlay _logHaze = default!;

    private PanelView _view = PanelView.Empty;
    private TimeSpan _sinceRefresh;

    /// <summary>What the header and readouts show for the picked map.</summary>
    public sealed record PanelView(
        string Subheading,
        CMUWeatherCycleState? State,
        string Event,
        string TimeLeft,
        string Sirens,
        bool Paused,
        bool FirstDropComplete,
        string Notice)
    {
        public static readonly PanelView Empty = new(string.Empty, null, "-", "-", "-", false, false, string.Empty);
    }

    public CMUWeatherPanelWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("cmu-weather-panel-title");
        MinSize = new(1120, 700);
        SetSize = new(1240, 760);

        foreach (var mode in Enum.GetValues<CMUWeatherWarningMode>())
            CustomWarning.AddItem(mode.ToString(), (int) mode);

        foreach (var option in new[] { CustomWarning, CustomWeather, CustomDamageType, CustomBuildUp, DirectWeather })
        {
            var button = option;
            button.OnItemSelected += args => button.SelectId(args.Id);
        }

        _tabs.OnTabChanged += tab => _selectedTab = tab;

        Build();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _stylesheets.CrtThemeChanged += Build;
        _cfg.OnValueChanged(CCVars.CMUCrtMenuEffect, OnEffectOptionChanged);
        _cfg.OnValueChanged(CCVars.CMUChatCrtHaze, OnEffectOptionChanged);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _stylesheets.CrtThemeChanged -= Build;
        _cfg.UnsubValueChanged(CCVars.CMUCrtMenuEffect, OnEffectOptionChanged);
        _cfg.UnsubValueChanged(CCVars.CMUChatCrtHaze, OnEffectOptionChanged);
    }

    /// <summary>Shows the picked map's cycle in the header and readouts.</summary>
    public void SetView(PanelView view)
    {
        _view = view;
        RenderView();
    }

    /// <summary>Adds a line to the console log, unless it repeats the last one.</summary>
    public void Log(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || (_logLines.Count > 0 && _logLines[_logLines.Count - 1].EndsWith(line, StringComparison.Ordinal)))
            return;

        _logLines.Add($"[{DateTime.Now:HH:mm:ss}] {line}");
        if (_logLines.Count > LogLines)
            _logLines.RemoveAt(0);

        RenderLog();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // The panel shows live timers, so ask the server for a fresh state every couple of seconds.
        _sinceRefresh += TimeSpan.FromSeconds(args.DeltaSeconds);
        if (_sinceRefresh < RefreshInterval)
            return;

        _sinceRefresh = TimeSpan.Zero;
        OnRefreshTick?.Invoke();
    }

    private void OnEffectOptionChanged(bool _)
    {
        ApplyEffectOptions();
    }

    private void ApplyEffectOptions()
    {
        _kit.Screen.Visible = _cfg.GetCVar(CCVars.CMUCrtMenuEffect);
        _logHaze.Visible = _cfg.GetCVar(CCVars.CMUChatCrtHaze);
    }

    /// <summary>Builds the terminal chrome around the persistent inputs, in the current theme's palette.</summary>
    private void Build()
    {
        Contents.RemoveAllChildren();
        foreach (var page in new List<Control>(_tabs.Children))
            page.Orphan();

        _kit = new CrtConsoleKit();
        var kit = _kit;

        _stateTag = kit.Tag(out _stateText);
        kit.Root.AddChild(kit.Header(Loc.GetString("cmu-weather-panel-heading"), out _subheading, _stateTag));

        var body = CrtConsoleKit.Row(10);
        body.VerticalExpand = true;
        kit.Root.AddChild(body);

        // Maps
        var mapsPanel = kit.Section(Loc.GetString("cmu-weather-panel-maps"), out var mapsColumn);
        mapsPanel.HorizontalExpand = false;
        mapsPanel.VerticalExpand = true;
        mapsColumn.VerticalExpand = true;
        mapsColumn.AddChild(Take(Maps));
        mapsColumn.AddChild(ButtonRow(
            Styled(Refresh, CmuButtonStyles.Variant.Neutral),
            Styled(AddCycle, CmuButtonStyles.Variant.Affirm)));
        body.AddChild(mapsPanel);

        var right = CrtConsoleKit.Column(8);
        right.HorizontalExpand = true;
        right.VerticalExpand = true;
        body.AddChild(right);

        // Readouts
        var readouts = CrtConsoleKit.Row(6);
        readouts.AddChild(kit.Readout(Loc.GetString("cmu-weather-panel-readout-event"), "-", out _eventValue));
        readouts.AddChild(kit.Readout(Loc.GetString("cmu-weather-panel-readout-time"), "-", out _timeValue));
        readouts.AddChild(kit.Readout(Loc.GetString("cmu-weather-panel-readout-sirens"), "-", out _sirenValue));
        right.AddChild(readouts);

        // Cycle controls
        var controls = kit.Section(Loc.GetString("cmu-weather-panel-controls"), out var controlsColumn);
        _flags = CrtConsoleKit.Row(6);
        controlsColumn.AddChild(_flags);
        controlsColumn.AddChild(ButtonRow(
            Styled(End, CmuButtonStyles.Variant.Danger),
            Styled(RollNow, CmuButtonStyles.Variant.Caution),
            Styled(TestSirens, CmuButtonStyles.Variant.Neutral)));
        controlsColumn.AddChild(Take(FirstDrop));
        right.AddChild(controls);

        // Tabs
        _tabs.AddChild(Page(
            Help("cmu-weather-panel-events-help"),
            Take(Events),
            ButtonRow(
                Styled(StartEvent, CmuButtonStyles.Variant.Caution),
                Styled(StartEventNow, CmuButtonStyles.Variant.Danger))));
        TabContainer.SetTabTitle(_tabs.GetChild(0), Loc.GetString("cmu-weather-panel-tab-events"));

        _tabs.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            Children =
            {
                Page(
                    Help("cmu-weather-panel-custom-help"),
                    Field("cmu-weather-panel-weather", CustomWeather),
                    Field("cmu-weather-panel-name", CustomName),
                    Field("cmu-weather-panel-duration", CustomDuration),
                    Field("cmu-weather-panel-warning", CustomWarning),
                    Field("cmu-weather-panel-build-up", CustomBuildUp),
                    Field("cmu-weather-panel-build-up-time", CustomBuildUpTime),
                    Field("cmu-weather-panel-lightning", CustomLightning),
                    Field("cmu-weather-panel-strikes", CustomStrikes),
                    Field("cmu-weather-panel-smothering", CustomSmothering),
                    Take(CustomCleans),
                    Field("cmu-weather-panel-damage-type", CustomDamageType),
                    Field("cmu-weather-panel-damage", CustomDamage),
                    Field("cmu-weather-panel-xeno-multiplier", CustomXenoMultiplier),
                    Field("cmu-weather-panel-message", CustomMessage),
                    ButtonRow(
                        Styled(StartCustom, CmuButtonStyles.Variant.Caution),
                        Styled(StartCustomNow, CmuButtonStyles.Variant.Danger))),
            },
        });
        TabContainer.SetTabTitle(_tabs.GetChild(1), Loc.GetString("cmu-weather-panel-tab-custom"));

        _tabs.AddChild(Page(
            Take(Paused),
            Field("cmu-weather-panel-warn-time", WarnSeconds),
            Field("cmu-weather-panel-between-events", BetweenEvents),
            Field("cmu-weather-panel-between-checks", BetweenChecks),
            Field("cmu-weather-panel-check-variance", CheckVariance),
            Field("cmu-weather-panel-start-chance", StartChance),
            Help("cmu-weather-panel-settings-help"),
            ButtonRow(Styled(SaveSettings, CmuButtonStyles.Variant.Affirm))));
        TabContainer.SetTabTitle(_tabs.GetChild(2), Loc.GetString("cmu-weather-panel-tab-settings"));

        _tabs.AddChild(Page(
            Help("cmu-weather-panel-direct-help"),
            Field("cmu-weather-panel-weather", DirectWeather),
            Field("cmu-weather-panel-direct-duration", DirectDuration),
            ButtonRow(
                Styled(SetDirect, CmuButtonStyles.Variant.Affirm),
                Styled(ClearDirect, CmuButtonStyles.Variant.Caution)),
            CrtConsoleKit.Text(Loc.GetString("cmu-weather-panel-active").ToUpperInvariant(), kit.Small, CrtTerminalPalette.TextDim),
            Take(ActiveWeather)));
        TabContainer.SetTabTitle(_tabs.GetChild(3), Loc.GetString("cmu-weather-panel-tab-direct"));

        _tabs.CurrentTab = Math.Clamp(_selectedTab, 0, _tabs.ChildCount - 1);
        right.AddChild(Take(_tabs));

        // Console log, hazed like chat
        var logPanel = kit.Section(Loc.GetString("cmu-weather-panel-log"), out var logColumn);
        var logScreen = new Control { HorizontalExpand = true, MinHeight = 96 };
        var logScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        logScroll.AddChild(Take(_log));
        logScreen.AddChild(logScroll);
        _logHaze = new CrtScanlineOverlay { HorizontalExpand = true, VerticalExpand = true };
        logScreen.AddChild(_logHaze);
        logColumn.AddChild(logScreen);
        kit.Root.AddChild(logPanel);

        kit.Root.AddChild(kit.Footer(out _footer));

        Contents.AddChild(kit.Tube);

        ApplyEffectOptions();
        RenderView();
        RenderLog();
    }

    private void RenderView()
    {
        var view = _view;
        _subheading.Text = view.Subheading.ToUpperInvariant();
        _eventValue.Text = view.Event;
        _timeValue.Text = view.TimeLeft;
        _sirenValue.Text = view.Sirens;

        var (state, color) = view.State switch
        {
            CMUWeatherCycleState.Warning => ("cmu-weather-panel-state-warning", CrtTerminalPalette.Caution),
            CMUWeatherCycleState.Running => ("cmu-weather-panel-state-running", CrtTerminalPalette.Alert),
            CMUWeatherCycleState.Cooldown => ("cmu-weather-panel-state-cooldown", CrtTerminalPalette.Accent),
            CMUWeatherCycleState.Idle => ("cmu-weather-panel-state-idle", CrtTerminalPalette.TextDim),
            _ => ("cmu-weather-panel-state-offline", CrtTerminalPalette.Surface4),
        };
        CrtConsoleKit.SetTag(_stateTag, _stateText, Loc.GetString(state), color);
        _timeValue.FontColorOverride = view.State is CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running
            ? color
            : CrtTerminalPalette.TextBright;

        _flags.RemoveAllChildren();
        if (view.State != null)
        {
            _flags.AddChild(_kit.Chip(Loc.GetString(view.Paused ? "cmu-weather-panel-flag-paused" : "cmu-weather-panel-flag-cycling"),
                view.Paused ? CrtTerminalPalette.Caution : CrtTerminalPalette.Accent));
            _flags.AddChild(_kit.Chip(Loc.GetString(view.FirstDropComplete ? "cmu-weather-panel-flag-dropped" : "cmu-weather-panel-flag-not-dropped"),
                view.FirstDropComplete ? CrtTerminalPalette.Accent : CrtTerminalPalette.TextDim));
        }

        _footer.Text = view.Notice;
    }

    private void RenderLog()
    {
        var message = new FormattedMessage();
        message.PushColor(CrtTerminalPalette.Text);
        message.AddText(_logLines.Count == 0 ? Loc.GetString("cmu-weather-panel-log-empty") : string.Join('\n', _logLines));
        message.Pop();
        _log.SetMessage(message);
    }

    private static T Take<T>(T control) where T : Control
    {
        control.Orphan();
        return control;
    }

    private Button Styled(Button button, CmuButtonStyles.Variant variant)
    {
        Take(button);
        CmuButtonStyles.Apply(button, variant);
        button.Label.FontOverride = _kit.Small;
        return button;
    }

    private Control Help(string loc)
    {
        return CrtConsoleKit.Wrapping(Loc.GetString(loc), CrtTerminalPalette.TextDim);
    }

    private BoxContainer Field(string label, Control input)
    {
        var name = CrtConsoleKit.Text(Loc.GetString(label).ToUpperInvariant(), _kit.Small, CrtTerminalPalette.TextDim);
        name.MinWidth = 230;
        name.VerticalAlignment = VAlignment.Center;
        var row = CrtConsoleKit.Row(6);
        row.AddChild(name);
        row.AddChild(Take(input));
        return row;
    }

    private static BoxContainer ButtonRow(params Control[] children)
    {
        var row = CrtConsoleKit.Row(6);
        foreach (var child in children)
            row.AddChild(child);

        return row;
    }

    private static BoxContainer Page(params Control[] children)
    {
        var page = CrtConsoleKit.Column(8);
        page.HorizontalExpand = true;
        page.VerticalExpand = true;
        page.Margin = new Thickness(8);

        foreach (var child in children)
            page.AddChild(child);

        return page;
    }
}
