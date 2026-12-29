using System.Linq;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Crippling;
using Content.Shared._RMC14.Xenonids.Empower;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Paralyzing;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Bone;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Slowing;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Standard;
using Content.Shared._RMC14.Xenonids.Punch;
using Content.Shared._RMC14.Xenonids.ScissorCut;
using Content.Shared._RMC14.Xenonids.Soak;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared._RMC14.Shields;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Caste abilities and weed planting for swarm members of the AI hive.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;

    /// <summary>The farthest abilities below are used from, except the boiler's glob.</summary>
    private const float AbilityRange = 7;

    private readonly HashSet<Entity<XenoWeedsComponent>> _nearbyWeeds = new();

    /// <summary>Uses one ready ability that suits the distance to the enemy the member is fighting.</summary>
    public void UseAbility(EntityUid member)
    {
        RegenRangedPlasma(member);
        RegenBuilderPlasma(member);
        EntityUid target;
        if (TryComp(member, out NPCMeleeCombatComponent? combat))
            target = combat.Target;
        else if (TryComp(member, out CMUSwarmAgentComponent? agent) && agent.RangedTarget is { } ranged &&
                 agent.RangedUntil > _timing.CurTime)
            target = ranged;
        else
            return;

        if (IsCasting(member) || TerminatingOrDeleted(target) || !_mobState.IsAlive(target) || IsProtectedCapture(target) ||
            !Transform(member).Coordinates.TryDistance(EntityManager, _transform, Transform(target).Coordinates, out var distance) ||
            distance > AbilityReach(member) || !_actionBlocker.CanAttack(member, target) ||
            !_interaction.InRangeUnobstructed(member, target, AbilityReach(member)))
            return;

        foreach (var action in _actions.GetActions(member).ToArray())
        {
            if (!_actions.ValidAction(action) || _actions.GetEvent(action) is not { } ev || !Suits(member, ev, distance))
                continue;

            var attempt = new ActionAttemptEvent(member);
            RaiseLocalEvent(action, ref attempt);
            if (attempt.Cancelled || !_rmcActions.CanUseActionPopup(member, action, target))
                continue;

            _actions.SetEventTarget(action, target);
            _actions.PerformAction(member, action, ev, predicted: false);
            if (IsCasting(member))
            {
                _steering.Unregister(member);
                return;
            }

            // Nothing happened without a cooldown, so another one may still work.
            if (_actions.IsCooldownActive(action.Comp))
                return;
        }
    }

    private bool Suits(EntityUid member, BaseActionEvent ev, float distance)
    {
        return ev switch
        {
            // The praetorian's dash would only take it into the enemy.
            XenoLeapActionEvent => distance > 1.5f && !IsRanged(member) && TryComp(member, out XenoLeapComponent? leap) &&
                                   leap.Range >= FixedPoint2.New(distance) &&
                                   (!leap.KnockdownRequiresInvisibility || HasComp<XenoActiveInvisibleComponent>(member)),
            XenoTurnInvisibleActionEvent => distance > 2 && !HasComp<XenoActiveInvisibleComponent>(member),
            XenoChargeActionEvent => distance is > 2.5f and <= 6,
            XenoDefensiveShieldActionEvent => distance <= 3,
            XenoSoakActionEvent => distance <= 3,
            XenoSpitActionEvent => true,
            XenoChargeSpitActionEvent => distance <= 6,
            XenoSlowingSpitActionEvent => distance > 1.5f,
            XenoScatteredSpitActionEvent => distance is > 1 and <= 6,
            XenoAcidBallActionEvent => distance > 2,
            XenoSprayAcidActionEvent => distance <= 5,
            XenoBombardActionEvent => distance > 3,
            XenoParalyzingSlashActionEvent => distance <= 2,
            XenoLungeActionEvent => distance is > 1.5f and <= 5,
            XenoBoneChipsActionEvent => distance > 1.5f,
            XenoHeadbuttActionEvent => distance <= 3,
            XenoScissorCutActionEvent => distance <= 3,
            XenoEmpowerActionEvent => distance <= 3,
            XenoTailStabEvent => distance <= 2.5f,
            XenoDirectionalStompActionEvent => distance <= 2.5f,
            XenoCripplingStrikeActionEvent => distance <= 2,
            XenoPunchActionEvent => distance <= 1.5f,
            XenoFlingActionEvent => distance <= 1.5f,
            XenoTailSweepActionEvent => distance <= 1.5f,
            _ => false,
        };
    }

    /// <summary>The weed node of this hive closest by, if one is within range.</summary>
    public EntityUid? NearbyNode(EntityUid hive, EntityCoordinates coordinates, float range)
    {
        _nearbyWeeds.Clear();
        _lookup.GetEntitiesInRange(coordinates, range, _nearbyWeeds);
        foreach (var weeds in _nearbyWeeds)
        {
            if (weeds.Comp.IsSource && !TerminatingOrDeleted(weeds) && _hive.GetHive(weeds.Owner)?.Owner == hive)
                return weeds;
        }

        return null;
    }

    /// <summary>Plants a weed node under a member that is not fighting, unless one is within spacing already.</summary>
    /// <returns>The new node.</returns>
    public EntityUid? PlantNode(EntityUid hive, EntityUid member, float spacing)
    {
        if (HasComp<NPCMeleeCombatComponent>(member) || !HasNodePlasma(member) ||
            NearbyNode(hive, Transform(member).Coordinates, spacing) != null)
            return null;

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoPlantWeedsActionEvent>(member).ToArray())
        {
            if (!_actions.ValidAction(action))
                continue;

            _actions.PerformAction(member, action, predicted: false);
            return NearbyNode(hive, Transform(member).Coordinates, spacing);
        }

        return null;
    }

    /// <summary>Whether a member can pay for another weed node.</summary>
    public bool HasNodePlasma(EntityUid member)
    {
        return TryComp(member, out XenoPlasmaComponent? plasma) &&
               _plasma.HasPlasma((member, plasma), new XenoPlantWeedsActionEvent().PlasmaCost);
    }

    public bool OnOwnWeeds(EntityUid member) => _weeds.IsOnFriendlyWeeds(member);

    /// <summary>Keeps a member where it is for a while, to regain plasma.</summary>
    public void HoldStill(EntityUid member, TimeSpan duration)
    {
        EndHunt(member);
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.PauseUntil = _timing.CurTime + duration;
    }
}
