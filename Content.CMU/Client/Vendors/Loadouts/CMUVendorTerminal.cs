using System.Linq;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Vendors.Loadouts;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Audio.Sources;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     The screen of a loadout vendor: a terminal in the CRT theme, with the theme's tube effect, a
///     blinking prompt cursor and keypress sounds. Build the page into <see cref="Root"/> of a
///     <see cref="CMUTerminalWindow"/>'s terminal.
/// </summary>
/// <remarks>
///     Follows the player's settings: the phosphor colour and effect strengths come from the CRT
///     theme, the tube pass only runs while the menu effect is on, and the sounds follow the interface
///     volume. Reduced motion stops the blink.
///     With the theme off the screen falls back to the plain palette.
/// </remarks>
public sealed class CMUVendorTerminal
{
    private const float BlinkPeriod = 0.53f;

    private static readonly string[] BoldStack =
    {
        "/Fonts/RobotoMono/RobotoMono-Bold.ttf",
        "/Fonts/NotoSans/NotoSans-Regular.ttf",
        "/Fonts/NotoSans/NotoSansSymbols-Regular.ttf",
        "/Fonts/NotoSans/NotoSansSymbols2-Regular.ttf",
    };

    private readonly IConfigurationManager _cfg;
    private readonly CMUVendorTerminalSystem _system;

    public readonly Font Small;
    public readonly Font Body;
    public readonly Font Bold;
    public readonly Font Title;

    /// <summary>The padded column the page is built in.</summary>
    public readonly BoxContainer Root;

    /// <summary>The screen behind the CRT tube.</summary>
    public readonly Control Tube;

    /// <summary>The tube effect over it.</summary>
    public readonly CrtScreenControl Crt;
    private readonly List<PanelContainer> _cursors = new();
    private float _blinkTime;

    public CMUVendorTerminal()
    {
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        var cache = IoCManager.Resolve<IResourceCache>();
        _system = IoCManager.Resolve<IEntityManager>().System<CMUVendorTerminalSystem>();

        Small = cache.GetFont(StyleNano.CrtChatFontStack, 10);
        Body = cache.GetFont(StyleNano.CrtChatFontStack, 12);
        Bold = cache.GetFont(BoldStack, 12);
        Title = cache.GetFont(BoldStack, 15);

        var kit = new CrtConsoleKit();
        Root = kit.Root;
        Tube = kit.Tube;

        // A machine's screen rather than a page being read, so the whole tube runs, like the ATM's.
        Crt = Tube.Children.OfType<CrtScreenControl>().First();
        Crt.Roll = true;
        Crt.Grain = true;
        // Flat glass: the bulge bent rows, tabs and text off true and made them harder to read.
        Crt.Curvature = 0f;
    }

    public CMUVendorTerminalSystem System => _system;

    /// <summary>How far <see cref="IconTint"/> goes from an item's own colours to the phosphor's.</summary>
    public float TintStrength { get; set; } = 0.55f;

    public void Update(float frameTime)
    {
        // The tube pass is the part that can hurt readability, so it follows the menu-effect setting;
        // CrtScreenControl itself already stops drawing with the theme off.
        Crt.Visible = _cfg.GetCVar(CCVars.CMUCrtMenuEffect);

        _blinkTime += frameTime;
        var lit = !_system.CursorBlinks || _blinkTime % (BlinkPeriod * 2) < BlinkPeriod;
        foreach (var cursor in _cursors)
        {
            cursor.Modulate = lit ? Color.White : Color.Transparent;
        }
    }

