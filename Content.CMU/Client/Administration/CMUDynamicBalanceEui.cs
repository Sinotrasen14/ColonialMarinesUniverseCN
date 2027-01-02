using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Eui;
using Content.Client.UserInterface.Controls;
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
        _window.OnSetShift += OnSetShift;
        _window.OnDraftEord += OnDraftEord;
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
        _window.OnSetShift -= OnSetShift;
        _window.OnDraftEord -= OnDraftEord;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnApply(CMUDynamicBalanceValues values) => SendMessage(new CMUDynamicBalanceSetMsg(values));
    private void OnChangeLarva(NetEntity hive, int delta) => SendMessage(new CMUDynamicBalanceLarvaMsg(hive, delta));
    private void OnDraftEord() => SendMessage(new CMUDynamicBalanceEordDraftMsg());
    private void OnSetShift(float shift) => SendMessage(new CMUDynamicBalanceShiftMsg(shift));
}

public sealed class CMUDynamicBalanceWindow : DefaultWindow
{
    public event Action<CMUDynamicBalanceValues>? OnApply;
    public event Action<NetEntity, int>? OnChangeLarva;
    public event Action<float>? OnSetShift;
    public event Action? OnDraftEord;

    private readonly LineEdit _received = new() { MinWidth = 95 };
    private readonly LineEdit _speed = new() { MinWidth = 95 };
    private readonly LineEdit _dealt = new() { MinWidth = 95 };
    private readonly CheckBox _respawnEnabled = new() { Text = Loc.GetString("cmu-dynamic-balance-respawn-enabled") };
    private readonly CheckBox _eordEnabled = new() { Text = Loc.GetString("cmu-dynamic-balance-eord-enabled") };
    private readonly ConfirmButton _eordDraft = new()
    {
        Text = Loc.GetString("cmu-dynamic-balance-eord-draft"),
        ConfirmationText = Loc.GetString("cmu-dynamic-balance-eord-draft-confirm"),
        ToolTip = Loc.GetString("cmu-dynamic-balance-eord-draft-tooltip"),
        ResetTime = TimeSpan.FromSeconds(4),
        Disabled = true,
    };
    private readonly LineEdit _respawnMinutes = new() { MinWidth = 95 };
    private readonly LineEdit _tierThree = new() { MinWidth = 95 };
    private readonly LineEdit _xenoSlots = new() { MinWidth = 95 };
    private readonly LineEdit _queenGovfor = new() { MinWidth = 95 };
    private readonly LineEdit _queenSever = new() { MinWidth = 95 };
    private readonly Label _verdict = new();
    // GridContainer swaps the two separations when it places its children, so unless they are equal the rows run over
    // whatever is below the table.
    private readonly GridContainer _scoreTable = new() { Columns = 4, HSeparationOverride = 6, VSeparationOverride = 6 };
    private readonly ScoreRow _ground;
    private readonly ScoreRow _ship;
    private readonly ScoreRow _govfor;
    private readonly ScoreRow _tierZero;
    private readonly ScoreRow _tierOne;
    private readonly ScoreRow _tierTwo;
    private readonly ScoreRow _tierThreePoints;
    private readonly ScoreRow _tierFour;
    private readonly ScoreRow _mutations;
    private readonly ScoreRow _xenos;
    private readonly CMUBalanceChart _chart = new();
    private readonly Slider _shiftSlider = new() { MinValue = -1, MaxValue = 1, HorizontalExpand = true, MinWidth = 220 };
    private readonly Label _shiftPick = new() { MinWidth = 50 };
    private readonly Label _shift = new();
    private readonly CheckBox _autoBalance = new() { Text = Loc.GetString("cmu-dynamic-balance-auto") };
    private readonly LineEdit _shiftStep = new() { MinWidth = 95 };
    private readonly LineEdit _balanceArmor = new() { MinWidth = 95 };
    private readonly Label _feedback = new();
    private readonly BoxContainer _hiveList = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly Button _apply;
    private readonly Button _reset;
    private CMUDynamicBalanceValues? _currentValues;
    private List<CMUDynamicBalanceHive>? _hives;
    private float? _shownShift;

