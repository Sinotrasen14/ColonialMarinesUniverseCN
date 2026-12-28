using Content.Shared._RMC14.Bioscan;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared.Nuke;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     The bomb's countdown presentation: the stock nuke's timing animation and a beep nearby (every 30 seconds, every
///     second in the last three minutes), then the
///     detonation sound played in full before the blast, which lands as it ends. The hive hears of it in character
///     when the countdown starts and at five and one minutes left.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;

    private static readonly TimeSpan XenoWarningFive = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan XenoWarningOne = TimeSpan.FromMinutes(1);

    private static readonly SoundSpecifier DetonationSound =
        new SoundPathSpecifier("/Audio/CMU14/RoundEnd/nuclear_detonation2.ogg");

    // Music for everyone: one piece as the countdown starts, another from six minutes left, both at 60% of the
    // files' level.
    private static readonly AudioParams MusicParams =
        AudioParams.Default.WithVolume(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(0.6f));

    private static readonly SoundSpecifier StartMusic =
        new SoundPathSpecifier("/Audio/CMU14/NuclearWar/nuke_start.ogg", MusicParams);

    private static readonly SoundSpecifier StageMusic =
        new SoundPathSpecifier("/Audio/CMU14/NuclearWar/nuke_stage.ogg", MusicParams);
    private static readonly TimeSpan StageMusicAt = TimeSpan.FromMinutes(6);

    private static readonly SoundSpecifier CountdownBeep = new SoundPathSpecifier("/Audio/Machines/Nuke/general_beep.ogg",
        AudioParams.Default.WithVolume(-4f).WithMaxDistance(12f));

    // A beep every 30 seconds while more than 3 minutes are left, then every second.
    private static readonly TimeSpan FastBeepWindow = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan SlowBeepInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FastBeepInterval = TimeSpan.FromSeconds(1);

    /// <summary>Starts the bomb's armed look and warns the hive; call when the countdown starts.</summary>
    private void ShowBombArmed(CMUNuclearWarRuleComponent rule)
    {
        if (rule.Target is { } bomb)
            _appearance.SetData(bomb, NukeVisuals.State, NukeVisualState.Armed);

        WarnHive("cmu-nw-xeno-armed");
        StopAudio(ref rule.StartMusic);
        rule.StartMusic = _audio.PlayGlobal(StartMusic, Filter.Broadcast(), true)?.Entity;
    }

    private void StopAudio(ref EntityUid? audio)
    {
        if (audio is { } playing)
            _audio.Stop(playing);

        audio = null;
    }

    /// <summary>An in-character warning to the hive, with the hive's announcement sound.</summary>
    private void WarnHive(string message)
    {
        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, _distress.TheHive, Loc.GetString(message),
            new BioscanComponent().XenoSound, PopupType.Large);
    }

    /// <summary>
    ///     Warns the hive once as the countdown crosses five and then one minute left. A warning re-arms whenever
    ///     the time left is back above it, after a defusal or an admin adding time.
    /// </summary>
    private void WarnHiveOfTimeLeft(CMUNuclearWarRuleComponent rule, TimeSpan left)
    {
        if (left > XenoWarningFive)
            rule.XenoWarnedFive = false;
        else if (!rule.XenoWarnedFive)
        {
            rule.XenoWarnedFive = true;
            if (left > XenoWarningOne)
                WarnHive("cmu-nw-xeno-five");
        }

        if (left > XenoWarningOne)
            rule.XenoWarnedOne = false;
        else if (!rule.XenoWarnedOne)
        {
            rule.XenoWarnedOne = true;
            WarnHive("cmu-nw-xeno-one");
        }
    }

    /// <summary>
    ///     Starts the second piece of music at its countdown threshold. Adding time above the threshold stops it
    ///     until the countdown reaches it again.
    /// </summary>
    private void UpdateStageMusic(CMUNuclearWarRuleComponent rule, TimeSpan left)
    {
        if (left > StageMusicAt)
        {
            rule.StageMusicPlayed = false;
            StopAudio(ref rule.StageMusic);
        }
        else if (!rule.StageMusicPlayed)
        {
            rule.StageMusicPlayed = true;
            StopAudio(ref rule.StartMusic);
            rule.StageMusic = _audio.PlayGlobal(StageMusic, Filter.Broadcast(), true)?.Entity;
        }
    }

    /// <summary>
    ///     Advances the countdown's sound and look. When the time left reaches the detonation sound's length, the sound
    ///     starts for everyone and the deadline moves to its end, so the blast follows the sound. True once the
    ///     countdown has run out.
    /// </summary>
    private bool TickCountdown(CMUNuclearWarRuleComponent rule)
    {
        if (rule.Deadline is not { } deadline || rule.Target is not { } bomb)
            return false;

        var now = Timing.CurTime;
        WarnHiveOfTimeLeft(rule, deadline - now);
        // Turned off on request: the four and a half minute piece from six minutes left. Uncomment to bring it back.
        // UpdateStageMusic(rule, deadline - now);
        if (!rule.DetonationStarted)
        {
            var sound = _audio.ResolveSound(DetonationSound);
            var length = _audio.GetAudioLength(sound);
            if (deadline - now <= length)
            {
                rule.Deadline = deadline = now + length;
                rule.DetonationStarted = true;
                rule.DetonationAudio = _audio.PlayGlobal(sound, Filter.Broadcast(), true)?.Entity;
                _appearance.SetData(bomb, NukeVisuals.State, NukeVisualState.YoureFucked);
            }
            // An admin taking time off can drop the countdown into the fast window between two slow beeps.
            else if (now >= rule.NextBeep ||
                     deadline - now <= FastBeepWindow && rule.NextBeep - now > FastBeepInterval)
            {
                _audio.PlayPvs(CountdownBeep, bomb);
                var left = deadline - now;
                // The slow beeps stop short of the 3-minute mark so the fast ones start right on it.
                rule.NextBeep = left > FastBeepWindow
                    ? now + (left - FastBeepWindow < SlowBeepInterval ? left - FastBeepWindow : SlowBeepInterval)
                    : now + FastBeepInterval;
            }
        }

        return now >= deadline;
    }

    /// <summary>
    ///     Stops the detonation sound, if it started, and puts the bomb back to its armed or idle look. Call whenever
    ///     the countdown stops or is pushed back.
    /// </summary>
    private void ResetCountdownEffects(CMUNuclearWarRuleComponent rule)
    {
        StopAudio(ref rule.DetonationAudio);
        StopAudio(ref rule.StartMusic);
        StopAudio(ref rule.StageMusic);
        rule.DetonationStarted = false;
        rule.NextBeep = TimeSpan.Zero;
        if (rule.Target is { } bomb && Exists(bomb))
        {
            _appearance.SetData(bomb, NukeVisuals.State,
                rule.Deadline != null ? NukeVisualState.Armed : NukeVisualState.Idle);
        }
    }
}