    /// <summary>A "&gt; message█" prompt line. The cursor blinks.</summary>
    public Control Prompt(out Label text)
    {
        var row = CrtConsoleKit.Row(6);
        row.Margin = new Thickness(2, 0);
        row.AddChild(CrtConsoleKit.Text(">", Bold, CrtTerminalPalette.Accent));
        // Not clipped: a clipped label has no width of its own, and the cursor sits right after the text.
        text = CrtConsoleKit.Text(string.Empty, Body, CrtTerminalPalette.Text);
        row.AddChild(text);

        var cursor = new PanelContainer
        {
            MinSize = new Vector2(7, 13),
            VerticalAlignment = Control.VAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = CrtTerminalPalette.Accent },
        };
        _cursors.Add(cursor);
        row.AddChild(cursor);
        return row;
    }

    /// <summary>A line of the sidebar: its text on the left and a count on the right.</summary>
    public CMUTerminalSidebarButton SidebarButton(string text, bool heading)
    {
        var button = new CMUTerminalSidebarButton(this, text, heading);
        button.OnPressed += _ => _system.PlayKeypress();
        return button;
    }

    /// <summary>A line of a list to pick from, with the item's icon when <paramref name="icon"/> names one.</summary>
    public CMUTerminalSidebarButton OptionButton(string text, string? icon, Color color, bool selected)
    {
        var button = new CMUTerminalSidebarButton(this, text, false, icon, color, 6);
        button.SetSelected(selected);
        button.OnPressed += _ => _system.PlayKeypress();
        return button;
    }

    /// <summary>A terminal key: plays a keypress when pressed.</summary>
    public Button Button(string text, CmuButtonStyles.Variant variant = CmuButtonStyles.Variant.Neutral)
    {
        var button = new Button { Text = text };
        Style(button, variant);
        return button;
    }

    /// <param name="confirm">Ask for a second press first.</param>
    public Button Button(string text, Action onPressed, CmuButtonStyles.Variant variant, bool confirm)
    {
        Button button;
        if (confirm)
        {
            // Its OnPressed hides the button's own, which goes off on the first press.
            var asking = new ConfirmButton { Text = text, ConfirmationText = Loc.GetString("cmu-loadout-viewer-confirm") };
            asking.OnPressed += _ => onPressed();
            button = asking;
        }
        else
        {
            button = new Button { Text = text };
            button.OnPressed += _ => onPressed();
        }

        Style(button, variant);
        return button;
    }

    public void Style(Button button, CmuButtonStyles.Variant variant)
    {
        CmuButtonStyles.Apply(button, variant);
        button.Label.FontOverride = Small;
        button.OnPressed += _ => _system.PlayKeypress();
    }

    /// <summary>Plays a keypress for each character typed into <paramref name="edit"/>.</summary>
    public void Keyboard(LineEdit edit)
    {
        edit.OnTextChanged += _ => _system.PlayKeypress();
    }

    /// <summary>One line of a list: a fill that brightens while it is the one being looked at.</summary>
    public static PanelContainer ListRow(bool selected, out BoxContainer row)
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = selected ? CrtTerminalPalette.Surface4 : CrtTerminalPalette.Surface1,
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 6,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
        };
        row = CrtConsoleKit.Row(8);
        panel.AddChild(row);
        return panel;
    }

    /// <summary>The name of a loadout in its row, taking the width the rest leaves.</summary>
    public void Name(BoxContainer row, string text)
    {
        var name = CrtConsoleKit.Text(text, Bold, CrtTerminalPalette.TextBright);
        name.HorizontalExpand = true;
        name.ClipText = true;
        name.VerticalAlignment = Control.VAlignment.Center;
        row.AddChild(name);
    }

    /// <summary>A small word or two in a row.</summary>
    public Label Tag(BoxContainer row, string text, Color? color = null, string? tooltip = null)
    {
        var tag = CrtConsoleKit.Text(text, Small, color ?? CrtTerminalPalette.TextDim);
        tag.VerticalAlignment = Control.VAlignment.Center;
        tag.Margin = new Thickness(0, 0, 6, 0);
        tag.ToolTip = tooltip;
        tag.MouseFilter = tooltip == null ? Control.MouseFilterMode.Ignore : Control.MouseFilterMode.Pass;
        row.AddChild(tag);
        return tag;
    }

    /// <summary>A field that runs <paramref name="onChanged"/> with what is typed into it.</summary>
    public LineEdit SearchField(string placeholder, Action<string> onChanged)
    {
        var search = new LineEdit { PlaceHolder = placeholder, HorizontalExpand = true, Margin = new Thickness(0, 0, 6, 0) };
        Keyboard(search);
        search.OnTextChanged += args => onChanged(args.Text.Trim());
        return search;
    }

    /// <summary>A column that scrolls when it is longer than the space it has.</summary>
    public static ScrollContainer Scroll(int separation, out BoxContainer column)
    {
        var scroll = new ScrollContainer { VerticalExpand = true, HorizontalExpand = true, HScrollEnabled = false };
        column = CrtConsoleKit.Column(separation);
        column.HorizontalExpand = true;
        column.Margin = new Thickness(0, 0, 6, 0);
        scroll.AddChild(column);
        return scroll;
    }

    /// <summary>A titled block; returns the column its contents go in.</summary>
    public PanelContainer Section(out BoxContainer column, out Label heading)
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = CrtTerminalPalette.Surface1.WithAlpha(0.85f),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 6,
                ContentMarginBottomOverride = 8,
            },
        };
        column = CrtConsoleKit.Column(4);
        heading = CrtConsoleKit.Text(string.Empty, Bold, CrtTerminalPalette.Accent);
        heading.ClipText = true;
        column.AddChild(heading);
        column.AddChild(new PanelContainer
        {
            MinHeight = 1,
            PanelOverride = new StyleBoxFlat { BackgroundColor = CrtTerminalPalette.Line },
        });
        panel.AddChild(column);
        return panel;
    }

    /// <summary>An item's icon, in the phosphor colour if the player has icon tint on.</summary>
    public EntityPrototypeView Icon(string prototype, Vector2 size)
    {
        var view = new EntityPrototypeView
        {
            SetSize = size,
            Stretch = SpriteView.StretchMode.Fill,
            MouseFilter = Control.MouseFilterMode.Ignore,
            Modulate = IconTint,
        };
        view.SetPrototype(prototype);
        return view;
    }

    /// <summary>
    ///     How an item's icon is tinted on the screen: drawn in the phosphor, the way a monochrome tube
    ///     would show it, while staying recognisable. Untinted with the theme off.
    /// </summary>
    public Color IconTint => StyleNano.CrtUiEnabled
        ? Color.InterpolateBetween(Color.White, CrtTerminalPalette.Accent, TintStrength)
        : Color.White;
}

