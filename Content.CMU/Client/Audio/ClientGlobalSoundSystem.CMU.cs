using Content.Shared.CMU14.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Client.Audio;

public sealed partial class ClientGlobalSoundSystem
{
    /// <summary>Faded admin music: its fade length and the track's length, both in seconds.</summary>
    private readonly Dictionary<EntityUid, (float Fade, float Length)> _adminFades = new();
    private readonly List<EntityUid> _adminFadesDone = new();

    /// <summary>Quietest gain a fade reaches; a true zero would be negative infinity decibels.</summary>
    private const float SilentGain = 0.001f;

    private void OnCMUStopAdminSound(CMUStopAdminSoundEvent ev)
    {
        foreach (var stream in _adminAudio.Keys)
        {
            _audio.Stop(stream);
        }

        _adminAudio.Clear();
        _adminFades.Clear();
    }

    private void OnCMUFadedAdminSound(CMUFadedAdminSoundEvent ev)
    {
        if (!_adminAudioEnabled)
            return;

        // Same gain handling as admin music, starting silent.
        var audioParams = ev.AudioParams ?? AudioParams.Default;
        var baseVolume = MathF.Min(audioParams.Volume, 0f);
        var stream = _audio.PlayGlobal(ev.Specifier, Filter.Local(), false,
            audioParams.WithVolume(baseVolume + _bgmVolumeOffset + SharedAudioSystem.GainToVolume(SilentGain)));
        if (stream is not { } audio)
            return;

        _adminAudio[audio.Entity] = baseVolume;
        _adminFades[audio.Entity] = (ev.FadeSeconds, (float) _audio.GetAudioLength(ev.Specifier).TotalSeconds);
    }

    /// <summary>
    ///     Sets each faded stream's volume from where it is in the track, so seeking and the BGM slider stay right.
    /// </summary>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_adminFades.Count == 0)
            return;

        _adminFadesDone.Clear();
        foreach (var (stream, (fade, length)) in _adminFades)
        {
            // Stopped, toggled off or finished: admin music forgets it, and so do we.
            if (!_adminAudio.TryGetValue(stream, out var baseVolume) || !TryComp(stream, out AudioComponent? audio))
            {
                _adminFadesDone.Add(stream);
                continue;
            }

            var position = audio.PlaybackPosition;
            var gain = Math.Clamp(position / fade, 0f, 1f) * Math.Clamp((length - position) / fade, 0f, 1f);
            _audio.SetVolume(stream,
                baseVolume + _bgmVolumeOffset + SharedAudioSystem.GainToVolume(MathF.Max(gain, SilentGain)), audio);
        }

        foreach (var stream in _adminFadesDone)
        {
            _adminFades.Remove(stream);
        }
    }
}
