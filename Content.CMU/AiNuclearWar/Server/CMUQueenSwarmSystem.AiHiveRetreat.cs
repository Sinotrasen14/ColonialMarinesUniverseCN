using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.ForTheHive;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has badly hurt members of the AI hive fall back to weeds, rest there until they healed, and return.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;

    /// <summary>The share of its health a member returns with.</summary>
    private const float HealedShare = 0.8f;

    /// <summary>It rests this close to the weed node, and fights off enemies that come this close.</summary>
    private const float RefugeRange = 3;
    private const float RefugeFightRange = 8;

    /// <summary>One that has not arrived by then fights on, for a while at least.</summary>
    private static readonly TimeSpan RetreatPatience = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetreatCooldown = TimeSpan.FromSeconds(30);

    /// <summary>Boilers stay this far from enemies until they can bombard again.</summary>
    private const float RechargeDistance = 14;

    /// <summary>The use delay of a second does not count.</summary>
    private static readonly TimeSpan RechargeMinimum = TimeSpan.FromSeconds(2);

    public bool IsRetreating(EntityUid member) => CompOrNull<CMUSwarmAgentComponent>(member)?.Refuge != null;

    /// <summary>Whether a member has less than this share of its health left, and nowhere to go to yet.</summary>
    public bool NeedsRefuge(EntityUid member, float share) =>
        share > 0 && TryComp(member, out CMUSwarmAgentComponent? agent) && agent.Refuge == null &&
        agent.NextRetreat <= _timing.CurTime && HealthShare(member) < share &&
        // An acider about to blow up does so among its enemies.
        !HasComp<ActiveForTheHiveComponent>(member);

    /// <summary>Whether boilers keep away while they cannot bombard.</summary>
    public void SetRecharge(EntityUid member, bool recharges)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.Recharges = recharges;
    }

    /// <summary>Whether a member could wait somewhere safe until it can bombard again.</summary>
    public bool NeedsRechargeRefuge(EntityUid member) =>
        TryComp(member, out CMUSwarmAgentComponent? agent) && agent.Refuge == null &&
        agent.NextRetreat <= _timing.CurTime && IsRecharging(member, agent);

    private bool IsRecharging(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (!agent.Recharges || !IsArtillery(member) || IsCasting(member))
            return false;

        if (!HasSpitPlasma(member))
            return true;

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoBombardActionEvent>(member))
        {
            if (action.Comp.Cooldown is { } cooldown && cooldown.End > _timing.CurTime + RechargeMinimum)
                return true;
        }

        return false;
    }

    /// <summary>Has a boiler that cannot bombard yet back off from enemies, and wait once they are far enough.</summary>
    private bool TryRecharge(EntityUid member, CMUSwarmAgentComponent agent, Dictionary<EntityUid, TimeSpan> sightings)
    {
        if (!IsRecharging(member, agent))
            return false;

        var from = _transform.GetMapCoordinates(member);
        MapCoordinates? threat = null;
        var nearest = RechargeDistance;
        foreach (var enemy in sightings.Keys)
        {
            if (TerminatingOrDeleted(enemy))
                continue;

            var at = _transform.GetMapCoordinates(enemy);
            var distance = (at.Position - from.Position).Length();
            if (at.MapId != from.MapId || distance >= nearest)
                continue;

            threat = at;
            nearest = distance;
        }

        EntityCoordinates? spot = null;
        if (threat is { } near)
        {
            spot = FindRetreat(member, from, near);
            // With its back to the wall it fights.
            if (spot == null && nearest <= RangedMinDistance)
                return false;
        }

        agent.RangedUntil = TimeSpan.Zero;
        RemComp<NPCMeleeCombatComponent>(member);
        if (TryComp(member, out CMUSwarmTraversalComponent? traversal) && traversal.Route != null)
            ClearTraversal(member, traversal);
        if (spot is { } away)
        {
            Wake(member, agent);
            SetSlow(member, agent, false);
            SteerTo(member, away, 0.5f);
        }
        else
        {
            _steering.Unregister(member);
        }

        return true;
    }

    /// <summary>Sends a member to a weed node or the core to heal, or to wait until it can bombard again.</summary>
    public void Retreat(EntityUid member, EntityUid refuge, bool recharge = false)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent))
            return;

        CancelWork(member, agent);
        agent.Refuge = refuge;
        agent.RefugeToRecharge = recharge;
        agent.RetreatUntil = _timing.CurTime + RetreatPatience;
        agent.RangedUntil = TimeSpan.Zero;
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

        var done = agent.RefugeToRecharge ? !IsRecharging(member, agent) : HealthShare(member) >= HealedShare;
        if (TerminatingOrDeleted(refuge) || done)
        {
            StopRetreat(member);
            return false;
        }

        if (Within(member, refuge, RefugeRange) && (OnOwnWeeds(member) || Within(member, refuge, 1.5f)))
        {
            agent.RetreatUntil = _timing.CurTime + RetreatPatience;
            foreach (var enemy in sightings.Keys)
            {
                if (!TerminatingOrDeleted(enemy) && Within(member, enemy, RefugeFightRange))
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
}
