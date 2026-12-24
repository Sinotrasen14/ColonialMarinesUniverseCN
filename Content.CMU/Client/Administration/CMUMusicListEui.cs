using System.Linq;
using System.Numerics;
using Content.Client.Eui;
using Content.Shared.CMU14.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Administration;

[UsedImplicitly]
public sealed class CMUMusicListEui : BaseEui
{
    private CMUMusicListWindow? _window;

    public override void Opened()
    {
        _window = new CMUMusicListWindow();
        _window.OnClose += OnWindowClosed;
        _window.OnPlay += OnPlay;
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is CMUMusicListState list)
            _window?.UpdateState(list);
    }

    public override void Closed()
    {
        if (_window == null)
            return;

        _window.OnClose -= OnWindowClosed;
        _window.OnPlay -= OnPlay;
        _window.Close();
        _window = null;
    }

    private void OnWindowClosed() => SendMessage(new CloseEuiMessage());
    private void OnPlay(string track, CMUMusicTarget target) => SendMessage(new CMUMusicPlayMsg(track, target));
}

/// <summary>
///     Searchable list of the jukebox tracks. Preview plays the selected track on this client only, with a seek
///     bar; the other buttons ask the server to play it to an audience.
/// </summary>
public sealed class CMUMusicListWindow : DefaultWindow
{
    private const string JukeboxPrefix = "/Audio/Jukebox/";

    public event Action<string, CMUMusicTarget>? OnPlay;

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly ItemList _list = new() { VerticalExpand = true, HorizontalExpand = true };
    private readonly Label _count = new();
    private readonly Label _feedback = new() { FontColorOverride = Color.LightGreen };
    private readonly Button _preview = new();
    private readonly Button _stop = new();
    private readonly Slider _seek = new() { HorizontalExpand = true, MinValue = 0f, MaxValue = 1f };
    private readonly Label _time = new() { MinWidth = 90 };
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly NowPlayingPanel _shipPanel = new("cmu-admin-music-list-target-govfor-ship");
    private readonly NowPlayingPanel _planetPanel = new("cmu-admin-music-list-target-planet");
    private CMUMusicNowPlaying? _shipPlaying;
    private CMUMusicNowPlaying? _planetPlaying;
    private readonly List<Button> _needsSelection = new();
    private List<string> _tracks = new();
    private string? _selected;

    private EntityUid? _previewEntity;
    private float _previewLength;

    public CMUMusicListWindow()
    {
        Title = Loc.GetString("cmu-admin-music-list");
        MinSize = new Vector2(820, 560);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };

        _search.PlaceHolder = Loc.GetString("cmu-admin-music-list-search");
        _search.OnTextChanged += _ => Refill();
        var searchRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        searchRow.AddChild(_search);
        searchRow.AddChild(_count);
        root.AddChild(searchRow);

        _list.OnItemSelected += args => SetSelected(_list[args.ItemIndex].Metadata as string);
        _list.OnItemDeselected += _ => SetSelected(null);
        root.AddChild(_list);

        // Preview: this client only, never through the server.
        _preview.Text = Loc.GetString("cmu-admin-music-list-preview");
        _preview.OnPressed += _ => StartPreview();
        _needsSelection.Add(_preview);
        _stop.Text = Loc.GetString("cmu-admin-music-list-stop");
        _stop.OnPressed += _ => StopPreview();
        _seek.OnReleased += _ => Seek(_seek.Value);
        var previewRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        previewRow.AddChild(_preview);
        previewRow.AddChild(_stop);
        previewRow.AddChild(_seek);
        previewRow.AddChild(_time);
        root.AddChild(previewRow);

        var buttons = new GridContainer { Columns = 3, HorizontalExpand = true };
        buttons.AddChild(PlayButton("cmu-admin-music-list-play-govfor-ship", CMUMusicTarget.GovforShip));
        buttons.AddChild(PlayButton("cmu-admin-music-list-play-planet", CMUMusicTarget.Planet));
        buttons.AddChild(PlayButton("cmu-admin-music-list-play-everyone", CMUMusicTarget.Everyone));
        root.AddChild(buttons);
        root.AddChild(_feedback);

