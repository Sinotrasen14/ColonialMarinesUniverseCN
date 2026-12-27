using System.Linq;
using System.Numerics;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.DoAfter;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Server.CMU14.Xenomorphs.Runner;

[RegisterComponent]
public sealed partial class CMUHiveRoutesComponent : Component
{
    public readonly Dictionary<(EntityUid Grid, Vector2i Tile), TimeSpan> Failures = new();
}

public sealed partial class CMUCasteCoordinationComponent
{
    public TimeSpan NextDetour, DetourUntil, MovedAt;
    public TimeSpan CheckExit, YieldUntil;
    public EntityCoordinates? AdvanceFrom;
}

public sealed partial class CMURunnerCombatSystem
{
    private CMUHiveRoutesComponent? Reports(EntityUid uid) =>
        _coordinationHive.GetHive(uid) is {} hive ? CompOrNull<CMUHiveRoutesComponent>(hive.Owner) : null;

    // Report only the obstructed stride. A failed long path does not mean
    // the destination itself is impassable to the rest of the hive.
    internal void ReportFailure(EntityUid uid, EntityCoordinates here, EntityCoordinates step, TimeSpan now)
    {
        if (here.EntityId != step.EntityId || _coordinationHive.GetHive(uid) is not {} hive) return;
        var delta = step.Position - here.Position;
        var cell = (here.Position + (delta.LengthSquared() > 1 ? Bearing(delta) : delta)).Floored();
        if (cell == here.Position.Floored()) return;
        var failures = EnsureComp<CMUHiveRoutesComponent>(hive.Owner).Failures;
        if (failures.Count >= 128)
            failures.Remove(failures.MinBy(pair => pair.Value).Key);
        failures[(here.EntityId, cell)] = now + TimeSpan.FromSeconds(6);
        if (TryComp<CMUXenoMarchComponent>(uid, out var march))
        {
            march.NextRoute = march.Check = default;
            march.RallyPost = null;
        }
        if (TryComp<CMUAdminXenoComponent>(uid, out var member))
            _packs.RequestPackUpdate(member.Pack);
    }

