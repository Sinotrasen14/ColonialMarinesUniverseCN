using System.Linq;
using System.Numerics;
using Content.Client._RMC14.Attachable.Components;
using Content.Client._RMC14.Attachable.Systems;
using Content.Client.Clickable;
using Content.Client.CMU14.Interface;
using Content.Client.CMU14.Storage;
using Content.Client.Stylesheets;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.IconLabel;
using Content.Shared._RMC14.Medical.IV;
using Content.Shared._RMC14.Storage;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared._RMC14.Webbing;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Lobby;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     A whole loadout on one page, to screenshot and show to others: the character, and around it each item it wears
///     with what is packed inside. Drawn as saved, whatever the vendors would swap. It is a terminal like the other
///     loadout windows, so it follows the CRT options.
/// </summary>
public sealed partial class CMULoadoutPictureWindow : CMUTerminalWindow
{
    [Dependency] private IClickMapManager _clickMaps = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ILocalizationManager _localization = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Cells in one line of a bag, at most.</summary>
    private const int Columns = 8;

    private const float CellSize = 56;

    /// <summary>The sizes the page is tried at, for the largest that fits the screen.</summary>
    private static readonly float[] Zooms = { 1f, 0.9f, 0.8f, 0.7f, 0.6f, 0.5f };

    /// <summary>What the window adds around the page.</summary>
    private static readonly Vector2 Chrome = new(60, 110);

    /// <summary>Slots by column, and whether a bag's contents go under it rather than over it.</summary>
    private static readonly (string Slot, bool Under)[] Left =
        { ("jumpsuit", false), ("outerClothing", false), ("suitstorage", true), ("pocket2", true) };

    private static readonly (string Slot, bool Under)[] Right = { ("back", true), ("belt", true) };

    private static readonly string[] Small = { "gloves", "shoes", "eyes", "neck", "ears", "ears2" };

    private readonly Label _heading;
    private readonly Label _subheading;
    private readonly BoxContainer _page;

    /// <summary>One of each item, drawn wherever it is shown. They only exist on this client, while the window is open.</summary>
    private readonly Dictionary<string, Drawn> _items = new();

    /// <summary>Weapons with their attachments on, and the attachments that can't be drawn on them.</summary>
    private readonly Dictionary<CMULoadoutItem, (Drawn Weapon, List<CMULoadoutItem> Missing)> _weapons = new();

    private float _zoom = 1f;

    /// <summary>An item's entity and the part of it that isn't see-through, in pixels from its middle.</summary>
    private sealed record Drawn(EntityUid Entity, UIBox2 Bounds);

    /// <summary>How many items the page draws, for tests.</summary>
    public int DrawnItems { get; private set; }

    /// <summary>Whether the whole page is on screen, without scrolling.</summary>
    public bool Fits { get; private set; }

    public CMULoadoutPictureWindow()
    {
        IoCManager.InjectDependencies(this);
        // A picture has to be clear, so this is a much fainter tube than the other windows', over truer colours. The
        // roll bar would spoil a screenshot.
        Term.TintStrength = 0.25f;
        Term.Crt.Roll = false;
        Term.Crt.Grain = false;
        Term.Crt.Vignette = 0f;
        Term.Crt.Strength = 0.5f;

        var header = CrtConsoleKit.Row();
        _heading = CrtConsoleKit.Text(string.Empty, Term.Title, CrtTerminalPalette.TextBright);
        _heading.ClipText = true;
        _heading.HorizontalExpand = true;
        header.AddChild(_heading);
        _subheading = CrtConsoleKit.Text(string.Empty, Term.Small, StyleNano.CrtUiEnabled ? CrtTerminalPalette.Text : CrtTerminalPalette.TextDim);
        _subheading.VerticalAlignment = VAlignment.Center;
        header.AddChild(_subheading);
        Term.Root.AddChild(header);

        // Only scrolls when even the smallest size is too big for the screen.
        var scroll = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true };
        _page = CrtConsoleKit.Row(0);
        _page.HorizontalAlignment = HAlignment.Center;
        _page.VerticalAlignment = VAlignment.Center;
        _page.Margin = new Thickness(8);
        scroll.AddChild(_page);
        // The theme's background is almost black, and so is a lot of the gear.
        var backdrop = new PanelContainer { HorizontalExpand = true, VerticalExpand = true };
        if (StyleNano.CrtUiEnabled)
            backdrop.PanelOverride = new StyleBoxFlat { BackgroundColor = CrtTerminalPalette.Surface2 };