/// <summary>A window that is a <see cref="CMUVendorTerminal"/>'s screen.</summary>
public abstract class CMUTerminalWindow : DefaultWindow
{
    protected readonly CMUVendorTerminal Term = new();

    protected CMUTerminalWindow()
    {
        Contents.AddChild(Term.Tube);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Term.Update(args.DeltaSeconds);
    }
}

/// <summary>A line to press on a <see cref="CMUVendorTerminal"/>: a role, a folding section's heading or an option.</summary>
public sealed class CMUTerminalSidebarButton : ContainerButton
{
    public readonly Label Text;
    public readonly Label Count;

    private readonly bool _heading;
    private readonly Color? _color;
    private readonly float _indent;
    private bool _selected;

    public CMUTerminalSidebarButton(CMUVendorTerminal term, string text, bool heading, string? icon = null, Color? color = null, float indent = 18)
    {
        _heading = heading;
        _color = color;
        _indent = heading ? 6 : indent;
        HorizontalExpand = true;
        MinHeight = heading ? 26 : 24;
        // The stock button style tints itself per state, which would dim the fill to a murky grey.
        ModulateSelfOverride = Color.White;

        var row = CrtConsoleKit.Row(6);
        row.MouseFilter = MouseFilterMode.Ignore;
        if (icon != null)
            row.AddChild(term.Icon(icon, new Vector2(20, 20)));

        Text = CrtConsoleKit.Text(text, heading ? term.Bold : term.Small, CrtTerminalPalette.Text);
        Text.HorizontalExpand = true;
        Text.ClipText = true;
        Text.VerticalAlignment = VAlignment.Center;
        row.AddChild(Text);
        Count = CrtConsoleKit.Text(string.Empty, term.Small, CrtTerminalPalette.TextDim);
        Count.VerticalAlignment = VAlignment.Center;
        row.AddChild(Count);
        AddChild(row);
        Refresh();
    }

    /// <summary>The open role is drawn in inverse video, phosphor fill with dark text, like a terminal's highlight.</summary>
    public void SetSelected(bool selected)
    {
        _selected = selected;
        Refresh();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        // Runs from the base constructor too, before the labels exist.
        if (Text != null)
            Refresh();
    }

    private void Refresh()
    {
        var fill = _selected ? CrtTerminalPalette.Accent
            : IsHovered ? CrtTerminalPalette.Surface4
            : _heading ? CrtTerminalPalette.Surface3
            : CrtTerminalPalette.Surface1;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = fill,
            ContentMarginLeftOverride = _indent,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 3,
            ContentMarginBottomOverride = 3,
        };
        Text.FontColorOverride = _selected ? CrtTerminalPalette.Void : _color ?? (_heading ? CrtTerminalPalette.Accent : CrtTerminalPalette.Text);
        Count.FontColorOverride = _selected ? CrtTerminalPalette.Void : CrtTerminalPalette.TextDim;
    }
}

/// <summary>
///     The title strip of a <see cref="CMUVendorTerminal"/>: a coloured edge, the heading, the network line under it and
///     a status tag on the right.
/// </summary>
public sealed class TerminalHeader
{
    public readonly Control Root;
    public readonly Label Heading;
    public readonly Label Network;

    private readonly PanelContainer _edge;
    private readonly PanelContainer _tag;
    private readonly Label _tagText;