    public CMUDynamicBalanceWindow()
    {
        Title = Loc.GetString("cmu-dynamic-balance-title");
        MinSize = new Vector2(960, 620);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-damage-received", _received));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-speed", _speed));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-damage-dealt", _dealt));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-govfor-per-tier-three", _tierThree));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-govfor-per-xeno", _xenoSlots));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-govfor-for-queen", _queenGovfor));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-queen-sever", _queenSever));
        root.AddChild(CreateFactorRow("cmu-dynamic-balance-respawn-minutes", _respawnMinutes));
        root.AddChild(_respawnEnabled);
        root.AddChild(_eordEnabled);
        _eordDraft.OnPressed += _ => OnDraftEord?.Invoke();
        root.AddChild(_eordDraft);

        _apply = new Button { Text = Loc.GetString("cmu-dynamic-balance-apply"), Disabled = true, HorizontalExpand = true };
        _apply.OnPressed += _ => Apply();
        _reset = new Button { Text = Loc.GetString("cmu-dynamic-balance-reset"), Disabled = true, HorizontalExpand = true };
        _reset.OnPressed += _ =>
        {
            SetFields(CMUDynamicBalanceValues.Default);
            Apply();
        };
        root.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-larva-title"), StyleClasses = { "LabelKeyText" } });
        root.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
            Children = { _hiveList },
        });

        foreach (var column in new[] { "unit", "count", "points", "total" })
            _scoreTable.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-column-" + column), StyleClasses = { "LabelSubText" } });
        _ground = AddScoreRow("ground");
        _ship = AddScoreRow("ship");
        _govfor = AddScoreRow("govfor", false);
        _tierFour = AddScoreRow("tier-four");
        _tierThreePoints = AddScoreRow("tier-three");
        _tierTwo = AddScoreRow("tier-two");
        _tierOne = AddScoreRow("tier-one");
        _tierZero = AddScoreRow("tier-zero", false);
        _mutations = AddScoreRow("mutation");
        _xenos = AddScoreRow("xenos", false);

        _shiftSlider.OnValueChanged += _ => _shiftPick.Text = Picked().ToString("+0.00;-0.00;0", CultureInfo.InvariantCulture);
        _shiftSlider.OnReleased += _ =>
        {
            // Take the slider back to whatever the server makes of it.
            _shownShift = null;
            OnSetShift?.Invoke(Picked());
        };

        var score = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
            Children =
            {
                new Label { Text = Loc.GetString("cmu-dynamic-balance-score-title"), StyleClasses = { "LabelKeyText" } },
                _scoreTable,
                _verdict,
                _shift,
                _autoBalance,
                CreateFactorRow("cmu-dynamic-balance-step", _shiftStep),
                CreateFactorRow("cmu-dynamic-balance-armor", _balanceArmor),
                new BoxContainer
                {
                    SeparationOverride = 6,
                    Children = { new Label { Text = Loc.GetString("cmu-dynamic-balance-set-shift") }, _shiftSlider, _shiftPick },
                },
                new BoxContainer
                {
                    SeparationOverride = 12,
                    Children =
                    {
                        new Label { Text = Loc.GetString("cmu-dynamic-balance-chart-applied"), FontColorOverride = CMUBalanceChart.AppliedColor },
                        new Label { Text = Loc.GetString("cmu-dynamic-balance-chart-target"), FontColorOverride = CMUBalanceChart.TargetColor },
                        new Label { Text = Loc.GetString("cmu-dynamic-balance-chart-axis"), StyleClasses = { "LabelSubText" } },
                    },
                },
                _chart,
            },
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children =
            {
                new BoxContainer
                {
                    VerticalExpand = true,
                    Children =
                    {
                        root,
                        // Scrolls on screens too low for the whole column.
                        new ScrollContainer
                        {
                            HorizontalExpand = true,
                            HScrollEnabled = false,
                            ReturnMeasure = true,
                            Children = { score },
                        },
                    },
                },
                _feedback,
                new BoxContainer { Children = { _apply, _reset } },
            },
        });
    }

    /// <summary>How many of a unit there are, what each is worth and what they add up to.</summary>
    private sealed record ScoreRow(Label Count, LineEdit? Points, Label Fixed, Label Total)
    {
        public void Set(int count, int? points, int total)
        {
            Count.Text = count.ToString(CultureInfo.InvariantCulture);
            Fixed.Text = points?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            Total.Text = total.ToString(CultureInfo.InvariantCulture);
        }
    }

    private ScoreRow AddScoreRow(string unit, bool editable = true)
    {
        var row = new ScoreRow(new Label(), editable ? new LineEdit { MinWidth = 70 } : null, new Label(), new Label());
        _scoreTable.AddChild(new Label { Text = Loc.GetString("cmu-dynamic-balance-unit-" + unit) });
        _scoreTable.AddChild(row.Count);
        _scoreTable.AddChild(row.Points == null ? row.Fixed : row.Points);
        _scoreTable.AddChild(row.Total);
        return row;
    }

    private float Picked() => MathF.Round(_shiftSlider.Value * 20) / 20;

    private static BoxContainer CreateFactorRow(string name, LineEdit input) => new()
    {
        Orientation = BoxContainer.LayoutOrientation.Horizontal,
        Children = { new Label { Text = Loc.GetString(name), HorizontalExpand = true }, input },
    };

    public void UpdateState(CMUDynamicBalanceState state)
    {
        UpdateScore(state.Score ?? new CMUBalanceScore(state.Values.Weights, 0, 0, 0, 0, 0, 0, 0, 0));
        _verdict.Text = state.Score is { } score
            ? Loc.GetString("cmu-dynamic-balance-verdict", ("verdict", score.VerdictText))
            : Loc.GetString("cmu-dynamic-balance-score-none");
        _chart.SetData(state.History);
        _shiftSlider.Disabled = state.Score == null;
        // Leave the slider alone while it is held.
        if (_shownShift != state.Shift && !_shiftSlider.Grabbed)
        {
            _shownShift = state.Shift;
            _shiftSlider.SetValueWithoutEvent(state.Shift);
            _shiftPick.Text = state.Shift.ToString("+0.00;-0.00;0", CultureInfo.InvariantCulture);
        }

        _shift.Text = CMUBalanceScore.ShiftText(state.Shift, state.Values.BalanceArmor);
        if (_currentValues != state.Values)
        {
            _currentValues = state.Values;
            // Setting this asks for the first click again, so not on every refresh.
            _eordDraft.Disabled = !state.Values.EordEnabled;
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

    private void UpdateScore(CMUBalanceScore score)
    {
        var weights = score.Weights;
        _ground.Set(score.Ground, weights.Ground, score.Ground * weights.Ground);
        _ship.Set(score.Ship, weights.Ship, score.Ship * weights.Ship);
        _govfor.Set(score.Ground + score.Ship, null, score.GovforPoints);
        _tierZero.Set(score.TierZero, CMUBalanceWeights.TierZero, score.TierZero * CMUBalanceWeights.TierZero);
        _tierOne.Set(score.TierOne, weights.TierOne, score.TierOne * weights.TierOne);
        _tierTwo.Set(score.TierTwo, weights.TierTwo, score.TierTwo * weights.TierTwo);
        _tierThreePoints.Set(score.TierThree, weights.TierThree, score.TierThree * weights.TierThree);
        _tierFour.Set(score.TierFour, weights.TierFour, score.TierFour * weights.TierFour);
        _mutations.Set(score.Mutations, weights.Mutation, score.Mutations * weights.Mutation);
        _xenos.Set(score.TierZero + score.TierOne + score.TierTwo + score.TierThree + score.TierFour, null, score.XenoPoints);
    }

    private static void SetPoints(ScoreRow row, int points)
    {
        if (row.Points != null)
            row.Points.Text = points.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryGetPoints(ScoreRow row, out int points) =>
        int.TryParse(row.Points?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out points);

    private void SetFields(CMUDynamicBalanceValues values)
    {
        _received.Text = values.DamageReceived.ToString(CultureInfo.InvariantCulture);
        _speed.Text = values.Speed.ToString(CultureInfo.InvariantCulture);
        _dealt.Text = values.DamageDealt.ToString(CultureInfo.InvariantCulture);
        _respawnEnabled.Pressed = values.RespawnEnabled;
        _eordEnabled.Pressed = values.EordEnabled;
        _autoBalance.Pressed = values.AutoBalance;
        _shiftStep.Text = values.ShiftStep.ToString(CultureInfo.InvariantCulture);
        _balanceArmor.Text = values.BalanceArmor.ToString(CultureInfo.InvariantCulture);
        SetPoints(_ground, values.Weights.Ground);
        SetPoints(_ship, values.Weights.Ship);
        SetPoints(_tierOne, values.Weights.TierOne);
        SetPoints(_tierTwo, values.Weights.TierTwo);
        SetPoints(_tierThreePoints, values.Weights.TierThree);
        SetPoints(_tierFour, values.Weights.TierFour);
        SetPoints(_mutations, values.Weights.Mutation);
        _respawnMinutes.Text = values.RespawnMinutes.ToString(CultureInfo.InvariantCulture);
        _tierThree.Text = values.GovforPerTierThree.ToString(CultureInfo.InvariantCulture);
        _xenoSlots.Text = values.GovforPerXeno.ToString(CultureInfo.InvariantCulture);
        _queenGovfor.Text = values.GovforForQueen.ToString(CultureInfo.InvariantCulture);
        _queenSever.Text = values.QueenSeverChance.ToString(CultureInfo.InvariantCulture);
    }

    private void Apply()
    {
        if (!float.TryParse(_received.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var received) ||
            !float.TryParse(_speed.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) ||
            !float.TryParse(_dealt.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dealt) ||
            !int.TryParse(_respawnMinutes.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var respawnMinutes) ||
            !int.TryParse(_tierThree.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tierThree) ||
            !int.TryParse(_xenoSlots.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var xenoSlots) ||
            !int.TryParse(_queenGovfor.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var queenGovfor) ||
            !int.TryParse(_queenSever.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var queenSever) ||
            !int.TryParse(_balanceArmor.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var balanceArmor) ||
            !float.TryParse(_shiftStep.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var shiftStep) ||
            !TryGetPoints(_ground, out var ground) || !TryGetPoints(_ship, out var ship) ||
            !TryGetPoints(_tierOne, out var one) || !TryGetPoints(_tierTwo, out var two) ||
            !TryGetPoints(_tierThreePoints, out var three) || !TryGetPoints(_tierFour, out var four) ||
            !TryGetPoints(_mutations, out var mutation))
        {
            _feedback.Text = Loc.GetString("cmu-dynamic-balance-invalid");
            return;
        }

        var values = new CMUDynamicBalanceValues(received, speed, dealt, _respawnEnabled.Pressed, respawnMinutes, _eordEnabled.Pressed,
            tierThree, xenoSlots, queenGovfor, queenSever, _autoBalance.Pressed, balanceArmor, shiftStep,
            new CMUBalanceWeights(ground, ship, one, two, three, four, mutation));
        if (!values.IsValid)
        {
            _feedback.Text = Loc.GetString("cmu-dynamic-balance-invalid");
            return;
        }

        _feedback.Text = string.Empty;
        OnApply?.Invoke(values);
    }
}
