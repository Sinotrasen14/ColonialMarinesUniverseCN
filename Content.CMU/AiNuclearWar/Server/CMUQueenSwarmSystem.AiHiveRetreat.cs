using System.Numerics;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.ForTheHive;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has hurt members of the AI hive break off and go to weeds, rest there until they healed, and return.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;

    /// <summary>The share of its health a member returns with.</summary>
    private const float HealedShare = 0.8f;

    /// <summary>It rests this close to the weed node, and fights off enemies that come this close.</summary>
    private const float RefugeRange = 3;
    private const float RefugeFightRange = 8;
    private const float PassingRange = 3;

    /// <summary>One that has not arrived by then fights on, for a while at least.</summary>
    private static readonly TimeSpan RetreatPatience = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetreatCooldown = TimeSpan.FromSeconds(30);

    /// <summary>One that was followed to its refuge makes a stand there for this long.</summary>
    private static readonly TimeSpan StandTime = TimeSpan.FromSeconds(10);

    public bool IsRetreating(EntityUid member) => CompOrNull<CMUSwarmAgentComponent>(member)?.Refuge != null;

    /// <summary>Whether a member has less than this share of its health left, and nowhere to go to yet.</summary>
    public bool NeedsRefuge(EntityUid member, float share) =>
        share > 0 && TryComp(member, out CMUSwarmAgentComponent? agent) && agent.Refuge == null &&
        agent.NextRetreat <= _timing.CurTime && HealthShare(member) < share &&
        // An acider about to blow up does so among its enemies.
        !HasComp<ActiveForTheHiveComponent>(member);

    /// <summary>Sends a member to a weed node or the core to heal, out of a fight if need be.</summary>
    public void Retreat(EntityUid member, EntityUid refuge)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent))
            return;

        if (TryComp(member, out CMURunnerCombatComponent? brain) && !brain.Paused)
            _fights.StopFight(member, brain);

        CancelWork(member, agent);
        agent.Refuge = refuge;
        agent.RetreatUntil = _timing.CurTime + RetreatPatience;
        agent.MeltTarget = null;
        agent.WeaponTarget = null;
    }

    /// <summary>Has a member carry on, healed or not.</summary>
    public void StopRetreat(EntityUid member, TimeSpan cooldown = default)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Refuge == null)
            return;

        agent.Refuge = null;
        agent.NextRetreat = _timing.CurTime + cooldown;
        _steering.Unregister(member);
        Wake(member, agent);
    }

    private float HealthShare(EntityUid member)
    {
        if (!_mobThresholds.TryGetIncapThreshold(member, out var limit) || limit.Value.Float() <= 0)
            return 1;

        return 1 - _damageable.GetTotalDamage(member).Float() / limit.Value.Float();
    }

    /// <returns>False when it should fight or follow its orders.</returns>
    private bool TryRetreat(EntityUid member, CMUSwarmAgentComponent agent, Dictionary<EntityUid, TimeSpan> sightings)
    {
        if (agent.Refuge is not { } refuge)
            return false;

        if (TerminatingOrDeleted(refuge) || HealthShare(member) >= HealedShare)
        {
            StopRetreat(member);
            return false;
        }

        // It claws at those who stand in its way.
        if (EnemyWithin(member, sightings, PassingRange))
            return false;

        if (Within(member, refuge, RefugeRange) && (OnOwnWeeds(member) || Within(member, refuge, 1.5f)))
        {
            agent.RetreatUntil = _timing.CurTime + RetreatPatience;
            if (EnemyWithin(member, sightings, RefugeFightRange))
            {
                StopRetreat(member, StandTime);
                return false;
            }

            RemComp<NPCMeleeCombatComponent>(member);
            _steering.Unregister(member);
            if (!HasComp<XenoRestingComponent>(member))
                _rest.TryRestAction(member, ignoreCooldown: true);
            return true;
        }

        if (agent.RetreatUntil <= _timing.CurTime)
        {
            StopRetreat(member, RetreatCooldown);
            return false;
        }

        Wake(member, agent);
        SetSlow(member, agent, false);
        RemComp<NPCMeleeCombatComponent>(member);
        if (!TraverseToAnchor(member, refuge))
            MoveTo(member, new EntityCoordinates(refuge, Vector2.Zero), 1.2f);
        return true;
    }

    private bool EnemyWithin(EntityUid member, Dictionary<EntityUid, TimeSpan> sightings, float range)
    {
        foreach (var enemy in sightings.Keys)
        {
            if (!TerminatingOrDeleted(enemy) && Within(member, enemy, range))
                return true;
        }

        return false;
    }
}
