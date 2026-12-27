using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Eui;
using Content.Shared.CMU14.Administration;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CMU14.Administration;

[UsedImplicitly]
public sealed class CMUDynamicBalanceEui : BaseEui
{
    private CMUDynamicBalanceWindow? _window;

    public override void Opened()
    {
        _window = new CMUDynamicBalanceWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnApply += OnApply;
        _window.OnChangeLarva += OnChangeLarva;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMUDynamicBalanceState balance)
            _window?.UpdateState(balance);
    }

    public override void Closed()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.OnApply -= OnApply;
        _window.OnChangeLarva -= OnChangeLarva;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnApply(CMUDynamicBalanceValues values) => SendMessage(new CMUDynamicBalanceSetMsg(values));
    private void OnChangeLarva(NetEntity hive, int delta) => SendMessage(new CMUDynamicBalanceLarvaMsg(hive, delta));
}

public sealed class CMUDynamicBalanceWindow : DefaultWindow
{
    public event Action<CMUDynamicBalanceValues>? OnApply;
    public event Action<NetEntity, int>? OnChangeLarva;

    private readonly LineEdit _received = new() { MinWidth = 95 };
    private readonly LineEdit _speed = new() { MinWidth = 95 };
    private readonly LineEdit _dealt = new() { MinWidth = 95 };
    private readonly CheckBox _respawnEnabled = new() { Text = Loc.GetString("cmu-dynamic-balance-respawn-enabled") };
    private readonly CheckBox _eordEnabled = new() { Text = Loc.GetString("cmu-dynamic-balance-eord-enabled") };
    private readonly LineEdit _respawnMinutes = new() { MinWidth = 95 };
    private readonly LineEdit _tierThree = new() { MinWidth = 95 };
    private readonly LineEdit _xenoSlots = new() { MinWidth = 95 };
    private readonly Label _score = new();
    private readonly Label _shift = new();
    private readonly CheckBox _autoBalance = new() { Text = Loc.GetString("cmu-dynamic-balance-auto") };
    private readonly Label _feedback = new();
    private readonly BoxContainer _hiveList = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly Button _apply;
    private readonly Button _reset;
    private CMUDynamicBalanceValues? _currentValues;
    private List<CMUDynamicBalanceHive>? _hives;

    public CMUDynamicBalanceWindow()
    {
        Title = Loc.GetString("cmu-dynamic-balance-title");
        MinSize = new Vector2(440, 610);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };
        root.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-score-title"), StyleClasses = { "LabelKeyText" } });
        root.AddChild(_score);
        root.AddChild(_shift);
        root.AddChild(_autoBalance);
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-damage-received", _received));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-speed", _speed));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-damage-dealt", _dealt));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-govfor-per-tier-three", _tierThree));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-govfor-per-xeno", _xenoSlots));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-respawn-minutes", _respawnMinutes));
        root.AddChild(_respawnEnabled);
        root.AddChild(_eordEnabled);

        _apply = new Button { Text = Loc.GetString("cmu-dynamic-balance-apply"), Disabled = true, HorizontalExpand = true };
        _apply.OnPressed += _ => Apply();
        _reset = new Button { Text = Loc.GetString("cmu-dynamic-balance-reset"), Disabled = true, HorizontalExpand = true };
        _reset.OnPressed += _ =>
        {
            SetFields(CMUDynamicBalanceValues.Default);
            Apply();
        };
        root.AddChild(new BoxContainer { Children = { _apply, _reset } });
        root.AddChild(_feedback);
        root.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-larva-title"), StyleClasses = { "LabelKeyText" } });
        root.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
            Children = { _hiveList },
        });
        Contents.AddChild(root);
    }

    private static BoxContainer CreateFactorRow(string name, LineEdit input) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal,
        Children = { new Label { Text = Loc.GetString(name), HorizontalExpand = true }, input },
    };

    public void UpdateState(CMUDynamicBalanceState state)
    {
        _score.Text = ScoreText(state.Score);
        _shift.Text = CMUBalanceScore.ShiftText(state.Shift);
        if (_currentValues != state.Values)
        {
            _currentValues = state.Values;
            SetFields(state.Values);
        }
        _apply.Disabled = false;
        _reset.Disabled = false;

        if (_hives != null && _hives.SequenceEqual(state.Hives))
            return;

        _hives = state.Hives;
        _hiveList.RemoveAllChildren();
        if (state.Hives.Count == 0)
        {
            _hiveList.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-no-hives") });
            return;
        }

        foreach (var hive in state.Hives)
        {
            var label = new Label
            {
                Text = Loc.GetString(hive.PoolEnabled ? "cmu-dynamic-balance-hive-row" : "cmu-dynamic-balance-hive-disabled",
                    ("name", hive.Name), ("count", hive.Larva)),
                HorizontalExpand = true,
            };
            var add = new Button { Text = "+1", Disabled = !hive.PoolEnabled };
            add.OnPressed += _ => OnChangeLarva?.Invoke(hive.Id, 1);
            var remove = new Button { Text = "-1", Disabled = !hive.PoolEnabled || hive.Larva <= 0 };
            remove.OnPressed += _ => OnChangeLarva?.Invoke(hive.Id, -1);
            _hiveList.AddChild(new BoxContainer { Children = { label, remove, add } });
        }
    }

    private static string ScoreText(CMUBalanceScore? score)
    {
        if (score is not { } value)
            return Loc.GetString("cmu-dynamic-balance-score-none");

        return Loc.GetString("cmu-dynamic-balance-score", ("ground", value.Ground), ("ship", value.Ship),
            ("govfor", value.GovforPoints), ("xenos", value.Xenos), ("points", value.XenoPoints),
            ("verdict", value.VerdictText));
    }

    private void SetFields(CMUDynamicBalanceValues values)
    {
        _received.Text = values.DamageReceived.ToString(CultureInfo.InvariantCulture);
        _speed.Text = values.Speed.ToString(CultureInfo.InvariantCulture);
        _dealt.Text = values.DamageDealt.ToString(CultureInfo.InvariantCulture);
        _respawnEnabled.Pressed = values.RespawnEnabled;
        _eordEnabled.Pressed = values.EordEnabled;
        _autoBalance.Pressed = values.AutoBalance;
        _respawnMinutes.Text = values.RespawnMinutes.ToString(CultureInfo.InvariantCulture);
        _tierThree.Text = values.GovforPerTierThree.ToString(CultureInfo.InvariantCulture);
        _xenoSlots.Text = values.GovforPerXeno.ToString(CultureInfo.InvariantCulture);
    }

    private void Apply()
    {
        if (!float.TryParse(_received.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var received) ||
            !float.TryParse(_speed.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) ||
            !float.TryParse(_dealt.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dealt) ||
            !int.TryParse(_respawnMinutes.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var respawnMinutes) ||
            !int.TryParse(_tierThree.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tierThree) ||
            !int.TryParse(_xenoSlots.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var xenoSlots))
        {
            _feedback.Text = Loc.GetString("cmu-dynamic-balance-invalid");
            return;
        }

        var values = new CMUDynamicBalanceValues(received, speed, dealt, _respawnEnabled.Pressed, respawnMinutes, _eordEnabled.Pressed,
            tierThree, xenoSlots, _autoBalance.Pressed);
        if (!values.IsValid)
        {
            _feedback.Text = Loc.GetString("cmu-dynamic-balance-invalid");
            return;
        }

        _feedback.Text = string.Empty;
        OnApply?.Invoke(values);
    }
}
