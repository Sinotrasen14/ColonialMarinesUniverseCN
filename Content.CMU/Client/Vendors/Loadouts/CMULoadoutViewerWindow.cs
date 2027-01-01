using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     One loadout as a terminal record: its worn items on an inventory grid, with
///     print, overwrite and delete. Clicking a slot lists what is packed inside that item.
/// </summary>
public sealed partial class CMULoadoutViewerWindow : CMUTerminalWindow
{
    private static readonly Vector2 CellSize = new(64, 64);

    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>A list of replacements longer than this can be searched.</summary>
    private const int SearchableOptions = 8;

    private const string SlotTextures = "/Textures/Interface/Default/Slots/";

    /// <summary>The inventory grid, with the ears and neck under it.</summary>
    private static readonly (string Slot, string Texture)[] Grid =
    {
        ("eyes", "glasses"), ("head", "head"), ("mask", "mask"),
        ("jumpsuit", "uniform"), ("outerClothing", "suit"), ("gloves", "gloves"),
        ("belt", "belt"), ("shoes", "shoes"), ("suitstorage", "suit_storage"),
        ("back", "back"), ("pocket1", "pocket"), ("pocket2", "pocket"),
        ("ears", "ears"), ("neck", "neck"), ("ears2", "ears"),
    };

    /// <summary>What a button asks of the vendor.</summary>
    public event Action<BoundUserInterfaceMessage>? OnSend;

    /// <summary>RENAME, NOTE or DUPLICATE, which ask for text first, on the loadout shown.</summary>
    public event Action<CMULoadoutNameMode, CMUSavedLoadout>? OnDialog;

    /// <summary>Showing a kit an import would add, not one of the player's own.</summary>
    public bool Previewing => _mode == ViewerMode.Preview;

    /// <summary>The public loadout shown, when it is another player's rather than the player's own.</summary>
    public int? PublicId => _mode == ViewerMode.Public ? _publicId : null;

    [Flags]
    private enum ViewerMode : byte
    {
        /// <summary>One of the player's own loadouts.</summary>
        Own = 1,

        /// <summary>The same, with controls to change it on each line.</summary>
        Editing = 2,
        Preview = 4,
        Public = 8,

        /// <summary>Anyone's, opened by an admin to look at.</summary>
        Inspected = 16,
    }

    private readonly TerminalHeader _header;
    private readonly Label _prompt;
    private readonly GridContainer _grid;
    private readonly CMULoadoutFigure _figure;
    private readonly Label _detailTitle;
    private readonly BoxContainer _details;
    private readonly Button _print;
    private readonly Button _topUp;
    private readonly Button _share;
    private readonly RichTextLabel _note;
    private readonly List<(Button Button, ViewerMode Modes)> _buttons = new();
    private readonly BoxContainer _footer;
    private readonly Label _status;
    private ViewerMode _mode;
    private string? _previewPlayer;
    private int _publicId;
    private bool _isDefault;
    private bool _isPublic;

    private CMULoadoutStock? _stock;

    private CMUSavedLoadout? _loadout;
    private string? _selectedSlot;

    /// <summary>The saved item whose replacements are listed.</summary>
    private string? _choosing;

    /// <summary>Each item's place in the loadout, which <see cref="CMULoadoutStock.Missing"/> goes by.</summary>
    private readonly Dictionary<CMULoadoutItem, int> _places = new();
    private TimeSpan _nextPrint;
    private float _statusAccumulator = float.MaxValue;
    private CMULoadoutPictureWindow? _picture;

    public CMULoadoutViewerWindow()
    {
        IoCManager.InjectDependencies(this);

        Title = Loc.GetString("cmu-loadout-viewer-title");
        MinSize = new Vector2(780, 560);
        SetSize = new Vector2(850, 645);
        var root = Term.Root;
        _header = new TerminalHeader(Term, string.Empty);
        root.AddChild(_header.Root);
        root.AddChild(Term.Prompt(out _prompt));
        _prompt.Text = Loc.GetString("cmu-loadout-viewer-prompt");
        // Wraps, as a note can be longer than one line.
        _note = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(2, 0) };
        root.AddChild(_note);

        var body = CrtConsoleKit.Row(10);
        body.VerticalExpand = true;

