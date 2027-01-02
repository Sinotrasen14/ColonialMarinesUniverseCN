using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Charge.CursorCharge;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Physics;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has members of the AI hive claw at whoever is in reach, even while they are on their way elsewhere.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    private const float ClawReach = 1.5f;

    /// <summary>An enemy this close with something in between is got at by opening that.</summary>
    private const float BehindReach = 2;

    /// <summary>Who to claw at: the one it goes for, or someone in reach until it gets there.</summary>
    private EntityUid ClawTarget(EntityUid member, CMUSwarmAgentComponent agent, EntityUid target,
        Dictionary<EntityUid, TimeSpan> sightings)
    {
        // A charge is aimed at whom it fights.
        if (!agent.AttacksAllHumans || HasComp<XenoChargerStateComponent>(member) || InClawReach(member, target))
            return target;

        return NearestInClawReach(member, sightings) ?? target;
    }

    /// <summary>Claws at someone in reach without changing where it goes.</summary>
    private void ClawInPassing(EntityUid member, CMUSwarmAgentComponent agent, Dictionary<EntityUid, TimeSpan> sightings)
    {
        // Clawing would reveal a hidden one, and may interrupt what another prepares.
        if (!agent.AttacksAllHumans || HasComp<XenoActiveInvisibleComponent>(member) || IsCasting(member) ||
            NearestInClawReach(member, sightings) is not { } target)
        {
            agent.ClawsInPassing = false;
            RemComp<NPCMeleeCombatComponent>(member);
            return;
        }

        agent.ClawsInPassing = true;
        var melee = EnsureComp<NPCMeleeCombatComponent>(member);
        melee.Target = target;
        melee.ExternalSteering = true;
        melee.WideSwings = true;
    }

    /// <summary>Pries or breaks a window, a door or the like that stands between it and an enemy close by.</summary>
    /// <returns>False when nothing does, when it cannot be opened, or when it can claw at someone else.</returns>
    private bool TryClearWayTo(EntityUid member, CMUSwarmAgentComponent agent, EntityUid enemy,
        Dictionary<EntityUid, TimeSpan> sightings)
    {
        if (!agent.AttacksAllHumans || HasComp<XenoChargerStateComponent>(member) || !Within(member, enemy, BehindReach) ||
            _interaction.InRangeUnobstructed(member, enemy, BehindReach) || NearestInClawReach(member, sightings) != null)
            return false;

        var from = _transform.GetMapCoordinates(member);
        var way = _transform.GetMapCoordinates(enemy).Position - from.Position;
        if (way.LengthSquared() < 0.01f)
            return false;

        // The same that blocks claws.
        var ray = new CollisionRay(from.Position, Vector2.Normalize(way),
            (int) (CollisionGroup.Impassable | CollisionGroup.InteractImpassable));
        foreach (var hit in _physics.IntersectRayWithPredicate(from.MapId, ray, way.Length(),
                     other => other == member || HasComp<MobStateComponent>(other), returnOnFirstHit: true))
        {
            var obstacle = hit.HitEntity;
            if (!MayMeltBlocking(obstacle) || !MayPry(member, obstacle) && !MaySmash(member, obstacle))
                return false;

            agent.ClawsInPassing = false;
            agent.SmashTarget = obstacle;
            agent.SmashUntil = _timing.CurTime + SmashPatience;
            return TrySmash(member, agent);
        }

        return false;
    }

    private EntityUid? NearestInClawReach(EntityUid member, Dictionary<EntityUid, TimeSpan> sightings)
    {
        var here = _transform.GetMapCoordinates(member);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var enemy in sightings.Keys)
        {
            if (TerminatingOrDeleted(enemy) || !_mobState.IsAlive(enemy) || !InClawReach(member, enemy))
                continue;

            var distance = (_transform.GetMapCoordinates(enemy).Position - here.Position).LengthSquared();
            if (distance >= best)
                continue;

            nearest = enemy;
            best = distance;
        }

        return nearest;
    }

    private bool InClawReach(EntityUid member, EntityUid target) =>
        Within(member, target, ClawReach) && _interaction.InRangeUnobstructed(member, target, ClawReach);
}