    public TerminalHeader(CMUVendorTerminal term, string heading)
    {
        var column = CrtConsoleKit.Column(0);
        _edge = new PanelContainer { MinHeight = 2 };
        SetEdge(CrtTerminalPalette.Accent);
        column.AddChild(_edge);

        var strip = CrtConsoleKit.Strip(CrtTerminalPalette.Surface3);
        var row = CrtConsoleKit.Row();
        var titles = CrtConsoleKit.Column(0);
        titles.HorizontalExpand = true;
        Heading = CrtConsoleKit.Text(heading, term.Title, CrtTerminalPalette.TextBright);
        Heading.ClipText = true;
        titles.AddChild(Heading);
        Network = CrtConsoleKit.Text(string.Empty, term.Small, CrtTerminalPalette.TextDim);
        Network.ClipText = true;
        titles.AddChild(Network);
        row.AddChild(titles);

        _tag = new PanelContainer { VerticalAlignment = Control.VAlignment.Center };
        _tagText = CrtConsoleKit.Text(string.Empty, term.Bold, CrtTerminalPalette.Void);
        _tagText.Margin = new Thickness(8, 3);
        _tag.AddChild(_tagText);
        row.AddChild(_tag);

        strip.AddChild(row);
        column.AddChild(strip);
        Root = column;
    }

    /// <summary>Colours the edge, which is how a vendor shows whose it is.</summary>
    public void SetEdge(Color color)
    {
        _edge.PanelOverride = new StyleBoxFlat { BackgroundColor = color };
    }

    public void SetTag(string text, Color color)
    {
        CrtConsoleKit.SetTag(_tag, _tagText, text, color);
    }
}

/// <summary>
///     The client side of the loadout terminals: their keypress sounds and the names they show.
/// </summary>
/// <remarks>
///     Sounds go through the audio manager directly, like the interface click, rather than as
///     audio entities: the screens can be opened from the lobby, where there is no map to put an
///     entity on.
/// </remarks>
public sealed partial class CMUVendorTerminalSystem : EntitySystem
{
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const string SoundPath = "/Audio/CMU14/Interface/Terminal/";
    private const int KeypressCount = 4;

    private const float KeypressGain = 0.36f;

    private readonly List<IAudioSource> _keypresses = new();
    private bool _loaded;
    private int _lastKeypress = -1;

    public override void Shutdown()
    {
        base.Shutdown();
        _keypresses.ForEach(source => source.Dispose());
        _keypresses.Clear();
        _loaded = false;
    }

    /// <summary>Whether the prompt cursor should blink.</summary>
    public bool CursorBlinks => !_cfg.GetCVar(CCVars.ReducedMotion);

    /// <summary>An item's name, or a line saying it is gone when a loadout still lists one that was removed.</summary>
    public string ItemName(string proto)
    {
        return _prototypes.TryIndex<EntityPrototype>(proto, out var prototype)
            ? prototype.Name
            : Loc.GetString("cmu-loadout-viewer-missing-item", ("id", proto));
    }

    /// <summary>A role's name, or its ID when it was removed.</summary>
    public string RoleName(string category)
    {
        return _prototypes.TryIndex<CMULoadoutCategoryPrototype>(category, out var role) ? Loc.GetString(role.Name) : category;
    }

    /// <summary>One key of the terminal's keyboard, never the same recording twice running.</summary>
    public void PlayKeypress()
    {
        Load();
        if (_keypresses.Count == 0)
            return;

        var index = _random.Next(_keypresses.Count);
        if (index == _lastKeypress && _keypresses.Count > 1)
            index = (index + 1) % _keypresses.Count;

        _lastKeypress = index;
        var source = _keypresses[index];
        source.Gain = KeypressGain * _random.NextFloat(0.8f, 1f) * _cfg.GetCVar(CCVars.InterfaceVolume);
        source.Restart();
    }

    /// <summary>Loads the sounds the first time one is wanted.</summary>
    private void Load()
    {
        if (_loaded)
            return;

        _loaded = true;
        for (var i = 1; i <= KeypressCount; i++)
        {
            if (Create($"{SoundPath}keypress_{i}.ogg") is { } source)
                _keypresses.Add(source);
        }
    }

    private IAudioSource? Create(string path)
    {
        if (!_cache.TryGetResource<AudioResource>(path, out var resource))
        {
            Log.Warning($"Missing terminal sound {path}");
            return null;
        }

        var source = _audio.CreateAudioSource(resource.AudioStream);
        if (source != null)
            source.Global = true;

        return source;
    }
}
