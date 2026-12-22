using System.Numerics;
using Content.Client.Administration.Managers;
using Content.Client.CMU14.Interface;
using Content.Client.UserInterface.Controls;
using Content.Shared.Administration;
using Content.Shared.CMU14.NuclearWar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.NuclearWar;

public sealed class CMUNuclearBombBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NuclearBombWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<NuclearBombWindow>();
        for (var i = 0; i < _window.DiskButtons.Length; i++)
        {
            var slot = i;
            _window.DiskButtons[i].OnPressed += _ => SendMessage(new CMUNuclearDiskMsg(slot));
        }
        _window.AnchorButton.OnPressed += _ => SendMessage(new CMUNuclearAnchorMsg());
        _window.SafetyButton.OnPressed += _ => SendMessage(new CMUNuclearSafetyMsg());
        _window.StartButton.OnPressed += _ => SendMessage(new CMUNuclearStartMsg());
        if (_window.Admin is { } admin)
        {
            admin.SpawnDisks.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.SpawnDisks));
            admin.AddMinute.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.AddMinute));
            admin.RemoveMinute.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.RemoveMinute));
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CMUNuclearBombBuiState bomb)
            _window?.UpdateState(bomb);
    }
}

/// <summary>
///     The bomb's control panel, after TGMC's: three disk slots, then the anchor bolts, the safety and the timer,
///     which only unlock once every disk is in.
/// </summary>
public sealed class NuclearBombWindow : DefaultWindow
{
    private static readonly Color[] Tints = [Color.FromHex("#FF6868"), Color.FromHex("#64FF97"), Color.FromHex("#64ACFF")];

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IClientAdminManager _admins = default!;
    public readonly Button[] DiskButtons = new Button[NuclearRules.Channels.Length];
    public readonly Button AnchorButton;
    public readonly Button SafetyButton;
    public readonly ConfirmButton StartButton;
    private readonly Label[] _diskStates = new Label[NuclearRules.Channels.Length];
    private readonly PanelContainer _tag;
    private readonly Label _tagText;
    private readonly Label _subheading;
    private readonly Label _timer;
    private readonly ProgressBar _countdown;
    private readonly Label _hint;
    private TimeSpan? _deadline;
    private int _finalSeconds = NuclearRules.FinalSeconds;

    /// <summary>Shown to admins only; the server checks again.</summary>
    public readonly (Button SpawnDisks, Button AddMinute, Button RemoveMinute)? Admin;

    public NuclearBombWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("cmu-nw-ui-bomb-title");
        MinSize = SetSize = new Vector2(440, 470);

        var kit = new CrtConsoleKit();
        _tag = kit.Tag(out _tagText);
        kit.Root.AddChild(kit.Header(Loc.GetString("cmu-nw-ui-bomb-heading"), out _subheading, _tag));

        kit.Root.AddChild(kit.Section(Loc.GetString("cmu-nw-ui-timer"), out var timerColumn));
        _timer = CrtConsoleKit.Text("10:00", kit.Huge, CrtTerminalPalette.TextDim);
        _timer.HorizontalAlignment = HAlignment.Center;
        timerColumn.AddChild(_timer);
        _countdown = Bar(CrtTerminalPalette.Alert);
        timerColumn.AddChild(_countdown);

        kit.Root.AddChild(kit.Section(Loc.GetString("cmu-nw-ui-disks"), out var diskColumn));
        for (var i = 0; i < DiskButtons.Length; i++)
        {
            var row = CrtConsoleKit.Row();
            var name = Loc.GetString("cmu-nw-ui-disk-name", ("color", Loc.GetString("cmu-nw-" + NuclearRules.Channels[i])));
            row.AddChild(kit.Chip(name, Tints[i]));
            _diskStates[i] = CrtConsoleKit.Text(string.Empty, kit.Body, CrtTerminalPalette.Text);
            _diskStates[i].HorizontalExpand = true;
            _diskStates[i].VerticalAlignment = VAlignment.Center;
            row.AddChild(_diskStates[i]);
            DiskButtons[i] = Action(kit, CmuButtonStyles.Variant.Neutral);
            DiskButtons[i].HorizontalExpand = false;
            DiskButtons[i].MinWidth = 96;
            row.AddChild(DiskButtons[i]);
            diskColumn.AddChild(row);
        }

        kit.Root.AddChild(kit.Section(Loc.GetString("cmu-nw-ui-controls"), out var controlColumn));
        var controls = CrtConsoleKit.Row();
        AnchorButton = Action(kit, CmuButtonStyles.Variant.Caution);
        SafetyButton = Action(kit, CmuButtonStyles.Variant.Caution);
        StartButton = new ConfirmButton
        {
            Text = Loc.GetString("cmu-nw-ui-start"),
            ConfirmationText = Loc.GetString("cmu-nw-ui-confirm"),
            HorizontalExpand = true,
            MinHeight = 34,
        };
        CmuButtonStyles.Apply(StartButton, CmuButtonStyles.Variant.Danger);
        StartButton.Label.FontOverride = kit.Bold;
        controls.AddChild(AnchorButton);
        controls.AddChild(SafetyButton);
        controls.AddChild(StartButton);
        controlColumn.AddChild(controls);
        _hint = CrtConsoleKit.Text(string.Empty, kit.Small, CrtTerminalPalette.TextDim);
        controlColumn.AddChild(_hint);

