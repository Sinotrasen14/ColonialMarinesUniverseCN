using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.NuclearWar;

public sealed partial class NuclearHudSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    private Label? _label;
    private PanelContainer? _flash;
    private TimeSpan _expires;
    private bool _tasks;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<NuclearStatusEvent>(OnStatus);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _progress = null;
            _printStages = null;
            _activePrinters = null;
            _mapStatusExpires = TimeSpan.Zero;
            _nukeArmed = false;
            Clear();
        });
    }

    private void OnStatus(NuclearStatusEvent ev)
    {
        _progress = ev.PrintProgress;
        _printStages = ev.PrintStages;
        _activePrinters = ev.ActivePrinters;
        _nukeArmed = ev.Seconds > 0;
        _mapStatusExpires = _timing.CurTime + TimeSpan.FromSeconds(3);
        var owner = _players.LocalEntity;
        if (owner == null || _ui.ActiveScreen == null)
            return;

        _tasks = ev.Rows.Length > 0;
        if ((_tasks && HasComp<XenoComponent>(owner)) ||
            (!_tasks && !ev.Flash && ev.Seconds == 0 && ev.CollapseSeconds == 0))
        {
            Clear();
            return;
        }

        var parent = _ui.ActiveScreen.FindControl<LayoutContainer>("ViewportContainer");
        _expires = _timing.CurTime + TimeSpan.FromSeconds(3);
        if (ev.Flash)
        {
            Clear();
            _flash = new PanelContainer { PanelOverride = new Robust.Client.Graphics.StyleBoxFlat
                { BackgroundColor = Color.White }, MouseFilter = Control.MouseFilterMode.Ignore };
            parent.AddChild(_flash);
            LayoutContainer.SetAnchorPreset(_flash, LayoutContainer.LayoutPreset.Wide);
            _expires = _timing.CurTime + TimeSpan.FromSeconds(1);
            return;
        }

        if (_label?.Parent != parent)
        {
            Clear();
            _label = new Label { MouseFilter = Control.MouseFilterMode.Ignore, FontColorOverride = Color.Gold };
            parent.AddChild(_label);
            LayoutContainer.SetAnchorPreset(_label, LayoutContainer.LayoutPreset.TopLeft);
            LayoutContainer.SetMarginLeft(_label, 16);
            LayoutContainer.SetMarginTop(_label, 110);
        }

        var lines = new List<string>();
        if (_tasks)
        {
            lines.Add(Loc.GetString("cmu-nw-title"));
            lines.AddRange(ev.Rows);
        }
        if (ev.Seconds > 0)
            lines.Add(Loc.GetString("cmu-nw-timer", ("time", TimeSpan.FromSeconds(ev.Seconds).ToString(@"mm\:ss"))));
        if (ev.CollapseSeconds > 0)
            lines.Add(Loc.GetString("cmu-nw-collapse-timer", ("time", TimeSpan.FromSeconds(ev.CollapseSeconds).ToString(@"mm\:ss"))));
        _label.Text = string.Join("\n", lines);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_label == null && _flash == null)
            return;
        if (_timing.CurTime >= _expires || _players.LocalEntity == null ||
            _tasks && HasComp<XenoComponent>(_players.LocalEntity))
            Clear();
        else if (_flash != null)
            _flash.Modulate = Color.White.WithAlpha((float) (_expires - _timing.CurTime).TotalSeconds);
    }

    public override void Shutdown()
    {
        Clear();
        base.Shutdown();
    }

    private void Clear()
    {
        _label?.Dispose();
        _label = null;
        _flash?.Dispose();
        _flash = null;
    }
}
