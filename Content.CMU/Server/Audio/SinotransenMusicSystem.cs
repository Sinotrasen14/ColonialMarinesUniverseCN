using Content.Server.Audio;
using Content.Shared.CMU14.Administration;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Audio;

/// <summary>
///     Sinotransen Music: admin music that never stacks. A player still listening to a track is skipped when the
///     next one plays, instead of hearing both at once; stopping their music frees them for the next track.
///     It also remembers what the GovFor ship and the planet are listening to, for the music list's progress bars.
/// </summary>
public sealed class SinotransenMusicSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ServerGlobalSoundSystem _globalSound = default!;

    /// <summary>When each listener's current track ends.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _listeningUntil = new();

    /// <summary>The track each channel is playing and who received it.</summary>
    private readonly Dictionary<CMUMusicTarget, (CMUMusicNowPlaying Playing, HashSet<NetUserId> Listeners)> _channels = new();

    /// <summary>Raised whenever what a channel is playing changes.</summary>
    public event Action? Changed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void Clear()
    {
        _listeningUntil.Clear();
        _channels.Clear();
        Changed?.Invoke();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        // A reconnecting client has lost whatever it was playing.
        if (args.NewStatus is SessionStatus.Disconnected or SessionStatus.Connecting)
            Forget(new[] { args.Session.UserId });
    }

    public bool IsListening(ICommonSession session) =>
        _listeningUntil.TryGetValue(session.UserId, out var until) && until > _timing.CurTime;

    /// <summary>What <paramref name="channel"/> is playing now, or null once its track has ended or been stopped.</summary>
    public CMUMusicNowPlaying? NowPlaying(CMUMusicTarget channel) =>
        _channels.TryGetValue(channel, out var entry) && entry.Playing.Start + entry.Playing.Length > _timing.CurTime
            ? entry.Playing
            : null;

    /// <summary>
    ///     Plays <paramref name="specifier"/> with fades to the recipients who are not listening to another track,
    ///     and records it as what <paramref name="channels"/> are playing.
    /// </summary>
    /// <returns>How many players it was sent to and how many were skipped because their track was still playing.</returns>
    public (int Played, int Skipped) Play(Filter recipients, ResolvedPathSpecifier specifier, float fadeSeconds,
        IEnumerable<CMUMusicTarget> channels, AudioParams? audioParams = null, bool replay = true)
    {
        var free = new List<ICommonSession>();
        var skipped = 0;
        foreach (var session in recipients.Recipients)
        {
            if (IsListening(session))
                skipped++;
            else
                free.Add(session);
        }

        if (free.Count == 0)
            return (0, skipped);

        _globalSound.PlayAdminGlobalFaded(Filter.Empty().AddPlayers(free), specifier, fadeSeconds, audioParams, replay);
        var length = _audio.GetAudioLength(specifier);
        var now = _timing.CurTime;
        var listeners = new HashSet<NetUserId>();
        foreach (var session in free)
        {
            _listeningUntil[session.UserId] = now + length;
            listeners.Add(session.UserId);
        }

        var playing = new CMUMusicNowPlaying(specifier.Path.ToString(), now, length);
        foreach (var channel in channels)
            _channels[channel] = (playing, listeners);

        Changed?.Invoke();
        return (free.Count, skipped);
    }

    /// <summary>Forgets these players' tracks, for when their admin music is stopped.</summary>
    public void Stopped(IEnumerable<ICommonSession> sessions)
    {
        var ids = new List<NetUserId>();
        foreach (var session in sessions)
            ids.Add(session.UserId);
        Forget(ids);
    }

    /// <summary>Frees these players; a channel nobody is listening to any more is cleared.</summary>
    private void Forget(IEnumerable<NetUserId> users)
    {
        var changed = false;
        foreach (var user in users)
        {
            _listeningUntil.Remove(user);
            foreach (var (_, entry) in _channels)
                changed |= entry.Listeners.Remove(user);
        }

        var emptied = new List<CMUMusicTarget>();
        foreach (var (channel, entry) in _channels)
        {
            if (entry.Listeners.Count == 0)
                emptied.Add(channel);
        }

        foreach (var channel in emptied)
            _channels.Remove(channel);

        if (changed || emptied.Count > 0)
            Changed?.Invoke();
    }
}
