using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Nuclear War and Crash size the hive by the living govfor: one tier 3 slot and one xeno slot per so many of
///     them, both set in the dynamic balance panel.
/// </summary>
public sealed partial class NuclearWarSystem
{
    /// <summary>Runs once a second with the rule's update.</summary>
    private void UpdateQuota()
    {
        if (MainHive() is not { } hive)
            return;

        var govfor = 0;
        var query = EntityQueryEnumerator<MobStateComponent, MindContainerComponent>();
        while (query.MoveNext(out var uid, out var mob, out var mind))
        {
            if (mob.CurrentState != MobState.Dead && mind.HasMind && Marine(uid) && !_threat.IsEliminated(uid, mob))
                govfor++;
        }

        var tierThree = NuclearRules.QuotaSlots(govfor, _cfg.GetCVar(AU14CCVars.GovforPerTierThreeSlot));
        var xenos = NuclearRules.QuotaSlots(govfor, _cfg.GetCVar(AU14CCVars.GovforPerXenoSlot));
        var quota = EnsureComp<CMUHiveQuotaComponent>(hive);
        if (quota.TierThreeSlots == tierThree && quota.XenoSlots == xenos)
            return;

        quota.TierThreeSlots = tierThree;
        quota.XenoSlots = xenos;
        Dirty(hive.Owner, quota);
    }

    /// <summary>The ratio larva are produced towards: the one of the xeno slots, or its default when they are unlimited.</summary>
    private int HumansPerXeno() =>
        _cfg.GetCVar(AU14CCVars.GovforPerXenoSlot) is > 0 and var perSlot ? perSlot : NuclearRules.HumansPerXeno;
}
