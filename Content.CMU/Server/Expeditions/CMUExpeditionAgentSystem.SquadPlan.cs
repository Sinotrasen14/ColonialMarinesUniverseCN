using System.Linq;
using System.Diagnostics;
using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentSystem
{
    private sealed class SquadPlan
    {
        public readonly List<EntityUid> Members = new();
        public readonly Dictionary<EntityUid, (EntityCoordinates Point, TimeSpan Until)> Supplies = new();
        public string Phase = "holding";
        public string PhaseReason = "no-contact";
        public TimeSpan Until;
        public bool PressureHandled;
        public EntityCoordinates? Rally;
        public EntityCoordinates? Contact;
        public EntityCoordinates? CasualtyPoint;
        public EntityUid? Runner;
        public EntityUid? Leader;
        public EntityUid? UrgentThreat;
    }

    private readonly Dictionary<EntityUid, SquadPlan> _squadPlans = new();
    private readonly HashSet<SquadPlan> _pendingSquadRefresh = new();
    private TimeSpan _nextSquadPlan;
    private double _squadPlanMilliseconds;

    private void RequestSquadRefresh(CMUExpeditionAgentComponent agent)
    {
        if (PlanFor(agent) is { } plan)
            _pendingSquadRefresh.Add(plan);
        else if (agent.Squad != 0)
            _nextSquadPlan = TimeSpan.Zero;
    }

    private void UpdateSquadPlans(TimeSpan now)
    {
        if (now < _nextSquadPlan)
        {
            // A regroup may have started between periodic scans.
            foreach (var plan in _squadPlans.Values)
                if (plan.Phase == "withdraw" && now >= plan.Until)
                    _pendingSquadRefresh.Add(plan);
            if (_pendingSquadRefresh.Count == 0)
                return;

            // Coalesce a whole panel order or several casualties into one local
            // reassessment. Global membership, patrol and supply scans stay at 1 Hz.
            var pendingStart = Stopwatch.GetTimestamp();
            foreach (var pending in _pendingSquadRefresh)
                if (pending.Members.Count > 0)
                    RefreshSquadPlan(pending, now);
            _pendingSquadRefresh.Clear();
            _squadPlanMilliseconds = Stopwatch.GetElapsedTime(pendingStart).TotalMilliseconds;
            return;
        }
        _pendingSquadRefresh.Clear();
        _nextSquadPlan = now + TimeSpan.FromSeconds(1);
        var started = Stopwatch.GetTimestamp();
        foreach (var plan in _squadPlans.Values)
            plan.Members.Clear();
        var roots = new Dictionary<(MapId Map, int Squad), EntityUid>();
        var query = EntityQueryEnumerator<CMUExpeditionAgentComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var agent, out var transform))
        {
            if (agent.Squad == 0 || transform.MapUid == null)
                continue;
            if (agent.SquadRoot is { } previousRoot && !Exists(previousRoot))
                agent.SquadRoot = null;
            if (agent.SquadRoot == null)
            {
                var key = (transform.MapID, agent.Squad);
                if (!roots.TryGetValue(key, out var root))
                    roots[key] = root = uid;
                agent.SquadRoot = root;
            }
            if (!_squadPlans.TryGetValue(agent.SquadRoot.Value, out var plan))
                _squadPlans[agent.SquadRoot.Value] = plan = new SquadPlan();
            plan.Members.Add(uid);
        }
        foreach (var (root, plan) in _squadPlans.ToArray())
        {
            if (plan.Members.Count == 0)
            {
                _squadPlans.Remove(root);
                continue;
            }
            plan.Members.Sort((a, b) => a.CompareTo(b));
            RefreshSquadPlan(plan, now);
        }
        UpdateSquadOperations(now);
        _squadPlanMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    private void RefreshSquadPlan(SquadPlan plan, TimeSpan now)
    {
        if (plan.Leader is not { } current || !plan.Members.Contains(current) || !CanOrderSquadMember(current))
            plan.Leader = plan.Members.FirstOrDefault(member => CanOrderSquadMember(member) && !HasComp<CMUExpeditionMedicComponent>(member),
                plan.Members.FirstOrDefault(CanOrderSquadMember, plan.Members[0]));
        var leader = plan.Leader.Value;
        var anchor = Transform(leader).Coordinates;
        var local = plan.Members.Where(member => CanOrderSquadMember(member) && _transform.InRange(anchor, Transform(member).Coordinates, 22)).ToArray();
        foreach (var member in plan.Members)
        {
            var detached = Comp<CMUExpeditionAgentComponent>(member);
            if (detached.SquadPhase != "withdraw" || local.Contains(member) || !CanOrderSquadMember(member))
                continue;
            EndRegroup(member, detached);
            detached.SquadPhase = "holding";
            detached.SquadPhaseReason = "no-contact";
            detached.Duty = CMUSquadDuty.Reserve;
        }
        if (local.Length == 0)
        {
            plan.Phase = "no-active-members";
            plan.PhaseReason = "no-active-members";
            plan.PressureHandled = false;
            return;
        }
        var observers = local.Select(member => Comp<CMUExpeditionAgentComponent>(member)).ToArray();
        var contact = observers.Where(agent => agent.LastSeen is { } seen && now < agent.ForgetAt &&
            Exists(seen.EntityId) && Transform(seen.EntityId).MapID == Transform(leader).MapID).MaxBy(agent => agent.LastContact);
        plan.Contact = contact?.LastSeen;
        // Only the current nearby rush can trigger a squad emergency. Its evidence
        // must still be fresh when an incapacitated observer can no longer run Observe.
        var rushing = local.Where(member => Comp<CMUExpeditionAgentComponent>(member) is var observer &&
            observer.RushTarget is { } rush && observer.MeleeMemory.TryGetValue(rush, out var memory) && now < memory.Until).ToArray();
        var melee = rushing.Length > 0;
        plan.UrgentThreat = rushing
            .OrderBy(member => MeleeClearance(Comp<CMUExpeditionAgentComponent>(member), Transform(member).Coordinates))
            .Select(member => Comp<CMUExpeditionAgentComponent>(member).RushTarget).FirstOrDefault();
        var antiArmor = local.Any(member => Comp<CMUExpeditionAgentComponent>(member) is var observer &&
            now < observer.ForgetAt && PrioritizingVehicle(observer) && HasReadyRocket(member));
        var regroupReason = melee || antiArmor ? null : RegroupReason(plan, anchor, local, observers, now);
        var assault = observers.Any(agent => agent.AssaultDestination != null);
        var travelling = observers.Any(agent => agent.OrderedDestination != null || agent.TravelGoal != null);
        var (phase, reason) = melee ? ("anti-rush", "closing-melee-threat") :
            regroupReason != null ? ("withdraw", regroupReason) :
            contact == null ? assault ? ("assault-advance", "assault-objective") :
                travelling ? ("travelling", "moving-to-order") : ("holding", "no-contact") :
            antiArmor ? ("anti-armor", "vehicle-contact") :
            assault ? ("assault", "assault-contact") : ("fire-and-move", "engaging-contact");
        // Only a brief grace follows a close rush. Ordinary phases retain their
        // assignment, but a new assault or its completion takes effect immediately.
        var assaultChanged = phase is "assault" or "assault-advance" || plan.Phase is "assault" or "assault-advance";
        var changed = phase != plan.Phase && (now >= plan.Until || plan.Phase == "withdraw" || phase is "anti-rush" or "withdraw" ||
                plan.Phase != "anti-rush" &&
                (contact == null || assaultChanged || phase == "anti-armor" || plan.Phase is "holding" or "travelling" or "anti-armor"));
        if (changed)
        {
            plan.Phase = phase;
            plan.PhaseReason = reason;
            plan.Until = now + TimeSpan.FromSeconds(phase switch { "anti-rush" => 1.25, "withdraw" => 6, _ => 8 });
            plan.Rally = anchor;
            foreach (var member in plan.Members)
                Comp<CMUExpeditionAgentComponent>(member).DutyUntil = TimeSpan.Zero;
        }
        else if (phase == plan.Phase)
        {
            plan.PhaseReason = reason;
            if (phase == "anti-rush")
                plan.Until = now + TimeSpan.FromSeconds(1.25);
        }
        plan.Rally ??= anchor;
        var direction = contact?.LastSeen is { } seen
            ? _transform.ToMapCoordinates(seen).Position - _transform.GetWorldPosition(leader) : Vector2.UnitY;
        if (direction.LengthSquared() < .01f)
            direction = Vector2.UnitY;
        direction = Vector2.Normalize(direction);
        var side = new Vector2(-direction.Y, direction.X);
        // Freeze the rally on entry. With no observed bearing, close around
        // the leader instead of retreating in an arbitrary compass direction.
        if (changed && plan.Phase == "withdraw" && contact != null)
            plan.Rally = _transform.ToCoordinates(anchor.EntityId, _transform.ToMapCoordinates(anchor).Offset(-direction * 3));
        // A single soldier can receive Assault while the rest regroup.
        var assaultAdvancer = plan.Phase == "assault" || plan.Phase == "withdraw" && assault && contact != null
            ? SelectAssaultAdvancer(local, observers, now) : null;
        var advancing = local.Any(member => Comp<CMUExpeditionAgentComponent>(member) is { Duty: CMUSquadDuty.Advance } existing &&
            now < existing.DutyUntil && existing.LastDamage < existing.RetreatDamage && existing.RecoveryUntil <= now);
        for (var index = 0; index < local.Length; index++)
        {
            var member = local[index];
            var agent = observers[index];
            var overrideWithdrawal = plan.Phase == "withdraw" && agent.AssaultDestination != null;
            var memberPhase = overrideWithdrawal ? contact == null ? "assault-advance" : "assault" : plan.Phase;
            if (agent.SquadPhase != memberPhase)
            {
                if (agent.SquadPhase == "withdraw")
                    EndRegroup(member, agent);
                agent.DutyUntil = TimeSpan.Zero;
                agent.NextDutyMove = TimeSpan.Zero;
                RequestThink(agent, now);
            }
            agent.SquadPhase = memberPhase;
            agent.SquadPhaseReason = overrideWithdrawal ? contact == null ? "assault-objective" : "assault-contact" : plan.PhaseReason;
            var advanceChanged = memberPhase == "assault" && (member == assaultAdvancer) != (agent.Duty == CMUSquadDuty.Advance);
            if (advanceChanged)
                RequestThink(agent, now);
            var recovering = agent.RecoveryUntil > now || agent.LastDamage >= agent.RetreatDamage;
            if (!advanceChanged && now < agent.DutyUntil && recovering == (agent.Duty == CMUSquadDuty.Recover))
            {
                advancing |= agent.Duty == CMUSquadDuty.Advance;
                continue;
            }
            var duty = member == assaultAdvancer ? CMUSquadDuty.Advance :
                recovering ? CMUSquadDuty.Recover :
                HasComp<CMUExpeditionMedicComponent>(member) ? CMUSquadDuty.Medic :
                agent.AntiVehicle && plan.Phase == "anti-armor" ? CMUSquadDuty.AntiArmor :
                index == local.Length - 1 && local.Length > 3 ? CMUSquadDuty.RearGuard :
                !advancing && plan.Phase == "fire-and-move" && agent.CombatRole is not (CMUExpeditionCombatRole.Support or CMUExpeditionCombatRole.Marksman)
                    ? CMUSquadDuty.Advance : CMUSquadDuty.Overwatch;
            advancing |= duty == CMUSquadDuty.Advance;
            agent.Duty = duty;
            agent.DutyUntil = now + TimeSpan.FromSeconds(6);
            var fallingBack = memberPhase == "withdraw";
            var origin = fallingBack && plan.Rally is { } rally && Exists(rally.EntityId) ? rally : anchor;
            var offset = fallingBack
                ? side * ((index % 3 - 1) * 1.6f) - direction * (index / 3 * 1.6f)
                : side * ((index - (local.Length - 1) * .5f) * 2.2f) -
                    direction * (duty is CMUSquadDuty.Medic or CMUSquadDuty.Recover or CMUSquadDuty.RearGuard ? 3 : memberPhase == "anti-rush" ? 2 : 0);
            var world = _transform.ToMapCoordinates(origin).Offset(offset);
            var point = _transform.ToCoordinates(anchor.EntityId, world);
            var rear = fallingBack ? origin : _transform.ToCoordinates(anchor.EntityId,
                _transform.ToMapCoordinates(anchor).Offset(-direction * (1 + index * 1.1f)));
            agent.DutyPoint = null;
            // A broad firing line may fall inside corridor walls. Fall back to staggered
            // depth and nearby live ground instead of losing the defensive assignment.
            foreach (var candidate in NearbySquadPositions(point, 1).Concat(NearbySquadPositions(rear, 2)))
            {
                if (!TrySquadCoordinates(candidate, out var usable) || !ValidOrderPoint(member, usable) ||
                    KnownDangerCost(agent, usable) > 5 || Reserved(member, usable) ||
                    fallingBack && (GrenadeDanger(usable) || !KnownDangerPassage(member, agent, Transform(member).Coordinates, usable)) ||
                    local.Any(other => other != member && Comp<CMUExpeditionAgentComponent>(other).DutyPoint is { } assigned &&
                        _transform.InRange(assigned, usable, 1.3f)))
                    continue;
                agent.DutyPoint = usable;
                break;
            }
        }
        foreach (var source in plan.Supplies.Where(pair => pair.Value.Until <= now || !Exists(pair.Key)).Select(pair => pair.Key).ToArray())
            plan.Supplies.Remove(source);
        if (plan.Runner is { } runner && (!plan.Members.Contains(runner) ||
            Comp<CMUExpeditionAgentComponent>(runner) is { SupplySource: null, DeliveryRecipient: null }))
            plan.Runner = null;
    }

    private SquadPlan? PlanFor(CMUExpeditionAgentComponent agent) =>
        agent.SquadRoot is { } root && _squadPlans.TryGetValue(root, out var plan) ? plan : null;

    private string? RegroupReason(SquadPlan plan, EntityCoordinates anchor, EntityUid[] local,
        CMUExpeditionAgentComponent[] observers, TimeSpan now)
    {
        var casualties = plan.Members.Count(member =>
            Comp<CMUExpeditionAgentComponent>(member).CasualtyPressureUntil > now &&
            !_mobs.IsAlive(member) && _transform.InRange(anchor, Transform(member).Coordinates, 22));
        var low = 0;
        // Count a wounded, empty rifleman once. Hand utility isn't ammunition loss.
        for (var i = 0; i < local.Length; i++)
        {
            var observer = observers[i];
            if (observer.LastDamage >= observer.RetreatDamage || observer.RecoveryUntil > now ||
                observer.Stress > .85f && observer.Courage < .6f)
                casualties++;
            else if ((!_guns.TryGetGun(local[i], out var gun) || WeaponAmmo(gun) == 0) && !HasUsableCarriedAmmo(local[i]))
                low++;
        }
        if (casualties + low < Math.Max(2, local.Length / 2))
        {
            plan.PressureHandled = false;
            return null;
        }

        // One regroup per pressure episode. Neither a body nor an empty gun
        // can restart the same fallback after arrival or the hard deadline.
        var handled = plan.PressureHandled;
        plan.PressureHandled = true;
        if (observers.All(a => a.AssaultDestination != null || a.HoldPosition) ||
            (plan.Phase == "withdraw" ? now >= plan.Until || Regrouped(local) : handled))
            return null;
        return casualties > 0 ? "casualty-withdrawal" : "ammunition-withdrawal";
    }

    private EntityUid? SelectAssaultAdvancer(EntityUid[] local, CMUExpeditionAgentComponent[] observers, TimeSpan now) =>
        Enumerable.Range(0, local.Length)
            .Where(i => CanTakeAssaultBound(local[i], observers[i], now))
            .OrderByDescending(i => observers[i].AssaultBoundDestination != null)
            .ThenBy(i => observers[i].AssaultObjectiveSecured)
            .ThenBy(i => observers[i].CombatRole is
                CMUExpeditionCombatRole.Support or CMUExpeditionCombatRole.Marksman or CMUExpeditionCombatRole.Medic)
            .ThenBy(i => observers[i].AssaultBoundsCompleted)
            .ThenBy(i => observers[i].AssaultNextBound)
            .Select(i => (EntityUid?) local[i]).FirstOrDefault();

    private bool Regrouped(EntityUid[] local)
    {
        foreach (var member in local)
        {
            var agent = Comp<CMUExpeditionAgentComponent>(member);
            if (!agent.HoldPosition && agent.AssaultDestination == null && agent.SquadPhase == "withdraw" &&
                agent.DutyPoint is { } point && Exists(point.EntityId) &&
                !_transform.InRange(Transform(member).Coordinates, point, 1.1f))
                return false;
        }
        return true;
    }

    private void EndRegroup(EntityUid uid, CMUExpeditionAgentComponent agent)
    {
        // A hazard escape, medical action or a new order can own movement by now.
        if (agent.DutyPoint is { } point && agent.CoverDestination == point &&
            agent.State == CMUExpeditionAgentState.Reposition)
        {
            ReleaseManeuver(uid, agent);
            ClearCover(agent);
            _steering.Unregister(uid);
            agent.State = CMUExpeditionAgentState.Guard;
        }
        agent.DutyPoint = null;
        agent.DutyUntil = TimeSpan.Zero;
        RequestThink(agent, _timing.CurTime);
    }

    private void RemoveFromSquadPlan(Entity<CMUExpeditionAgentComponent> ent)
    {
        if (PlanFor(ent.Comp) is not { } plan)
            return;

        // Other members continue using the cached plan until its next one-second refresh.
        plan.Members.Remove(ent.Owner);
        if (plan.Leader == ent.Owner)
            plan.Leader = null;
        if (plan.Runner == ent.Owner)
            plan.Runner = null;
    }

    private bool WaitAtRally(EntityUid uid, CMUExpeditionAgentComponent agent)
    {
        if (agent.SquadPhase != "withdraw" || agent.AssaultDestination != null || agent.HoldPosition ||
            agent.Target != null || agent.LastDamage >= agent.HealDamage ||
            agent.DutyPoint is not { } rally || !Exists(rally.EntityId) ||
            !_transform.InRange(Transform(uid).Coordinates, rally, 1.1f))
            return false;
        _steering.Unregister(uid);
        if (agent.DecisionReason != "at-rally")
            RequestSquadRefresh(agent);
        agent.State = CMUExpeditionAgentState.Watch;
        Decision(agent, "regroup", "at-rally");
        return true;
    }

    private bool FollowSquadDuty(EntityUid uid, CMUExpeditionAgentComponent agent, TimeSpan now)
    {
        if (agent.HoldPosition || agent.Action != null || agent.PendingWeapon != null || agent.Treatment != null ||
            agent.TreatmentMedicine != null || agent.FlareItem != null ||
            agent.RushTarget != null || CommittedMovement(agent) || HasCoverCommitment(uid, agent, now) ||
            !OptionalDecisionReady(agent) || agent.DutyPoint is not { } point || !Exists(point.EntityId) ||
            agent.Home is not { } home || !_transform.InRange(home, point, agent.LeashRange) ||
            agent.AssaultDestination != null && (agent.SquadPhase == "withdraw" ||
                agent.Duty == CMUSquadDuty.Recover && agent.Target == null))
            return false;
        var regroup = agent.SquadPhase == "withdraw";
        var start = Transform(uid).Coordinates;
        if (_transform.InRange(start, point, 1.1f))
            return regroup && WaitAtRally(uid, agent);
        // A plan can request movement, never invent visibility or authorize an unsafe shot.
        var reposition = agent.SquadPhase is "anti-rush" or "withdraw" || agent.Duty == CMUSquadDuty.Recover ||
            agent.Duty == CMUSquadDuty.Medic && agent.Target != null;
        if (!reposition || !regroup && agent.Target == null && agent.RecoveryUntil <= now || now < agent.NextDutyMove)
            return false;
        agent.NextDutyMove = now + TimeSpan.FromSeconds(regroup ? 0.5 : 4);
        if (!ValidOrderPoint(uid, point) || Reserved(uid, point) || GrenadeDanger(point) ||
            !TraversablePassage(uid, start, point) || !KnownDangerPassage(uid, agent, start, point) ||
            ExposureScore(uid, agent, point) > ExposureScore(uid, agent, start) ||
            !TryReserveManeuver(uid, agent, now, point))
            return false;
        if (!BeginMove(uid, agent, point, CMUExpeditionAgentState.Reposition, now))
        {
            ReleaseManeuver(uid, agent);
            return false;
        }
        if (regroup)
        {
            agent.OrderRoute.Clear();
            Decision(agent, "regroup", "moving-to-rally");
        }
        else
            Decision(agent, "squad-move", agent.SquadPhase, 1);
        return true;
    }
}
