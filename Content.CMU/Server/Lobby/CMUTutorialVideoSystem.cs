using System.IO;
using System.Linq;
using System.Text.Json;
using Content.Server.GameTicking;
using Content.Shared.CMU14.Lobby;
using Robust.Shared.ContentPack;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Content.Server.CMU14.Lobby;

/// <summary>
///     Keeps the lobby's tutorial videos, across restarts too. Covers are image files in a folder of the server's data
///     directory, named "id-title", which is also where titles come from. The server sends both to the clients.
/// </summary>
public sealed partial class CMUTutorialVideoSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public const int MaxVideos = 10;

    private const int MaxTitleLength = 80;
    private const int CoverWidth = 640;
    private const int CoverHeight = 360;
    private const int CoverQuality = 80;

    private static readonly ResPath SavePath = new("/cmu_tutorial_videos.json");
    private static readonly ResPath CoverDir = new("/cmu_tutorial_covers");
    private static readonly JsonSerializerOptions SaveOptions = new() { IgnoreReadOnlyProperties = true };
    private static readonly string[] CoverExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    private readonly List<CMUTutorialVideo> _videos = new();

    public IReadOnlyList<CMUTutorialVideo> Videos => _videos;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        Load();
    }

    /// <summary>Where covers belong, for telling admins.</summary>
    public string CoverFolder => Path.Combine(_resources.UserData.RootDir ?? string.Empty, CoverDir.Filename);

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev) =>
        RaiseNetworkEvent(new CMUTutorialVideosEvent(_videos), ev.PlayerSession);

    /// <summary>Adds a video, or updates it if it is already there, with the title and cover of its file.</summary>
    /// <returns>The video, or null if there is no room for it.</returns>
    public CMUTutorialVideo? Add(string id)
    {
        if (_videos.Count >= MaxVideos && !_videos.Exists(v => v.Id == id))
            return null;

        var index = _videos.FindIndex(v => v.Id == id);
        var video = ReadFile(index == -1 ? new CMUTutorialVideo(id, id, Array.Empty<byte>()) : _videos[index]);
        if (index == -1)
            _videos.Add(video);
        else
            _videos[index] = video;

        Changed();
        return video;
    }

    public bool Remove(string id)
    {
        if (_videos.RemoveAll(v => v.Id == id) == 0)
            return false;

        Changed();
        return true;
    }

    /// <param name="icon">A state of map_blips.rsi, or empty to go by the title.</param>
    public bool SetIcon(string id, string icon)
    {
        var index = _videos.FindIndex(v => v.Id == id);
        if (index == -1)
            return false;

        _videos[index] = _videos[index] with { Icon = icon };
        Changed();
        return true;
    }

    private void Changed()
    {
        Save();
        RaiseNetworkEvent(new CMUTutorialVideosEvent(_videos), Filter.Broadcast(), recordReplay: false);
    }

    /// <summary>Takes title and cover from the video's file. What the file does not give stays as it is.</summary>
    private CMUTutorialVideo ReadFile(CMUTutorialVideo video)
    {
        try
        {
            foreach (var name in _resources.UserData.DirectoryEntries(CoverDir).Order(StringComparer.Ordinal))
            {
                if (!TryParseFileName(name, video.Id, out var title))
                    continue;

                if (title.Length > 0)
                    video = video with { Title = title };
                return video with { Cover = ShrinkCover(_resources.UserData.ReadAllBytes(CoverDir / name)) };
            }
        }
        catch (Exception e)
        {
            Log.Warning($"Could not read the cover of video {video.Id}: {e.Message}");
        }

        return video;
    }

    /// <summary>Whether an image file is the cover of a video: "id-title.jpg", or just "id.jpg".</summary>
    /// <param name="title">Empty if the name has none.</param>
    public static bool TryParseFileName(string name, string id, out string title)
    {
        title = string.Empty;
        if (!CoverExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            return false;

        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem == id)
            return true;
        if (!stem.StartsWith($"{id}-", StringComparison.Ordinal))
            return false;

        title = stem[(id.Length + 1)..].Trim();
        if (title.Length > MaxTitleLength)
            title = title[..MaxTitleLength];
        return true;
    }

    private static byte[] ShrinkCover(byte[] data)
    {
        using var image = Image.Load<Rgba32>(data);
        image.Mutate(context => context.Resize(new ResizeOptions
        {
            Size = new Size(CoverWidth, CoverHeight),
            Mode = ResizeMode.Crop,
        }));

        using var stream = new MemoryStream();
        image.SaveAsJpeg(stream, new JpegEncoder { Quality = CoverQuality });
        return stream.ToArray();
    }

    private void Load()
    {
        try
        {
            _resources.UserData.CreateDir(CoverDir);
            if (_resources.UserData.TryReadAllText(SavePath, out var json) &&
                JsonSerializer.Deserialize<List<CMUTutorialVideo>>(json) is { } videos)
            {
                // Files may have been added or replaced while the server was down.
                foreach (var video in videos)
                    _videos.Add(ReadFile(video));
            }
        }
        catch (Exception e)
        {
            Log.Error($"Could not load the tutorial videos: {e}");
        }
    }

    private void Save()
    {
        try
        {
            _resources.UserData.WriteAllText(SavePath, JsonSerializer.Serialize(_videos, SaveOptions));
        }
        catch (Exception e)
        {
            Log.Error($"Could not save the tutorial videos: {e}");
        }
    }
}
