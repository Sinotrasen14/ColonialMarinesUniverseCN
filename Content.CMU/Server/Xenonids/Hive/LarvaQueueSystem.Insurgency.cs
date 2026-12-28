using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
// Named one by one because that namespace has a CMULarvaBurstEvent of its own.
using CMUHiveQuotaComponent = Content.Shared.CMU14.Xenomorphs.Hive.CMUHiveQuotaComponent;
using CMUJoinBurrowedLarvaAttemptEvent = Content.Shared.CMU14.Xenomorphs.Hive.CMUJoinBurrowedLarvaAttemptEvent;

namespace Content.Server._RMC14.Xenonids.JoinXeno;

public sealed partial class LarvaQueueSystem
{
    private void InitializeCMULarvaLimit()
    {
        SubscribeLocalEvent<XenoComponent, CMULarvaBurstEvent>(OnCMUBurst);
        SubscribeLocalEvent<HiveMemberComponent, MobStateChangedEvent>(OnCMUXenoStateChanged);
        SubscribeLocalEvent<CMUJoinBurrowedLarvaAttemptEvent>(OnCMUJoinAttempt);
    }

    private void OnCMUJoinAttempt(ref CMUJoinBurrowedLarvaAttemptEvent args)
    {
        args.Cancelled |= CMUAtLimit(args.Hive);
    }

    /// <summary>How many living xenos the hive may have, or 0 for no limit.</summary>
    private int CMUXenoLimit(EntityUid hive, out bool quota)
    {
        quota = TryComp(hive, out CMUHiveQuotaComponent? comp) && comp.XenoSlots != null;
        if (quota)
            return comp!.XenoSlots!.Value;

        return (_gameTicker.CurrentPreset ?? _gameTicker.Preset)?.ID == "Insurgency"
            ? _config.GetCVar(CCVars.CMUInsurgencyXenoLimit)
            : 0;
    }

    public bool CMUAtLimit(EntityUid hive, EntityUid? exclude = null)
    {
        var limit = CMUXenoLimit(hive, out var quota);
        if (limit <= 0)
            return false;

        var count = 0;
        var members = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (members.MoveNext(out var uid, out var xeno, out var member))
        {
            if (member.Hive != hive || uid == exclude || xeno.Role == LesserDroneRole ||
                HasComp<XenoParasiteComponent>(uid) || _mobState.IsDead(uid) ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            // A quota is for players, so the hive's AI minions don't use it up.
            if (quota && HasComp<CMUSwarmLesserComponent>(uid) && !HasMind(uid))
                continue;

            // An unclaimed embryo is still inside its host. A player already in one owns a slot.
            if (HasComp<BursterComponent>(uid) && !HasMind(uid))
                continue;

            if (++count >= limit)
                return true;
        }

        return false;
    }

    private bool HasMind(EntityUid uid) => TryComp(uid, out MindContainerComponent? mind) && mind.HasMind;

    private void OnCMUBurst(Entity<XenoComponent> larva, ref CMULarvaBurstEvent args)
    {
        if (larva.Comp.Role != LarvaRole || HasMind(larva) || _hive.GetHive(larva.Owner) is not { } hive)
            return;

        // Under a quota every unclaimed burst goes to the hive's larva pool.
        CMUXenoLimit(hive, out var quota);
        if (!quota && !CMUAtLimit(hive, larva.Owner))
            return;

        args.Burrowed = true;
        QueueDel(larva);
        CancelPendingClaimForInvalidTarget(larva);
        _hive.CMUBankBurst(hive);
    }

    private void OnCMUXenoStateChanged(Entity<HiveMemberComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead && HasComp<XenoComponent>(ent) && _hive.GetHive(ent.Owner) is { } hive &&
            hive.Comp.BurrowedLarva > 0 && !hive.Comp.BurrowedLarvaEnabled)
            TryClaimForHive(hive);
    }
}
