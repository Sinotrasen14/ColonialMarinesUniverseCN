using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentSystem
{
    private readonly List<VehicleLane> _vehicleLanes = new();

    private readonly record struct VehicleLane(EntityUid Body, MapId Map, Vector2 Center,
        Vector2 Forward, Vector2 Side, float HalfWidth, float HalfLength, float Speed)
    {
        public bool Threatens(Vector2 position, out float seconds)
        {
            var relative = position - Center;
            var along = Vector2.Dot(relative, Forward);
            seconds = MathF.Max(0, along - HalfLength) / Speed;
            return along >= 0 && seconds <= 1.2f && MathF.Abs(Vector2.Dot(relative, Side)) <= HalfWidth;
        }
    }

    // These movers advance along their grid, so physics velocity alone misses a charging APC.
    // Use the same world bounds as vehicle runover and share one snapshot across the due agents.
    private void SnapshotMovingVehicles()
    {
        _vehicleLanes.Clear();
        var query = EntityQueryEnumerator<GridVehicleMoverComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mover, out var transform))
        {
            if (MathF.Abs(mover.CurrentSpeed) < 0.35f || transform.MapID == MapId.Nullspace)
                continue;
            var forward = _transform.GetWorldRotation(uid).ToWorldVec() * MathF.Sign(mover.CurrentSpeed);
            var side = new Vector2(-forward.Y, forward.X);
            var bounds = _lookup.GetWorldAABB(uid, transform);
            var half = (bounds.TopRight - bounds.BottomLeft) / 2;
            _vehicleLanes.Add(new VehicleLane(uid, transform.MapID, bounds.Center, forward, side,
                Vector2.Dot(half, Vector2.Abs(side)) + RouteClearance,
                Vector2.Dot(half, Vector2.Abs(forward)) + RouteClearance, MathF.Abs(mover.CurrentSpeed)));
        }
    }

    private bool AvoidMovingVehicle(EntityUid uid, CMUExpeditionAgentComponent agent, TimeSpan now)
    {
        var transform = Transform(uid);
        var start = transform.Coordinates;
        var position = _transform.GetWorldPosition(transform);
        if (agent.DodgePoint is { } previous)
        {
            if (now < agent.DodgeUntil && Exists(previous.EntityId) &&
                Transform(previous.EntityId).MapID == transform.MapID && !_transform.InRange(start, previous, ArrivalRange) &&
                SafeDodge(uid, agent, start, previous))
            {
                Move(uid, previous, validated: true);
                Decision(agent, "vehicle-evasion", "clearing-lane");
                return true;
            }
            agent.DodgePoint = null;
            agent.DodgeVehicle = null;
            _steering.Unregister(uid);
            agent.State = CMUExpeditionAgentState.Guard;
        }

        if (_vehicleLanes.Count == 0 || HasComp<VehicleRideSurfaceRiderComponent>(uid))
            return false;
        var next = position;
        if (TryComp<NPCSteeringComponent>(uid, out var steering) && Exists(steering.Coordinates.EntityId))
        {
            var step = _transform.ToMapCoordinates(steering.Coordinates).Position - position;
            next += step / MathF.Max(1, step.Length());
        }
        VehicleLane? danger = null;
        var earliest = float.MaxValue;
        foreach (var lane in _vehicleLanes)
        {
            if (lane.Map != transform.MapID ||
                !lane.Threatens(position, out var time) && !lane.Threatens(next, out time) ||
                time >= earliest || !Visible(uid, lane.Body, 18))
                continue;
            danger = lane;
            earliest = time;
        }
        if (danger is not { } threat)
            return false;

        var offset = Vector2.Dot(position - threat.Center, threat.Side);
        var preferred = offset < 0 ? -1 : 1;
        // Try the nearer shoulder first. Never sidestep through a wall, into a
        // grenade, through friendly covering fire or into another moving vehicle.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var sign = attempt % 2 == 0 ? preferred : -preferred;
            var advance = (attempt / 2) switch { 0 => 0f, 1 => 1f, _ => -1f };
            var target = position + threat.Side * (sign * (threat.HalfWidth + 0.55f) - offset) + threat.Forward * advance;
            if (Vector2.DistanceSquared(position, target) > 25 ||
                !TrySquadCoordinates(_transform.ToCoordinates(start.EntityId, new MapCoordinates(target, transform.MapID)), out var point) ||
                !SafeDodge(uid, agent, start, point) || Reserved(uid, point))
                continue;
            CancelAgentActivity(uid, agent, "incoming-vehicle");
            agent.OrderRoute.Clear();
            agent.DodgePoint = point;
            agent.DodgeVehicle = threat.Body;
            agent.DodgeUntil = now + TimeSpan.FromSeconds(1.35);
            agent.State = CMUExpeditionAgentState.Reposition;
            Move(uid, point, validated: true);
            Decision(agent, "vehicle-evasion", "sidestepping-vehicle");
            return true;
        }

        // Don't walk into the lane if both shoulders are blocked. Already in
        // the lane, leave the normal combat controller free to engage or move.
        if (threat.Threatens(position, out _))
            return false;
        _steering.Unregister(uid);
        Decision(agent, "vehicle-evasion", "waiting-for-crossing");
        return true;
    }

    private bool SafeDodge(EntityUid uid, CMUExpeditionAgentComponent agent, EntityCoordinates start, EntityCoordinates point)
    {
        var map = _transform.ToMapCoordinates(point);
        foreach (var lane in _vehicleLanes)
            if (lane.Map == map.MapId && lane.Threatens(map.Position, out _))
                return false;
        return !GrenadeDanger(point) && TraversablePassage(uid, start, point, allowVault: false) &&
            KnownDangerPassage(uid, agent, start, point) && !CrossesCoveringFire(uid, agent, start, point);
    }
}
