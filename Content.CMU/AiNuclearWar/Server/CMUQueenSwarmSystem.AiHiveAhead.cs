using System.Numerics;
using Content.Server.NPC.Pathfinding;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Has members of the AI hive look along their long ways, and plan anew when something was built across them or
///     when others have just been shot there.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>Tiles from where someone was shot at which it no longer matters.</summary>
    public const float FireReach = 4;

    /// <summary>Shots this close to each other count as one place.</summary>
    private const float FirePlace = 3;

    /// <summary>One clawed or stabbed up close says nothing about that place.</summary>
    private const float FireMinDistance = 2.5f;

    private const int MostFirePlaces = 64;

    /// <summary>How long after the last shot a place is still avoided.</summary>
    public static readonly TimeSpan FireTime = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan LookAheadInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>Tiles of its way that a member looks at, and how far it may have got since it last did.</summary>
    private const int LookAhead = 12;
    private const int LookAheadSteps = 16;

    private readonly List<CMUFirePlace> _fire = new();

    /// <summary>Remembers where a member was shot. It costs the others as much as a death there, but not for long.</summary>
    public void NoteFire(EntityUid member, EntityUid? shooter)
    {
        if (shooter is not { } enemy || TerminatingOrDeleted(enemy) || HasComp<XenoComponent>(enemy) ||
            Within(member, enemy, FireMinDistance))
            return;

        var xform = Transform(member);
        if (xform.GridUid is not { } grid)
            return;

        var now = _timing.CurTime;
        var position = _transform.ToCoordinates(grid, _transform.GetMapCoordinates(member, xform)).Position;
        foreach (var place in _fire)
        {
            if (place.Grid != grid || place.Until <= now || (place.Position - position).Length() > FirePlace)
                continue;

            place.Until = now + FireTime;
            return;
        }

        FadeFire();
        if (_fire.Count >= MostFirePlaces)
            return;

        _fire.Add(new CMUFirePlace { Grid = grid, Position = position, Since = now, Until = now + FireTime });
        // Whoever plans next should know.
        _nextDeathCosts = TimeSpan.Zero;
    }

    private void FadeFire() => _fire.RemoveAll(place => place.Until <= _timing.CurTime || TerminatingOrDeleted(place.Grid));

    /// <summary>Has a member plan anew if its way has become worse. It keeps to the old one until then.</summary>
    private void LookAlongWay(EntityUid member, CMUSwarmOrder order, CMUSwarmRouteComponent route)
    {
        var now = _timing.CurTime;
        if (route.Replan || route.Pending || route.Points.Count == 0 || route.Way is not { } way || route.NextLook > now)
            return;

        route.NextLook = now + LookAheadInterval;
        if (!TryComp(way.Grid, out MapGridComponent? grid) || Transform(member).GridUid != way.Grid)
            return;

        var here = _transform.ToCoordinates(way.Grid, _transform.GetMapCoordinates(member)).Position.Floored();
        var nearest = float.MaxValue;
        var step = route.Step;
        for (var i = route.Step; i < Math.Min(route.Step + LookAheadSteps, way.Tiles.Count); i++)
        {
            var distance = (way.Tiles[i] - here).LengthSquared;
            if (distance > nearest)
                continue;

            nearest = distance;
            step = i;
        }

        route.Step = step;
        for (var i = step; i < Math.Min(step + LookAhead, way.Tiles.Count); i++)
        {
            var shot = IsNewlyUnderFire(way, way.Tiles[i]);
            if (!shot && !IsWalledOff((way.Grid, grid), way.Tiles[i]))
                continue;

            route.Replan = true;
            // The navmesh needs a moment to notice a new wall. After searches that found no way it keeps waiting longer.
            var wait = shot ? way.PlannedAt + RouteRetry : now + RouteRetry;
            if (route.Failures == 0)
                route.NextRequest = wait;
            if (order.Route == way)
                order.Route = null;
            return;
        }
    }

    /// <summary>Whether someone was shot there since this way was planned. If it still leads there, that is the best way.</summary>
    private bool IsNewlyUnderFire(CMUSwarmSharedRoute way, Vector2i tile)
    {
        if (DeathCost <= 0)
            return false;

        var center = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        foreach (var place in _fire)
        {
            if (place.Grid == way.Grid && place.Since > way.PlannedAt && place.Until > _timing.CurTime &&
                (place.Position - center).Length() < FireReach)
                return true;
        }

        return false;
    }

    /// <summary>Whether a wall or the like stands there. Doors can be opened.</summary>
    private bool IsWalledOff(Entity<MapGridComponent> grid, Vector2i tile) =>
        _turf.IsTileBlocked(grid, tile, CollisionGroup.Impassable, grid.Comp,
            ignore: uid => HasComp<DoorComponent>(uid) || HasComp<MobStateComponent>(uid));

    /// <summary>Notes the tiles a way leads over, except for those that look blocked already.</summary>
    private void NoteTiles(CMUSwarmSharedRoute way, EntityUid uid, List<PathPoly> path)
    {
        way.Grid = uid;
        if (!TryComp(uid, out MapGridComponent? grid))
            return;

        Vector2? last = null;
        foreach (var poly in path)
        {
            if (poly.Coordinates.EntityId != uid)
                continue;

            var next = poly.Coordinates.Position;
            var from = last ?? next;
            var steps = Math.Max(1, (int) MathF.Ceiling((next - from).Length()));
            for (var i = 1; i <= steps; i++)
            {
                var tile = Vector2.Lerp(from, next, (float) i / steps).Floored();
                if ((way.Tiles.Count == 0 || way.Tiles[^1] != tile) && !IsWalledOff((uid, grid), tile))
                    way.Tiles.Add(tile);
            }

            last = next;
        }
    }
}

/// <summary>A place where a xeno of the AI hive was just shot.</summary>
public sealed class CMUFirePlace
{
    public EntityUid Grid;
    public Vector2 Position;
    public TimeSpan Since;
    public TimeSpan Until;
}
