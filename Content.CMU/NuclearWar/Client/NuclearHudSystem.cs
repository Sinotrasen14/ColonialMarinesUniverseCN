using System.Numerics;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.NuclearWar;

/// <summary>
///     Nuclear War's status: the printer rows and the countdowns, drawn in the bottom-right corner of the tactical
///     map, and the white flash of the detonation over the whole screen.
/// </summary>
public sealed partial class NuclearHudSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;
    private static readonly Color StatusText = Color.Gold;
    private static readonly Color StatusBackground = Color.Black.WithAlpha(0.6f);
    private const int StatusFontSize = 11;
    private PanelContainer? _flash;
    private TimeSpan _flashExpires;
    private readonly List<string> _statusLines = new();
    private TimeSpan _statusExpires;
    private bool _tasks;
    private VectorFont? _statusFont;
    private float _statusFontScale;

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
        if (owner == null)
            return;

        if (ev.Flash)
        {
            _statusLines.Clear();
            ShowFlash();
            return;
        }

        _tasks = ev.Rows.Length > 0;
        _statusLines.Clear();
        if (_tasks && HasComp<XenoComponent>(owner))
            return;

        if (_tasks)
        {
            _statusLines.Add(Loc.GetString("cmu-nw-title"));
            _statusLines.AddRange(ev.Rows);
        }
        if (ev.Seconds > 0)
            _statusLines.Add(Loc.GetString("cmu-nw-timer", ("time", TimeSpan.FromSeconds(ev.Seconds).ToString(@"mm\:ss"))));
        if (ev.CollapseSeconds > 0)
            _statusLines.Add(Loc.GetString("cmu-nw-collapse-timer", ("time", TimeSpan.FromSeconds(ev.CollapseSeconds).ToString(@"mm\:ss"))));
        _statusExpires = _timing.CurTime + TimeSpan.FromSeconds(3);
    }

    /// <summary>
    ///     Draws the latest status in the bottom-right corner of a tactical map's <paramref name="box"/>, on a dark
    ///     backing; nothing when there is no fresh status for this player.
    /// </summary>
    public void DrawMapStatus(DrawingHandleScreen handle, UIBox2 box, float scale)
    {
        if (_statusLines.Count == 0 || _timing.CurTime >= _statusExpires || _players.LocalEntity == null ||
            _tasks && HasComp<XenoComponent>(_players.LocalEntity))
            return;

        if (_statusFont == null || !MathHelper.CloseTo(_statusFontScale, scale))
        {
            _statusFont = new VectorFont(_resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"),
                (int) MathF.Round(StatusFontSize * scale));
            _statusFontScale = scale;
        }

        var padding = 6 * scale;
        var lineHeight = _statusFont.GetLineHeight(1f);
        var width = 0f;
        foreach (var line in _statusLines)
        {
            width = MathF.Max(width, handle.GetDimensions(_statusFont, line, 1f).X);
        }

        var size = new Vector2(width + padding * 2, lineHeight * _statusLines.Count + padding * 2);
        var margin = 8 * scale;
        var topLeft = box.BottomRight - size - new Vector2(margin);
        handle.DrawRect(UIBox2.FromDimensions(topLeft, size), StatusBackground);
        for (var i = 0; i < _statusLines.Count; i++)
        {
            handle.DrawString(_statusFont, topLeft + new Vector2(padding, padding + i * lineHeight), _statusLines[i],
                StatusText);
        }
    }

    private void ShowFlash()
    {
        if (_ui.ActiveScreen?.FindControl<LayoutContainer>("ViewportContainer") is not { } parent)
            return;

        ClearFlash();
        _flash = new PanelContainer { PanelOverride = new StyleBoxFlat { BackgroundColor = Color.White },
            MouseFilter = Control.MouseFilterMode.Ignore };
        parent.AddChild(_flash);
        LayoutContainer.SetAnchorPreset(_flash, LayoutContainer.LayoutPreset.Wide);
        _flashExpires = _timing.CurTime + TimeSpan.FromSeconds(1);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_flash == null)
            return;

        if (_timing.CurTime >= _flashExpires)
            ClearFlash();
        else
            _flash.Modulate = Color.White.WithAlpha((float) (_flashExpires - _timing.CurTime).TotalSeconds);
    }

    public override void Shutdown()
    {
        Clear();
        base.Shutdown();
    }

    private void ClearFlash()
    {
        _flash?.Dispose();
        _flash = null;
    }

    private void Clear()
    {
        ClearFlash();
        _statusLines.Clear();
    }
}