    // Only the outgoing fighter requests space. Two approaching fighters
    // must not repeatedly yield to each other at a doorway.
    internal void ClearExitLane(EntityUid uid, CMUCasteCoordinationComponent a,
        EntityCoordinates here, EntityCoordinates next, TimeSpan now)
    {
        if (now < a.CheckExit || here.EntityId != next.EntityId) return;
        a.CheckExit = now + TimeSpan.FromSeconds(.2);
        var forward = Bearing(next.Position - here.Position);
        var side = new Vector2(-forward.Y, forward.X);
        foreach (var ally in _lookup.GetEntitiesInRange<CMUCasteCoordinationComponent>(_xform.ToMapCoordinates(here), 2.6f))
        {
            var id = ally.Owner;
            var mate = ally.Comp;
            if (id == uid || mate.Withdrawing || mate.Guarding != null || mate.BracedForBattery ||
                mate.Bombarding || mate.YieldUntil > now || !_mob.IsAlive(id) ||
                HasComp<Robust.Shared.Player.ActorComponent>(id) || HasComp<ActiveDoAfterComponent>(id) ||
                HasComp<StunnedComponent>(id) || HasComp<XenoLeapingComponent>(id) ||
                HasComp<XenoActiveLungeComponent>(id) || HasComp<XenoRestingComponent>(id) ||
                !_coordinationHive.FromSameHive(uid, id) || !TryComp<CMURunnerCombatComponent>(id, out var brain) ||
                brain.Disengaging || brain.EscapePoint != null || brain.Target is {} enemy &&
                !TerminatingOrDeleted(enemy) && _xform.GetMapCoordinates(id).InRange(_xform.GetMapCoordinates(enemy), 1.7f))
                continue;

            var at = _xform.GetMoverCoordinates(id);
            var delta = at.Position - here.Position;
            var across = Vector2.Dot(side, delta);
            if (at.EntityId != here.EntityId || Math.Abs(across) >= .85f ||
                Vector2.Dot(forward, delta) is < 0 or > 2.3f) continue;
            var (layer, mask) = _physics.GetHardCollision(id);
            var posts = NearbyPosts(id, at);
            var best = float.MaxValue;
            EntityCoordinates? shoulder = null;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var step = at.Offset(side * (sign * 1.25f - across));
                var cost = Crowding(posts, step.Position) + Vector2.Distance(at.Position, step.Position);
                if (cost >= best || !ClearReturnStep(id, at, step, layer, mask)) continue;
                if (mate.RecoveryThreat is {} gun && now - gun.Time < TimeSpan.FromSeconds(3) &&
                    HasBallisticCover(gun.At, _xform.ToMapCoordinates(at)) &&
                    !HasBallisticCover(gun.At, _xform.ToMapCoordinates(step))) continue;
                best = cost;
                shoulder = step;
            }
            if (shoulder is not {} open) continue;
            mate.YieldUntil = now + TimeSpan.FromSeconds(.35);
            brain.PlanReason = "Step aside for a withdrawing hive mate";
            Move(id, open, .15f, immediate: true);
            break;
        }
    }

    private bool RecoverAdvance(EntityUid uid, CMURunnerCombatComponent brain, CMUCasteCoordinationComponent a, TimeSpan now)
    {
        if (a.Withdrawing || brain.Target != null || brain.EscapePoint != null ||
            brain.Decision is not (RunnerDecision.AdvancingTogether or RunnerDecision.PushingWeeds) ||
            !TryComp<NPCSteeringComponent>(uid, out var nav) ||
            HasComp<ActiveDoAfterComponent>(uid) || HasComp<StunnedComponent>(uid) ||
            HasComp<XenoLeapingComponent>(uid) || HasComp<XenoActiveLungeComponent>(uid) ||
            HasComp<XenoRestingComponent>(uid))
        {
            a.AdvanceFrom = null;
            a.DetourUntil = default;
            return false;
        }
        if (now < a.DetourUntil && nav.Status == SteeringStatus.Moving && !brain.TookHit) return true;
        var here = _xform.GetMoverCoordinates(uid);
        var goal = nav.Coordinates;
        if (goal.EntityId != here.EntityId || now < a.NextDetour) return false;
        if (a.AdvanceFrom is not {} last || last.EntityId != here.EntityId ||
            Vector2.DistanceSquared(last.Position, here.Position) > .16f)
        {
            a.AdvanceFrom = here;
            a.MovedAt = now;
        }
        var delta = goal.Position - here.Position;
        if (delta.Length() <= nav.Range + .15f || nav.Status != SteeringStatus.NoPath &&
            (nav.Status != SteeringStatus.Moving || now - a.MovedAt < TimeSpan.FromSeconds(1))) return false;

        a.MovedAt = now;
        a.NextDetour = now + TimeSpan.FromSeconds(.8);
        ReportFailure(uid, here, goal, now);
        var direction = Bearing(delta);
        var side = new Vector2(-direction.Y, direction.X);
        var (layer, mask) = _physics.GetHardCollision(uid);
        var posts = NearbyPosts(uid, here);
        var memory = Reports(uid);
        var best = float.MaxValue;
        EntityCoordinates? avoid = null;
        for (var i = 0; i < 6; i++)
        {
            var step = here.Offset(side * (i % 2 == 0 ? 1 : -1) + direction * (1 - i / 2));
            if (memory?.Failures.GetValueOrDefault((step.EntityId, step.Position.Floored())) > now ||
                !ClearReturnStep(uid, here, step, layer, mask)) continue;
            var score = Crowding(posts, step.Position) + Vector2.Distance(goal.Position, step.Position);
            if (score >= best) continue;
            best = score;
            avoid = step;
        }
        _steering.Unregister(uid);
        if (avoid is not {} alternate) return false;
        a.DetourUntil = now + TimeSpan.FromSeconds(.35);
        brain.PlanReason = "Step around a blocked approach and request a new route";
        Move(uid, alternate, .2f, immediate: true);
        return true;
    }
}
