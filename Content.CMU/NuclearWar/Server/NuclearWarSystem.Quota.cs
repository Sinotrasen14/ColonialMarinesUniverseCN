using Content.Server.CMU14.Threats;
using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Nuclear War and Crash size the hive by the living govfor: one tier 3 slot and one xeno slot per so many of
///     them, and a Queen only once there were enough of them. All are set in the dynamic balance panel.
/// </summary>
public sealed partial class NuclearWarSystem
{
    private static readonly EntProtoId QueenCaste = "CMXenoQueen";
    private static readonly EntProtoId ShrikeCaste = "CMXenoShrike";

    /// <summary>A hive that can't have a Queen yet starts out with a Shrike leading it.</summary>
    private void OnLeaderBody(ref ThreatLeaderBodyEvent args)
    {
        if (args.Body == QueenCaste && QueryActiveRules().MoveNext(out _, out _, out var rule, out _) &&
            !TryUnlockQueen(rule, LivingGovfor()))
            args.Body = ShrikeCaste;
    }

    private bool TryUnlockQueen(CMUNuclearWarRuleComponent rule, int govfor) =>
        rule.QueenUnlocked |= NuclearRules.AllowsQueen(govfor, _cfg.GetCVar(AU14CCVars.GovforForQueen));

    private int LivingGovfor()
    {
        var govfor = 0;
        var query = EntityQueryEnumerator<MobStateComponent, MindContainerComponent>();
        while (query.MoveNext(out var uid, out var mob, out var mind))
        {
            if (mob.CurrentState != MobState.Dead && mind.HasMind && Marine(uid) && !_threat.IsEliminated(uid, mob))
                govfor++;
        }

        return govfor;
    }

    /// <summary>Runs once a second with the rule's update.</summary>
    private void UpdateQuota(CMUNuclearWarRuleComponent rule)
    {
        if (MainHive() is not { } hive)
            return;

        var govfor = LivingGovfor();
        var queenLocked = !TryUnlockQueen(rule, govfor);
        var tierThree = NuclearRules.QuotaSlots(govfor, _cfg.GetCVar(AU14CCVars.GovforPerTierThreeSlot));
        var xenos = NuclearRules.QuotaSlots(govfor, _cfg.GetCVar(AU14CCVars.GovforPerXenoSlot));
        var quota = EnsureComp<CMUHiveQuotaComponent>(hive);
        if (quota.TierThreeSlots == tierThree && quota.XenoSlots == xenos && quota.QueenLocked == queenLocked)
            return;

        quota.TierThreeSlots = tierThree;
        quota.XenoSlots = xenos;
        var opened = quota.QueenLocked && !queenLocked;
        quota.QueenLocked = queenLocked;
        Dirty(hive.Owner, quota);
        if (opened)
            WarnHive("cmu-nw-queen-unlocked");
    }

    /// <summary>The ratio larva are produced towards: the one of the xeno slots, or its default when they are unlimited.</summary>
    private int HumansPerXeno() =>
        _cfg.GetCVar(AU14CCVars.GovforPerXenoSlot) is > 0 and var perSlot ? perSlot : NuclearRules.HumansPerXeno;
}
