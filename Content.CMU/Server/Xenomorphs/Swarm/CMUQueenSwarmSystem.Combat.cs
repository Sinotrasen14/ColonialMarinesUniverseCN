using System.Numerics;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared._RMC14.Entrenching;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private void InitializeCombat()
    {
        SubscribeLocalEvent<CMUSwarmLesserComponent, MeleeHitEvent>(OnLesserMeleeHit);
    }

    private void OnLesserMeleeHit(Entity<CMUSwarmLesserComponent> ent, ref MeleeHitEvent args)
    {
        // A facehugger may attach after the swarm selected this target but before its attack lands.
        foreach (var target in args.HitEntities)
        {
            if (!IsProtectedCapture(target))
                continue;

            args.Handled = true;
            return;
        }
    }

    private EntityUid? SelectEnemy(EntityUid member, Dictionary<EntityUid, TimeSpan> sightings, Dictionary<EntityUid, int> assigned,
        CMUSwarmAgentComponent agent, EntityUid anchor, float leash)
    {
        EntityUid? target = null;
        var bestScore = float.MaxValue;
        foreach (var hostile in sightings.Keys)
        {
            if (!Transform(member).Coordinates.TryDistance(EntityManager, _transform, Transform(hostile).Coordinates, out var distance))
                continue;
            if (distance > leash || agent.Aggression == CMUSwarmAggression.Defensive && distance > 3 ||
                !Within(anchor, hostile, leash) && agent.Order is not { Hunt: true } && // CNCMU
                agent.Order?.Kind != CMUSwarmOrderKind.Idle)
                continue;
            if (agent.Order?.Kind == CMUSwarmOrderKind.Idle && agent.Home is { } home && !Reached(hostile, home, leash))
                continue;
            // Each committed lesser makes another nearby enemy more attractive,
            // while distance still discourages running past a much closer threat.
            var score = distance + assigned.GetValueOrDefault(hostile) * 3f;
            if (score >= bestScore)
                continue;
            target = hostile;
            bestScore = score;
        }
        return target;
    }

    private void ApproachPrey(EntityUid member, EntityUid target, int slot)
    {
        // Keep the moving target as a pathfinding goal until close enough to
        // surround it. Anchor the final offset to the floor so turning in place
        // cannot spin the entire swarm around the victim.
        var center = _transform.GetMoverCoordinates(target);
        if (Reached(member, center, 3f))
        {
            // Six more places per ring keeps the gap between neighbours
            // roughly constant. The inner three rings are within claw reach.
            var ring = 1;
            while (slot >= 6 * ring)
            {
                slot -= 6 * ring;
                ring++;
            }

            var radius = ring * 0.45f;
            var angle = MathF.Tau * (slot + (ring % 2) * 0.5f) / (6 * ring);
            var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            var position = new EntityCoordinates(center.EntityId, center.Position + offset);
            if (HasFloor(position) && _interaction.InRangeUnobstructed(
                    _transform.ToMapCoordinates(center), _transform.ToMapCoordinates(position), radius + 0.05f))
            {
                MoveTo(member, position, 0.08f, group: true, contact: true);
                return;
            }
        }

        MoveTo(member, new EntityCoordinates(target, Vector2.Zero), 0.2f, group: true);
    }

    private EntityUid? BlockingBarricade(EntityUid member, EntityUid enemy)
    {
        var from = _transform.GetMapCoordinates(member);
        var to = _transform.GetMapCoordinates(enemy);
        var delta = to.Position - from.Position;
        if (from.MapId != to.MapId || delta.LengthSquared() < 0.01f)
            return null;
        var ray = new CollisionRay(from.Position, Vector2.Normalize(delta),
            (int) (CollisionGroup.Impassable | CollisionGroup.InteractImpassable | CollisionGroup.BarricadeImpassable));
        // Only breach an obstruction immediately ahead on the way to an enemy.
        // A wall in front must prevent selecting a barricade behind it.
        foreach (var hit in _physics.IntersectRayWithPredicate(from.MapId, ray, Math.Min(delta.Length(), 2f),
                     obstacle => obstacle == member || obstacle == enemy, returnOnFirstHit: true))
        {
            return HasComp<BarricadeComponent>(hit.HitEntity) && Transform(hit.HitEntity).Anchored
                ? hit.HitEntity
                : null;
        }
        return null;
    }
}
