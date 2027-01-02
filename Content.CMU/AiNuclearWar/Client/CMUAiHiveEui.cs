using System.Globalization;
using System.Numerics;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Eui;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CMU14.AiNuclearWar;

[UsedImplicitly]
public sealed class CMUAiHiveEui : BaseEui
{
    private CMUAiHiveWindow? _window;

    public override void Opened()
    {
        _window = new CMUAiHiveWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnSet += OnSet;
        _window.Regrow.OnPressed += OnRegrow;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMUAiHiveState hive)
            _window?.UpdateState(hive);
    }

    public override void Closed()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.OnSet -= OnSet;
        _window.Regrow.OnPressed -= OnRegrow;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnRegrow(BaseButton.ButtonEventArgs args) => SendMessage(new CMUAiHiveRegrowMsg());
    private void OnSet(CMUAiHiveSetting setting, float value) => SendMessage(new CMUAiHiveSetMsg(setting, value));
}

public sealed class CMUAiHiveWindow : DefaultWindow
{
    public event Action<CMUAiHiveSetting, float>? OnSet;

    /// <summary>Only works once the core is gone.</summary>
    public readonly Button Regrow = new() { Text = Loc.GetString("cmu-ai-hive-regrow"), Disabled = true };

    private readonly ProgressBar _bar = new() { MinValue = 0, MaxValue = CMUAiHiveProgress.Max, MinHeight = 28, HorizontalExpand = true };
    private readonly Label _barText = new() { HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center };
    private readonly Label _growth = new() { StyleClasses = { "LabelSubText" } };
    private readonly Label _wave = new();
    private readonly Label[] _stages = new Label[CMUAiHiveProgress.Starts.Length];
    private readonly LineEdit[] _inputs = new LineEdit[CMUAiHiveSettings.All.Length];
    private readonly Button[] _buttons = new Button[CMUAiHiveSettings.All.Length];
    private readonly float?[] _shown = new float?[CMUAiHiveSettings.All.Length];
    private readonly Label _feedback = new();

    public CMUAiHiveWindow()
    {
        Title = Loc.GetString("cmu-ai-hive-title");
        MinSize = new Vector2(560, 640);

        _bar.AddChild(_barText);
        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children =
            {
                new Label { Text = Loc.GetString("cmu-ai-hive-progress"), StyleClasses = { "LabelKeyText" } },
                _bar,
                _growth,
                new Label { Text = Loc.GetString("cmu-ai-hive-wave"), StyleClasses = { "LabelKeyText" } },
                _wave,
            },
        };
        for (var i = 0; i < _stages.Length; i++)
        {
            var end = i + 1 < _stages.Length ? CMUAiHiveProgress.Starts[i + 1] : CMUAiHiveProgress.Max;
            _stages[i] = new Label
            {
                Text = Loc.GetString("cmu-ai-hive-stage-" + i, ("from", Text(CMUAiHiveProgress.Starts[i])), ("to", Text(end))),
            };
            root.AddChild(_stages[i]);
        }

        foreach (var setting in CMUAiHiveSettings.All)
            AddSetting(root, setting);

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children =
            {
                new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false, Children = { root } },
                _feedback,
                Regrow,
                new CommandButton { Command = "cmu-ai-xeno show", Text = Loc.GetString("cmu-ai-hive-show") },
            },
        });
    }

    private void AddSetting(BoxContainer root, CMUAiHiveSetting setting)
    {
        var (min, max) = CMUAiHiveSettings.Range(setting);
        var input = new LineEdit { MinWidth = 90 };
        var button = new Button { Text = Loc.GetString("cmu-ai-hive-apply") };
        button.OnPressed += _ => Apply();
        input.OnTextEntered += _ => Apply();
        _inputs[(int) setting] = input;
        _buttons[(int) setting] = button;
        root.AddChild(new BoxContainer
        {
            SeparationOverride = 6,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("cmu-ai-hive-set-" + setting.ToString().ToLowerInvariant(), ("min", Text(min)), ("max", Text(max))),
                    HorizontalExpand = true,
                },
                input,
                button,
            },
        });

        void Apply()
        {
            if (button.Disabled)
                return;

            if (!float.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                !CMUAiHiveSettings.IsValid(setting, value))
            {
                _feedback.Text = Loc.GetString("cmu-ai-hive-invalid", ("min", Text(min)), ("max", Text(max)));
                return;
            }

            _feedback.Text = string.Empty;
            OnSet?.Invoke(setting, value);
        }
    }

    public void UpdateState(CMUAiHiveState state)
    {
        var progress = state.Values[(int) CMUAiHiveSetting.Progress];
        _bar.Value = progress;
        _barText.Text = state.Active
            ? Loc.GetString("cmu-ai-hive-progress-value", ("progress", Text(progress)))
            : Loc.GetString("cmu-ai-hive-inactive");
        _growth.Text = Loc.GetString(state.Growing ? "cmu-ai-hive-growing" : "cmu-ai-hive-not-growing");
        _growth.Visible = state.Active;
        _wave.Text = state.Wave is { } wave
            ? Loc.GetString("cmu-ai-hive-wave-value", ("seconds", wave.Seconds), ("one", wave.TierOne), ("two", wave.TierTwo),
                ("three", wave.TierThree), ("builders", wave.Builders), ("weeders", wave.Weeders))
            : Loc.GetString("cmu-ai-hive-wave-none");
        Regrow.Disabled = !state.Fallen;
        _buttons[(int) CMUAiHiveSetting.Progress].Disabled = !state.Active;
        var current = (int) CMUAiHiveProgress.Stage(progress);
        for (var i = 0; i < _stages.Length; i++)
            _stages[i].FontColorOverride = state.Active && i == current ? Color.LimeGreen : null;

        foreach (var setting in CMUAiHiveSettings.All)
        {
            // Only when they change, to leave alone what is being typed. Progress always does, and the bar shows it.
            var index = (int) setting;
            if (setting == CMUAiHiveSetting.Progress || _shown[index] == state.Values[index])
                continue;

            _shown[index] = state.Values[index];
            _inputs[index].Text = Text(state.Values[index]);
        }
    }

    private static string Text(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