        var side = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            MinWidth = 240,
            SeparationOverride = 12,
            Margin = new Thickness(0, 8, 8, 8),
        };
        side.AddChild(new Label { Text = Loc.GetString("cmu-admin-music-list-now-playing") });
        side.AddChild(_shipPanel);
        side.AddChild(_planetPanel);

        var columns = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, VerticalExpand = true };
        columns.AddChild(root);
        columns.AddChild(side);
        Contents.AddChild(columns);
        OnClose += StopPreview;
        SetSelected(null);
        ShowPreviewStopped();
    }

    public void UpdateState(CMUMusicListState state)
    {
        _feedback.Text = state.Feedback ?? string.Empty;
        _shipPlaying = state.GovforShip;
        _planetPlaying = state.Planet;
        if (_tracks.SequenceEqual(state.Tracks))
            return;

        _tracks = state.Tracks;
        Refill();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _shipPanel.Show(_shipPlaying, _timing.CurTime);
        _planetPanel.Show(_planetPlaying, _timing.CurTime);
        if (_previewEntity is not { } entity)
            return;

        // The audio entity goes away by itself when the track ends.
        if (!_entities.TryGetComponent(entity, out AudioComponent? audio))
        {
            _previewEntity = null;
            ShowPreviewStopped();
            return;
        }

        // While the bar is held, it shows where the drop will seek to instead of the live position.
        var position = _seek.Grabbed ? _seek.Value : audio.PlaybackPosition;
        if (!_seek.Grabbed)
            _seek.SetValueWithoutEvent(position);
        _time.Text = $"{Clock(position)} / {Clock(_previewLength)}";
    }

    private void StartPreview()
    {
        if (_selected == null)
            return;

        StopPreview();
        var audio = _entities.System<SharedAudioSystem>();
        var specifier = new ResolvedPathSpecifier(new ResPath(_selected));
        var played = audio.PlayGlobal(specifier, Filter.Local(), false, AudioParams.Default);
        if (played is not { } sound)
            return;

        _previewEntity = sound.Entity;
        _previewLength = (float) audio.GetAudioLength(specifier).TotalSeconds;
        _seek.MaxValue = MathF.Max(_previewLength, 0.01f);
        _seek.SetValueWithoutEvent(0f);
        _seek.Disabled = false;
        _stop.Disabled = false;
    }

    private void StopPreview()
    {
        if (_previewEntity is { } entity)
            _entities.System<SharedAudioSystem>().Stop(entity);

        _previewEntity = null;
        ShowPreviewStopped();
    }

    private void Seek(float position)
    {
        if (_previewEntity is { } entity)
            _entities.System<SharedAudioSystem>().SetPlaybackPosition(entity, position);
    }

    private void ShowPreviewStopped()
    {
        _seek.SetValueWithoutEvent(0f);
        _seek.Disabled = true;
        _stop.Disabled = true;
        _time.Text = $"{Clock(0)} / {Clock(0)}";
    }

    private Button PlayButton(string loc, CMUMusicTarget target)
    {
        var button = new Button { Text = Loc.GetString(loc), HorizontalExpand = true };
        button.OnPressed += _ =>
        {
            if (_selected != null)
                OnPlay?.Invoke(_selected, target);
        };
        _needsSelection.Add(button);
        return button;
    }

    private void Refill()
    {
        var filter = _search.Text.Trim();
        _list.Clear();
        var shown = 0;
        foreach (var track in _tracks)
        {
            var name = DisplayName(track);
            if (filter.Length > 0 && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;

            var item = _list.AddItem(name);
            item.Metadata = track;
            if (track == _selected)
                item.Selected = true;
            shown++;
        }

        _count.Text = Loc.GetString("cmu-admin-music-list-count", ("shown", shown), ("total", _tracks.Count));
        if (_selected != null && !_tracks.Contains(_selected))
            SetSelected(null);
    }

    private void SetSelected(string? track)
    {
        _selected = track;
        foreach (var button in _needsSelection)
            button.Disabled = track == null;
    }

    private static string Clock(float seconds)
    {
        var total = (int) MathF.Max(seconds, 0f);
        return $"{total / 60}:{total % 60:00}";
    }

    /// <summary>The path under the jukebox folder, without the extension: subfolders stay visible.</summary>
    private static string DisplayName(string track)
    {
        var path = new ResPath(track);
        var name = track.StartsWith(JukeboxPrefix, StringComparison.Ordinal) ? track[JukeboxPrefix.Length..] : track;
        var extension = path.Extension;
        return extension.Length > 0 && name.EndsWith("." + extension, StringComparison.Ordinal)
            ? name[..^(extension.Length + 1)]
            : name;
    }
}

/// <summary>One channel's now playing: the track, a progress bar and the elapsed / total time.</summary>
public sealed class NowPlayingPanel : BoxContainer
{
    private const string JukeboxPrefix = "/Audio/Jukebox/";

    private readonly Label _track = new() { ClipText = true };
    private readonly ProgressBar _progress = new() { MinValue = 0f, MaxValue = 1f, MinHeight = 14, HorizontalExpand = true };
    private readonly Label _time = new();

    public NowPlayingPanel(string titleLoc)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        AddChild(new Label { Text = Loc.GetString(titleLoc), FontColorOverride = Color.Gold });
        AddChild(_track);
        AddChild(_progress);
        AddChild(_time);
    }

    /// <summary>Shows <paramref name="playing"/> at server time <paramref name="now"/>; a finished track shows as nothing.</summary>
    public void Show(CMUMusicNowPlaying? playing, TimeSpan now)
    {
        if (playing is not { } track || now >= track.Start + track.Length)
        {
            _track.Text = Loc.GetString("cmu-admin-music-list-nothing-playing");
            _progress.Value = 0f;
            _time.Text = string.Empty;
            return;
        }

        var name = track.Track.StartsWith(JukeboxPrefix, StringComparison.Ordinal)
            ? track.Track[JukeboxPrefix.Length..]
            : track.Track;
        var dot = name.LastIndexOf('.');
        _track.Text = dot > 0 ? name[..dot] : name;

        var elapsed = (float) Math.Clamp((now - track.Start).TotalSeconds, 0, track.Length.TotalSeconds);
        var total = (float) track.Length.TotalSeconds;
        _progress.Value = total > 0 ? elapsed / total : 0f;
        _time.Text = $"{Clock(elapsed)} / {Clock(total)}";
    }

    private static string Clock(float seconds)
    {
        var whole = (int) MathF.Max(seconds, 0f);
        return $"{whole / 60}:{whole % 60:00}";
    }
}
