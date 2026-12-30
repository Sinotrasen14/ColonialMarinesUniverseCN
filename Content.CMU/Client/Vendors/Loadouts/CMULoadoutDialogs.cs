using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     A terminal prompt: the name for a new loadout, a new name for one, or the
///     player to import from.
/// </summary>
public sealed class CMULoadoutNameWindow : CMUTerminalWindow
{
    /// <summary>The role to duplicate into, else empty; then the text entered.</summary>
    public event Action<string, string>? OnSubmit;

    private readonly CMULoadoutNameMode _mode;
    private string _role = string.Empty;
    private readonly LineEdit _name = new() { HorizontalExpand = true };

    /// <param name="loadout">The name of the loadout this is about, when it is one already saved.</param>
    /// <param name="text">What to start with in the field.</param>
    /// <param name="roles">Roles to choose from when duplicating, by id.</param>
    /// <param name="role">The role chosen to begin with.</param>
    public CMULoadoutNameWindow(CMULoadoutNameMode mode, string? loadout = null, string? text = null,
        List<(string Id, string Name)>? roles = null, string? role = null)
    {
        _mode = mode;
        var key = mode.ToString().ToLowerInvariant();
        Title = Loc.GetString($"cmu-loadout-vendor-{key}-title");
        MinSize = new Vector2(540, roles != null ? 250 : 210);
        SetSize = MinSize;

        var root = Term.Root;
        var header = new TerminalHeader(Term, Loc.GetString($"cmu-loadout-terminal-{key}-heading"));
        header.Network.Text = Loc.GetString($"cmu-loadout-vendor-{key}-hint", ("name", (loadout ?? string.Empty).ToUpperInvariant()));
        header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-input"), CrtTerminalPalette.Accent);
        root.AddChild(header.Root);

        root.AddChild(Field(Loc.GetString(mode switch
        {
            CMULoadoutNameMode.Import => "cmu-loadout-vendor-import-player",
            CMULoadoutNameMode.Note => "cmu-loadout-vendor-note-text",
            _ => "cmu-loadout-vendor-save-name",
        }), _name));
        if (roles is { Count: > 0 })
            root.AddChild(RoleField(roles, role));

        root.AddChild(new Control { VerticalExpand = true });

        var buttons = CrtConsoleKit.Row();
        buttons.HorizontalAlignment = HAlignment.Right;
        var submit = Term.Button(Loc.GetString($"cmu-loadout-vendor-{key}-confirm"),
            CmuButtonStyles.Variant.Affirm);
        submit.OnPressed += _ => Submit();
        buttons.AddChild(submit);
        var cancel = Term.Button(Loc.GetString("cmu-loadout-vendor-cancel"));
        cancel.OnPressed += _ => Close();
        buttons.AddChild(cancel);
        root.AddChild(buttons);

        var max = mode switch
        {
            CMULoadoutNameMode.Note => CMULoadoutSlots.MaxNoteLength,
            CMULoadoutNameMode.Import => CMULoadoutSlots.MaxPlayerNameLength,
            _ => CMULoadoutSlots.MaxNameLength,
        };
        _name.IsValid = entered => entered.Length <= max;
        if (text != null)
        {
            _name.Text = text;
            _name.SelectAllOnFocus = true;
        }

        _name.OnTextEntered += _ => Submit();
        OnOpen += () => _name.GrabKeyboardFocus();
    }

