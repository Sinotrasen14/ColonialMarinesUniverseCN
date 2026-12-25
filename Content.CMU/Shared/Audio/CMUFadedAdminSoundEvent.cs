using Content.Shared.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Audio;

/// <summary>
///     Admin music that fades in over its first <see cref="FadeSeconds"/> and out over its last. Clients treat it as
///     admin music otherwise: the admin sound toggle, the BGM volume and stopglobalsound all apply.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUFadedAdminSoundEvent(ResolvedSoundSpecifier specifier, AudioParams? audioParams, float fadeSeconds)
    : GlobalSoundEvent(specifier, audioParams)
{
    public readonly float FadeSeconds = fadeSeconds;
}