        if (_admins.HasFlag(AdminFlags.Admin))
        {
            MinSize = SetSize = new Vector2(440, 550);
            kit.Root.AddChild(kit.Section(Loc.GetString("cmu-nw-ui-admin"), out var adminColumn));
            var adminRow = CrtConsoleKit.Row();
            var spawn = AdminButton(kit, "cmu-nw-ui-admin-disks");
            var add = AdminButton(kit, "cmu-nw-ui-admin-add-minute");
            var remove = AdminButton(kit, "cmu-nw-ui-admin-remove-minute");
            adminRow.AddChild(spawn);
            adminRow.AddChild(add);
            adminRow.AddChild(remove);
            adminColumn.AddChild(adminRow);
            Admin = (spawn, add, remove);
        }

        Contents.AddChild(kit.Tube);
    }

    internal static Button AdminButton(CrtConsoleKit kit, string text)
    {
        var button = Action(kit, CmuButtonStyles.Variant.Neutral);
        button.Text = Loc.GetString(text);
        return button;
    }

    public void UpdateState(CMUNuclearBombBuiState state)
    {
        _deadline = state.Deadline;
        _finalSeconds = state.FinalSeconds;
        var armed = state.Deadline != null;
        var inserted = 0;
        for (var i = 0; i < DiskButtons.Length && i < state.Disks.Length; i++)
        {
            var present = state.Disks[i];
            inserted += present ? 1 : 0;
            _diskStates[i].Text = Loc.GetString(present ? "cmu-nw-ui-disk-in" : "cmu-nw-ui-disk-out");
            _diskStates[i].FontColorOverride = present ? CrtTerminalPalette.TextBright : CrtTerminalPalette.TextDim;
            DiskButtons[i].Text = Loc.GetString(present ? "cmu-nw-ui-eject" : "cmu-nw-ui-insert");
            DiskButtons[i].Disabled = armed;
        }

        var authorized = inserted == NuclearRules.Channels.Length;
        AnchorButton.Text = Loc.GetString(state.Anchored ? "cmu-nw-ui-unanchor" : "cmu-nw-ui-anchor");
        AnchorButton.Disabled = armed || !authorized;
        SafetyButton.Text = Loc.GetString(state.Safety ? "cmu-nw-ui-safety-disable" : "cmu-nw-ui-safety-enable");
        SafetyButton.Disabled = armed || !authorized;
        StartButton.Disabled = armed || !authorized || !state.Anchored || state.Safety;
        if (Admin is { } admin)
        {
            admin.SpawnDisks.Disabled = armed || authorized;
            admin.AddMinute.Disabled = !armed;
            admin.RemoveMinute.Disabled = !armed;
        }

        _subheading.Text = Loc.GetString("cmu-nw-ui-bomb-status", ("disks", inserted),
            ("anchor", Loc.GetString(state.Anchored ? "cmu-nw-ui-anchored-short" : "cmu-nw-ui-loose-short")),
            ("safety", Loc.GetString(state.Safety ? "cmu-nw-ui-safe-short" : "cmu-nw-ui-unsafe-short")));
        var (tag, color) = armed ? ("cmu-nw-ui-tag-armed", CrtTerminalPalette.Alert)
            : authorized ? ("cmu-nw-ui-tag-ready", CrtTerminalPalette.Caution)
            : ("cmu-nw-ui-tag-locked", CrtTerminalPalette.Surface4);
        CrtConsoleKit.SetTag(_tag, _tagText, Loc.GetString(tag), color);
        _hint.Text = Loc.GetString(armed ? "cmu-nw-ui-hint-armed"
            : !authorized ? "cmu-nw-ui-hint-disks"
            : !state.Anchored ? "cmu-nw-ui-hint-anchor"
            : state.Safety ? "cmu-nw-ui-hint-safety"
            : "cmu-nw-ui-hint-start");
        UpdateTimer();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_deadline != null)
            UpdateTimer();
    }

    private void UpdateTimer()
    {
        var total = TimeSpan.FromSeconds(_finalSeconds);
        var left = _deadline is { } end ? end - _timing.CurTime : total;
        // An admin can add time past the usual countdown.
        if (left > total)
            total = left;
        if (left < TimeSpan.Zero)
            left = TimeSpan.Zero;
        _timer.Text = $"{(int) left.TotalMinutes:00}:{left.Seconds:00}";
        _timer.FontColorOverride = _deadline != null ? CrtTerminalPalette.Alert : CrtTerminalPalette.TextDim;
        _countdown.Value = (float) (left / total);
    }

    private static Button Action(CrtConsoleKit kit, CmuButtonStyles.Variant variant)
    {
        var button = new Button { HorizontalExpand = true, MinHeight = 34 };
        CmuButtonStyles.Apply(button, variant);
        button.Label.FontOverride = kit.Bold;
        return button;
    }

    internal static ProgressBar Bar(Color fill)
    {
        return new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            MinHeight = 14,
            HorizontalExpand = true,
            BackgroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = CrtTerminalPalette.Surface3 },
            ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = fill },
        };
    }
}