        _grid = new GridContainer { Columns = 3, HSeparationOverride = 6, VSeparationOverride = 6, VerticalAlignment = VAlignment.Top };
        body.AddChild(_grid);
        _figure = new CMULoadoutFigure(Term);
        body.AddChild(_figure);

        var section = Term.Section(out var column, out _detailTitle);
        column.AddChild(CMUVendorTerminal.Scroll(2, out _details));
        column.VerticalExpand = true;
        body.AddChild(section);
        root.AddChild(body);

        var footer = CrtConsoleKit.Strip(CrtTerminalPalette.Surface1);
        _footer = CrtConsoleKit.Row();
        const ViewerMode printable = ViewerMode.Own | ViewerMode.Public;
        _print = AddButton("print", printable, () => Print(false), CmuButtonStyles.Variant.Affirm);
        _topUp = AddButton("top-up", printable, () => Print(true), CmuButtonStyles.Variant.Affirm);
        _share = AddButton("make-public", ViewerMode.Own, () => Send((c, n) => new CMULoadoutVendorSetPublicMsg(c, n, !_isPublic)));
        AddButton("duplicate", ViewerMode.Editing, () => OpenDialog(CMULoadoutNameMode.Duplicate));
        AddButton("note", ViewerMode.Editing, () => OpenDialog(CMULoadoutNameMode.Note));
        AddButton("rename", ViewerMode.Editing, () => OpenDialog(CMULoadoutNameMode.Rename));
        AddButton("picture", ViewerMode.Own | ViewerMode.Public | ViewerMode.Preview | ViewerMode.Inspected, ShowPicture);
        AddButton("copy", ViewerMode.Public, () => OnSend?.Invoke(new CMULoadoutVendorPublicCopyMsg(_publicId)));
        AddButton("overwrite", ViewerMode.Own, () => Send((c, n) => new CMULoadoutVendorOverwriteMsg(c, n)), CmuButtonStyles.Variant.Caution, confirm: true);
        AddButton("edit", ViewerMode.Own, () => SetEditing(true));
        AddButton("delete", ViewerMode.Editing, () => Send((c, n) => new CMULoadoutVendorDeleteMsg(c, n)), CmuButtonStyles.Variant.Danger, confirm: true);
        AddButton("done", ViewerMode.Editing, () => SetEditing(false), CmuButtonStyles.Variant.Affirm);
        AddButton("import", ViewerMode.Preview, () => OnSend?.Invoke(new CMULoadoutVendorImportConfirmMsg()), CmuButtonStyles.Variant.Affirm);
        AddButton("cancel", ViewerMode.Preview, Close);
        AddButton("close", ViewerMode.Public | ViewerMode.Inspected, Close);
        SetMode(ViewerMode.Own);

