using System.Numerics;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared.NPC;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.DoAfter;
using Content.Shared.Physics;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed class CasteReturnRoute
{
    public readonly List<EntityCoordinates> Steps = new();
    public int Next;
    public TimeSpan Review;
    public bool AvoidingFire, Blocked;
    public EntityCoordinates? FailedStep;
    public TimeSpan RetryAfter;
    public EntityCoordinates? Shelter;
    public bool TakingCover, SharingLane;
    public int RecoveryCandidates;
    public float RecoveryRisk, RouteCost;
    public EntityCoordinates? DepartedCover;
    public TimeSpan LeftCoverAt;
}

public sealed partial class CMUCasteCoordinationComponent
{
    public (MapCoordinates At, TimeSpan Time)? LastImpact;
    public (MapCoordinates At, TimeSpan Time)? RecoveryThreat;
}

public sealed partial class CMURunnerCombatSystem
{
    // Store shot origins, never a live reference to the position of a hidden
    // marine. The ordinary target/attack history is cleared on disengagement.
    private void RememberRifle(EntityUid uid, CMUCasteCoordinationComponent a, EntityUid shooter, TimeSpan now)
    {
        var source = _xform.GetMapCoordinates(shooter);
        var here = _xform.GetMapCoordinates(uid);
        if (here.MapId != source.MapId || HasBallisticCover(source, here)) return;
        if (a.LastImpact is {} last && now - last.Time < TimeSpan.FromSeconds(1.2) && last.At.InRange(here, 2))
            WarnFiringLane(uid, a, source, here, now);
        a.RecoveryThreat = (source, now);
        a.LastImpact = (here, now);
        var shots = a.RecentRifles;
        var index = shots.FindIndex(s => s.Shooter == shooter);
        var changed = index < 0 || !shots[index].At.InRange(source, 1) ||
                      now - shots[index].Seen > TimeSpan.FromSeconds(1.5);
        if (index >= 0) shots.RemoveAt(index);
        if (shots.Count == 4) shots.RemoveAt(0);
        shots.Add((shooter, source, now));
        if (changed && a.ReturnRoute is {} route && route.Review > now + TimeSpan.FromSeconds(0.15))
            route.Review = now + TimeSpan.FromSeconds(0.15);
    }

    private static bool OpenReturnFloor(PathPoly? poly, EntityUid grid, int layer, int mask) =>
        poly != null && poly.GraphUid == grid && poly.IsValid() &&
        (poly.Data.Flags & (PathfindingBreadcrumbFlag.Space | PathfindingBreadcrumbFlag.Climb |
                            PathfindingBreadcrumbFlag.Hazard)) == 0 &&
        (poly.Data.CollisionLayer & mask) == 0 && (poly.Data.CollisionMask & layer) == 0;

    // Check both the current physics fixtures (including fresh resin) and
    // the floor under the whole stride. A clear shape cast alone can cross lava.
    private bool ClearReturnStep(EntityUid uid, EntityCoordinates here, EntityCoordinates step, int layer, int mask)
    {
        if (here.EntityId != step.EntityId || !_steering.CanMoveStraightTo(uid, _xform.ToMapCoordinates(step)))
            return false;
        var delta = step.Position - here.Position;
        var count = (int) MathF.Ceiling(delta.Length() * 6);
        for (var i = 1; i <= count; i++)
        {
            var sample = here.Offset(delta * (i / (float) count));
            if (!OpenReturnFloor(_path.GetPoly(sample), here.EntityId, layer, mask)) return false;
        }
        return true;
    }

