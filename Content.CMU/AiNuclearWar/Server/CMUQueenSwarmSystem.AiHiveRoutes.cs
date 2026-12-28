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

    private int _pendingRoutes;

    /// <returns>Whether the member is on its way, or waiting for a route. False to steer there directly.</returns>
    private bool TryFollowRoute(EntityUid member, EntityCoordinates destination)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Order is not { Hunt: true })
            return false;

        var from = _transform.GetMapCoordinates(member);
        var to = _transform.ToMapCoordinates(destination);
        var distance = (to.Position - from.Position).Length();
        if (from.MapId != to.MapId || distance <= ShortDistance)
        {
            RemComp<CMUSwarmRouteComponent>(member);
            return false;
        }

        var route = EnsureComp<CMUSwarmRouteComponent>(member);
        while (route.Points.TryPeek(out var reached) && (TerminatingOrDeleted(reached.EntityId) || Reached(member, reached, 2)))
            route.Points.Dequeue();

        // It got stuck on the way to this point.
        if (route.Points.Count > 0 && TryComp(member, out NPCSteeringComponent? steering) &&
            steering.Status == SteeringStatus.NoPath)
            route.Points.Clear();

        var moved = route.Target.MapId != to.MapId || (to.Position - route.Target.Position).Length() > 10 + distance / 4;
        if ((route.Points.Count == 0 || moved) && !route.Pending && _pendingRoutes < MaxPendingRoutes &&
            _timing.CurTime >= route.NextRequest)
            PlanRoute(member, route, to);

        if (route.Points.TryPeek(out var next))
            SteerTo(member, next, 1);
        else
            _steering.Unregister(member);

        return true;
    }

    private async void PlanRoute(EntityUid member, CMUSwarmRouteComponent route, MapCoordinates target)
    {
        var xform = Transform(member);
        // A target on a landed ship has its own navmesh, so head for the ground there.
        if (xform.GridUid is not { } grid)
            return;

        route.Pending = true;
        route.Target = target;
        route.NextRequest = _timing.CurTime + RouteInterval;
        _pendingRoutes++;
        PathResultEvent result;
        try
        {
            result = await _pathfinding.GetLongPath(member, _transform.ToCoordinates(grid, _transform.GetMapCoordinates(member)),
                _transform.ToCoordinates(grid, target), PathFlags.Climbing | PathFlags.Prying | PathFlags.Interact, RouteMaxNodes);
        }
        finally
        {
            _pendingRoutes--;
            route.Pending = false;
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

        route.Failures = 0;
        route.Points.Clear();
        EntityCoordinates? last = null;
        for (var i = 0; i < result.Path.Count; i++)
        {
            var point = result.Path[i].Coordinates;
            if (i < result.Path.Count - 1 && last is { } previous &&
                (point.Position - previous.Position).Length() < RoutePointSpacing)
                continue;

            last = point;
            route.Points.Enqueue(point);
        }
    }
}
