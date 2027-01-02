using System.Numerics;
using Content.Client._RMC14.TacticalMap;
using Content.Client.CMU14.Interface;
using Content.Shared._RMC14.Areas;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaPhase;

namespace Content.Client.CMU14.Ship.Serica;

public sealed class CMUSericaBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CMUSericaWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CMUSericaWindow>();
        _window.Order += (order, site) => SendMessage(new CMUSericaOrderMessage(order, site));
        if (State is CMUSericaState state)
            _window.Refresh(state);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is CMUSericaSiteRejected rejection)
            _window?.Reject(rejection);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CMUSericaState flight)
            _window?.Refresh(flight);
    }
}

public sealed class CMUSericaWindow : DefaultWindow
{
    public event Action<CMUSericaOrder, Vector2i?>? Order;
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly TacticalMapControl _map;
    private readonly Label _status;
    private readonly Label _coordinates;
    private readonly Label _clock;
    private readonly Button _orbit;
    private readonly Button _descend;
    private readonly Button _evac;
    private readonly Button _abort;
    private readonly Label _help;
    private readonly BoxContainer _fine;
    private readonly LineEdit _x = new() { MinWidth = 66, HorizontalExpand = true };
    private readonly LineEdit _y = new() { MinWidth = 66, HorizontalExpand = true };
    private readonly Button _scan;
    private readonly Button _reset;
    private CMUSericaOrder? _pending;
    private CMUSericaState? _flight;
    private CMUSericaSiteRejected? _rejection;

