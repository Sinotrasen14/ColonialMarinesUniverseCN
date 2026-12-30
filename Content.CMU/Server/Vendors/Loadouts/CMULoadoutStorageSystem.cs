using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Vendors.Loadouts;

/// <summary>
///     Reads and writes players' saved loadouts. Read from the database when they open a loadout vendor, held until they
///     close it, written back on change.
///     A failed read is never cached, so it can't be saved over what is stored.
/// </summary>
public sealed partial class CMULoadoutStorageSystem : EntitySystem
{
    [Dependency] private CMULoadoutBuilderSystem _builder = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ITaskManager _task = default!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        IncludeFields = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Dictionary<NetUserId, CMUSavedLoadoutList> _loadouts = new();
    private readonly Dictionary<NetUserId, List<Action<bool>>> _loading = new();
    private readonly Dictionary<NetUserId, Task> _writing = new();

    /// <summary>
    ///     The newest data the database doesn't have yet, or failed to take. Someone who opens a vendor again before it is
    ///     written gets this, not the older row, which they would then save over it.
    /// </summary>
    private readonly Dictionary<NetUserId, Unsaved> _unsaved = new();

    public override void Initialize()
    {
        base.Initialize();
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            // Nobody has a vendor open any more, even those whose body went before it closed.
            _loadouts.Clear();
            WriteUnsaved();
        });
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            Unload(args.Session.UserId);
    }

    /// <summary>Frees the user's loadouts. What isn't written yet has its own copy, so nothing is lost.</summary>
    public void Unload(NetUserId user)
    {
        _loadouts.Remove(user);
    }

    public bool TryGetLoadouts(NetUserId user, [NotNullWhen(true)] out CMUSavedLoadoutList? loadouts)
    {
        return _loadouts.TryGetValue(user, out loadouts);
    }

    /// <summary>Runs <paramref name="onLoaded"/> on the main thread once the user's loadouts are in, with false if reading failed.</summary>
    public void EnsureLoaded(NetUserId user, Action<bool> onLoaded)
    {
        if (_loadouts.ContainsKey(user))
        {
            onLoaded(true);
            return;
        }

        if (_unsaved.TryGetValue(user, out var unsaved))
        {
            _loadouts[user] = Deserialize(unsaved.Data);
            onLoaded(true);
            return;
        }

        if (_loading.TryGetValue(user, out var waiting))
        {
            waiting.Add(onLoaded);
            return;
        }

        _loading[user] = new List<Action<bool>> { onLoaded };
        Load(user);
    }

    private async void Load(NetUserId user)
    {
        var loaded = await Read(user);
        if (loaded != null && _player.TryGetSessionById(user, out _))
            _loadouts[user] = loaded;

        if (!_loading.Remove(user, out var callbacks))
            return;

        foreach (var callback in callbacks)
        {
            callback(loaded != null);
        }
    }

    /// <summary>
    ///     Someone's loadouts without keeping them loaded, for an import or an admin. Null when they couldn't be read, which
    ///     isn't the same as having none. Like every wait here, it resumes on the main thread.
    /// </summary>
    public async Task<CMUSavedLoadoutList?> Read(NetUserId user)
    {
        if (_loadouts.TryGetValue(user, out var cached))
            return cached;

        if (_unsaved.TryGetValue(user, out var unsaved))
            return Deserialize(unsaved.Data);

        try
        {
            var loadouts = Deserialize(await _db.GetCmuSavedLoadoutsAsync(user));
            loadouts.Loadouts.ForEach(_builder.CompactMeals);
            return loadouts;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read saved loadouts of {user}:\n{e}");
            return null;
        }
    }

    /// <summary>Writes the user's cached loadouts back. Writes for one user go out one at a time, in order.</summary>
    public void Save(NetUserId user)
    {
        if (!_loadouts.TryGetValue(user, out var loadouts))
            return;

        _unsaved[user] = new Unsaved(Serialize(loadouts), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        StartWriting(user);
    }

    /// <summary>
    ///     Waits until everything is written, trying again what failed before. For server shutdown, before the
    ///     database closes.
    /// </summary>
    public void Flush()
    {
        WriteUnsaved();
        if (_writing.Count > 0)
            _task.BlockWaitOnTask(Task.WhenAll(_writing.Values.ToList()));
    }

    private void WriteUnsaved()
    {
        foreach (var user in _unsaved.Keys.ToList())
        {
            StartWriting(user);
        }
    }

    private void StartWriting(NetUserId user)
    {
        // A write under way goes on to anything newer itself.
        if (_writing.ContainsKey(user))
            return;

        var write = Write(user);
        if (!write.IsCompleted)
            _writing[user] = write;
    }

    /// <summary>Writes the user's newest data until the database has it or fails.</summary>
    private async Task Write(NetUserId user)
    {
        while (_unsaved.TryGetValue(user, out var unsaved))
        {
            var stored = false;
            try
            {
                await _db.SetCmuSavedLoadoutsAsync(user, unsaved.Data, unsaved.Modified);
                stored = true;
            }
            catch (Exception e)
            {
                Log.Error($"Failed to save loadouts of {user}:\n{e}");
            }

            // Changed again meanwhile.
            if (!ReferenceEquals(_unsaved.GetValueOrDefault(user), unsaved))
                continue;

            if (stored)
                _unsaved.Remove(user);

            break;
        }

        _writing.Remove(user);
    }

    /// <summary>The loadouts as compressed JSON. Item names repeat so much that it is a small fraction of the plain text.</summary>
    public static byte[] Serialize(CMUSavedLoadoutList loadouts)
    {
        using var data = new MemoryStream();
        using (var compressed = new BrotliStream(data, CompressionLevel.Optimal))
        {
            JsonSerializer.Serialize(compressed, loadouts, JsonOptions);
        }

        return data.ToArray();
    }

    /// <summary>No row yet is an empty list. Throws on data that can't be read, so it is never cached and saved over.</summary>
    public static CMUSavedLoadoutList Deserialize(byte[]? data)
    {
        if (data == null)
            return new CMUSavedLoadoutList();

        using var compressed = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
        var list = JsonSerializer.Deserialize<CMUSavedLoadoutList>(compressed, JsonOptions) ?? new CMUSavedLoadoutList();
        list.Loadouts.RemoveAll(loadout => string.IsNullOrEmpty(loadout.Name) || string.IsNullOrEmpty(loadout.Category));
        return list;
    }

    /// <summary>A deep copy, so a public kit and the saved one it came from never share objects.</summary>
    public static CMUSavedLoadout Copy(CMUSavedLoadout loadout)
    {
        var copy = JsonSerializer.Deserialize<CMUSavedLoadout>(JsonSerializer.SerializeToUtf8Bytes(loadout, JsonOptions), JsonOptions)!;
        copy.Pinned = false;
        return copy;
    }

    /// <param name="Modified">When they changed, in Unix seconds, so writing it late never replaces something newer.</param>
    private sealed record Unsaved(byte[] Data, long Modified);
}
