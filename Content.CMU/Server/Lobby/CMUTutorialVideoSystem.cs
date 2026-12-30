using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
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
///     Keeps the lobby's tutorial videos, across restarts too. The client sandbox has no web access, so the server
///     fetches titles and covers and sends them along.
/// </summary>
public sealed partial class CMUTutorialVideoSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public const int MaxVideos = 10;

    private const int MaxTitleLength = 80;
    private const int MaxDownloadBytes = 8 * 1024 * 1024;
    private const int CoverWidth = 640;
    private const int CoverHeight = 360;
    private const int CoverQuality = 80;

    private static readonly ResPath SavePath = new("/cmu_tutorial_videos.json");

    private readonly List<CMUTutorialVideo> _videos = new();
    private HttpClient _http = default!;

    public IReadOnlyList<CMUTutorialVideo> Videos => _videos;

    public override void Initialize()
    {
        base.Initialize();
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = MaxDownloadBytes,
        };
        // Bilibili refuses requests that name no client.
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        Load();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _http.Dispose();
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev) =>
        RaiseNetworkEvent(new CMUTutorialVideosEvent(_videos), ev.PlayerSession);

    /// <summary>
    ///     Adds a video, or updates it if it is already there. What is not given is asked of Bilibili; if that fails, the
    ///     video is added without it.
    /// </summary>
    /// <returns>The video, or null if there is no room for it.</returns>
    public async Task<CMUTutorialVideo?> Add(string id, string? title, string? coverUrl)
    {
        if (IsFull(id))
            return null;

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(coverUrl))
        {
            var info = await FetchInfo(id);
            title = string.IsNullOrWhiteSpace(title) ? info.Title : title;
            coverUrl = string.IsNullOrWhiteSpace(coverUrl) ? info.CoverUrl : coverUrl;
        }

        var cover = coverUrl == null ? null : await FetchCover(coverUrl);

        // The list may have changed during the downloads.
        if (IsFull(id))
            return null;

        var index = _videos.FindIndex(v => v.Id == id);
        var old = index == -1 ? null : _videos[index];
        title = (title ?? old?.Title ?? id).Trim();
        if (title.Length > MaxTitleLength)
            title = title[..MaxTitleLength];

        var video = new CMUTutorialVideo(id, title, cover ?? old?.Cover ?? Array.Empty<byte>());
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

    private bool IsFull(string id) => _videos.Count >= MaxVideos && !_videos.Exists(v => v.Id == id);

    private void Changed()
    {
        Save();
        RaiseNetworkEvent(new CMUTutorialVideosEvent(_videos), Filter.Broadcast(), recordReplay: false);
    }

    private async Task<(string? Title, string? CoverUrl)> FetchInfo(string id)
    {
        try
        {
            var body = await _http.GetStringAsync($"https://api.bilibili.com/x/web-interface/view?bvid={id}");
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.GetProperty("code").GetInt32() != 0)
            {
                Log.Warning($"Bilibili knows no video {id}: {json.RootElement.GetProperty("message").GetString()}");
                return default;
            }

            var data = json.RootElement.GetProperty("data");
            return (data.GetProperty("title").GetString(), data.GetProperty("pic").GetString());
        }
        catch (Exception e)
        {
            Log.Warning($"Could not look up video {id}: {e.Message}");
            return default;
        }
    }

    private async Task<byte[]?> FetchCover(string url)
    {
        try
        {
            var data = await _http.GetByteArrayAsync(url);
            return await Task.Run(() => ShrinkCover(data));
        }
        catch (Exception e)
        {
            Log.Warning($"Could not fetch the video cover {url}: {e.Message}");
            return null;
        }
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
            if (_resources.UserData.TryReadAllText(SavePath, out var json) &&
                JsonSerializer.Deserialize<List<CMUTutorialVideo>>(json) is { } videos)
                _videos.AddRange(videos);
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
            _resources.UserData.WriteAllText(SavePath, JsonSerializer.Serialize(_videos));
        }
        catch (Exception e)
        {
            Log.Error($"Could not save the tutorial videos: {e}");
        }
    }
}
