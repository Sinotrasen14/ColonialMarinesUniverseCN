using System.Numerics;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed partial class CMURunnerCombatSystem
{
    // Reserve a side of a moving victim only after a melee decision. A missed
    // review expires naturally when the owner retreats, switches targets or dies.
    private bool TrySurround(EntityUid uid, CMURunnerCombatComponent brain, EntityUid target,
        Vector2 velocity, float reach)
    {
        var now = _time.CurTime;
        if (brain.Target != target || brain.Disengaging || brain.EscapePoint != null ||
            HasComp<ActiveDoAfterComponent>(uid) || HasComp<XenoLeapingComponent>(uid) ||
            HasComp<XenoActiveLungeComponent>(uid) || !_mob.IsAlive(target) ||
            TryComp<CMUCasteCoordinationComponent>(uid, out var member) &&
            (member.Withdrawing || member.Guarding != null || member.BatteryDuty || member.Bombarding))
            return false;

        var here = _xform.GetMapCoordinates(uid);
        var center = _xform.GetMapCoordinates(target);
        if (!here.InRange(center, 7) || Transform(uid).GridUid is not {} grid ||
            Transform(target).GridUid != grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        // Tackle and tail chains can think every tick. Don't repeat the nearby
        // search and shape casts if we are already following this short step.
        if (brain.SurroundTarget == target && now < brain.SurroundReview &&
            TryComp<NPCSteeringComponent>(uid, out var steering) &&
            steering.Status == SteeringStatus.Moving && steering.Coordinates == brain.SurroundStep)
            return true;

        Span<Vector2> claims = stackalloc Vector2[24];
        Span<Vector2> exits = stackalloc Vector2[24];
        var occupied = 0;
        var count = 0;
        var shared = false;
        foreach (var other in _lookup.GetEntitiesInRange<CMURunnerCombatComponent>(center, 7))
        {
            var ally = other.Comp;
            if (other.Owner == uid || !_mob.IsAlive(other.Owner) || HasComp<ActorComponent>(other.Owner) ||
                !_coordinationHive.FromSameHive(uid, other.Owner) || Transform(other.Owner).GridUid != grid)
                continue;
            if (TryComp<CMUCasteCoordinationComponent>(other.Owner, out var partner) && partner.Withdrawing)
            {
                if (occupied == exits.Length) continue;
                exits[occupied++] = _xform.GetWorldPosition(other.Owner) - center.Position;
                if (partner.ReturnRoute is {} route)
                    for (var j = route.Next; j < Math.Min(route.Next + 3, route.Steps.Count) && occupied < exits.Length; j++)
                        exits[occupied++] = _xform.ToMapCoordinates(route.Steps[j]).Position - center.Position;
                continue;
            }
            if (ally.Target != target || ally.Disengaging || ally.EscapePoint != null) continue;
            var held = ally.SurroundTarget == target && now < ally.SurroundUntil;
            var offset = held ? ally.SurroundOffset : _xform.GetWorldPosition(other.Owner) - center.Position;
            if (!held && offset.LengthSquared() > 4 &&
                TryComp<CMUCasteCombatComponent>(other.Owner, out var kit) && kit.FiringDistance > 0 && !kit.PressMelee)
                continue;
            shared = true;
            if (held || offset.LengthSquared() <= 4)
                claims[count++] = offset;
            if (count == claims.Length) break;
        }
        if (!shared && occupied == 0 || !_interaction.InRangeUnobstructed(uid, target, 7))
        {
            brain.SurroundTarget = null;
            return false;
        }

        var from = here.Position - center.Position;
        var gap = from.Length();
        var speed = Math.Max(1, Comp<MovementSpeedModifierComponent>(uid).CurrentSprintSpeed);
        var lead = velocity * Math.Clamp((gap - reach) / speed, .08f, .25f);
        if (lead.LengthSquared() > .36f) lead = Bearing(lead) * .6f;
        var size = CompOrNull<RMCSizeComponent>(uid)?.Size;
        var radius = Math.Clamp(reach - .25f, .4f, size == RMCSizes.Big ? 1.35f : 1.15f);
        var keep = brain.SurroundTarget == target && now < brain.SurroundUntil;
        var facing = Bearing(velocity);
        var nav = CompOrNull<CMUPackTerrainComponent>(grid);
        var start = _xform.ToCoordinates(grid, here);
        // Rank cheap geometry first. Only sweep a few of the most promising
        // approaches even when the target stands inside an obstructed room.
        const int sectors = 16;
        Span<float> scores = stackalloc float[sectors];
        Span<Vector2> offsets = stackalloc Vector2[sectors];
        for (var i = 0; i < sectors; i++)
        {
            var angle = MathF.Tau * i / sectors;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var offset = direction * radius;
            offsets[i] = offset;
            var clearance = 2 * radius;
            foreach (var taken in claims[..count])
                clearance = Math.Min(clearance, Vector2.Distance(taken, offset));

            // The first pursuer closes directly. Subsequent ones fill the
            // widest free angle, with faster castes favouring the cut-off.
            var score = Vector2.Distance(from, offset + lead) - 2.3f * clearance;
            score += Math.Max(0, (size == RMCSizes.Big ? 1.05f : .8f) - clearance) * 6;
            if (keep) score += 1.4f * Vector2.Distance(offset, brain.SurroundOffset);
            if (count > 0 && velocity.LengthSquared() > .5f)
                score -= Math.Clamp(speed * .15f, .4f, 1.3f) * Vector2.Dot(facing, direction);
            if (brain.SupportingMarine != null && CoverAt(brain.SupportPosition, center.Offset(offset + lead)) < 3)
                score += 5;
            score += ExitLaneCost(from, offset + lead, exits[..occupied]);
            scores[i] = score;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var pick = 0;
            for (var i = 1; i < sectors; i++)
                if (scores[i] < scores[pick]) pick = i;
            scores[pick] = float.PositiveInfinity;
            var offset = offsets[pick];
            var point = center.Offset(offset + lead);
            if (!ClearStep(point) || !_interaction.InRangeUnobstructed(point, center, radius + .65f,
                    predicate: e => e == uid || e == target))
                continue;

            // Peel around the victim's shoulder on the way to the far side.
            // A straight line to an opposite slot would still run through the stack.
            var forward = Bearing(from);
            if (gap > radius && Vector2.Dot(forward, offset) < -.25f)
            {
                var side = new Vector2(-forward.Y, forward.X);
                if (Vector2.Dot(side, offset) < 0) side = -side;
                // The cut-off has to pass outside the near flanker, who is
                // already running to the shoulder. Split before reaching it.
                var width = Math.Clamp((gap - radius) * .6f, 0, 1.2f);
                var shoulder = center.Offset(lead + side * (radius + width) + forward * (width * .75f));
                if (ExitLaneCost(from, shoulder.Position - center.Position, exits[..occupied]) < 3 &&
                    ClearStep(shoulder) && (brain.SupportingMarine == null ||
                    CoverAt(brain.SupportPosition, shoulder) >= CoverAt(brain.SupportPosition, point)))
                    point = shoulder;
            }
            brain.SurroundTarget = target;
            brain.SurroundOffset = offset;
            brain.SurroundUntil = now + TimeSpan.FromSeconds(.35);
            var goal = _xform.ToCoordinates(grid, point);
            brain.SurroundStep = goal;
            brain.SurroundReview = now + TimeSpan.FromMilliseconds(80);
            Move(uid, goal, .1f, immediate: true);
            return true;
        }
        // In a doorway keep the original approach available.
        brain.SurroundTarget = null;
        return false;

        bool ClearStep(MapCoordinates destination)
        {
            var delta = _xform.ToCoordinates(grid, destination).Position - start.Position;
            var steps = Math.Max(1, (int)MathF.Ceiling(delta.Length() * 3));
            for (var step = 1; step <= steps; step++)
            {
                var cell = (start.Position + delta * (step / (float)steps)).Floored();
                if (!_exitMaps.TryGetTileRef(grid, map, cell, out var tile) || tile.Tile.IsEmpty ||
                    nav?.Lava.Contains(cell) == true || nav?.DeniedUntil.GetValueOrDefault(cell) > now)
                    return false;
            }
            return _steering.CanMoveStraightTo(uid, destination);
        }
    }

    // Penalize cutting across an outgoing fighter, even if the final
    // melee slot is free. Keep a single-file passage usable.
    internal static float ExitLaneCost(Vector2 from, Vector2 to, ReadOnlySpan<Vector2> exits)
    {
        var delta = to - from;
        var length = Math.Max(.001f, delta.LengthSquared());
        var cost = 0f;
        foreach (var point in exits)
        {
            var t = Math.Clamp(Vector2.Dot(point - from, delta) / length, 0, 1);
            var clearance = Vector2.Distance(point, from + t * delta);
            if (t > 0) cost = Math.Max(cost, (1.15f - clearance) * 9);
        }
        return cost;
    }
}
