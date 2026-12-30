using System.Linq;
using System.Numerics;
using Content.Server.Destructible;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.ClawSharpness;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Item;
using Content.Shared.NPC;
using Content.Shared.Prying.Components;
using Content.Shared.Prying.Systems;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Notices targets that no way leads to. If there are no others, members of the AI hive take the way with the least
///     to break, and break through.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private PryingSystem _prying = default!;
    [Dependency] private XenoClawsSystem _claws = default!;

    /// <summary>One failed search may only mean that the navmesh is rebuilding.</summary>
    public const int MaxRouteFailures = 3;

    /// <summary>Failed searches of a whole squad at once count as one.</summary>
    private static readonly TimeSpan RouteFailureInterval = TimeSpan.FromSeconds(1.5);

    /// <summary>How long others are preferred before the next look for a way.</summary>
    private static readonly TimeSpan UnreachableTime = TimeSpan.FromMinutes(2);

    /// <summary>Close enough to an obstacle to work on it.</summary>
    private const float BreachRange = 3;

    private const float BreachReach = 1.3f;

    /// <summary>How long one tries to get to what it wants to break.</summary>
    private static readonly TimeSpan SmashPatience = TimeSpan.FromSeconds(15);

    /// <summary>Whether no way was found lately to where an order leads.</summary>
    public bool IsUnreachable(CMUSwarmOrder order) =>
        order.UnreachableUntil > _timing.CurTime || order.BlockedUntil > _timing.CurTime;

    /// <summary>Lets those with an order break what is in their way, or no longer.</summary>
    public void SetBreach(CMUSwarmOrder order, bool breach)
    {
        if (order.Breach == breach)
            return;

        order.Breach = breach;
        order.Route = null;
    }

    private void NoteNoWay(CMUSwarmOrder order)
    {
        if (_timing.CurTime < order.NextRouteFailure)
            return;

        order.NextRouteFailure = _timing.CurTime + RouteFailureInterval;
        if (++order.RouteFailures >= MaxRouteFailures)
            order.UnreachableUntil = _timing.CurTime + UnreachableTime;
    }

    private static void NoteWay(CMUSwarmOrder order)
    {
        order.RouteFailures = 0;
        order.UnreachableUntil = TimeSpan.Zero;
    }

    /// <summary>For short ways, which are left to steering.</summary>
    private void NoteSteering(EntityUid member, CMUSwarmOrder order)
    {
        if (!TryComp(member, out NPCSteeringComponent? steering))
            return;

        if (steering.Status == SteeringStatus.NoPath)
            NoteNoWay(order);
        else if (steering.CurrentPath.Count > 0)
            NoteWay(order);
    }

    /// <summary>The first thing to break along a way, and the way up to there.</summary>
    /// <returns>The whole way when nothing has to be broken.</returns>
    private (List<PathPoly> Path, EntityCoordinates? Obstacle) UntilObstacle(EntityUid member, List<PathPoly> path)
    {
        var (layer, mask) = _physics.GetHardCollision(member);
        var first = path.FindIndex(poly => PathfindingSystem.NeedsBreach(poly, layer, mask));
        return first < 0 ? (path, null) : (path.GetRange(0, first), path[first].Coordinates);
    }

    /// <returns>False when it should carry on with its orders.</returns>
    private bool TryBreach(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (agent.Order is not { Hunt: true, Breach: true } order || agent.AvoidsCombat ||
            !TryComp(member, out CMUSwarmRouteComponent? route) || route.Obstacle is not { } place ||
            !Reached(member, place, BreachRange))
            return false;

        if (FindObstacle(member, place) is not { } obstacle)
        {
            // It is open. The navmesh needs a moment to notice.
            route.Obstacle = null;
            route.Points.Clear();
            route.NextRequest = _timing.CurTime + RouteRetry;
            order.Route = null;
            return false;
        }

        // Claws are faster than acid, and cost no plasma.
        if (CanClaw(member, obstacle))
        {
            Claw(member, agent, obstacle);
            return true;
        }

        if (agent.Melts.HasFlag(CMUMeltTargets.Blocking) && !_acid.IsMelted(obstacle) && Melt(member, agent, obstacle, true))
            return true;

        if (IsMeltable(obstacle))
            CallForAcid(member, agent, obstacle);
        return false;
    }

    /// <summary>Carries on with what it was stuck at for long, until that is broken.</summary>
    private bool TrySmash(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (agent.SmashTarget is not { } obstacle)
            return false;

        if (TryPry(member, agent, obstacle))
            return true;

        if (!TerminatingOrDeleted(obstacle) && Within(member, obstacle, BreachReach))
            agent.SmashUntil = _timing.CurTime + SmashPatience;

        if (agent.AvoidsCombat || agent.SmashUntil <= _timing.CurTime || !MaySmash(member, obstacle))
        {
            agent.SmashTarget = null;
            RemComp<NPCMeleeCombatComponent>(member);
            return false;
        }

        Claw(member, agent, obstacle);
        return true;
    }

    /// <summary>Goes to a door and pries it open.</summary>
    private bool TryPry(EntityUid member, CMUSwarmAgentComponent agent, EntityUid door)
    {
        if (agent.SmashUntil <= _timing.CurTime || !MayPry(member, door))
            return false;

        Wake(member, agent);
        SetSlow(member, agent, false);
        RemComp<NPCMeleeCombatComponent>(member);
        if (TryComp(member, out DoAfterComponent? afters) &&
            afters.DoAfters.Values.Any(after => after.Args.Event is DoorPryDoAfterEvent && _doAfter.IsRunning(after.Id)))
        {
            _steering.Unregister(member);
            return true;
        }

        if (!_interaction.InRangeUnobstructed(member, door))
        {
            SteerTo(member, new EntityCoordinates(door, Vector2.Zero), 1.2f);
            return true;
        }

        _steering.Unregister(member);
        _prying.TryPry(door, member, out _, member);
        return true;
    }

    /// <summary>Not shutters with power, for one.</summary>
    private bool MayPry(EntityUid member, EntityUid door)
    {
        if (TerminatingOrDeleted(door) || !TryComp(door, out DoorComponent? doorComp) ||
            doorComp.State is not (DoorState.Closed or DoorState.Denying) || !TryComp(member, out PryingComponent? pry) || !pry.Enabled)
            return false;

        var attempt = new BeforePryEvent(member, pry.PryPowered, pry.Force, true);
        RaiseLocalEvent(door, ref attempt);
        return !attempt.Cancelled;
    }

    private bool MaySmash(EntityUid member, EntityUid obstacle) =>
        !TerminatingOrDeleted(obstacle) && !HasComp<ItemComponent>(obstacle) && _pathfinding.IsBreachable(obstacle) &&
        CanClaw(member, obstacle);

    private void Claw(EntityUid member, CMUSwarmAgentComponent agent, EntityUid obstacle)
    {
        Wake(member, agent);
        SetSlow(member, agent, false);
        if (!Within(member, obstacle, BreachReach))
            SteerTo(member, new EntityCoordinates(obstacle, Vector2.Zero), 0.6f);
        else
            _steering.Unregister(member);
        EnsureComp<NPCMeleeCombatComponent>(member).Target = obstacle;
    }

    private EntityUid? FindObstacle(EntityUid member, EntityCoordinates place)
    {
        if (TerminatingOrDeleted(place.EntityId))
            return null;

        foreach (var uid in _lookup.GetEntitiesInRange(place, 0.4f, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries)
                     .OrderBy(uid => uid.Id))
        {
            if (uid != member && !HasComp<ItemComponent>(uid) && _pathfinding.IsBreachable(uid) &&
                _physics.IsCurrentlyHardCollidable(member, uid))
                return uid;
        }

        return null;
    }

    private bool CanClaw(EntityUid member, EntityUid target)
    {
        if (!HasComp<DestructibleComponent>(target) || !HasComp<DamageableComponent>(target) ||
            TryComp(target, out ImmuneToUnarmedComponent? immune) && immune.ApplyToXenos)
            return false;

        return !TryComp(target, out ReceiverXenoClawsComponent? receiver) ||
               _claws.HasClawStrength(member, receiver.MinimumClawStrength) ||
               receiver.MinimumXenoTier is { } tier && TryComp(member, out XenoComponent? xeno) && xeno.Tier >= tier;
    }
}