    // A corner can stop a bullet without buying enough time to stand up.
    // Check both shoulders and a short unobstructed step by the pursuer.
    internal float RecoveryRisk(MapCoordinates gun, MapCoordinates point)
    {
        if (!gun.InRange(point, 11)) return 0;
        var delta = point.Position - gun.Position;
        var gap = delta.Length();
        if (gap < 1 || CoverAt(gun, point) < 3) return 24 + Math.Max(0, 6 - gap) * 3;
        var forward = delta / gap;
        var side = new Vector2(-forward.Y, forward.X);
        var risk = Math.Max(0, 6 - gap) * 2;
        for (var stride = 1; stride <= 2; stride++)
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var peek = gun.Offset((forward + side * (sign * 1.25f)) * stride);
            if (!HasBallisticCover(gun, peek) && !HasBallisticCover(peek, point))
                return risk + 9;
        }
        return risk;
    }

    private bool UnsafeRecovery(CMUCasteCoordinationComponent a, MapCoordinates here, TimeSpan now)
    {
        if (a.RecoveryThreat is {} threat && now - threat.Time < TimeSpan.FromSeconds(9) &&
            RecoveryRisk(threat.At, here) >= 8) return true;
        foreach (var (_, gun, seen) in a.RecentRifles)
            if (now - seen < TimeSpan.FromSeconds(3) && RecoveryRisk(gun, here) >= 8) return true;
        return false;
    }

    private void PlanReturn(EntityUid uid, CMUCasteCoordinationComponent a, CasteReturnRoute route,
        EntityCoordinates here, EntityCoordinates home, int layer, int mask, TimeSpan now,
        List<MapCoordinates>? preview = null)
    {
        var zone = preview == null && TryComp<CMUAdminXenoComponent>(uid, out var member) &&
                   member.Pack.Grid == home.EntityId && member.Pack.Zone is {} fallback &&
                   fallback.Survey.Ground.Contains(home.Position.Floored()) ? fallback : null;
        var previous = route.Shelter;
        var wasTakingCover = route.TakingCover;
        if (a.LastImpact is {} recent && recent.Time > route.LeftCoverAt || now < route.RetryAfter)
            route.DepartedCover = null;
        route.TakingCover = route.SharingLane = false;
        route.RecoveryCandidates = 0;
        route.RecoveryRisk = route.RouteCost = 0;
        route.Steps.Clear();
        route.Shelter = null;
        route.Next = 0;
        route.Review = now + TimeSpan.FromSeconds(0.8);
        var origin = _xform.ToMapCoordinates(here);
        // A preview starts at a hypothetical landing. Only use information
        // available from our actual position and recent squad reports.
        var observer = preview == null ? origin : _xform.GetMapCoordinates(uid);
        var guns = preview ?? new List<MapCoordinates>(4);
        var cap = preview == null ? 4 : 8;
        foreach (var (_, at, seen) in a.RecentRifles)
            if (at.MapId == origin.MapId && now - seen < TimeSpan.FromSeconds(1.5)) guns.Add(at);
        if (guns.Count < cap)
        {
            foreach (var marine in _lookup.GetEntitiesInRange<MarineComponent>(observer, 10))
            {
                if (!_mob.IsAlive(marine.Owner) || !_interaction.InRangeUnobstructed(uid, marine.Owner, 10)) continue;
                var at = _xform.GetMapCoordinates(marine.Owner);
                if (guns.Exists(g => g.InRange(at, 0.75f)) || HasBallisticCover(at, observer)) continue;
                guns.Add(at);
                if (guns.Count == cap) break;
            }
        }
        if (a.RecoveryThreat is {} threat && now - threat.Time < TimeSpan.FromSeconds(9) &&
            threat.At.MapId == origin.MapId && !guns.Exists(g => g.InRange(threat.At, .75f)))
            guns.Add(threat.At);
        // Share only observed hits and firing positions. A casualty still
        // warns the next fighter, but no longer claims a recovery spot.
        var impacts = new List<MapCoordinates>();
        var exits = new List<Vector2>();
        var lanes = new List<Vector2>();
        foreach (var ally in _lookup.GetEntitiesInRange<CMUCasteCoordinationComponent>(observer, 13))
        {
            var mate = ally.Comp;
            if (!_coordinationHive.FromSameHive(uid, ally.Owner)) continue;
            if (mate.LastImpact is {} hit && now - hit.Time < TimeSpan.FromSeconds(4) &&
                hit.At.MapId == origin.MapId) impacts.Add(hit.At);
            foreach (var (_, at, seen) in mate.RecentRifles)
            {
                if (guns.Count >= 8) break;
                if (at.MapId == origin.MapId && now - seen < TimeSpan.FromSeconds(2.5) &&
                    !guns.Exists(g => g.InRange(at, 0.75f))) guns.Add(at);
            }
            if (ally.Owner == uid || !mate.Withdrawing || !_mob.IsAlive(ally.Owner)) continue;
            var location = _xform.GetMoverCoordinates(ally.Owner);
            if (location.EntityId != here.EntityId) continue;
            var other = mate.ReturnRoute;
            exits.Add(other?.Shelter?.Position ?? location.Position);
            if (other == null) continue;
            for (var i = other.Next; i < Math.Min(other.Next + 5, other.Steps.Count); i++)
                lanes.Add(other.Steps[i].Position);
        }
        route.AvoidingFire = guns.Count > 0 || impacts.Count > 0;
        route.SharingLane = exits.Count > 0;
        if (_path.GetPoly(here) is not {} start || !start.IsValid()) return;

        // Bounded A* over the same walkable polygons as native steering. A
        // longer protected lane can beat the direct route. Exposure is a cost
        // so a single exposed exit remains usable when there is no alternative.
        var costs = new Dictionary<PathPoly, float> { [start] = 0 };
        var parents = new Dictionary<PathPoly, PathPoly>();
        var risk = new Dictionary<PathPoly, float>();
        var pending = new PriorityQueue<PathPoly, float>();
        pending.Enqueue(start, 0);
        var best = float.MaxValue;
        PathPoly? end = null;
        // The home heuristic overestimates the distance to a different
        // weed patch. Use cost order when searching for multiple exits.
        float Estimate(Vector2 point) => route.AvoidingFire ? 0 :
            Math.Max(0, Vector2.Distance(point, home.Position) - 2.35f);

        var reports = Reports(uid);
        var examined = 0;
        while (pending.TryDequeue(out var poly, out var priority) && priority < best && ++examined <= 480)
        {
            var cost = costs[poly];
            var pos = poly.Coordinates;
            var distance = Vector2.Distance(pos.Position, home.Position);
            if (priority > cost + Estimate(pos.Position) + 0.01f) continue;
            var danger = Exposure(poly);
            if (distance < 2.35f || route.AvoidingFire && distance <= 10)
            {
                var weed = _weeds.GetWeedsOnFloor(pos);
                var heals = weed != null && _coordinationHive.FromSameHive(uid, weed.Value);
                // A dry corner is a temporary break in line of sight, never
                // a healing destination. Recheck it as the rifle reports age.
                // Do not stop at the first dry corner when the protected
                // side of a wall continues all the way to the nest.
                if (heals || preview == null && route.AvoidingFire && danger == 0 &&
                    (distance < 2.35f || guns.Count >= 2 || Vector2.DistanceSquared(here.Position, home.Position) <= 12.25f))
                {
                    var score = cost + distance * 0.55f + danger * 10 + (heals ? 0 : 22);
                    var endpoint = _xform.ToMapCoordinates(pos);
                    var recovery = 0f;
                    foreach (var gun in guns)
                        recovery = Math.Max(recovery, RecoveryRisk(gun, endpoint));
                    score += recovery;
                    if (zone != null && !zone.Survey.Ground.Contains(pos.Position.Floored()))
                        score += 6;
                    route.RecoveryCandidates++;
                    // Moving out of a blind corner reveals the same rifles
                    // again. Do not bounce back to that pocket every review.
                    // A hit or obstruction restores it as an ordinary option.
                    if (!heals && route.DepartedCover is {} pocket &&
                        Vector2.DistanceSquared(pocket.Position, pos.Position) <= 9)
                        score += 32;
                    foreach (var exit in exits)
                        score += Math.Max(0, 2.25f - Vector2.Distance(exit, pos.Position)) * 3;
                    if (previous is {} old && Vector2.DistanceSquared(old.Position, pos.Position) > 0.36f)
                        score += 0.8f;
                    if (score < best)
                    {
                        best = score;
                        route.RecoveryRisk = recovery;
                        route.RouteCost = cost;
                        end = poly;
                        route.TakingCover = !heals || preview == null && recovery >= 8;
                    }
                }
            }
            foreach (var next in poly.Neighbors)
            {
                if (!OpenReturnFloor(next, here.EntityId, layer, mask)) continue;
                var step = Vector2.Distance(pos.Position, next.Box.Center);
                if (costs.TryGetValue(next, out var known) && known <= cost + step) continue;
                var into = Exposure(next);
                var total = cost + step * (1 + (danger + into) * 0.5f);
                // A queue in a firing lane is much worse than sharing a
                // protected doorway. Never mark the only exit impassable.
                if (lanes.Exists(v => Vector2.DistanceSquared(v, next.Box.Center) < 0.81f))
                    total += step * (into > 0 ? 2.5f : 0.45f);
                if (reports?.Failures.GetValueOrDefault((here.EntityId, next.Box.Center.Floored())) > now)
                    total += 12;
                else if (route.FailedStep is {} failed && now < route.RetryAfter &&
                    Vector2.DistanceSquared(next.Box.Center, failed.Position) < 0.49f) total += 12;
                if (costs.ContainsKey(next) && known <= total) continue;
                var predicted = total + Estimate(next.Box.Center);
                if (predicted >= best) continue;
                parents[next] = poly;
                costs[next] = total;
                pending.Enqueue(next, predicted);
            }
        }
        if (end == null) return;
        if (wasTakingCover && !route.TakingCover && previous != null)
        {
            route.DepartedCover = previous;
            route.LeftCoverAt = now;
        }
        route.Shelter = end.Coordinates;
        var current = end;
        while (parents.TryGetValue(current, out var parent))
        {
            route.Steps.Add(current.Coordinates);
            current = parent;
        }
        // Approach the center of the first cell before rounding a tight
        // corner. A body touching a wall can otherwise slide into the jamb.
        if (Vector2.DistanceSquared(here.Position, start.Box.Center) > 0.04f &&
            (preview != null || route.Steps.Count == 0 || !ClearReturnStep(uid, here, route.Steps[^1], layer, mask) ||
             Vector2.Dot(Bearing(route.Steps[^1].Position - start.Box.Center),
                 Bearing(start.Box.Center - here.Position)) < 0.45f && route.Blocked))
            route.Steps.Add(start.Coordinates);
        route.Steps.Reverse();

        float Exposure(PathPoly cell)
        {
            if (risk.TryGetValue(cell, out var cached)) return cached;
            var world = _xform.ToMapCoordinates(cell.Coordinates);
            var value = 0f;
            foreach (var gun in guns)
            {
                if (!gun.InRange(world, 10.5f) || HasBallisticCover(gun, world)) continue;
                value += gun.InRange(world, 3) ? 4 : 1.4f;
            }
            foreach (var hit in impacts)
                if (hit.InRange(world, 1.6f) && !HasBallisticCover(hit, world))
                    value += hit.InRange(world, 0.8f) ? 2 : 0.75f;
            risk[cell] = value;
            return value;
        }
    }

    // Spend an unused escape only on a clear section of the planned
    // withdrawal. A Warrior's Lunge requires prey and is never a free dash.
    private bool TryExitLeap(EntityUid uid, CMURunnerCombatComponent brain, CMUCasteCoordinationComponent a,
        CasteReturnRoute route, EntityCoordinates here, int layer, int mask, TimeSpan now)
    {
        if (!route.AvoidingFire || a.LastImpact is not {} impact ||
            now - impact.Time > TimeSpan.FromSeconds(1.5) || a.RecoveryThreat is not {} threat ||
            now - threat.Time > TimeSpan.FromSeconds(1.5) ||
            route.Next >= route.Steps.Count || now < a.NextExitLeap ||
            brain.LeapAction.Id is not ("ActionXenoAssault" or "ActionXenoLeap") ||
            HasComp<ActiveDoAfterComponent>(uid) || !TryComp<XenoLeapComponent>(uid, out var leap) ||
            !TryComp<XenoPlasmaComponent>(uid, out var plasma) || !_supportPlasma.HasPlasma((uid, plasma), leap.PlasmaCost) ||
            ReadyLeap(uid) == null) return false;
        a.NextExitLeap = now + TimeSpan.FromSeconds(0.2);
        var origin = _xform.ToMapCoordinates(here);
        if (!origin.InRange(threat.At, 12) || HasBallisticCover(threat.At, origin)) return false;
        var best = 0f;
        EntityCoordinates? landing = null;
        var range = (float) leap.Range;
        for (var i = route.Next; i < route.Steps.Count; i++)
        {
            var step = route.Steps[i];
            var distance = Vector2.Distance(here.Position, step.Position);
            if (distance > range) break;
            if (distance < 1.75f || !ClearReturnStep(uid, here, step, layer, mask)) continue;
            var end = _xform.ToMapCoordinates(step);
            if (!_interaction.InRangeUnobstructed(origin, end, 0, CollisionGroup.BarricadeImpassable,
                    e => !Transform(e).Anchored)) continue;
            var gain = Vector2.Distance(end.Position, threat.At.Position) -
                       Vector2.Distance(origin.Position, threat.At.Position);
            if (!HasBallisticCover(threat.At, end) && (gain < 1.5f ||
                WoundFraction(uid) < .18f && !origin.InRange(threat.At, 3))) continue;
            var score = distance + gain;
            foreach (var (_, at, seen) in a.RecentRifles)
            {
                if (now - seen > TimeSpan.FromSeconds(1.5) || at.MapId != origin.MapId) continue;
                if (HasBallisticCover(at, end)) score += 2;
                else if (Vector2.Distance(at.Position, end.Position) < Vector2.Distance(at.Position, origin.Position))
                    score -= 2;
            }
            if (score <= best) continue;
            best = score;
            landing = step;
        }

        if (landing is not {} goal || !TryCasteAction(uid, brain, uid, brain.LeapAction.Id, goal)) return false;
        _steering.Unregister(uid);
        brain.PlanReason = "Leap down the clear escape lane toward weeds";
        route.Review = now;
        a.NextSupport = now + _time.TickPeriod;
        return true;
    }

    private void ReturnToWeeds(EntityUid uid, CMURunnerCombatComponent brain, CMUCasteCoordinationComponent a,
        EntityCoordinates here, EntityCoordinates home, TimeSpan now)
    {
        var route = a.ReturnRoute ??= new CasteReturnRoute();
        var (layer, mask) = _physics.GetHardCollision(uid);
        if (Vector2.DistanceSquared(here.Position, a.LastStep) > 0.09f)
        {
            route.Blocked = false;
            a.LastStep = here.Position;
            a.LastMoved = a.LastProgress = now;
        }
        while (route.Next < route.Steps.Count &&
               Vector2.DistanceSquared(here.Position, route.Steps[route.Next].Position) <= 0.04f)
            route.Next++;
        if (route.Next >= route.Steps.Count && route.Shelter == null && now >= route.RetryAfter &&
            TryComp<NPCSteeringComponent>(uid, out var nav) && nav.Status == SteeringStatus.NoPath)
        {
            ReportFailure(uid, here, nav.Coordinates, now);
            route.RetryAfter = now + TimeSpan.FromSeconds(1);
            route.Blocked = true;
            route.Review = now;
            _steering.Unregister(uid);
        }
        var stalled = route.Next < route.Steps.Count && now - a.LastMoved > TimeSpan.FromSeconds(0.26);
        var blocked = route.Next < route.Steps.Count &&
                      !ClearReturnStep(uid, here, route.Steps[route.Next], layer, mask);
        if (stalled || blocked)
        {
            route.FailedStep = route.Steps[route.Next];
            ReportFailure(uid, here, route.Steps[route.Next], now);
            route.RetryAfter = now + TimeSpan.FromSeconds(1.25);
            route.Blocked = true;
            route.Review = now;
            _steering.Unregister(uid);
            a.LastMoved = now;
        }
        if (now >= route.Review)
            PlanReturn(uid, a, route, here, home, layer, mask, now);

        if (route.Next >= route.Steps.Count)
        {
            if (route.Shelter != null)
            {
                _steering.Unregister(uid);
                brain.PlanReason = route.TakingCover ? "Stay upright until the route to safer weeds clears" :
                    "Reassess the rifle lanes at the recovery point";
                return;
            }
            // The local graph may still be rebuilding after construction.
            // Follow a clear breadcrumb until native navigation catches up.
            var goal = home;
            var reports = Reports(uid);
            var origin = _xform.ToMapCoordinates(here);
            var best = Vector2.Distance(home.Position, here.Position);
            foreach (var point in a.Trail)
            {
                var distance = Vector2.Distance(point.Position, home.Position);
                if (distance >= best || Vector2.DistanceSquared(point.Position, here.Position) < .36f ||
                    reports?.Failures.GetValueOrDefault((point.EntityId, point.Position.Floored())) > now ||
                    !ClearReturnStep(uid, here, point, layer, mask)) continue;
                var end = _xform.ToMapCoordinates(point);
                if (a.RecoveryThreat is {} gun && now - gun.Time < TimeSpan.FromSeconds(9) &&
                    !HasBallisticCover(gun.At, end) && (HasBallisticCover(gun.At, origin) ||
                    Vector2.Distance(end.Position, gun.At.Position) < Vector2.Distance(origin.Position, gun.At.Position))) continue;
                goal = point;
                best = distance;
            }
            // On a stale graph, local steering can still take a safe step
            // away from the gun instead of reversing a just-completed leap.
            if (goal == home && a.RecoveryThreat is {} threat && now - threat.Time < TimeSpan.FromSeconds(4) &&
                origin.InRange(threat.At, 11) && !HasBallisticCover(threat.At, origin))
            {
                var posts = NearbyPosts(uid, here);
                var safest = float.MaxValue;
                for (var i = 0; i < 8; i++)
                {
                    var angle = MathF.Tau * i / 8;
                    var point = here.Offset(new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 1.4f);
                    if (reports?.Failures.GetValueOrDefault((point.EntityId, point.Position.Floored())) > now ||
                        !ClearReturnStep(uid, here, point, layer, mask)) continue;
                    var end = _xform.ToMapCoordinates(point);
                    var protectedStep = HasBallisticCover(threat.At, end);
                    var gain = Vector2.Distance(end.Position, threat.At.Position) -
                               Vector2.Distance(origin.Position, threat.At.Position);
                    if (!protectedStep && gain < .2f) continue;
                    var cost = Vector2.Distance(home.Position, point.Position) + Crowding(posts, point.Position) -
                               gain - (protectedStep ? 6 : 0);
                    if (cost >= safest) continue;
                    safest = cost;
                    goal = point;
                }
            }
            brain.PlanReason = goal == home ? "Navigate to weeds while the local graph rebuilds" :
                "Use a safe return step while finding a path to weeds";
            ClearExitLane(uid, a, here, goal, now);
            Move(uid, goal, 0.3f, immediate: goal != home);
            return;
        }

        if (TryExitLeap(uid, brain, a, route, here, layer, mask, now)) return;

        // Skip collinear samples only. A direct shortcut through a bend
        // could put the fighter back in a lane the search deliberately left.
        var next = route.Steps[route.Next];
        var heading = Bearing(next.Position - here.Position);
        while (route.Next + 1 < route.Steps.Count)
        {
            var farther = route.Steps[route.Next + 1];
            if (Vector2.DistanceSquared(farther.Position, here.Position) > 5.29f ||
                Vector2.Dot(heading, Bearing(farther.Position - next.Position)) < 0.985f ||
                !ClearReturnStep(uid, here, farther, layer, mask)) break;
            next = farther;
            route.Next++;
        }
        brain.PlanReason = route.TakingCover ? "Break line of sight before returning to weeds" :
            route.SharingLane ? "Spread out along the safest routes to weeds" :
            route.Blocked ? "Reroute around a blocked withdrawal" :
            route.AvoidingFire ? "Minimize exposure to rifles on the way to weeds" :
            "Follow connected floor back to the nest";
        if (Vector2.DistanceSquared(here.Position, next.Position) < 1)
            a.NextSupport = now + _time.TickPeriod;
        ClearExitLane(uid, a, here, next, now);
        Move(uid, next, 0.13f, immediate: true);
    }
}
