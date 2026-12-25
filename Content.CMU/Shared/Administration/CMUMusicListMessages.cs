using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Administration;

/// <summary>Who an admin plays a track to from the music list. Previewing to yourself never reaches the server.</summary>
[Serializable, NetSerializable]
public enum CMUMusicTarget : byte
{
    GovforShip,
    Planet,
    Everyone,
}

/// <summary>A track playing on one channel: started at <see cref="Start"/> in server time, lasting <see cref="Length"/>.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUMusicNowPlaying(string Track, TimeSpan Start, TimeSpan Length);

[Serializable, NetSerializable]
public sealed class CMUMusicListState(
    List<string> tracks,
    string? feedback,
    CMUMusicNowPlaying? govforShip,
    CMUMusicNowPlaying? planet) : EuiStateBase
{
    /// <summary>Every playable file under /Audio/Jukebox, as resource paths.</summary>
    public readonly List<string> Tracks = tracks;

    /// <summary>The outcome of the last play request, already localized.</summary>
    public readonly string? Feedback = feedback;

    /// <summary>What the GovFor ship and the planet are listening to, or null.</summary>
    public readonly CMUMusicNowPlaying? GovforShip = govforShip;

    public readonly CMUMusicNowPlaying? Planet = planet;
}

[Serializable, NetSerializable]
public sealed class CMUMusicPlayMsg(string track, CMUMusicTarget target) : EuiMessageBase
{
    public readonly string Track = track;
    public readonly CMUMusicTarget Target = target;
}
