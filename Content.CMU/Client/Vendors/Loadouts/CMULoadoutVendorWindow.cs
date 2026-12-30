using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     The loadout list as a terminal: roles on the left under sections that fold, as on role
///     selection, and on the right the saved loadouts of the open role with up, down and select, the
///     loadouts others made public this round under them, and buttons to save what you wear or import
///     someone else's loadout.
/// </summary>
public sealed partial class CMULoadoutVendorWindow : CMUTerminalWindow
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>What a button in a row asks of the vendor.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;
    public event Action? OnSave;
    public event Action? OnImport;

    public string? SelectedCategory { get; private set; }
    public TimeSpan NextPrint { get; private set; }

    private readonly TerminalHeader _header;
    private readonly Label _prompt;
    private readonly BoxContainer _sidebar;
    private readonly BoxContainer _list;
    private readonly LineEdit _search;
    private readonly Label _slots;
    private readonly Button _save;
    private readonly Button _import;
    private readonly List<RoleSection> _sections = new();
    private readonly Dictionary<string, RoleEntry> _roles = new();
    private List<ProtoId<CMULoadoutCategoryPrototype>> _categories = new();

    private CMULoadoutVendorListMsg? _data;
    private LocId? _networkName;
    private (string Category, string Name)? _viewing;
    private int? _viewingPublic;
    private bool _pickedRole;
    private float _statusAccumulator = float.MaxValue;

    public CMULoadoutVendorWindow()
    {
        IoCManager.InjectDependencies(this);

        MinSize = new Vector2(760, 440);
        SetSize = new Vector2(900, 600);

        var root = Term.Root;
        _header = new TerminalHeader(Term, Loc.GetString("cmu-loadout-terminal-heading"));
        root.AddChild(_header.Root);
        root.AddChild(Term.Prompt(out _prompt));

        var body = CrtConsoleKit.Row(10);
        body.VerticalExpand = true;
        var sideScroll = CMUVendorTerminal.Scroll(2, out _sidebar);
        sideScroll.HorizontalExpand = false;
        sideScroll.SetWidth = 260;
        body.AddChild(sideScroll);

        var content = CrtConsoleKit.Column(4);
        content.HorizontalExpand = true;
        _search = Term.SearchField(Loc.GetString("cmu-loadout-search-loadouts"), _ => Rebuild());
        content.AddChild(_search);
        content.AddChild(CMUVendorTerminal.Scroll(3, out _list));
        body.AddChild(content);
        root.AddChild(body);

        var footer = CrtConsoleKit.Strip(CrtTerminalPalette.Surface1);
        var row = CrtConsoleKit.Row();
        _save = Term.Button(Loc.GetString("cmu-loadout-vendor-save-button"), CmuButtonStyles.Variant.Affirm);
        _save.OnPressed += _ => OnSave?.Invoke();
        row.AddChild(_save);
        _import = Term.Button(Loc.GetString("cmu-loadout-vendor-import-button"));
        _import.OnPressed += _ => OnImport?.Invoke();
        row.AddChild(_import);
        row.AddChild(new Control { HorizontalExpand = true });
        _slots = CrtConsoleKit.Text(string.Empty, Term.Small, CrtTerminalPalette.TextDim);
        _slots.VerticalAlignment = VAlignment.Center;
        row.AddChild(_slots);
        footer.AddChild(row);
        root.AddChild(footer);

        Rebuild();
    }

    public void SetVendor(CMULoadoutVendorComponent vendor)
    {
        _networkName = vendor.Network;
        _header.SetEdge(vendor.AccentColor);

        BuildSidebar(vendor.Categories);
        if (vendor.Categories.Count > 0)
            SelectRole(vendor.Categories[0].Id);
    }

    /// <summary>Files the vendor's roles under their sections, in the order the vendor lists them, all folded.</summary>
    private void BuildSidebar(List<ProtoId<CMULoadoutCategoryPrototype>> categories)
    {
        _categories = categories;
        _sidebar.RemoveAllChildren();
        _sections.Clear();
        _roles.Clear();

        foreach (var category in categories)
        {
            if (!_prototypes.TryIndex(category, out var proto))
                continue;

            var section = _sections.Find(s => s.Title == proto.Section) ?? AddSection(proto.Section);
            var id = category.Id;
            var name = Loc.GetString(proto.Name);
            var button = Term.SidebarButton(name, false);
            button.OnPressed += _ =>
            {
                // Setting the text raises no event, and picking the role rebuilds the list anyway.
                _search.Text = string.Empty;
                SelectRole(id);
            };
            section.Roles.AddChild(button);
            _roles[id] = new RoleEntry(name, button, section);
        }

        foreach (var section in _sections)
        {
            section.Heading.Count.Text = section.Roles.ChildCount.ToString();
        }
    }

    private RoleSection AddSection(LocId title)
    {
        var name = Loc.GetString(title);
        var heading = Term.SidebarButton(name, true);
        var roles = CrtConsoleKit.Column(1);
        var section = new RoleSection(title, name, heading, roles);
        heading.OnPressed += _ => section.SetOpen(!roles.Visible);
        section.SetOpen(false);
        _sidebar.AddChild(heading);
        _sidebar.AddChild(roles);
        _sections.Add(section);
        return section;
    }

    public void SetLoadouts(CMULoadoutVendorListMsg list)
    {
        _data = list;
        NextPrint = list.NextPrint;
        _statusAccumulator = float.MaxValue;

        // Open on the user's own role with only its section unfolded.
        if (!_pickedRole && list.UserCategories.Count > 0)
        {
            _pickedRole = true;
            foreach (var section in _sections)
            {
                section.SetOpen(false);
            }

            SelectRole(list.UserCategories[0]);
            return;
        }

        Rebuild();
    }

    /// <summary>Searches as if typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        Rebuild();
    }

    /// <summary>Marks the loadout open in the viewer, or none.</summary>
    public void SetViewing(string? category, string? name)
    {
        SetViewing(category != null && name != null ? (category, name) : null, null);
    }

    /// <summary>Marks the public loadout open in the viewer.</summary>
    public void SetViewingPublic(int id)
    {
        SetViewing(null, id);
    }

    private void SetViewing((string Category, string Name)? own, int? publicId)
    {
        // Sent again after each change to the loadout, mostly with the same one open.
        if (_viewing == own && _viewingPublic == publicId)
            return;

        _viewing = own;
        _viewingPublic = publicId;
        Rebuild();
    }

    private void SelectRole(string category)
    {
        SelectedCategory = category;
        foreach (var (id, role) in _roles)
        {
            role.Button.SetSelected(id == category);
        }

        if (_roles.TryGetValue(category, out var selected))
            selected.Section.SetOpen(true);

        Rebuild();
    }

    /// <summary>Marks the user's own role and how many loadouts each role holds, shared ones included.</summary>
    private void UpdateSidebar()
    {
        var counts = new Dictionary<string, int>();
        if (_data is { Loaded: true } data)
        {
            foreach (var category in data.Loadouts.Select(l => l.Category).Concat(data.Public.Select(l => l.Category)))
            {
                counts[category] = counts.GetValueOrDefault(category) + 1;
            }
        }

        foreach (var (id, role) in _roles)
        {
            // The general role is everyone's, so only a role with jobs is marked as theirs.
            var own = _data?.UserCategories.Contains(id) == true &&
                      _prototypes.TryIndex<CMULoadoutCategoryPrototype>(id, out var proto) && proto.Jobs.Count > 0;
            role.Button.Text.Text = own ? Loc.GetString("cmu-loadout-role-yours", ("role", role.Name)) : role.Name;
            role.Button.Count.Text = counts.TryGetValue(id, out var count) ? count.ToString() : string.Empty;
        }
    }

    private void Rebuild()
    {
        _list.RemoveAllChildren();
        UpdateSidebar();

        var link = _data?.Linked switch
        {
            null => string.Empty,
            < 0 => Loc.GetString("cmu-loadout-terminal-link-local"),
            0 => Loc.GetString("cmu-loadout-terminal-link-none"),
            { } count => Loc.GetString("cmu-loadout-terminal-link-count", ("count", count)),
        };
        var network = Loc.GetString(_networkName ?? "cmu-loadout-terminal-network-default");
        _header.Network.Text = link.Length == 0 ? network : $"{network} · {link}";
        _header.Network.FontColorOverride = _data?.Linked == 0 ? CrtTerminalPalette.Caution : CrtTerminalPalette.TextDim;

        var loaded = _data?.Loaded ?? false;
        _save.Disabled = !loaded || SelectedCategory == null;
        _import.Disabled = !loaded;

        if (_data == null || !loaded)
        {
            _prompt.Text = Loc.GetString("cmu-loadout-terminal-prompt-loading");
            _slots.Text = string.Empty;
            return;
        }

        _slots.Text = Loc.GetString("cmu-loadout-terminal-slots",
            ("used", _data.Loadouts.Count), ("max", CMULoadoutSlots.MaxSavedLoadouts));

        if (_search.Text.Trim() is { Length: > 0 } search)
        {
            ShowSearch(_data, search);
            return;
        }

        var profile = SelectedCategory != null && _roles.TryGetValue(SelectedCategory, out var open) ? open.Name.ToUpperInvariant() : string.Empty;
        var index = 0;
        foreach (var loadout in _data.Loadouts)
        {
            if (loadout.Category != SelectedCategory)
                continue;

            index++;
            AddRow(loadout, index);
        }

        _prompt.Text = index == 0
            ? Loc.GetString("cmu-loadout-terminal-prompt-empty", ("profile", profile))
            : Loc.GetString("cmu-loadout-terminal-prompt", ("profile", profile), ("count", index));

        if (index == 0)
        {
            var empty = CrtConsoleKit.Text(Loc.GetString("cmu-loadout-vendor-empty-tab"), Term.Small, CrtTerminalPalette.TextDim);
            empty.Margin = new Thickness(8, 6);
            _list.AddChild(empty);
        }

        AddPublicRows("cmu-loadout-terminal-default-heading", _data.Public.FindAll(p => p.Default && p.Category == SelectedCategory));
        AddPublicRows("cmu-loadout-terminal-public-heading", _data.Public.FindAll(p => !p.Default && p.Category == SelectedCategory));
    }

    private void AddPublicRows(string title, List<CMUPublicLoadoutSummary> loadouts)
    {
        if (loadouts.Count == 0)
            return;

        var heading = CrtConsoleKit.Text(Loc.GetString(title, ("count", loadouts.Count)), Term.Bold, CrtTerminalPalette.Accent);
        heading.Margin = new Thickness(2, 10, 0, 2);
        _list.AddChild(heading);
        foreach (var loadout in loadouts)
        {
            AddPublicRow(loadout);
        }
    }

    /// <summary>Loadouts under any role whose name, role, platoon or sharer has <paramref name="search"/> in it.</summary>
    private void ShowSearch(CMULoadoutVendorListMsg data, string search)
    {
        var found = 0;
        foreach (var loadout in data.Loadouts)
        {
            if (Found(loadout.Category, loadout.Name, loadout.Faction))
                AddRow(loadout, ++found, searching: true);
        }

        foreach (var loadout in data.Public)
        {
            if (!Found(loadout.Category, loadout.Name, loadout.Faction, loadout.Owner))
                continue;

            found++;
            AddPublicRow(loadout, searching: true);
        }

        _prompt.Text = Loc.GetString("cmu-loadout-terminal-prompt-search", ("count", found));

        bool Found(string category, params string?[] texts)
        {
            // A loadout under none of this vendor's roles isn't listed here at all.
            return _roles.TryGetValue(category, out var role) &&
                   texts.Append(role.Name).Any(t => t?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);
        }
    }

    /// <summary>The vendor's roles by id, in its order, with the section each is in.</summary>
    public List<(string Id, string Name)> Roles()
    {
        var roles = new List<(string Id, string Name)>();
        foreach (var category in _categories)
        {
            if (_roles.TryGetValue(category, out var role))
                roles.Add((category, $"{role.Name} ({role.Section.Name})"));
        }

        return roles;
    }

    /// <summary>Loadouts with the names of the roles they go under: the open role first, then in the vendor's order.</summary>
    public List<(CMULoadoutSummary Loadout, string Role)> ByRole(List<CMULoadoutSummary> loadouts)
    {
        return loadouts
            .OrderBy(l => l.Category != SelectedCategory)
            .ThenBy(l => _categories.FindIndex(c => c.Id == l.Category))
            .Select(l => (l, RoleName(l.Category)))
            .ToList();
    }

    private string RoleName(string role)
    {
        return _roles.TryGetValue(role, out var entry) ? entry.Name : string.Empty;
    }

    /// <summary>Starts a loadout's line in the list with its number or mark, its name, and its role among search results.</summary>
    private BoxContainer StartRow(bool viewing, string mark, bool lit, string name, string category, bool searching)
    {
        _list.AddChild(CMUVendorTerminal.ListRow(viewing, out var row));
        var number = CrtConsoleKit.Text(mark, Term.Small, lit ? CrtTerminalPalette.Accent : CrtTerminalPalette.TextDim);
        number.VerticalAlignment = VAlignment.Center;
        number.MinWidth = 20;
        row.AddChild(number);
        Term.Name(row, name);
        if (searching)
            Term.Tag(row, RoleName(category).ToUpperInvariant());

        return row;
    }

    private Button AddButton(BoxContainer row, string text, BoundUserInterfaceMessage message, string? tooltip = null,
        CmuButtonStyles.Variant variant = CmuButtonStyles.Variant.Neutral)
    {
        var button = Term.Button(text, variant);
        button.ToolTip = tooltip;
        button.OnPressed += _ => OnSend?.Invoke(message);
        row.AddChild(button);
        return button;
    }

    private void AddSelect(BoxContainer row, BoundUserInterfaceMessage message)
    {
        AddButton(row, Loc.GetString("cmu-loadout-vendor-select"), message, variant: CmuButtonStyles.Variant.Affirm).MinWidth = 76;
    }

    private void AddRow(CMULoadoutSummary loadout, int index, bool searching = false)
    {
        var (category, name) = (loadout.Category, loadout.Name);
        var row = StartRow(_viewing == (category, name), index.ToString("00"), loadout.Pinned, name, category, searching);
        AddFactionTag(row, loadout.Faction);
        if (loadout.Public)
            Term.Tag(row, Loc.GetString("cmu-loadout-terminal-tag-public"), CrtTerminalPalette.Accent, Loc.GetString("cmu-loadout-vendor-public-tooltip"));

        Term.Tag(row, Loc.GetString("cmu-loadout-vendor-item-count", ("count", loadout.Items)));
        var pin = loadout.Pinned ? "cmu-loadout-vendor-unpin" : "cmu-loadout-vendor-pin";
        AddButton(row, Loc.GetString(pin), new CMULoadoutVendorPinMsg(category, name, !loadout.Pinned), Loc.GetString($"{pin}-tooltip")).MinWidth = 62;

        // The order is within a role, so it means nothing among search results.
        if (!searching)
        {
            AddButton(row, "▲", new CMULoadoutVendorMoveMsg(category, name, true), Loc.GetString("cmu-loadout-vendor-move-up"));
            AddButton(row, "▼", new CMULoadoutVendorMoveMsg(category, name, false), Loc.GetString("cmu-loadout-vendor-move-down"));
        }

        AddSelect(row, new CMULoadoutVendorSelectMsg(category, name));
    }

    /// <summary>A default kit or a loadout another player made public: who shared it in place of the order buttons.</summary>
    private void AddPublicRow(CMUPublicLoadoutSummary loadout, bool searching = false)
    {
        var row = StartRow(_viewingPublic == loadout.Id, "»", true, loadout.Name, loadout.Category, searching);
        if (!loadout.Default)
            Term.Tag(row, Loc.GetString("cmu-loadout-terminal-public-owner", ("owner", loadout.Owner.ToUpperInvariant())));
        if (_data?.IsNative(loadout.Faction) == false)
            AddFactionTag(row, loadout.Faction);

        Term.Tag(row, Loc.GetString("cmu-loadout-vendor-item-count", ("count", loadout.Items)));
        AddSelect(row, new CMULoadoutVendorPublicSelectMsg(loadout.Id));
    }

    /// <summary>The platoon a loadout was saved in; amber when it isn't the user's, so some of it may be swapped.</summary>
    private void AddFactionTag(BoxContainer row, string? faction)
    {
        if (faction == null)
            return;

        if (_data?.IsNative(faction) != false)
            Term.Tag(row, faction);
        else
            Term.Tag(row, Loc.GetString("cmu-loadout-terminal-tag-foreign", ("faction", faction)), CrtTerminalPalette.Caution,
                Loc.GetString("cmu-loadout-vendor-foreign-tooltip", ("faction", faction)));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _statusAccumulator += args.DeltaSeconds;
        if (_statusAccumulator < 0.25f)
            return;

        _statusAccumulator = 0;
        if (_data is not { Loaded: true })
            _header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-loading"), CrtTerminalPalette.Caution);
        else if (_timing.CurTime < NextPrint)
            _header.SetTag(DescribeTag(_timing.CurTime, NextPrint), CrtTerminalPalette.Caution);
        else
            _header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-ready"), CrtTerminalPalette.Accent);
    }

    public static string DescribeTag(TimeSpan now, TimeSpan nextPrint)
    {
        return Loc.GetString("cmu-loadout-terminal-tag-restock", ("time", FormatWait(nextPrint - now)));
    }

    /// <summary>A wait as 3:59, rounded up so it never reads 0:00 while still waiting.</summary>
    public static string FormatWait(TimeSpan left)
    {
        var seconds = Math.Max(0, (int) Math.Ceiling(left.TotalSeconds));
        return $"{seconds / 60}:{seconds % 60:D2}";
    }

    public static string DescribeCooldown(TimeSpan now, TimeSpan nextPrint)
    {
        var left = nextPrint - now;
        return left > TimeSpan.Zero
            ? Loc.GetString("cmu-loadout-vendor-status-reloading", ("time", FormatWait(left)))
            : Loc.GetString("cmu-loadout-vendor-status-ready");
    }

    /// <summary>A role on the sidebar.</summary>
    private sealed record RoleEntry(string Name, CMUTerminalSidebarButton Button, RoleSection Section);

    /// <summary>A section of the sidebar: a heading that folds the roles under it.</summary>
    private sealed record RoleSection(LocId Title, string Name, CMUTerminalSidebarButton Heading, BoxContainer Roles)
    {
        public void SetOpen(bool open)
        {
            Roles.Visible = open;
            Heading.Text.Text = $"{(open ? "▼" : "►")} {Name}";
        }
    }
}