    public CMUSericaWindow()
    {
        Title = Loc.GetString("cmu-serica-title");
        MinSize = new Vector2(620, 560);
        SetSize = new Vector2(790, 740);
        var kit = new CrtConsoleKit();
        kit.Root.AddChild(kit.Header(Loc.GetString("cmu-serica-heading"), out _status));
        var info = CrtConsoleKit.Row();
        info.AddChild(kit.Readout(Loc.GetString("cmu-serica-coordinates"), "—", out _coordinates));
        info.AddChild(kit.Readout(Loc.GetString("cmu-serica-time"), "—", out _clock));
        kit.Root.AddChild(info);

        _map = new TacticalMapControl
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            RectClipContent = true,
            MouseFilter = MouseFilterMode.Stop,
        };
        _map.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick || _flight?.Phase != Selecting || _map.Texture == null)
                return;

            SetTarget(_map.PositionToIndices(args.RelativePosition));
            SubmitTarget();
            args.Handle();
        };
        kit.Root.AddChild(_map);

        _fine = CrtConsoleKit.Row(5);
        Axis(_x, "cmu-serica-x");
        Axis(_y, "cmu-serica-y");
        Nudge("cmu-serica-west", new Vector2i(-1, 0));
        Nudge("cmu-serica-east", new Vector2i(1, 0));
        Nudge("cmu-serica-north", new Vector2i(0, 1));
        Nudge("cmu-serica-south", new Vector2i(0, -1));
        _scan = kit.Button(Loc.GetString("cmu-serica-scan"));
        _scan.OnPressed += _ => SubmitTarget();
        _reset = kit.Button(Loc.GetString("cmu-serica-reset"));
        _reset.OnPressed += _ => SetTarget(_flight?.Site);
        _fine.AddChild(_scan);
        _fine.AddChild(_reset);
        kit.Root.AddChild(_fine);

        _help = CrtConsoleKit.Text(string.Empty, kit.Small, CrtTerminalPalette.Caution);
        kit.Root.AddChild(_help);
        var actions = CrtConsoleKit.Row();
        _orbit = ActionButton(CMUSericaOrder.Orbit);
        _descend = ActionButton(CMUSericaOrder.Descend);
        _evac = ActionButton(CMUSericaOrder.Evacuate);
        _abort = ActionButton(CMUSericaOrder.Abort);
        kit.Root.AddChild(actions);
        Contents.AddChild(kit.Tube);

        void Axis(LineEdit edit, string label)
        {
            edit.IsValid = value => value is "" or "-" || value.Length <= 7 && int.TryParse(value, out _);
            edit.OnTextChanged += _ => TargetChanged();
            edit.OnTextEntered += _ => SubmitTarget();
            _fine.AddChild(CrtConsoleKit.Text(Loc.GetString(label), kit.Small, CrtTerminalPalette.TextBright));
            _fine.AddChild(edit);
        }

        void Nudge(string label, Vector2i step)
        {
            var button = kit.Button(Loc.GetString(label));
            button.OnPressed += _ =>
            {
                if (Draft() is { } current)
                    SetTarget(current + step);
                else if (_flight is { Zones.Length: > 0 } state)
                    SetTarget((state.Site ?? state.Zones[0]) + step);
            };
            _fine.AddChild(button);
        }

        Button ActionButton(CMUSericaOrder order)
        {
            var button = kit.Button(string.Empty);
            button.HorizontalExpand = true;
            button.MinHeight = 44;
            button.OnPressed += _ =>
            {
                if (_pending == order)
                {
                    _pending = null;
                    Order?.Invoke(order, _flight?.Site);
                }
                else
                    _pending = order;
                if (_flight != null)
                    Refresh(_flight);
            };
            actions.AddChild(button);
            return button;
        }
    }

    private Vector2i? Draft()
        => int.TryParse(_x.Text, out var x) && int.TryParse(_y.Text, out var y) ? new Vector2i(x, y) : null;

    private void SetTarget(Vector2i? site)
    {
        _x.Text = site?.X.ToString() ?? string.Empty;
        _y.Text = site?.Y.ToString() ?? string.Empty;
        TargetChanged();
    }

    internal void Reject(CMUSericaSiteRejected rejection)
    {
        if (_flight?.Phase != Selecting || Draft() != rejection.Site)
            return;

        _rejection = rejection;
        _pending = null;
        Refresh(_flight);
    }

    private void TargetChanged()
    {
        _rejection = null;
        _pending = null;
        if (_flight != null)
            Refresh(_flight);
    }

    private void SubmitTarget()
    {
        if (_flight?.Phase != Selecting || _scan.Disabled || Draft() is not { } target)
            return;

        _rejection = null;
        _pending = null;
        Refresh(_flight);
        Order?.Invoke(CMUSericaOrder.Designate, target);
    }

    public void Refresh(CMUSericaState state)
    {
        if (_flight?.Phase != state.Phase || _flight.Site != state.Site)
        {
            _pending = null;
            _rejection = null;
            _x.Text = state.Site?.X.ToString() ?? string.Empty;
            _y.Text = state.Site?.Y.ToString() ?? string.Empty;
        }
        _flight = state;
        _fine.Visible = state.Phase == Selecting;
        var draft = Draft();
        var editing = _fine.Visible && (draft != state.Site ||
            draft == null && (_x.Text.Length != 0 || _y.Text.Length != 0));
        _reset.Disabled = !editing;
        _scan.Disabled = draft == null;
        _map.LandingBlocker = _rejection?.Tile;
        _map.LandingPreview = editing ? draft : null;
        _map.Landing = state;
        if (_map.Texture == null && _entities.TryGetEntity(state.Planet, out var planet) &&
            _entities.TryGetComponent(planet, out AreaGridComponent? area))
            _map.UpdateTexture((planet.Value, area));

        var elapsed = CMUSericaState.ApproachSeconds - state.Remaining;
        _status.Text = Loc.GetString(state.Phase switch
        {
            Liftoff when state.Emergency => "cmu-serica-status-emergency",
            Descending when elapsed < CMUSericaState.FirstVolley => "cmu-serica-status-locked",
            Descending when elapsed < CMUSericaState.AtmosphericEntry && state.Obstacles > 0 => "cmu-serica-status-clearance",
            Descending when elapsed < CMUSericaState.AtmosphericEntry => "cmu-serica-status-deorbit",
            Descending when state.Remaining > 30 => "cmu-serica-status-entry",
            _ => $"cmu-serica-status-{state.Phase.ToString().ToLowerInvariant()}",
        });
        _coordinates.Text = state.Site is { } p ? $"{p.X}, {p.Y}" : Loc.GetString("cmu-serica-unset");
        _clock.Text = state.Phase is CMUSericaPhase.Orbit or Withdrawn ? "—" : Clock(state.Remaining);
        _help.Text = state.Phase switch
        {
            Selecting when _rejection != null => _rejection.Message,
            Selecting when editing => Loc.GetString("cmu-serica-preview"),
            Selecting or Descending when state.Site != null && state.Obstacles > 0 =>
                Loc.GetString("cmu-serica-scan-clutter", ("count", state.Obstacles)),
            Selecting when state.Site != null && state.Clearance == 0 => Loc.GetString("cmu-serica-scan-clear"),
            Selecting when state.Clearance > 0 => Loc.GetString("cmu-serica-clearance", ("time", Clock(state.Clearance))),
            Selecting => Loc.GetString("cmu-serica-guide"),
            Charging when state.Disabled >= CMUSericaState.ReactorLimit => Loc.GetString("cmu-serica-paused"),
            Charging => Loc.GetString("cmu-serica-reactors", ("count", state.Disabled)),
            Landed => Loc.GetString("cmu-serica-grounded"),
            _ => string.Empty,
        };
        Configure(_orbit, CMUSericaOrder.Orbit, state.Phase == Selecting);
        Configure(_descend, CMUSericaOrder.Descend, state.Phase == Selecting,
            editing || _rejection != null || state.Clearance > 0 || state.Site == null);
        Configure(_evac, CMUSericaOrder.Evacuate, state.Phase == Landed, state.Remaining > 0);
        Configure(_abort, CMUSericaOrder.Abort, state.Phase == Charging,
            state.Remaining <= CMUSericaState.LastAbortSeconds);
    }

    private void Configure(Button button, CMUSericaOrder order, bool visible, bool disabled = false)
    {
        button.Visible = visible;
        button.Disabled = disabled;
        var label = Loc.GetString($"cmu-serica-order-{order.ToString().ToLowerInvariant()}");
        button.Text = _pending == order ? Loc.GetString("cmu-serica-confirm", ("order", label)) : label;
    }

    private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
}
