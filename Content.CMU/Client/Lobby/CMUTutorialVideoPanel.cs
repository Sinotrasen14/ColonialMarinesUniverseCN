using System.IO;
using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Stylesheets;
using Content.Shared.CMU14.Lobby;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client.CMU14.Lobby;

/// <summary>
///     The lobby's tutorial videos, one at a time: arrows on both sides, a dot for each video below. Pressing the cover
///     plays the video in its place.
/// </summary>
public sealed partial class CMUTutorialVideoPanel : Control
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IUriOpener _uri = default!;

    private readonly Label _title;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _stop;
    private readonly VideoScreen _screen;
    private readonly PageDots _dots;
    private readonly Dictionary<string, OwnedTexture> _textures = new();

    private CMUTutorialVideoSystem? _system;
    private IReadOnlyList<CMUTutorialVideo> _videos = Array.Empty<CMUTutorialVideo>();
    private int _index;
    private bool _suppressed;

    /// <summary>The id of the video that is playing.</summary>
    private string? _playing;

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
        _stop = new Button { Text = Loc.GetString("cmu-tutorial-video-stop"), Visible = false };
        _stop.OnPressed += _ => Stop();
        var browser = new Button { Text = Loc.GetString("cmu-tutorial-video-browser") };
        browser.OnPressed += _ => OpenBrowser();
        _screen = new VideoScreen();
        _screen.Cover.ToolTip = Loc.GetString("cmu-tutorial-video-play");
        _screen.Cover.OnPressed += _ => Play();
        _dots = new PageDots { HorizontalAlignment = HAlignment.Center };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = CmuPanelMetrics.GroupSeparation,
        };
        header.AddChild(_title);
        header.AddChild(_stop);
        header.AddChild(browser);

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
        column.AddChild(header);
        column.AddChild(row);
        column.AddChild(_dots);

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
        // A player left over from the last visit would start by itself.
        Stop();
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

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        // Nobody should hear a video they cannot see.
        if (!VisibleInTree)
            Stop();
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

        UpdateVisible();
        ShowCurrent();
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
        _screen.Texture = null;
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
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        if (_videos.Count == 0)
        {
            Stop();
            return;
        }

        var video = _videos[_index];
        if (_playing != video.Id)
            Stop();

        _title.Text = video.Title;
        _screen.Texture = _textures.GetValueOrDefault(video.Id);
        _previous.Disabled = _next.Disabled = _videos.Count == 1;
        _dots.SetPage(_index, _videos.Count);
    }

    private void Play()
    {
        if (_index >= _videos.Count)
            return;

        Stop();
        var video = _videos[_index];
        _playing = video.Id;
        _stop.Visible = true;
        _screen.SetPlayer(CMUBilibiliPlayer.Create(video));
    }

    private void Stop()
    {
        if (_playing == null)
            return;

        _playing = null;
        _stop.Visible = false;
        _screen.SetPlayer(null);
    }

    private void OpenBrowser()
    {
        if (_index >= _videos.Count)
            return;

        Stop();
        _uri.OpenUri(_videos[_index].Url);
    }

    private static Color ActiveColor => StyleNano.CrtUiEnabled ? CrtTerminalPalette.Accent : StyleNano.NanoGold;

    /// <summary>Shows the cover or the player. Shrinks when the window is too low for its full size.</summary>
    private sealed class VideoScreen : Control
    {
        private const float MaxShownHeight = 315;
        private const float MinShownHeight = 135;
        private const float Aspect = 16f / 9f;

        /// <summary>Kept free below, for the dots and for the messages at the bottom of the lobby.</summary>
        private const float BottomReserve = 170;

        public readonly ContainerButton Cover = new()
        {
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Black },
        };

        private readonly TextureRect _image = new()
        {
            CanShrink = true,
            Stretch = TextureRect.StretchMode.Scale,
        };

        private Control? _player;

        public Texture? Texture
        {
            set => _image.Texture = value;
        }

        public VideoScreen()
        {
            Cover.AddChild(_image);
            Cover.AddChild(new PlayMark(Cover));
            AddChild(Cover);
        }

        /// <summary>Taking a player out also ends its browser.</summary>
        public void SetPlayer(Control? player)
        {
            if (_player != null)
                RemoveChild(_player);

            _player = player;
            Cover.Visible = player == null;
            if (player != null)
                AddChild(player);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var height = MathF.Round(Math.Clamp(availableSize.Y - BottomReserve, MinShownHeight, MaxShownHeight));
            var size = new Vector2(MathF.Round(height * Aspect), height);
            base.MeasureOverride(size);
            return size;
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

    private sealed class PageDots : Control
    {
        private const float Radius = 4;
        private const float Spacing = 16;

        private int _page;
        private int _count;

        public void SetPage(int page, int count)
        {
            _page = page;
            _count = count;
            MinSize = new Vector2(Spacing * count, Radius * 2 + 2);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            for (var i = 0; i < _count; i++)
            {
                var centre = new Vector2(Spacing * (i + 0.5f) * UIScale, PixelSize.Y / 2f);
                handle.DrawCircle(centre, Radius * UIScale, i == _page ? ActiveColor : Color.Gray.WithAlpha(0.6f));
            }
        }
    }
}
