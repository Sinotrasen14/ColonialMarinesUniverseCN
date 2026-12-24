using Content.Shared.CMU14.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server.Audio;

public sealed partial class ServerGlobalSoundSystem
{
    public void StopAdminGlobal(Filter playerFilter, bool replay = true)
    {
        RaiseNetworkEvent(new CMUStopAdminSoundEvent(), playerFilter, recordReplay: replay);
        // Stopped listeners are free for the next Sinotransen Music track.
        EntityManager.System<Content.Server.CMU14.Audio.SinotransenMusicSystem>().Stopped(playerFilter.Recipients);
    }

    /// <summary>Admin music that fades in over its first <paramref name="fadeSeconds"/> and out over its last.</summary>
    public void PlayAdminGlobalFaded(Filter playerFilter, ResolvedSoundSpecifier specifier, float fadeSeconds,
        AudioParams? audioParams = null, bool replay = true)
    {
        RaiseNetworkEvent(new CMUFadedAdminSoundEvent(specifier, audioParams, fadeSeconds), playerFilter,
            recordReplay: replay);
    }
}