        backdrop.AddChild(scroll);
        Term.Root.AddChild(backdrop);

        OnClose += Clear;
    }

    /// <summary>Draws a loadout, at the largest size that fits <paramref name="screen"/>.</summary>
    public void Show(CMUSavedLoadout loadout, Vector2 screen)
    {
        Clear();
        Title = Loc.GetString("cmu-loadout-picture-title", ("name", loadout.Name));
        _heading.Text = loadout.Name;
        var role = Term.System.RoleName(loadout.Category);
        _subheading.Text = loadout.Faction is { } faction
            ? Loc.GetString("cmu-loadout-picture-subheading-faction", ("role", role), ("faction", faction), ("count", loadout.CountItems()))
            : Loc.GetString("cmu-loadout-picture-subheading", ("role", role), ("count", loadout.CountItems()));

        var size = Vector2.Zero;
        foreach (var zoom in Zooms)
        {
            _zoom = zoom;
            BuildPage(loadout);
            _page.Measure(Vector2Helpers.Infinity);
            size = _page.DesiredSize + Chrome;
            Fits = size.X <= screen.X && size.Y <= screen.Y;
            if (Fits)
                break;
        }

        SetSize = Vector2.Max(Vector2.Min(size, screen), new Vector2(480, 360));
    }

    private void BuildPage(CMUSavedLoadout loadout)
    {
        DrawnItems = 0;
        _page.RemoveAllChildren();
        _page.SeparationOverride = Scaled(44);

        var left = Column(26);
        foreach (var (slot, under) in Left)
        {
            AddWorn(left, loadout, slot, under);
        }

        var middle = Column(18);
        AddWorn(middle, loadout, "head", false);
        AddWorn(middle, loadout, "mask", false);
        var figure = new CMULoadoutFigure(Term, 8 * _zoom);
        figure.Show(loadout, null);
        middle.AddChild(figure);
        var small = Row(14);
        foreach (var slot in Small)
        {
            AddWorn(small, loadout, slot, true, 4);
        }

        if (small.ChildCount > 0)
            middle.AddChild(small);

        AddWorn(middle, loadout, "pocket1", true);

        var right = Column(18);
        foreach (var (slot, under) in Right)
        {
            AddWorn(right, loadout, slot, under);
        }

        foreach (var column in new[] { left, middle, right })
        {
            if (column.ChildCount > 0)
                _page.AddChild(column);
        }
    }

    /// <summary>A worn item with everything in it: its bag's contents in cells, and bags inside that in lines of their own.</summary>
    private void AddWorn(BoxContainer column, CMUSavedLoadout loadout, string slot, bool under, float scale = 5)
    {
        if (!loadout.Slots.TryGetValue(slot, out var worn))
            return;

        var icons = Row(10);
        var stored = new List<CMULoadoutItem>();
        var loose = new List<CMULoadoutItem>();
        var attached = new List<CMULoadoutItem>();
        var webbing = new List<CMULoadoutItem>();
        foreach (var item in worn.Contents ?? new List<CMULoadoutItem>())
        {
            if (item.Container == StorageComponent.ContainerId)
                stored.Add(item);
            else if (Has<WebbingComponent>(item.Proto))
                webbing.Add(item);
            else if (Has<AttachableComponent>(item.Proto) && Has<AttachableHolderComponent>(worn.Proto))
                attached.Add(item);
            else if (!Has<UniformAccessoryComponent>(item.Proto))
                loose.Add(item); // Patches and chevrons are on the character.
        }

        AddIcon(icons, worn, scale, attached.Count > 0 ? DrawWeapon(worn, attached, loose) : null);
        foreach (var item in webbing)
        {
            AddIcon(icons, item, 4);
        }

        if (loose.Count > 0)
            icons.AddChild(Cells(loose));

        var block = Column(8);
        var bags = Column(8);
        AddBags(bags, stored);
        if (bags.ChildCount > 0)
            block.AddChild(bags);
        if (!under && stored.Count > 0)
            block.AddChild(Cells(stored));
        block.AddChild(icons);
        if (under && stored.Count > 0)
            block.AddChild(Cells(stored));

        column.AddChild(block);
    }

    /// <summary>A line for each bag among <paramref name="items"/>, with a count for those packed the same.</summary>
    private void AddBags(BoxContainer column, List<CMULoadoutItem> items)
    {
        var lines = new List<(CMULoadoutItem Bag, List<CMULoadoutItem> Stored, int Count)>();
        foreach (var item in items)
        {
            var stored = item.Contents?.Where(c => c.Container == StorageComponent.ContainerId).ToList();
            if (stored is not { Count: > 0 })
                continue;

            var same = lines.FindIndex(l => l.Bag.Proto == item.Proto && SameContents(l.Stored, stored));
            if (same < 0)
                lines.Add((item, stored, 1));
            else
                lines[same] = lines[same] with { Count = lines[same].Count + 1 };
        }

        foreach (var (bag, stored, count) in lines)
        {
            var row = Row(10);
            row.AddChild(Cells(stored));
            AddIcon(row, bag, 3);
            if (count > 1)
            {
                var label = CrtConsoleKit.Text(Loc.GetString("cmu-loadout-picture-amount", ("amount", count)), Term.Title, CrtTerminalPalette.TextBright);
                label.VerticalAlignment = VAlignment.Center;
                row.AddChild(label);
            }

            column.AddChild(row);
            // A bag in a bag in a bag gets its line too.
            AddBags(column, stored);
        }
    }

    private static bool SameContents(List<CMULoadoutItem> a, List<CMULoadoutItem> b)
    {
        return a.Count == b.Count && a.Zip(b).All(pair =>
            pair.First.Proto == pair.Second.Proto &&
            pair.First.Count == pair.Second.Count &&
            SameContents(pair.First.Contents ?? new List<CMULoadoutItem>(), pair.Second.Contents ?? new List<CMULoadoutItem>()));
    }

    /// <summary>Items in the lines they are packed in.</summary>
    private Control Cells(List<CMULoadoutItem> items)
    {
        var lines = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 1,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        foreach (var packed in items.GroupBy(i => i.Y ?? 0).OrderBy(g => g.Key))
        {
            foreach (var line in packed.OrderBy(i => i.X ?? 0).Chunk(Columns))
            {
                var row = CrtConsoleKit.Row(1);
                foreach (var item in line)
                {
                    row.AddChild(Cell(item));
                }

                lines.AddChild(row);
            }
        }

        return lines;
    }

    private Control Cell(CMULoadoutItem item)
    {
        var size = MathF.Round(CellSize * _zoom);
        var cell = new PanelContainer
        {
            SetSize = new Vector2(size, size),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = StyleNano.CrtUiEnabled ? CrtTerminalPalette.Surface3 : CrtTerminalPalette.Surface2,
                BorderColor = StyleNano.CrtUiEnabled ? CrtTerminalPalette.TextDim : CrtTerminalPalette.Line,
                BorderThickness = new Thickness(1),
            },
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = Term.System.ItemName(item.Proto),
        };

        DrawnItems++;
        if (Draw(item.Proto) is not { } drawn)
        {
            // Not in the game any more.
            cell.AddChild(Corner("?"));
            return cell;
        }

        var room = (size - 4) / MathF.Max(drawn.Bounds.Width, drawn.Bounds.Height);
        cell.AddChild(new CMUKitSprite(drawn.Entity, drawn.Bounds, MathF.Min(2 * _zoom, room), Term.IconTint));
        if (item.Count is > 1 and var count)
            cell.AddChild(Corner(count.ToString()));
        else if (_entities.TryGetComponent(drawn.Entity, out IconLabelComponent? label) &&
                 new CMUIconLabelPresentation().TryGet(label, _localization, TimeSpan.Zero, out var text, out _))
            cell.AddChild(Corner(text));

        return cell;
    }

    /// <summary>A stack's count or a bottle's letters, in the corner of its cell.</summary>
    private PanelContainer Corner(string text)
    {
        // On its own dark patch, as plenty of items have something bright in that corner.
        var patch = new PanelContainer
        {
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Bottom,
            Margin = new Thickness(1),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = CrtTerminalPalette.Void.WithAlpha(0.7f),
                ContentMarginLeftOverride = 2,
                ContentMarginRightOverride = 2,
            },
        };
        patch.AddChild(CrtConsoleKit.Text(text, Term.Small, CrtTerminalPalette.TextBright));
        return patch;
    }

    private void AddIcon(BoxContainer row, CMULoadoutItem item, float scale, Drawn? drawn = null)
    {
        DrawnItems++;
        drawn ??= Draw(item.Proto);
        if (drawn == null)
        {
            row.AddChild(CrtConsoleKit.Text(Term.System.ItemName(item.Proto), Term.Small, CrtTerminalPalette.Alert));
            return;
        }

        row.AddChild(new CMUKitSprite(drawn.Entity, drawn.Bounds, scale * _zoom, Term.IconTint)
        {
            MouseFilter = MouseFilterMode.Pass,
            ToolTip = Term.System.ItemName(item.Proto),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        });
    }

    private bool Has<T>(string proto) where T : IComponent, new()
    {
        return _prototypes.TryIndex<EntityPrototype>(proto, out var prototype) && prototype.HasComp<T>(_entities.ComponentFactory);
    }

    /// <summary>The weapon with its attachments on. Those that can't be drawn on it are added to <paramref name="loose"/>.</summary>
    private Drawn? DrawWeapon(CMULoadoutItem weapon, List<CMULoadoutItem> attached, List<CMULoadoutItem> loose)
    {
        if (!_weapons.TryGetValue(weapon, out var known))
        {
            if (Spawn(weapon.Proto) is not { } entity)
                return null;

            var visuals = _entities.System<AttachableHolderVisualsSystem>();
            var missing = attached.Where(item => item.Container is not { } slot ||
                !_entities.TryGetComponent(entity, out AttachableHolderVisualsComponent? holder) ||
                Draw(item.Proto) is not { } attachment ||
                !visuals.CMUPreview((entity, holder), slot, attachment.Entity)).ToList();
            known = _weapons[weapon] = (new Drawn(entity, BoundsOf(entity)), missing);
        }

        loose.AddRange(known.Missing);
        return known.Weapon;
    }

    private Drawn? Draw(string proto)
    {
        if (_items.TryGetValue(proto, out var drawn))
            return drawn;

        if (Spawn(proto) is not { } entity)
            return null;

        return _items[proto] = new Drawn(entity, BoundsOf(entity));
    }

    private EntityUid? Spawn(string proto)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var prototype) || prototype.Abstract)
            return null;

        var entity = _entities.Spawn(proto, MapCoordinates.Nullspace);
        _entities.EnsureComponent<LobbyPreviewEntityComponent>(entity);
        ShowPacked(entity, proto);
        _entities.System<SpriteSystem>().ForceUpdate(entity);
        return entity;
    }

    /// <summary>
    ///     The server tells the client that bags are closed and blood packs are full, which it can't for these. Set as
    ///     data rather than on the sprite, which is redrawn from it a frame later.
    /// </summary>
    private void ShowPacked(EntityUid item, string proto)
    {
        if (_entities.HasComponent<CMStorageVisualizerComponent>(item))
        {
            var appearance = _entities.System<SharedAppearanceSystem>();
            appearance.SetData(item, StorageVisuals.StorageUsed, 1);
            appearance.SetData(item, StorageVisuals.Open, false);
        }

        if (_entities.TryGetComponent(item, out BloodPackComponent? pack) &&
            _entities.System<SharedSolutionContainerSystem>().TryGetSolution(proto, pack.Solution, out var solution))
        {
            pack.FillPercentage = 1;
            pack.FillColor = solution.GetColor(_prototypes);
        }
    }

    /// <summary>Most sprites are a small item in a 32 pixel square, which would leave the page mostly gaps.</summary>
    private UIBox2 BoundsOf(EntityUid entity)
    {
        UIBox2? bounds = null;
        if (_entities.TryGetComponent(entity, out SpriteComponent? sprite))
        {
            foreach (var layer in sprite.AllLayers.OfType<SpriteComponent.Layer>())
            {
                if (!layer.Visible || layer.ActualRsi is not { } rsi || !layer.State.IsValid)
                    continue;

                var min = rsi.Size;
                var max = Vector2i.Zero;
                for (var x = 0; x < rsi.Size.X; x++)
                {
                    for (var y = 0; y < rsi.Size.Y; y++)
                    {
                        if (!_clickMaps.IsOccluding(rsi, layer.State, RsiDirection.South, 0, new Vector2i(x, y)))
                            continue;

                        min = Vector2i.ComponentMin(min, new Vector2i(x, y));
                        max = Vector2i.ComponentMax(max, new Vector2i(x + 1, y + 1));
                    }
                }

                if (max.X <= min.X)
                    continue;

                var middle = new Vector2(rsi.Size.X, rsi.Size.Y) / 2 - layer.Offset * new Vector2(1, -1) * EyeManager.PixelsPerMeter;
                var box = new UIBox2(min.X - middle.X, min.Y - middle.Y, max.X - middle.X, max.Y - middle.Y);
                bounds = bounds is { } other
                    ? new UIBox2(Vector2.Min(box.TopLeft, other.TopLeft), Vector2.Max(box.BottomRight, other.BottomRight))
                    : box;
            }
        }

        return bounds ?? new UIBox2(-16, -16, 16, 16);
    }

    private BoxContainer Row(float separation)
    {
        var row = CrtConsoleKit.Row(Scaled(separation));
        row.HorizontalAlignment = HAlignment.Center;
        row.VerticalAlignment = VAlignment.Center;
        return row;
    }

    private BoxContainer Column(float separation)
    {
        var column = CrtConsoleKit.Column(Scaled(separation));
        column.HorizontalAlignment = HAlignment.Center;
        column.VerticalAlignment = VAlignment.Center;
        return column;
    }

    private int Scaled(float size)
    {
        return (int) MathF.Round(size * _zoom);
    }

    private void Clear()
    {
        _page.RemoveAllChildren();
        foreach (var drawn in _items.Values)
        {
            _entities.DeleteEntity(drawn.Entity);
        }

        _items.Clear();
        foreach (var (weapon, _) in _weapons.Values)
        {
            _entities.DeleteEntity(weapon.Entity);
        }

        _weapons.Clear();
    }
}

