using System.IO;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Stylesheets;
using Content.Shared.CMU14.Lobby;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.CMU14.Lobby;

/// <summary>
///     The lobby's tutorial videos, one at a time: arrows on both sides, below the map icon of each video's job, or a
///     dot if it has none. The next one slides in every few seconds. Pressing the cover opens
///     the video in the player's own browser, as the engine's has no decoder for what Bilibili serves.
/// </summary>
public sealed partial class CMUTutorialVideoPanel : Control
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUriOpener _uri = default!;

    /// <summary>Seconds each video is shown before the next one slides in.</summary>
    private const float SlideInterval = 7;

    private static readonly ResPath IconRsi = new("/Textures/_RMC14/Interface/map_blips.rsi");

    private readonly Label _title;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly VideoScreen _screen;
    private readonly PageMarks _marks;
    private readonly Dictionary<string, OwnedTexture> _textures = new();

    private CMUTutorialVideoSystem? _system;
    private IReadOnlyList<CMUTutorialVideo> _videos = Array.Empty<CMUTutorialVideo>();
    private int _index;
    private float _shownFor;
    private bool _suppressed;

    /// <summary>Hides the panel while something else needs its place.</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            _suppressed = value;
            UpdateVisible();
        }
    }

    public CMUTutorialVideoPanel()
    {
        IoCManager.InjectDependencies(this);
        Visible = false;

        _title = new Label
        {
            Align = Label.AlignMode.Center,
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { "LabelHeading" },
        };
        _previous = MakeArrow("<", "cmu-tutorial-video-previous", -1);
        _next = MakeArrow(">", "cmu-tutorial-video-next", 1);
        _screen = new VideoScreen();
        _screen.Cover.ToolTip = Loc.GetString("cmu-tutorial-video-play");
        _screen.Cover.OnPressed += _ => OpenBrowser();
        _marks = new PageMarks { HorizontalAlignment = HAlignment.Center };

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = CmuPanelMetrics.RowSeparation,
        };
        row.AddChild(_previous);
        row.AddChild(_screen);
        row.AddChild(_next);

        var column = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = CmuPanelMetrics.RowSeparation,
        };
        column.AddChild(_title);
        column.AddChild(row);
        column.AddChild(_marks);

        var panel = new PanelContainer { StyleClasses = { StyleNano.StyleClassCrtPanelTicked } };
        panel.AddChild(column);
        AddChild(panel);
    }

    private Button MakeArrow(string text, string toolTip, int step)
    {
        var button = new Button
        {
            Text = text,
            ToolTip = Loc.GetString(toolTip),
            MinWidth = CmuPanelMetrics.Row,
            StyleClasses = { "ButtonBig" },
        };
        button.OnPressed += _ => Step(step);
        return button;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _system = _entities.System<CMUTutorialVideoSystem>();
        _system.Updated += Refresh;
        Refresh();
    }

    protected override void ExitedTree()
    {
        // Entity systems may already be unregistered when the lobby leaves the tree.
        if (_system != null)
            _system.Updated -= Refresh;
        _system = null;
        ClearTextures();
        base.ExitedTree();
    }

    private void Refresh()
    {
        var shown = _index < _videos.Count ? _videos[_index].Id : null;
        _videos = _system?.Videos ?? Array.Empty<CMUTutorialVideo>();

        ClearTextures();
        foreach (var video in _videos)
        {
            if (LoadCover(video) is { } texture)
                _textures[video.Id] = texture;
        }

        // Stay on the same video when others come and go.
        _index = 0;
        for (var i = 0; i < _videos.Count; i++)
        {
            if (_videos[i].Id == shown)
                _index = i;
        }

        _marks.Background = FindIcon("background");
        _marks.Icons.Clear();
        foreach (var video in _videos)
            _marks.Icons.Add(video.ShownIcon is { } icon ? FindIcon(icon) : null);

        UpdateVisible();
        ShowCurrent(0);
    }

    private Texture? FindIcon(string state) =>
        _resources.TryGetResource<RSIResource>(IconRsi, out var rsi) && rsi.RSI.TryGetState(state, out var found)
            ? found.Frame0
            : null;

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // Not away from under the cursor of someone about to open it.
        if (!VisibleInTree || _videos.Count < 2 || _screen.Cover.IsHovered)
            return;

        _shownFor += args.DeltaSeconds;
        if (_shownFor >= SlideInterval)
            Step(1);
    }

    private OwnedTexture? LoadCover(CMUTutorialVideo video)
    {
        if (video.Cover.Length == 0)
            return null;

        try
        {
            using var stream = new MemoryStream(video.Cover);
            using var image = Image.Load<Rgba32>(stream);
            return _clyde.LoadTextureFromImage(image, $"tutorial video {video.Id}");
        }
        catch (Exception e)
        {
            Logger.GetSawmill("cmu.tutorial-video").Warning($"Could not read the cover of {video.Id}: {e.Message}");
            return null;
        }
    }

    private void ClearTextures()
    {
        _screen.Show(null, 0);
        foreach (var texture in _textures.Values)
            texture.Dispose();
        _textures.Clear();
    }

    private void UpdateVisible() => Visible = !_suppressed && _videos.Count > 0;

    private void Step(int step)
    {
        if (_videos.Count == 0)
            return;

        _index = (_index + step + _videos.Count) % _videos.Count;
        ShowCurrent(step);
    }

    /// <param name="step">1 or -1 to slide it in from the right or left, 0 to just show it.</param>
    private void ShowCurrent(int step)
    {
        _shownFor = 0;
        if (_videos.Count == 0)
            return;

        var video = _videos[_index];
        _title.Text = video.Title;
        _screen.Show(_textures.GetValueOrDefault(video.Id), step);
        _previous.Disabled = _next.Disabled = _videos.Count == 1;
        _marks.SetPage(_index);
    }

    private void OpenBrowser()
    {
        if (_index < _videos.Count)
            _uri.OpenUri(_videos[_index].Url);
    }

    private static Color ActiveColor => StyleNano.CrtUiEnabled ? CrtTerminalPalette.Accent : StyleNano.NanoGold;

    /// <summary>Shows the cover. Shrinks when the window is too low for its full size.</summary>
    private sealed class VideoScreen : Control
    {
        private const float MaxShownHeight = 315;
        private const float MinShownHeight = 135;
        private const float Aspect = 16f / 9f;

        /// <summary>Kept free below, for the icons and for the messages at the bottom of the lobby.</summary>
        private const float BottomReserve = 170;

        public readonly ContainerButton Cover = new()
        {
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Black },
        };

        private readonly SlidingImage _image = new();

        public void Show(Texture? texture, int step) => _image.Show(texture, step);

        public VideoScreen()
        {
            Cover.AddChild(_image);
            Cover.AddChild(new PlayMark(Cover));
            AddChild(Cover);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var height = MathF.Round(Math.Clamp(availableSize.Y - BottomReserve, MinShownHeight, MaxShownHeight));
            var size = new Vector2(MathF.Round(height * Aspect), height);
            base.MeasureOverride(size);
            return size;
        }
    }

    /// <summary>Pushes the last image out to one side as the next one comes in from the other.</summary>
    private sealed class SlidingImage : Control
    {
        private const float SlideTime = 0.45f;

        private Texture? _texture;
        private Texture? _last;
        private int _step;
        private float _progress = 1;

        public SlidingImage()
        {
            RectClipContent = true;
            MouseFilter = MouseFilterMode.Ignore;
        }

        public void Show(Texture? texture, int step)
        {
            _last = step == 0 ? null : _texture;
            _texture = texture;
            _step = step;
            _progress = step == 0 ? 1 : 0;
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            if (_progress < 1)
                _progress = Math.Min(1, _progress + args.DeltaSeconds / SlideTime);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var left = 1 - _progress;
            var offset = MathF.Round(left * left * left * PixelSize.X) * _step;
            if (_progress < 1)
                DrawAt(handle, _last, offset - PixelSize.X * _step);
            DrawAt(handle, _texture, offset);
        }

        private void DrawAt(DrawingHandleScreen handle, Texture? texture, float x)
        {
            if (texture != null)
                handle.DrawTextureRect(texture, UIBox2.FromDimensions(new Vector2(x, 0), PixelSize));
        }
    }

    private sealed class PlayMark : Control
    {
        private const float Radius = 30;

        private readonly BaseButton _button;
        private readonly Vector2[] _triangle = new Vector2[3];

        public PlayMark(BaseButton button)
        {
            _button = button;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var centre = (Vector2) PixelSize / 2;
            var radius = Radius * UIScale;
            handle.DrawCircle(centre, radius, Color.Black.WithAlpha(0.65f));

            _triangle[0] = centre + new Vector2(-0.35f, -0.5f) * radius;
            _triangle[1] = centre + new Vector2(-0.35f, 0.5f) * radius;
            _triangle[2] = centre + new Vector2(0.55f, 0) * radius;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _triangle, _button.IsHovered ? ActiveColor : Color.White);
        }
    }

    /// <summary>A mark for each video, as its job is drawn on the tactical map. The shown one is lit.</summary>
    private sealed class PageMarks : Control
    {
        /// <summary>Three times the size of the icons, to keep their pixels even.</summary>
        private const float IconSize = 21;
        private const float Spacing = 29;
        private const float DotRadius = 4;

        public readonly List<Texture?> Icons = new();
        public Texture? Background;

        private int _page;

        public void SetPage(int page)
        {
            _page = page;
            MinSize = new Vector2(Spacing * Icons.Count, IconSize + 2);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var size = new Vector2(MathF.Round(IconSize * UIScale));
            for (var i = 0; i < Icons.Count; i++)
            {
                var shown = i == _page;
                var centre = new Vector2(Spacing * (i + 0.5f) * UIScale, PixelSize.Y / 2f);
                if (Icons[i] is not { } icon)
                {
                    handle.DrawCircle(centre, DotRadius * UIScale, shown ? ActiveColor : Color.Gray.WithAlpha(0.6f));
                    continue;
                }

                var corner = centre - size / 2;
                var box = UIBox2.FromDimensions(new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y)), size);
                if (Background != null)
                    handle.DrawTextureRect(Background, box, shown ? ActiveColor : Color.Gray.WithAlpha(0.6f));
                handle.DrawTextureRect(icon, box, Color.White.WithAlpha(shown ? 1 : 0.5f));
            }
        }
    }
}
