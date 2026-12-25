using System.Numerics;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>TGMC-style resin turrets: spit at the nearest standing enemy in sight, like RMC's acid pillar targets.</summary>
public sealed class CMUHiveTurretSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedGunSystem _gun = default!;

    private static readonly TimeSpan IdleCheck = TimeSpan.FromSeconds(0.5);
    private readonly HashSet<Entity<MobStateComponent>> _candidates = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<CMUHiveTurretComponent, HiveMemberComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var turret, out _, out var xform))
        {
            if (_timing.CurTime < turret.NextFire)
                continue;

            if (FindTarget(uid, turret, xform) is not { } target)
            {
                turret.NextFire = _timing.CurTime + IdleCheck;
                continue;
            }

            turret.NextFire = _timing.CurTime + turret.FireDelay;
            var from = _transform.GetMapCoordinates(uid, xform);
            var direction = _transform.GetMapCoordinates(target).Position - from.Position;
            var projectile = Spawn(turret.Projectile, from);
            _hive.SetSameHive(uid, projectile);
            _gun.ShootProjectile(projectile, direction, Vector2.Zero, uid, uid, turret.Speed);
        }
    }

    private EntityUid? FindTarget(EntityUid turret, CMUHiveTurretComponent comp, TransformComponent xform)
    {
        _candidates.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, comp.Range, _candidates, LookupFlags.Uncontained);
        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        var origin = _transform.GetWorldPosition(xform);
        foreach (var candidate in _candidates)
        {
            if (_mobState.IsIncapacitated(candidate) || _standing.IsDown(candidate.Owner) ||
                HasComp<StunnedComponent>(candidate) || HasComp<XenoNestedComponent>(candidate) ||
                _hive.FromSameHiveOrAlly(turret, candidate.Owner))
                continue;

            var distance = (_transform.GetWorldPosition(candidate) - origin).LengthSquared();
            if (distance >= bestDistance || !_interaction.InRangeUnobstructed(turret, candidate.Owner, comp.Range + 0.5f))
                continue;

            best = candidate;
            bestDistance = distance;
        }

        return best;
    }
}
