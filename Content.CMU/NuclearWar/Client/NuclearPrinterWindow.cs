using System.Numerics;
using Content.Client.Administration.Managers;
using Content.Client.CMU14.Interface;
using Content.Shared.Administration;
using Content.Shared.CMU14.NuclearWar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.NuclearWar;

public sealed class CMUNuclearPrinterBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NuclearPrinterWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<NuclearPrinterWindow>();
        _window.RunButton.OnPressed += _ => SendMessage(new CMUNuclearRunMsg());
        if (_window.Admin is { } admin)
        {
            admin.Complete.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.CompleteStage));
            admin.RemoveStage.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.RemoveStage));
            admin.AddStage.OnPressed += _ => SendMessage(new CMUNuclearAdminMsg(CMUNuclearAdminAction.AddStage));
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CMUNuclearPrinterBuiState printer)
            _window?.UpdateState(printer);
    }
}

/// <summary>
///     The disk generator terminal, after TGMC's: overall progress, the running segment, and a button to run the next
///     segment or print the finished disk.
/// </summary>
public sealed class NuclearPrinterWindow : DefaultWindow
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IClientAdminManager _admins = default!;
    public readonly Button RunButton;

    /// <summary>Shown to admins only; the server checks again.</summary>
    public readonly (Button Complete, Button RemoveStage, Button AddStage)? Admin;
    private readonly CrtConsoleKit _kit;
    private readonly Label _subheading;
    private readonly Label _stages;
    private readonly Label _segment;
    private readonly ProgressBar _total;
    private readonly ProgressBar _current;
    private readonly RichTextLabel _status;
    private CMUNuclearPrinterBuiState? _state;

    public NuclearPrinterWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("cmu-nw-ui-printer-title");
        MinSize = SetSize = new Vector2(420, 340);

        _kit = new CrtConsoleKit();
        _kit.Root.AddChild(_kit.Header(Loc.GetString("cmu-nw-ui-printer-title"), out _subheading));

        _kit.Root.AddChild(_kit.Section(Loc.GetString("cmu-nw-ui-progress"), out var progress));
        _stages = CrtConsoleKit.Text(string.Empty, _kit.Bold, CrtTerminalPalette.TextBright);
        progress.AddChild(_stages);
        _total = NuclearBombWindow.Bar(CrtTerminalPalette.Accent);
        _total.MinHeight = 18;
        progress.AddChild(_total);
        _segment = CrtConsoleKit.Text(string.Empty, _kit.Body, CrtTerminalPalette.Text);
        progress.AddChild(_segment);
        _current = NuclearBombWindow.Bar(CrtTerminalPalette.Caution);
        progress.AddChild(_current);

        _status = CrtConsoleKit.Wrapping(string.Empty, CrtTerminalPalette.Text);
        _status.VerticalExpand = true;
        _kit.Root.AddChild(_status);

        RunButton = new Button { HorizontalExpand = true, MinHeight = 36 };
        CmuButtonStyles.Apply(RunButton, CmuButtonStyles.Variant.Affirm);
        RunButton.Label.FontOverride = _kit.Bold;
        _kit.Root.AddChild(RunButton);

        if (_admins.HasFlag(AdminFlags.Admin))
        {
            MinSize = SetSize = new Vector2(420, 420);
            _kit.Root.AddChild(_kit.Section(Loc.GetString("cmu-nw-ui-admin"), out var adminColumn));
            var adminRow = CrtConsoleKit.Row();
            var complete = NuclearBombWindow.AdminButton(_kit, "cmu-nw-ui-admin-complete");
            var remove = NuclearBombWindow.AdminButton(_kit, "cmu-nw-ui-admin-remove-stage");
            var add = NuclearBombWindow.AdminButton(_kit, "cmu-nw-ui-admin-add-stage");
            adminRow.AddChild(complete);
            adminRow.AddChild(remove);
            adminRow.AddChild(add);
            adminColumn.AddChild(adminRow);
            Admin = (complete, remove, add);
        }

        Contents.AddChild(_kit.Tube);
    }

    public void UpdateState(CMUNuclearPrinterBuiState state)
    {
        _state = state;
        var color = Loc.GetString("cmu-nw-" + state.Channel);
        Title = Loc.GetString("cmu-nw-ui-printer-heading", ("color", color));
        _subheading.Text = Loc.GetString("cmu-nw-ui-printer-sub");
        _total.ForegroundStyleBoxOverride = new StyleBoxFlat { BackgroundColor = state.Tint };
        var status = new FormattedMessage();
        status.PushColor(CrtTerminalPalette.Text);
        status.AddText(state.Status);
        status.Pop();
        _status.SetMessage(status);
        RunButton.Text = state.Action;
        RunButton.Disabled = !state.CanRun;
        if (Admin is { } admin)
        {
            admin.Complete.Disabled = state.Completed >= state.Total;
            admin.RemoveStage.Disabled = state.Total <= 1;
            admin.AddStage.Disabled = state.Total >= NuclearRules.MaxStages;
        }
        UpdateProgress();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_state?.StageEnd != null)
            UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (_state is not { } state)
            return;

        var stage = TimeSpan.FromSeconds(NuclearRules.StageSeconds);
        var left = state.StageEnd is { } end ? end - _timing.CurTime : TimeSpan.Zero;
        if (left < TimeSpan.Zero)
            left = TimeSpan.Zero;
        var fraction = state.StageEnd != null ? (float) (1 - left / stage) : 0f;
        _stages.Text = Loc.GetString("cmu-nw-ui-stages", ("done", state.Completed), ("total", state.Total));
        _total.Value = (state.Completed + fraction) / state.Total;
        _current.Value = fraction;
        _segment.Text = state.StageEnd != null
            ? Loc.GetString("cmu-nw-ui-segment-running", ("time", $"{(int) left.TotalMinutes:00}:{left.Seconds:00}"))
            : Loc.GetString("cmu-nw-ui-segment-idle");
    }
}