        // On its own line, so the buttons never squeeze it.
        _status = CrtConsoleKit.Text(string.Empty, Term.Small, CrtTerminalPalette.TextDim);
        _status.HorizontalExpand = true;
        _status.ClipText = true;
        var footerColumn = CrtConsoleKit.Column(4);
        footerColumn.AddChild(_status);
        footerColumn.AddChild(_footer);
        footer.AddChild(footerColumn);
        root.AddChild(footer);
        OnClose += () => _picture?.Close();
    }

    /// <summary>Opens the whole loadout on one page, to screenshot.</summary>
    private void ShowPicture()
    {
        if (_loadout == null)
            return;

        _picture ??= new CMULoadoutPictureWindow();
        _picture.Show(_loadout, UserInterfaceManager.WindowRoot.Size);
        if (!_picture.IsOpen)
            _picture.OpenCentered();
        else
            _picture.MoveToFront();
    }

    /// <summary>A button at the bottom, shown in <paramref name="modes"/>. Its text is cmu-loadout-viewer-<paramref name="key"/>.</summary>
    private Button AddButton(string key, ViewerMode modes, Action onPressed, CmuButtonStyles.Variant variant = CmuButtonStyles.Variant.Neutral, bool confirm = false)
    {
        var button = Term.Button(Loc.GetString($"cmu-loadout-viewer-{key}"), onPressed, variant, confirm);
        button.ToolTip = Loc.TryGetString($"cmu-loadout-viewer-{key}-tooltip", out var tooltip) ? tooltip : null;
        _footer.AddChild(button);
        _buttons.Add((button, modes));
        return button;
    }

    /// <summary>Sends a message about the player's own loadout on screen, by its category and name.</summary>
    private void Send(Func<string, string, BoundUserInterfaceMessage> message)
    {
        if (_loadout != null)
            OnSend?.Invoke(message(_loadout.Category, _loadout.Name));
    }

    private void OpenDialog(CMULoadoutNameMode dialog)
    {
        if (_loadout != null)
            OnDialog?.Invoke(dialog, _loadout);
    }

    private void Print(bool topUp)
    {
        if (_mode == ViewerMode.Public)
            OnSend?.Invoke(new CMULoadoutVendorPublicPrintMsg(_publicId, topUp));
        else
            Send((c, n) => new CMULoadoutVendorPrintMsg(c, n, topUp));
    }

    /// <summary>Shows or hides the controls that change the player's own loadout, as EDIT KIT and DONE do.</summary>
    public void SetEditing(bool editing)
    {
        SetMode(editing ? ViewerMode.Editing : ViewerMode.Own);
        BuildDetails();
    }

    private bool IsOwn => _mode is ViewerMode.Own or ViewerMode.Editing;

    public bool Matches(CMULoadoutSummary summary)
    {
        return IsOwn && _loadout?.Category == summary.Category && _loadout.Name == summary.Name;
    }

    public void SetVendor(CMULoadoutVendorComponent vendor)
    {
        _header.SetEdge(vendor.AccentColor);
    }

    public void SetNextPrint(TimeSpan nextPrint)
    {
        _nextPrint = nextPrint;
        _statusAccumulator = float.MaxValue;
    }

    /// <param name="isPublic">The player made it public this round.</param>
    /// <param name="stock">What the linked vendors could supply of it; null when they supply everything.</param>
    public void SetLoadout(CMUSavedLoadout loadout, bool isPublic = false, CMULoadoutStock? stock = null)
    {
        if (!IsOwn)
            _loadout = null;

        // Stays open for changes while it is the same loadout.
        SetMode(_mode == ViewerMode.Editing && IsShown(loadout) ? ViewerMode.Editing : ViewerMode.Own);
        _isPublic = isPublic;
        _share.Text = Loc.GetString(isPublic ? "cmu-loadout-viewer-make-private" : "cmu-loadout-viewer-make-public");
        _share.ToolTip = Loc.GetString(isPublic ? "cmu-loadout-viewer-make-private-tooltip" : "cmu-loadout-viewer-make-public-tooltip");
        Show(loadout, stock);
    }

    private bool IsShown(CMUSavedLoadout loadout)
    {
        return _loadout?.Category == loadout.Category && _loadout.Name == loadout.Name;
    }

    private void Show(CMUSavedLoadout loadout, CMULoadoutStock? stock = null)
    {
        _stock = stock;
        _statusAccumulator = float.MaxValue;
        var same = IsShown(loadout);
        _loadout = loadout;
        _places.Clear();
        foreach (var item in loadout.Flatten())
        {
            _places[item] = _places.Count;
        }

        if (!same)
        {
            _selectedSlot = null;
            _choosing = null;
            // A press on OVERWRITE meant the last loadout, so the second can't be on this one.
            foreach (var (button, _) in _buttons)
            {
                if (button is ConfirmButton asking)
                    asking.IsConfirming = false;
            }
        }

        _figure.Show(loadout, stock);
        _note.Visible = loadout.Note != null;
        if (loadout.Note != null)
        {
            // Added as text, so markup a player types is shown rather than used.
            var note = new FormattedMessage();
            note.PushTag(new MarkupNode("font", null, new Dictionary<string, MarkupParameter> { ["size"] = new MarkupParameter(10) }));
            note.AddText(Loc.GetString("cmu-loadout-viewer-note-line", ("note", loadout.Note)));
            note.Pop();
            _note.SetMessage(note, null, CrtTerminalPalette.TextBright);
        }

        var category = Term.System.RoleName(loadout.Category);
        Title = Loc.GetString("cmu-loadout-viewer-window-title", ("name", loadout.Name), ("category", category));
        _header.Heading.Text = Loc.GetString("cmu-loadout-viewer-heading", ("name", loadout.Name.ToUpperInvariant()));
        _header.Network.Text = Loc.GetString("cmu-loadout-viewer-subheading",
            ("profile", category.ToUpperInvariant()), ("count", loadout.CountItems()), ("version", loadout.Version));

        BuildGrid();
        BuildDetails();
        if (_picture is { IsOpen: true })
            _picture.Show(loadout, UserInterfaceManager.WindowRoot.Size);
    }

    /// <summary>
    ///     Shows a kit an import fetched from <paramref name="player"/>'s saved loadouts, with IMPORT and
    ///     CANCEL in place of the buttons for one's own loadouts. Nothing is saved until IMPORT.
    /// </summary>
    public void SetPreview(CMUSavedLoadout loadout, string player)
    {
        // Always a fresh look: a previewed kit is never the same record as the one shown before.
        _loadout = null;
        SetMode(ViewerMode.Preview);
        _previewPlayer = player;
        Show(loadout);
        Title = Loc.GetString("cmu-loadout-viewer-preview-title", ("name", loadout.Name));
        _header.Heading.Text = Loc.GetString("cmu-loadout-viewer-preview-heading", ("name", loadout.Name.ToUpperInvariant()));
    }

    /// <summary>Shows a loadout <paramref name="owner"/> made public, or a default kit when null, with PRINT KIT, SAVE COPY and CLOSE.</summary>
    public void SetPublicLoadout(int id, string? owner, CMUSavedLoadout loadout, CMULoadoutStock? stock = null)
    {
        if (_mode != ViewerMode.Public || _publicId != id)
            _loadout = null;

        SetMode(ViewerMode.Public);
        _publicId = id;
        _isDefault = owner == null;
        Show(loadout, stock);
        if (owner == null)
        {
            Title = loadout.Name;
            _header.Heading.Text = Loc.GetString("cmu-loadout-viewer-default-heading", ("name", loadout.Name.ToUpperInvariant()));
            _header.Network.Text = Loc.GetString("cmu-loadout-viewer-default-subheading",
                ("platoon", loadout.Faction ?? string.Empty), ("count", loadout.CountItems()));
            return;
        }

        Title = Loc.GetString("cmu-loadout-viewer-public-title", ("name", loadout.Name), ("owner", owner));
        _header.Heading.Text = Loc.GetString("cmu-loadout-viewer-public-heading", ("name", loadout.Name.ToUpperInvariant()));
        _header.Network.Text = Loc.GetString("cmu-loadout-viewer-public-subheading",
            ("owner", owner.ToUpperInvariant()), ("count", loadout.CountItems()));
    }

    /// <summary>Shows any kit of <paramref name="owner"/>'s to an admin, with nothing to do but CLOSE.</summary>
    public void SetInspected(CMUSavedLoadout loadout, string owner)
    {
        _loadout = null;
        SetMode(ViewerMode.Inspected);
        _previewPlayer = owner;
        Show(loadout);
        _header.SetTag(Loc.GetString("cmu-loadout-admin-tag"), CrtTerminalPalette.Caution);
    }

    private void SetMode(ViewerMode mode)
    {
        _mode = mode;
        _statusAccumulator = float.MaxValue;
        foreach (var (button, modes) in _buttons)
        {
            button.Visible = modes.HasFlag(mode);
        }
    }

    private CMULoadoutShortage ShortageOf(CMULoadoutItem item)
    {
        return _stock != null && _places.TryGetValue(item, out var place)
            ? _stock.Missing.GetValueOrDefault(place)
            : CMULoadoutShortage.None;
    }

    private void BuildGrid()
    {
        _grid.RemoveAllChildren();
        foreach (var (slot, texture) in Grid)
        {
            _grid.AddChild(CreateSlot(slot, texture, _loadout?.Slots.GetValueOrDefault(slot)));
        }
    }

    private Button CreateSlot(string slot, string texture, CMULoadoutItem? item)
    {
        var selected = _selectedSlot == slot;
        var button = new Button
        {
            MinSize = CellSize,
            SetSize = CellSize,
            StyleBoxOverride = new CrtStyleBox
            {
                BackgroundColor = selected ? CrtTerminalPalette.Surface3 : CrtTerminalPalette.Surface1,
                BorderColor = CrtTerminalPalette.Line,
                BorderThickness = StyleNano.CrtUiEnabled ? new Thickness(0) : new Thickness(1),
                CornerColor = item == null ? CrtTerminalPalette.Line
                    : ShortageOf(item) != CMULoadoutShortage.None ? CrtTerminalPalette.Alert
                    : CrtTerminalPalette.Accent,
                CornerLength = 12f,
                DrawCornerTicks = true,
            },
            ToolTip = item != null
                ? DescribeItem(item)
                : Loc.GetString("cmu-loadout-viewer-empty-slot", ("slot", Loc.GetString($"cmu-loadout-slot-{slot}"))),
        };

        var frame = new Control { MouseFilter = MouseFilterMode.Ignore };
        frame.AddChild(new TextureRect
        {
            TexturePath = SlotTextures + texture + ".png",
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            Modulate = CrtTerminalPalette.TextDim.WithAlpha(item == null ? 0.5f : 0.12f),
            MouseFilter = MouseFilterMode.Ignore,
        });

        if (item != null && _prototypes.HasIndex<EntityPrototype>(item.Proto))
        {
            var view = Term.Icon(item.Proto, CellSize - new Vector2(8, 8));
            view.HorizontalAlignment = HAlignment.Center;
            view.VerticalAlignment = VAlignment.Center;
            frame.AddChild(view);
        }

        button.AddChild(frame);
        button.ModulateSelfOverride = Color.White;
        button.OnPressed += _ => Term.System.PlayKeypress();
        button.OnPressed += _ =>
        {
            _selectedSlot = _selectedSlot == slot ? null : slot;
            BuildGrid();
            BuildDetails();
        };

        return button;
    }

    private string DescribeItem(CMULoadoutItem item)
    {
        var name = Term.System.ItemName(item.Proto);
        return item.Count is { } count and > 1 ? $"{name} ×{count}" : name;
    }

    private void BuildDetails()
    {
        _details.RemoveAllChildren();
        if (_loadout == null)
            return;

        _detailTitle.Text = (_selectedSlot != null
            ? Loc.GetString("cmu-loadout-viewer-slot-contents", ("slot", Loc.GetString($"cmu-loadout-slot-{_selectedSlot}")))
            : Loc.GetString("cmu-loadout-viewer-all-contents", ("count", _loadout.CountItems()))).ToUpperInvariant();
        foreach (var slot in CMULoadoutSlots.EquipOrder)
        {
            if ((_selectedSlot ?? slot) == slot && _loadout.Slots.TryGetValue(slot, out var item))
                AddRows(new List<CMULoadoutItem> { item }, 0);
        }

        if (_details.ChildCount == 0)
            _details.AddChild(CrtConsoleKit.Text(Loc.GetString("cmu-loadout-viewer-nothing"), Term.Small, CrtTerminalPalette.TextDim));
    }

    /// <summary>Lists items with what is inside them, folding identical empty siblings into one row.</summary>
    private void AddRows(List<CMULoadoutItem> items, int depth, CMULoadoutItem? parent = null)
    {
        // Items with contents stay their own row (grouped by reference), empty ones fold by prototype and count.
        foreach (var group in items.GroupBy(i => i.Contents is { Count: > 0 } ? (object) i : (i.Proto, i.Count, i.Filled, ShortageOf(i))))
        {
            var item = group.First();
            var amount = group.Count();
            var known = _prototypes.HasIndex<EntityPrototype>(item.Proto);
            var shortage = ShortageOf(item);
            var supplied = known && shortage == CMULoadoutShortage.None;

            var row = CrtConsoleKit.Row(4);
            row.Margin = new Thickness(depth * 14, 0, 0, 0);
            var bullet = CrtConsoleKit.Text("▸", Term.Small, supplied ? CrtTerminalPalette.Accent : CrtTerminalPalette.Alert);
            bullet.VerticalAlignment = VAlignment.Center;
            row.AddChild(bullet);

            if (known)
                row.AddChild(Term.Icon(item.Proto, new Vector2(24, 24)));

            var text = DescribeItem(item).ToUpperInvariant();
            if (amount > 1)
                text = Loc.GetString("cmu-loadout-viewer-row-amount", ("item", text), ("amount", amount));

            var label = CrtConsoleKit.Text(text, Term.Body, supplied ? CrtTerminalPalette.Text : CrtTerminalPalette.Alert);
            label.VerticalAlignment = VAlignment.Center;
            label.ClipText = true;
            label.HorizontalExpand = true;
            row.AddChild(label);
            if (item.Filled == true)
                Term.Tag(row, Loc.GetString("cmu-loadout-viewer-filled"), tooltip: Loc.GetString("cmu-loadout-viewer-filled-tooltip"));

            if (shortage != CMULoadoutShortage.None)
                Term.Tag(row, Loc.GetString($"cmu-loadout-shortage-{shortage.ToString().ToLowerInvariant()}"), CrtTerminalPalette.Alert);

            if (_mode == ViewerMode.Editing)
                AddRemoveButton(row, item);

            _details.AddChild(row);

            // What the vendors would issue in its place, right under it.
            // A loose attachment isn't swapped, only one on a gun.
            if (_stock != null && _stock.Swaps.TryGetValue(item.Proto, out var swap) &&
                (KindOf(item.Proto) != "attachment" || parent != null && KindOf(parent.Proto) == "weapon"))
                AddSwap(item.Proto, swap, depth);

            if (item.Contents is { Count: > 0 } contents)
                AddRows(contents, depth + 1, item);
        }
    }

    private void AddRemoveButton(BoxContainer row, CMULoadoutItem item)
    {
        // Taking out a bag takes what's in it too, so that asks twice.
        var holds = item.Contents is { Count: > 0 };
        var remove = Term.Button("X", Remove, CmuButtonStyles.Variant.Danger, holds);
        remove.ToolTip = Loc.GetString(holds ? "cmu-loadout-viewer-remove-bag-tooltip" : "cmu-loadout-viewer-remove-tooltip");
        row.AddChild(remove);

        void Remove()
        {
            if (_loadout != null && _places.TryGetValue(item, out var place))
                OnSend?.Invoke(new CMULoadoutVendorRemoveItemMsg(_loadout.Category, _loadout.Name, _places.Count, place));
        }
    }

    /// <summary>Which of the texts about replacements an item gets; null for gear, which has a closest match.</summary>
    private string? KindOf(string proto)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var prototype))
            return null;

        // Some attachments are guns too.
        return prototype.HasComp<AttachableComponent>(_components) ? "attachment"
            : prototype.HasComp<GunComponent>(_components) ? "weapon"
            : prototype.HasComp<BallisticAmmoProviderComponent>(_components) || prototype.HasComp<CartridgeAmmoComponent>(_components) ? "ammo"
            : null;
    }

    /// <summary>What is issued in place of an item; pressing it lists what else could be.</summary>
    private void AddSwap(string wanted, CMULoadoutSwap swap, int depth)
    {
        var margin = new Thickness(depth * 14 + 18, 0, 4, 1);
        var open = _choosing == wanted;
        var hasChoice = swap.Options.Exists(o => o != swap.Issued);
        var kind = KindOf(wanted) is { } known ? $"-{known}" : string.Empty;
        var text = swap.Issued == null
            ? Loc.GetString($"cmu-loadout-viewer-swap{kind}-none")
            : Loc.GetString("cmu-loadout-viewer-swap-row", ("item", Term.System.ItemName(swap.Issued).ToUpperInvariant()));

        var line = Term.OptionButton(text, null, CrtTerminalPalette.Caution, false);
        line.Margin = margin;
        line.Disabled = !hasChoice;
        line.Count.Text = !hasChoice ? string.Empty : Loc.GetString(open ? "cmu-loadout-viewer-swap-close" : "cmu-loadout-viewer-swap-change");
        line.ToolTip = Loc.GetString(kind.Length > 0 ? $"cmu-loadout-viewer-swap{kind}-tooltip"
            : swap.Chosen ? "cmu-loadout-viewer-swap-chosen-tooltip" : "cmu-loadout-viewer-swap-tooltip");
        line.OnPressed += _ =>
        {
            _choosing = open ? null : wanted;
            BuildDetails();
        };
        _details.AddChild(line);
        if (!open || !hasChoice)
            return;

        var listed = new List<(string Name, Control Button)>();
        if (swap.Options.Count > SearchableOptions)
        {
            var search = Term.SearchField(Loc.GetString("cmu-loadout-search"), text =>
            {
                foreach (var (name, button) in listed)
                {
                    button.Visible = name.Contains(text, StringComparison.OrdinalIgnoreCase);
                }
            });
            search.Margin = margin;
            _details.AddChild(search);
        }

        foreach (var option in swap.Options)
        {
            var name = Term.System.ItemName(option);
            listed.Add((name, AddOption(name, option, option == swap.Issued)));
        }

        if (swap.Chosen)
            AddOption(Loc.GetString($"cmu-loadout-viewer-swap{kind}-automatic"), null, false);

        Control AddOption(string name, string? issued, bool current)
        {
            var button = Term.OptionButton(name.ToUpperInvariant(), issued, CrtTerminalPalette.Text, current);
            button.Margin = margin;
            button.OnPressed += _ =>
            {
                _choosing = null;
                if (!current)
                    Replace(wanted, issued);

                BuildDetails();
            };
            _details.AddChild(button);
            return button;
        }
    }

    /// <summary>Has <paramref name="issued"/> printed in place of an item, or the closest match when null.</summary>
    private void Replace(string wanted, string? issued)
    {
        if (_loadout == null)
            return;

        OnSend?.Invoke(new CMULoadoutVendorReplaceMsg(_loadout.Category, wanted, issued));
        // The choice changes what the kit costs and holds, so have it estimated again.
        if (PublicId is { } id)
            OnSend?.Invoke(new CMULoadoutVendorPublicSelectMsg(id));
        else
            Send((c, n) => new CMULoadoutVendorSelectMsg(c, n));
    }

    /// <summary>Lists the replacements for a saved item, as if its line were pressed.</summary>
    public void ShowReplacements(string wanted, string? slot = null)
    {
        _selectedSlot = slot ?? _selectedSlot;
        _choosing = wanted;
        BuildDetails();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _statusAccumulator += args.DeltaSeconds;
        if (_statusAccumulator < 0.25f)
            return;

        _statusAccumulator = 0;
        if (Previewing)
        {
            _status.Text = Loc.GetString("cmu-loadout-viewer-preview-from-player", ("player", (_previewPlayer ?? string.Empty).ToUpperInvariant()));
            _status.FontColorOverride = CrtTerminalPalette.TextDim;
            _header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-preview"), CrtTerminalPalette.Caution);
            return;
        }

        if (_mode == ViewerMode.Inspected)
        {
            _status.Text = Loc.GetString("cmu-loadout-admin-view-status", ("player", (_previewPlayer ?? string.Empty).ToUpperInvariant()));
            return;
        }

        var restocking = _timing.CurTime < _nextPrint;
        SetPrintEnabled(!restocking);
        var status = CMULoadoutVendorWindow.DescribeCooldown(_timing.CurTime, _nextPrint).ToUpperInvariant();
        var missingStock = _stock is { } stock && stock.Available < stock.Total;
        if (_stock is { } shown)
            status = Loc.GetString("cmu-loadout-viewer-stock", ("status", status), ("available", shown.Available), ("total", shown.Total));
        if (_stock?.Swaps.Values.Count(s => s.Issued != null) is > 0 and var swapped)
            status = Loc.GetString("cmu-loadout-viewer-swapped", ("status", status), ("count", swapped));
        foreach (var cost in _stock?.Costs ?? new List<CMULoadoutCost>())
        {
            status = cost.Type == null
                ? Loc.GetString("cmu-loadout-viewer-cost", ("status", status), ("cost", cost.Cost), ("have", cost.Have))
                : Loc.GetString("cmu-loadout-viewer-cost-typed", ("status", status), ("cost", cost.Cost), ("have", cost.Have), ("type", cost.Type.ToUpperInvariant()));
        }

        _status.Text = status;
        _status.FontColorOverride = restocking || missingStock ? CrtTerminalPalette.Caution : CrtTerminalPalette.TextDim;
        _print.ToolTip = missingStock
            ? Loc.GetString("cmu-loadout-viewer-stock-tooltip", ("missing", _stock!.Total - _stock.Available))
            : null;
        if (restocking)
            _header.SetTag(CMULoadoutVendorWindow.DescribeTag(_timing.CurTime, _nextPrint), CrtTerminalPalette.Caution);
        else if (_mode == ViewerMode.Public ? !_isDefault : _isPublic)
            _header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-public"), CrtTerminalPalette.Accent);
        else
            _header.SetTag(Loc.GetString("cmu-loadout-terminal-tag-ready"), CrtTerminalPalette.Accent);
    }

    /// <summary>The button style's disabled look is faint on the tube, so the label is dimmed too.</summary>
    private void SetPrintEnabled(bool enabled)
    {
        foreach (var button in new[] { _print, _topUp })
        {
            button.Disabled = !enabled;
            button.Label.Modulate = enabled ? Color.White : Color.White.WithAlpha(0.3f);
        }
    }
}
