using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared.NPC;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Lets hunters cross the map. Steering only finds short paths, so they plan the whole way now and then
///     and steer from point to point along it.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private PathfindingSystem _pathfinding = default!;

    /// <summary>Tiles within which steering finds its own way.</summary>
    private const float ShortDistance = 15;

    private const float RoutePointSpacing = 8;
    private const int RouteMaxNodes = 12000;

    /// <summary>Routes planned at the same time.</summary>
    private const int MaxPendingRoutes = 4;

    private static readonly TimeSpan RouteInterval = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan RouteRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRouteRetry = TimeSpan.FromSeconds(20);

    /// <summary>How close to where someone planned a route others can use it, and for how long.</summary>
    private const float SharedRouteStart = 6;
    private const float SharedRouteTarget = 5;
    private static readonly TimeSpan SharedRouteTime = TimeSpan.FromSeconds(20);

    private int _pendingRoutes;

    /// <returns>Whether the member is on its way, or waiting for a route. False to steer there directly.</returns>
    private bool TryFollowRoute(EntityUid member, EntityCoordinates destination)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || (agent.AcidCall ?? agent.Order) is not { Hunt: true } order)
            return false;

        var from = _transform.GetMapCoordinates(member);
        var to = _transform.ToMapCoordinates(destination);
        var distance = (to.Position - from.Position).Length();
        var breach = !agent.AvoidsCombat && (order.Breach || agent.BreachLook == _timing.CurTime);
        if (from.MapId != to.MapId || distance <= ShortDistance && !(breach && PlansClose()))
        {
            if (from.MapId == to.MapId)
            {
                // Steering does not know what can be broken.
                if (breach && TryComp(member, out NPCSteeringComponent? close) && close.Status == SteeringStatus.NoPath)
                    agent.CloseBreachUntil = _timing.CurTime + CloseBreachTime;
                else
                    NoteSteering(member, order);
            }

            RemComp<CMUSwarmRouteComponent>(member);
            return false;
        }

        var route = EnsureComp<CMUSwarmRouteComponent>(member);
        if (route.Breach != breach)
        {
            route.Breach = breach;
            route.Obstacle = null;
            route.Points.Clear();
            route.Failures = 0;
            route.NextRequest = _timing.CurTime;
        }

        while (route.Points.TryPeek(out var reached) && (TerminatingOrDeleted(reached.EntityId) || Reached(member, reached, 2)))
            route.Points.Dequeue();

        // It got stuck on the way to this point.
        if (route.Points.Count > 0 && TryComp(member, out NPCSteeringComponent? steering) &&
            steering.Status == SteeringStatus.NoPath)
        {
            route.Points.Clear();
            route.Obstacle = null;
            // Or it would get the same route again.
            if (order.Route is { Pending: false })
                order.Route = null;
        }

        LookAlongWay(member, order, route);
        var moved = HasMoved(route);
        if ((route.Points.Count == 0 && route.Obstacle == null || moved || route.Replan) && !route.Pending && _pendingRoutes < MaxPendingRoutes &&
            _timing.CurTime >= route.NextRequest && !TryShareRoute(member, agent, order, route, from, to))
            PlanRoute(member, agent, route, to, order);

        if (route.Points.TryPeek(out var next))
            SteerTo(member, next, 1);
        else
            _steering.Unregister(member);

        return true;

        // Or it would turn back from something it was about to break as soon as it got close to the target.
        bool PlansClose() => order.Breach || agent.CloseBreachUntil > _timing.CurTime ||
                             TryComp(member, out CMUSwarmRouteComponent? old) && old is { Breach: true, Obstacle: not null } && !HasMoved(old);

        bool HasMoved(CMUSwarmRouteComponent planned) =>
            planned.Target.MapId != to.MapId || (to.Position - planned.Target.Position).Length() > 10 + distance / 4;
    }

    /// <summary>Uses the route of someone nearby who has the same order, so that a squad plans its way once.</summary>
    /// <returns>Whether there is one, or will be soon.</returns>
    private bool TryShareRoute(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmOrder order, CMUSwarmRouteComponent route, MapCoordinates from, MapCoordinates to)
    {
        if (order.Route is not { } shared || route.Replan && shared == route.Way || shared.Breach != route.Breach || shared.PlannedAt + SharedRouteTime <= _timing.CurTime ||
            shared.Start.MapId != from.MapId || (shared.Start.Position - from.Position).Length() > SharedRouteStart ||
            shared.Target.MapId != to.MapId || (shared.Target.Position - to.Position).Length() > SharedRouteTarget ||
            !_interaction.InRangeUnobstructed(from, shared.Start, SharedRouteStart + 0.5f))
            return false;

        if (shared.Pending)
            return true;

        if (shared.Points.Count == 0 && shared.Obstacle == null)
            return false;

        if (MustDetour(member, agent, order, shared.Obstacle))
            return true;

        route.Failures = 0;
        route.Target = to;
        route.NextRequest = _timing.CurTime + RouteInterval;
        TakeWay(route, shared);
        return true;
    }

    /// <summary>Has a member look for a way around something that it cannot break, unless there is none.</summary>
    private bool MustDetour(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmOrder order, EntityCoordinates? obstacle)
    {
        if (order.Breach || obstacle is not { } place || CanOpen(member, agent, place))
            return false;

        agent.DetourUntil = _timing.CurTime + DetourTime;
        return true;
    }

    private async void PlanRoute(EntityUid member, CMUSwarmAgentComponent agent, CMUSwarmRouteComponent route, MapCoordinates target, CMUSwarmOrder order)
    {
        var xform = Transform(member);
        // A target on a landed ship has its own navmesh, so head for the ground there.
        if (xform.GridUid is not { } grid)
            return;

        route.Pending = true;
        route.Target = target;
        route.NextRequest = _timing.CurTime + RouteInterval;
        _pendingRoutes++;
        var shared = order.Route = new CMUSwarmSharedRoute
        {
            Start = _transform.GetMapCoordinates(member),
            Target = target,
            PlannedAt = _timing.CurTime,
            Pending = true,
            Breach = route.Breach,
        };
        var breach = shared.Breach;
        PathResultEvent result;
        try
        {
            result = await _pathfinding.GetLongPath(member, _transform.ToCoordinates(grid, _transform.GetMapCoordinates(member)),
                _transform.ToCoordinates(grid, target), PathFlags.Climbing | PathFlags.Prying | PathFlags.Interact |
                (breach ? PathFlags.Breaching : PathFlags.None), RouteMaxNodes, DeathCosts());
        }
        finally
        {
            _pendingRoutes--;
            shared.Pending = false;
            route.Pending = false;
        }

        if (result.Result == PathResult.Path)
        {
            var path = result.Path;
            if (breach && !TerminatingOrDeleted(member))
                (path, shared.Obstacle) = UntilObstacle(member, path);
            // With something to break that they can break, it is a way like any other.
            if (shared.Obstacle == null || !order.Breach)
                NoteWay(order);
            else
                order.UnreachableUntil = _timing.CurTime + UnreachableTime;
            shared.Points.AddRange(RoutePoints(path));
            if (!TerminatingOrDeleted(grid))
                NoteTiles(shared, grid, path);
            var last = shared.Start.Position;
            foreach (var point in shared.Points)
            {
                var position = _transform.ToMapCoordinates(point).Position;
                shared.Length += (position - last).Length();
                last = position;
            }
        }
        else
        {
            NoteNoWay(order);
        }

        if (TerminatingOrDeleted(member))
            return;

        if (result.Result != PathResult.Path)
        {
            // The navmesh may only be rebuilding, so try again soon. But searching for a way that is not there
            // is the costliest search of all, so wait longer each time.
            var wait = RouteRetry * Math.Pow(2, Math.Min(route.Failures++, 5));
            route.NextRequest = _timing.CurTime + (wait < MaxRouteRetry ? wait : MaxRouteRetry);
            return;
        }

        // Its orders have changed meanwhile.
        if (route.Breach != breach)
            return;

        if (MustDetour(member, agent, order, shared.Obstacle))
            return;

        route.Failures = 0;
        TakeWay(route, shared);
    }

    private static void TakeWay(CMUSwarmRouteComponent route, CMUSwarmSharedRoute way)
    {
        route.Way = way;
        route.Step = 0;
        route.Replan = false;
        route.Obstacle = way.Obstacle;
        route.Points.Clear();
        foreach (var point in way.Points)
            route.Points.Enqueue(point);
    }

    private static List<EntityCoordinates> RoutePoints(List<PathPoly> path)
    {
        var points = new List<EntityCoordinates>();
        EntityCoordinates? last = null;
        for (var i = 0; i < path.Count; i++)
        {
            var point = path[i].Coordinates;
            if (i < path.Count - 1 && last is { } previous &&
                (point.Position - previous.Position).Length() < RoutePointSpacing)
                continue;

            last = point;
            points.Add(point);
        }

        return points;
    }
}
