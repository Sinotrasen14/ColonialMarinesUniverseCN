using System.Linq;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.DoAfter;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentSystem
{
    [Dependency] private VehicleSystem _vehicles = default!;

    private EntityUid? SquadExterior(EntityUid entity) =>
        _vehicles.TryGetVehicleFromInterior(entity, out var vehicle) && vehicle is { } body
            ? Transform(body).MapUid : Transform(entity).MapUid;

    // GM-spawned squads can be on the cabin map without a passenger component.
    // Only the vehicle containing this map may bridge an exterior assault.
    public bool CanReachAssaultMap(EntityUid uid, EntityUid? map, out EntityUid? transport)
    {
        transport = null;
        if (map == null)
            return false;
        if (Transform(uid).MapUid == map)
            return true;
        if (!_vehicles.TryGetVehicleFromInterior(uid, out var vehicle) ||
            vehicle is not { } body || Transform(body).MapUid != map || !HasComp<VehicleEnterComponent>(body))
            return false;
        transport = body;
        return true;
    }

    private void CancelHatchAction(CMUExpeditionAgentComponent agent)
    {
        if (agent.ExitAction is { } action && _doAfter.IsRunning(action))
            _doAfter.Cancel(action);
        agent.ExitAction = null;
        agent.AssaultHatch = null;
        agent.HatchProgressPoint = null;
        agent.NextHatchSearch = TimeSpan.Zero;
    }

    private void CancelDisembark(CMUExpeditionAgentComponent agent)
    {
        CancelHatchAction(agent);
        agent.AssaultTransport = null;
        agent.FailedHatch = null;
    }

    private bool FollowDisembark(EntityUid uid, CMUExpeditionAgentComponent agent, TimeSpan now)
    {
        if (agent.AssaultTransport is not { } vehicle || agent.AssaultDestination is not { } goal)
            return false;

        var start = Transform(uid).Coordinates;
        var map = Exists(goal.EntityId) ? Transform(goal.EntityId).MapUid : null;
        if (map != null && Transform(uid).MapUid == map)
        {
            CancelDisembark(agent);
            ClearCover(agent);
            ClearTraffic(agent);
            agent.Home = start;
            agent.OrderedDestination = goal;
            agent.State = CMUExpeditionAgentState.Guard;
            agent.AssaultDecision = "disembarked";
            Decision(agent, "assault", agent.AssaultDecision);
            return false;
        }

        if (!CanReachAssaultMap(uid, map, out var current) || current != vehicle)
        {
            ResetOrders(uid, agent);
            agent.Home = start;
            agent.OrderedDestination = null;
            Decision(agent, "assault", "transport-or-objective-lost");
            return true;
        }

        bool Wait(string reason, bool retry = false)
        {
            _steering.Unregister(uid);
            if (retry)
            {
                agent.FailedHatch = agent.AssaultHatch;
                CancelHatchAction(agent);
                ClearCover(agent);
                ClearTraffic(agent);
                agent.NextHatchSearch = now + TimeSpan.FromSeconds(0.6);
            }
            agent.AssaultDecision = reason;
            Decision(agent, "disembark", reason);
            return true;
        }

        if (now < agent.NextHatchSearch)
            return Wait(agent.AssaultDecision);
        if (TryComp<GridVehicleMoverComponent>(vehicle, out var mover) && MathF.Abs(mover.CurrentSpeed) > 0.5f)
            return Wait("transport-moving", true);
        if (TryComp<VehicleLockComponent>(vehicle, out var doorLock) && doorLock.Locked &&
            !HasComp<ActiveTankCookOffComponent>(vehicle))
            return Wait("transport-locked", true);
        if (agent.ExitAction != null)
            return _doAfter.IsRunning(agent.ExitAction)
                ? Wait("using-hatch")
                : Wait("exit-blocked-or-interrupted", true);

        if (agent.AssaultHatch == null && !SelectAssaultHatch(uid, agent, start))
            return Wait("no-reachable-free-hatch", true);
        if (agent.AssaultHatch is not { } hatch || !TryComp<VehicleExitComponent>(hatch, out var exit) ||
            Transform(hatch).MapID != Transform(uid).MapID || exit.PendingExit)
            return Wait("hatch-unavailable", true);

        if (_interaction.InRangeUnobstructed(uid, hatch, 1.4f))
        {
            _steering.Unregister(uid);
            // Use the same lock, exit footprint, pulling and do-after checks as a player.
            // Keep only this soldier's native exit action so a superseding order can stop it.
            _interaction.InteractionActivate(uid, hatch);
            if (TryComp<DoAfterComponent>(uid, out var actions))
            {
                foreach (var job in actions.DoAfters.Values)
                {
                    if (job.Args.Event is VehicleExitDoAfterEvent && job.Args.EventTarget == hatch && _doAfter.IsRunning(job.Id))
                    {
                        agent.ExitAction = job.Id;
                        return Wait("using-hatch");
                    }
                }
            }
            return Transform(uid).MapUid == map ? Wait("disembarked") : Wait("exit-denied", true);
        }

        if (agent.RouteDestination is not { } approach || !Exists(approach.EntityId))
            return Wait("hatch-route-lost", true);
        if (agent.HatchProgressPoint is not { } last || !_transform.InRange(last, start, 0.25f))
        {
            agent.HatchProgressAt = now;
            agent.HatchProgressPoint = start;
        }
        if (now - agent.HatchProgressAt >= TimeSpan.FromSeconds(2))
            return Wait("hatch-route-stalled", true);
        agent.State = CMUExpeditionAgentState.Reposition;
        Move(uid, approach);
        agent.AssaultDecision = "approaching-hatch";
        Decision(agent, "disembark", agent.AssaultDecision);
        return true;
    }

    private bool SelectAssaultHatch(EntityUid uid, CMUExpeditionAgentComponent agent, EntityCoordinates start)
    {
        var exits = new List<(EntityUid Hatch, float Distance)>();
        var query = EntityQueryEnumerator<VehicleExitComponent, TransformComponent>();
        while (query.MoveNext(out var hatch, out var exit, out var transform))
        {
            if (!exit.PendingExit && transform.MapID == Transform(uid).MapID &&
                start.TryDistance(EntityManager, transform.Coordinates, out var distance))
                exits.Add((hatch, distance));
        }
        foreach (var (hatch, _) in exits.OrderBy(x => x.Hatch == agent.FailedHatch).ThenBy(x => x.Distance))
        {
            if (!_interaction.InRangeUnobstructed(uid, hatch, 1.4f))
            {
                // The hatch tile itself can be solid. Walk to a usable adjacent stance.
                var point = Transform(hatch).Coordinates;
                if (!NearbySquadPositions(point, 1).Any(p =>
                        ValidOrderPoint(uid, p) &&
                        _interaction.InRangeUnobstructed(_transform.ToMapCoordinates(p), hatch, 1.4f, predicate: e => e == uid) &&
                        BuildTacticalRoute(uid, agent, p, allowVaults: false)))
                    continue;
            }
            agent.AssaultHatch = hatch;
            return true;
        }
        return false;
    }
}