    private BoxContainer RoleField(List<(string Id, string Name)> roles, string? selected)
    {
        var choice = new OptionButton
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 2),
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = CrtTerminalPalette.Surface2,
                BorderColor = CrtTerminalPalette.Line,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 6,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 3,
                ContentMarginBottomOverride = 3,
            },
        };
        for (var i = 0; i < roles.Count; i++)
        {
            choice.AddItem(roles[i].Name, i);
        }

        var index = Math.Max(0, roles.FindIndex(r => r.Id == selected));
        choice.SelectId(index);
        _role = roles[index].Id;
        choice.OnItemSelected += args =>
        {
            choice.SelectId(args.Id);
            _role = roles[args.Id].Id;
        };
        return Field(Loc.GetString("cmu-loadout-vendor-duplicate-role"), choice);
    }

    private BoxContainer Field(string label, LineEdit edit)
    {
        edit.Margin = new Thickness(0, 2);
        Term.Keyboard(edit);
        return Field(label, (Control) edit);
    }

    private BoxContainer Field(string label, Control edit)
    {
        var row = CrtConsoleKit.Row(6);
        var caption = CrtConsoleKit.Text($"> {label.ToUpperInvariant()}:", Term.Bold, CrtTerminalPalette.Accent);
        caption.MinWidth = 130;
        caption.VerticalAlignment = VAlignment.Center;
        row.AddChild(caption);
        row.AddChild(edit);
        return row;
    }

    private void Submit()
    {
        var name = _name.Text.Trim();
        // An empty note takes the old one off.
        if (name.Length == 0 && _mode != CMULoadoutNameMode.Note)
            return;

        OnSubmit?.Invoke(_role, name);
        Close();
    }
}

/// <summary>What a <see cref="CMULoadoutNameWindow"/> asks for.</summary>
public enum CMULoadoutNameMode : byte
{
    Save,
    Import,
    Rename,
    Duplicate,
    Note,
}

/// <summary>Another player's saved kits, to pick one to look over and import.</summary>
public sealed class CMULoadoutImportWindow : CMUTerminalWindow
{
    /// <summary>VIEW on a kit.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    private readonly List<(CMULoadoutSummary Loadout, string Role)> _loadouts;
    private readonly BoxContainer _list;

    /// <param name="loadouts">The kits and the names of their roles, in the order to list them.</param>
    public CMULoadoutImportWindow(string player, List<(CMULoadoutSummary Loadout, string Role)> loadouts)
    {
        _loadouts = loadouts;
        Title = Loc.GetString("cmu-loadout-vendor-import-title");
        MinSize = new Vector2(520, 320);
        SetSize = new Vector2(600, 440);

        var header = new TerminalHeader(Term, Loc.GetString("cmu-loadout-import-list-heading", ("player", player)));
        header.Network.Text = Loc.GetString("cmu-loadout-import-list-hint");
        header.SetTag(Loc.GetString("cmu-loadout-import-list-count", ("count", loadouts.Count)), CrtTerminalPalette.Accent);
        Term.Root.AddChild(header.Root);
        Term.Root.AddChild(Term.SearchField(Loc.GetString("cmu-loadout-import-list-search"), Rebuild));
        Term.Root.AddChild(CMUVendorTerminal.Scroll(3, out _list));
        Rebuild(string.Empty);
    }

    private void Rebuild(string search)
    {
        _list.RemoveAllChildren();
        foreach (var (loadout, role) in _loadouts)
        {
            if (!new[] { loadout.Name, loadout.Faction, role }.Any(t => t?.Contains(search, StringComparison.OrdinalIgnoreCase) == true))
                continue;

            _list.AddChild(CMUVendorTerminal.ListRow(false, out var row));
            Term.Name(row, loadout.Name);
            Term.Tag(row, role.ToUpperInvariant());
            if (loadout.Faction != null)
                Term.Tag(row, loadout.Faction);

            Term.Tag(row, Loc.GetString("cmu-loadout-vendor-item-count", ("count", loadout.Items)));

            var view = Term.Button(Loc.GetString("cmu-loadout-import-list-view"), CmuButtonStyles.Variant.Affirm);
            view.MinWidth = 76;
            view.OnPressed += _ => OnSend?.Invoke(new CMULoadoutVendorImportPickMsg(loadout.Category, loadout.Name));
            row.AddChild(view);
        }
    }
}