/// <summary>An item drawn without the empty space around it, over a soft shadow.</summary>
public sealed class CMUKitSprite : Control
{
    private readonly UIBox2 _bounds;
    private readonly float _scale;

    public CMUKitSprite(EntityUid entity, UIBox2 bounds, float scale, Color tint)
    {
        _bounds = bounds;
        _scale = scale;
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        AddChild(View(entity, Color.Black.WithAlpha(0.45f)));
        AddChild(View(entity, tint));
    }

    private SpriteView View(EntityUid entity, Color color)
    {
        // Big enough for the whole sprite, whose middle is the view's.
        var reach = MathF.Max(MathF.Max(-_bounds.Left, _bounds.Right), MathF.Max(-_bounds.Top, _bounds.Bottom));
        var view = new SpriteView
        {
            SetSize = new Vector2(reach, reach) * 2 * _scale,
            Stretch = SpriteView.StretchMode.None,
            Scale = new Vector2(_scale, _scale),
            OverrideDirection = Direction.South,
            MouseFilter = MouseFilterMode.Ignore,
            Modulate = color,
        };
        view.SetEntity(entity);
        return view;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(Vector2Helpers.Infinity);
        }

        return _bounds.Size * _scale;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var middle = finalSize / 2 - _bounds.Center * _scale;
        var shadow = new Vector2(1, 1) * MathF.Max(1, MathF.Round(_scale * 0.7f));
        foreach (var child in Children)
        {
            child.Arrange(UIBox2.FromDimensions(middle - child.SetSize / 2 + shadow, child.SetSize));
            shadow = Vector2.Zero;
        }

        return finalSize;
    }
}
