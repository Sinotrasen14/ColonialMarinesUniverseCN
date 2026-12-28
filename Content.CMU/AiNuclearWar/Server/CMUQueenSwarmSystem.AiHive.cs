using System.Linq;
using Content.Server.NPC.Components;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Orders for swarm members of a hive that has no queen to command them.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>Places around a hunted target before the next hunter starts again at the innermost one.</summary>
    private const int HuntSlots = 12;

    /// <summary>An order to chase a mob wherever it goes.</summary>
    public CMUSwarmOrder HuntMob(EntityUid target)
    {
        var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Attack, Hunt = true };
        order.Flags.Add(target);
        return order;
    }

    /// <summary>An order to go to an anchored object, or null when it has no free side to stand at.</summary>
    public CMUSwarmOrder? HuntObject(EntityUid hive, EntityUid target)
    {
        var center = Transform(target).Coordinates.SnapToGrid(EntityManager);
        foreach (var side in WorkSides)
        {
            var stand = center.Offset(side);
            if (!HasFloor(stand) || !_interaction.InRangeUnobstructed(target, stand))
                continue;

            var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Attack, Hunt = true };
            // Not a kind of player marker, so it goes away with the last hunter.
            order.Flags.Add(CreateFlag(hive, EnsureComp<CMUSwarmControllerComponent>(hive), CMUSwarmOrderKind.Guard, stand));
            return order;
        }

        return null;
    }

    /// <summary>An order to walk between anchored objects, or null when fewer than two can be stood next to.</summary>
    public CMUSwarmOrder? PatrolObjects(EntityUid hive, List<EntityUid> objects)
    {
        var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Patrol, Hunt = true };
        foreach (var target in objects)
        {
            if (HuntObject(hive, target) is { } visit)
                order.Flags.AddRange(visit.Flags);
        }

        return order.Flags.Count > 1 ? order : null;
    }

    /// <summary>Sends a member on a patrol, heading for the given stop first.</summary>
    /// <returns>False if it already walks that patrol.</returns>
    public bool GivePatrol(EntityUid member, CMUSwarmOrder order, int stop)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Order == order)
            return false;

        SetOrder(member, agent, order);
        agent.Waypoint = stop % order.Flags.Count;
        return true;
    }

    public int PatrolStop(EntityUid member) => CompOrNull<CMUSwarmAgentComponent>(member)?.Waypoint ?? 0;

    public void SkipPatrolStop(EntityUid member)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent) && agent.Order is { Kind: CMUSwarmOrderKind.Patrol } order)
            agent.Waypoint = (agent.Waypoint + 1) % order.Flags.Count;
    }

    public bool IsValidHunt(CMUSwarmOrder order) => order.Flags.All(flag => !TerminatingOrDeleted(flag));

    public void GiveHunt(EntityUid member, CMUSwarmOrder order)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Order == order)
            return;

        if (order.NextSlot >= HuntSlots)
            order.NextSlot = 0;
        SetOrder(member, agent, order);
    }

    /// <summary>Sends a member after a mob on its own, unless it already is.</summary>
    public void HuntOnly(EntityUid member, EntityUid target)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent) && agent.Order is { Hunt: true } order &&
            order.Flags.Contains(target))
            return;

        GiveHunt(member, HuntMob(target));
    }

    /// <summary>Lets a hunter roam where it is.</summary>
    public void EndHunt(EntityUid member)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Order is not { Hunt: true })
            return;

        SetOrder(member, agent, new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Idle });
        agent.Home = Transform(member).Coordinates;
    }

    /// <summary>Has one member next to the object use it, as a xeno player clicking it would, unless one already does.</summary>
    public void TryUseObject(IEnumerable<EntityUid> members, EntityUid target)
    {
        EntityUid? user = null;
        foreach (var member in members)
        {
            if (TerminatingOrDeleted(member) || !_interaction.InRangeUnobstructed(member, target))
                continue;
            if (TryComp(member, out DoAfterComponent? afters) && afters.DoAfters.Values.Any(after => _doAfter.IsRunning(after.Id)))
                return;
            if (!HasComp<NPCMeleeCombatComponent>(member))
                user ??= member;
        }

        if (user is { } worker)
            RaiseLocalEvent(target, new InteractHandEvent(worker, target));
    }
}
