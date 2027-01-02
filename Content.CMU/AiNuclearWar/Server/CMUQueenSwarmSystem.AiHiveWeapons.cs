using System.Linq;
using System.Numerics;
using Content.Server.Destructible;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Emplacements;
using Content.Shared._RMC14.Sentry;
using Content.Shared.Damage.Components;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has members of the AI hive claw at sentries and mounted guns when no enemy is around.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    private const float WeaponSearchRange = 8;

    /// <summary>More than this many would only be shot together.</summary>
    private const int MaxWeaponAttackers = 4;

    /// <summary>Close enough to hit it, so it is not out of reach.</summary>
    private const float WeaponReach = 2;

    /// <summary>How long one tries to get to a weapon, and how long it then leaves weapons alone.</summary>
    private static readonly TimeSpan WeaponPatience = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan WeaponCooldown = TimeSpan.FromSeconds(30);

    private readonly HashSet<Entity<SentryTargetingComponent>> _nearbyTurrets = new();

    /// <summary>Sentries, turrets and mounted guns that stand on the ground around a member.</summary>
    private List<EntityUid> NearbyWeapons(EntityUid member, float range)
    {
        var coordinates = Transform(member).Coordinates;
        _nearbySentries.Clear();
        _nearbyTurrets.Clear();
        _nearbyMounts.Clear();
        _lookup.GetEntitiesInRange(coordinates, range, _nearbySentries, LookupFlags.Uncontained);
        _lookup.GetEntitiesInRange(coordinates, range, _nearbyTurrets, LookupFlags.Uncontained);
        _lookup.GetEntitiesInRange(coordinates, range, _nearbyMounts, LookupFlags.Uncontained);
        return _nearbySentries.Select(ent => ent.Owner)
            .Union(_nearbyTurrets.Select(ent => ent.Owner))
            .Union(_nearbyMounts.Select(ent => ent.Owner))
            .Where(IsDeployed)
            .ToList();
    }

    private bool IsDeployed(EntityUid weapon)
    {
        if (TryComp(weapon, out SentryComponent? sentry))
            return sentry.Mode != SentryMode.Item;

        return Transform(weapon).Anchored;
    }

    private bool CanBreak(EntityUid weapon) =>
        !TerminatingOrDeleted(weapon) && IsDeployed(weapon) && HasComp<DamageableComponent>(weapon) &&
        HasComp<DestructibleComponent>(weapon) && !HasComp<GodmodeComponent>(weapon);

    /// <summary>Limits the weapons a member goes for to those that can shoot at something, or lifts the limit.</summary>
    public void SetWeaponArea(EntityUid member, EntityUid? center)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.WeaponArea = center;
    }

    private bool InWeaponArea(CMUSwarmAgentComponent agent, EntityUid weapon) =>
        agent.WeaponArea is not { } center || !TerminatingOrDeleted(center) && Within(center, weapon, WeaponSearchRange);

    /// <returns>False when it should carry on with its orders.</returns>
    private bool TryAttackWeapon(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmControllerComponent controller)
    {
        if (!agent.AttacksAllHumans || agent.AvoidsCombat)
            return false;

        if (agent.WeaponTarget is { } current &&
            (!CanBreak(current) || !InWeaponArea(agent, current) || Transform(current).MapUid != Transform(member).MapUid))
            agent.WeaponTarget = null;

        if (agent.WeaponTarget == null)
        {
            if (agent.NextWeapon > _timing.CurTime)
                return false;

            agent.NextWeapon = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(1, 2));
            if (FindWeapon(member, agent, controller) is not { } found)
                return false;

            agent.WeaponTarget = found;
            agent.WeaponUntil = _timing.CurTime + WeaponPatience;
        }

        var weapon = agent.WeaponTarget.Value;
        if (Within(member, weapon, WeaponReach))
        {
            agent.WeaponUntil = _timing.CurTime + WeaponPatience;
        }
        else if (agent.WeaponUntil <= _timing.CurTime)
        {
            agent.WeaponTarget = null;
            agent.NextWeapon = _timing.CurTime + WeaponCooldown;
            return false;
        }

        Wake(member, agent);
        SetSlow(member, agent, false);
        if (TryComp(member, out CMUSwarmTraversalComponent? traversal) && traversal.Route != null)
            ClearTraversal(member, traversal);

        var target = BlockingBarricade(member, weapon) ?? weapon;
        if (target != weapon && TryMeltBarricade(member, agent, target))
            return true;

        SteerTo(member, new EntityCoordinates(target, Vector2.Zero), 0.6f);
        EnsureComp<NPCMeleeCombatComponent>(member).Target = target;
        return true;
    }

    private EntityUid? FindWeapon(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmControllerComponent controller)
    {
        var from = _transform.GetWorldPosition(member);
        foreach (var weapon in NearbyWeapons(member, WeaponSearchRange).Where(CanBreak)
                     .OrderBy(weapon => (_transform.GetWorldPosition(weapon) - from).LengthSquared()))
        {
            if (InWeaponArea(agent, weapon) && _interaction.InRangeUnobstructed(member, weapon, WeaponSearchRange) &&
                controller.Members.Count(other => IsAttacking(other, weapon)) < MaxWeaponAttackers)
                return weapon;
        }

        return null;
    }

    private bool IsAttacking(EntityUid member, EntityUid weapon) =>
        TryComp(member, out CMUSwarmAgentComponent? agent) && agent.WeaponTarget == weapon &&
        agent.WeaponUntil > _timing.CurTime && _mobState.IsAlive(member);
}
