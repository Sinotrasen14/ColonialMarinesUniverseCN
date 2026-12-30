using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Eui;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>Opens the loadout admin window, with the viewer beside it for one loadout.</summary>
[UsedImplicitly]
public sealed class CMULoadoutAdminEui : BaseEui
{
    private readonly CMULoadoutAdminWindow _window = new();
    private CMULoadoutViewerWindow? _viewer;

    public override void Opened()
    {
        base.Opened();
        _window.OnSend += SendMessage;
        _window.OnClose += OnWindowClosed;
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window.OnClose -= OnWindowClosed;
        _window.Close();
        _viewer?.Close();
    }

    private void OnWindowClosed()
    {
        SendMessage(new CloseEuiMessage());
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMULoadoutAdminEuiState data)
            _window.SetState(data);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not CMULoadoutAdminViewMsg view)
            return;

        _viewer ??= new CMULoadoutViewerWindow();
        _viewer.SetInspected(view.Loadout, view.Owner);
        if (_viewer.IsOpen)
            _viewer.MoveToFront();
        else
            _viewer.OpenCenteredRight();
    }
}

/// <summary>
///     On the left the loadouts public this round and who may not share, on the right what a player has saved.
/// </summary>
public sealed partial class CMULoadoutAdminWindow : CMUTerminalWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    public event Action<EuiMessageBase>? OnSend;

    private readonly Label _sharedHeading;
    private readonly BoxContainer _shared;
    private readonly Label _blockedHeading;
    private readonly BoxContainer _blocked;
    private readonly LineEdit _player;
    private readonly Label _savedHeading;
    private readonly BoxContainer _saved;
    private string _filter = string.Empty;
    private CMULoadoutAdminEuiState? _state;

    public CMULoadoutAdminWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("cmu-loadout-admin-title");
        MinSize = new Vector2(860, 440);
        SetSize = new Vector2(1080, 620);

        var header = new TerminalHeader(Term, Loc.GetString("cmu-loadout-admin-heading"));
        header.Network.Text = Loc.GetString("cmu-loadout-admin-hint");
        header.SetTag(Loc.GetString("cmu-loadout-admin-tag"), CrtTerminalPalette.Caution);
        Term.Root.AddChild(header.Root);

        var body = CrtConsoleKit.Row(10);
        body.VerticalExpand = true;

        var shared = Term.Section(out var sharedColumn, out _sharedHeading);
        sharedColumn.AddChild(Term.SearchField(Loc.GetString("cmu-loadout-admin-filter"), text =>
        {
            _filter = text;
            Rebuild();
        }));
        sharedColumn.AddChild(CMUVendorTerminal.Scroll(3, out _shared));
        _blockedHeading = CrtConsoleKit.Text(string.Empty, Term.Bold, CrtTerminalPalette.Accent);
        sharedColumn.AddChild(_blockedHeading);
        _blocked = CrtConsoleKit.Column(3);
        sharedColumn.AddChild(_blocked);
        body.AddChild(shared);

        var saved = Term.Section(out var savedColumn, out _savedHeading);
        var lookup = CrtConsoleKit.Row(4);
        _player = Term.SearchField(Loc.GetString("cmu-loadout-admin-player"), _ => { });
        _player.IsValid = text => text.Length <= CMULoadoutSlots.MaxPlayerNameLength;
        _player.OnTextEntered += _ => Lookup(_player.Text);
        lookup.AddChild(_player);
        AddButton(lookup, "lookup", () => Lookup(_player.Text), CmuButtonStyles.Variant.Affirm);
        savedColumn.AddChild(lookup);
        savedColumn.AddChild(CMUVendorTerminal.Scroll(3, out _saved));
        body.AddChild(saved);

        Term.Root.AddChild(body);
        Rebuild();
    }

    private void Lookup(string player)
    {
        player = player.Trim();
        if (player.Length > 0)
            OnSend?.Invoke(new CMULoadoutAdminLookupMsg(player));
    }

    public void SetState(CMULoadoutAdminEuiState state)
    {
        _state = state;
        Rebuild();
    }

    private void Rebuild()
    {
        var shared = _state?.Shared ?? new List<CMULoadoutAdminEntry>();
        _sharedHeading.Text = Loc.GetString("cmu-loadout-admin-shared", ("count", shared.Count));
        _shared.RemoveAllChildren();
        foreach (var entry in shared.Where(Matches))
        {
            var row = AddEntry(_shared, entry, Loc.GetString("cmu-loadout-admin-by", ("character", entry.Character), ("username", entry.Owner.Username)));
            AddButton(row, "remove", () => OnSend?.Invoke(new CMULoadoutAdminRemoveMsg(entry.Id)), CmuButtonStyles.Variant.Danger, true);
            AddButton(row, "owner", () =>
            {
                _player.Text = entry.Owner.Username;
                Lookup(entry.Owner.Username);
            });
            AddBlockButton(row, entry.Owner);
        }

        if (_shared.ChildCount == 0)
            AddNotice(_shared, Loc.GetString(shared.Count == 0 ? "cmu-loadout-admin-none-shared" : "cmu-loadout-admin-none-match"));

        var blocked = _state?.Blocked ?? new List<CMULoadoutAdminPlayer>();
        _blockedHeading.Visible = blocked.Count > 0;
        _blockedHeading.Text = Loc.GetString("cmu-loadout-admin-blocked", ("count", blocked.Count));
        _blocked.RemoveAllChildren();
        foreach (var player in blocked)
        {
            _blocked.AddChild(CMUVendorTerminal.ListRow(false, out var row));
            Term.Name(row, player.Username);
            AddBlockButton(row, player);
        }

        _saved.RemoveAllChildren();
        var saved = _state?.Saved ?? new List<CMULoadoutAdminEntry>();
        if (_state?.Player is not { } owner)
        {
            _savedHeading.Text = Loc.GetString("cmu-loadout-admin-saved-none");
            AddNotice(_saved, _state?.Notice ?? Loc.GetString("cmu-loadout-admin-saved-hint"));
            return;
        }

        _savedHeading.Text = Loc.GetString("cmu-loadout-admin-saved",
            ("player", owner.Username.ToUpperInvariant()), ("count", saved.Count), ("max", CMULoadoutSlots.MaxSavedLoadouts));
        if (_state.Notice != null)
        {
            AddNotice(_saved, _state.Notice);
            return;
        }

        _saved.AddChild(CMUVendorTerminal.ListRow(false, out var ownerRow));
        Term.Name(ownerRow, owner.Username);
        AddBlockButton(ownerRow, owner);
        foreach (var entry in saved)
        {
            AddEntry(_saved, entry, null);
        }

        if (saved.Count == 0)
            AddNotice(_saved, Loc.GetString("cmu-loadout-admin-saved-empty"));
    }

    private bool Matches(CMULoadoutAdminEntry entry)
    {
        return new[] { entry.Character, entry.Owner.Username, entry.Loadout.Name, entry.Note }
            .Any(t => t?.Contains(_filter, StringComparison.OrdinalIgnoreCase) == true);
    }

    private void AddNotice(BoxContainer list, string text)
    {
        var notice = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(2, 4) };
        notice.SetMessage(text, defaultColor: CrtTerminalPalette.TextDim);
        list.AddChild(notice);
    }

    /// <summary>Lists a loadout over a few lines. Returns the row its buttons go in.</summary>
    private BoxContainer AddEntry(BoxContainer list, CMULoadoutAdminEntry entry, string? owner)
    {
        var loadout = entry.Loadout;
        var panel = CMUVendorTerminal.ListRow(false, out var row);
        list.AddChild(panel);
        var lines = CrtConsoleKit.Column(3);
        lines.HorizontalExpand = true;
        row.AddChild(lines);

        var title = CrtConsoleKit.Row(4);
        Term.Name(title, loadout.Name);
        if (entry.Id == 0 && loadout.Public)
            Term.Tag(title, Loc.GetString("cmu-loadout-terminal-tag-public"), CrtTerminalPalette.Accent);
        lines.AddChild(title);

        if (owner != null)
            AddLine(owner, CrtTerminalPalette.Text);

        var known = _prototypes.HasIndex<CMULoadoutCategoryPrototype>(loadout.Category);
        AddLine(Loc.GetString("cmu-loadout-admin-details",
            ("faction", loadout.Faction ?? "-"),
            ("role", Term.System.RoleName(loadout.Category)),
            ("items", loadout.Items)), CrtTerminalPalette.TextDim);
        if (entry.Note != null)
            AddLine(Loc.GetString("cmu-loadout-viewer-note-line", ("note", entry.Note)), CrtTerminalPalette.TextBright);
        // Why its owner may think it is lost.
        if (!known)
            AddLine(Loc.GetString("cmu-loadout-admin-role-gone"), CrtTerminalPalette.Alert);
        if (entry.GoneItems > 0)
            AddLine(Loc.GetString("cmu-loadout-admin-items-gone", ("count", entry.GoneItems)), CrtTerminalPalette.Alert);

        var buttons = CrtConsoleKit.Row(4);
        AddButton(buttons, "view", () => OnSend?.Invoke(new CMULoadoutAdminSelectMsg(entry.Id, loadout.Category, loadout.Name)), CmuButtonStyles.Variant.Affirm);
        lines.AddChild(buttons);
        return buttons;

        void AddLine(string text, Color color)
        {
            var line = CrtConsoleKit.Text(text, Term.Small, color);
            line.ClipText = true;
            line.ToolTip = text;
            line.MouseFilter = MouseFilterMode.Pass;
            lines.AddChild(line);
        }
    }

    private void AddBlockButton(BoxContainer row, CMULoadoutAdminPlayer player)
    {
        var blocked = _state?.Blocked.Exists(p => p.User == player.User) == true;
        AddButton(row, blocked ? "unblock" : "block", () => OnSend?.Invoke(new CMULoadoutAdminBlockMsg(player, !blocked)),
            blocked ? CmuButtonStyles.Variant.Affirm : CmuButtonStyles.Variant.Caution, !blocked);
    }

    private void AddButton(BoxContainer row, string key, Action onPressed, CmuButtonStyles.Variant variant = CmuButtonStyles.Variant.Neutral, bool confirm = false)
    {
        var button = Term.Button(Loc.GetString($"cmu-loadout-admin-{key}"), onPressed, variant, confirm);
        button.ToolTip = Loc.GetString($"cmu-loadout-admin-{key}-tooltip");
        row.AddChild(button);
    }
}
