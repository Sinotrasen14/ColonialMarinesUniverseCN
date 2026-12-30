using Content.Server.GameTicking;
using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Dropship;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem
{
    /// <summary>Ground govfor must be below this share of all living govfor before the hive may hijack.</summary>
    private const int HijackGroundPercent = 10;

    private void InitializeHijack()
    {
        SubscribeLocalEvent<CMUDropshipHijackAttemptEvent>(OnHijackAttempt);
        SubscribeLocalEvent<DropshipHijackStartEvent>(OnHijackStart);
    }

    /// <summary>The rule while its nuclear objectives are still in play.</summary>
    private CMUNuclearWarRuleComponent? Objective() => Active() is { Hijacked: false, BombDetonated: false } rule ? rule : null;

    /// <summary>The rule while the bomb still works, which it also does once the round has been decided.</summary>
    private CMUNuclearWarRuleComponent? BombRule()
    {
        if (GameTicker.RunLevel is not (GameRunLevel.InRound or GameRunLevel.PostRound))
            return null;

        var query = QueryActiveRules();
        return query.MoveNext(out _, out _, out var rule, out _) && rule is { Hijacked: false, BombDetonated: false }
            ? rule
            : null;
    }

    private void OnHijackAttempt(ref CMUDropshipHijackAttemptEvent ev)
    {
        if (ev.Reason != null || Active() == null)
            return;

        if (Active() is { Crash: true })
        {
            ev.Reason = Loc.GetString("cmu-crash-hijack-blocked");
            return;
        }

        var (ground, total) = CountGovfor();
        if (ground * 100 < total * HijackGroundPercent)
            return;

        ev.Reason = Loc.GetString("cmu-nw-hijack-blocked", ("ground", ground), ("total", total),
            ("percent", HijackGroundPercent));
    }

    private (int Ground, int Total) CountGovfor()
    {
        var ground = 0;
        var total = 0;
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var transform))
        {
            if (mob.CurrentState == MobState.Dead || !Marine(uid) || _threat.IsEvacuated(uid) ||
                _threat.IsEliminated(uid, mob))
                continue;

            total++;
            if (_planet.IsOnPlanetLevel(transform))
                ground++;
        }

        return (ground, total);
    }

    private void OnHijackStart(ref DropshipHijackStartEvent ev)
    {
        if (Active() is not { Hijacked: false } rule)
            return;

        // The hijack wipes the planet's hive structures, so the collapse timer and larva cycle stop with it.
        // Like TGMC, the nuke and the disk generators go dead too.
        rule.Hijacked = true;
        if (ev.HijackerType == DropshipHijackerType.Xeno)
            GrantHijackResin(rule);
        if (rule.Deadline != null)
        {
            rule.Deadline = null;
            rule.FinalRevision++;
            ResetCountdownEffects(rule);
        }

        RaiseNetworkEvent(new NuclearStatusEvent([], 0, false));
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-hijacked"));
        if (rule.Target is { } target)
            _ui.CloseUis(target);
        foreach (var printer in rule.Printers)
        {
            _ui.CloseUis(printer);
        }
    }
}
