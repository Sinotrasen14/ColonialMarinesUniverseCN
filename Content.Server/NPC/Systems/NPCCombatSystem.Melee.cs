using System.Linq;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared.CombatMode;
using Content.Shared._RMC14.Barricade;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCCombatSystem
{
    private const float TargetMeleeLostRange = 14f;

    private void InitializeMelee()
    {
        SubscribeLocalEvent<NPCMeleeCombatComponent, ComponentStartup>(OnMeleeStartup);
        SubscribeLocalEvent<NPCMeleeCombatComponent, ComponentShutdown>(OnMeleeShutdown);
    }

    // CMU14: private void OnMeleeShutdown(EntityUid uid, NPCMeleeCombatComponent component, ComponentShutdown args)
    private void OnMeleeShutdown(EntityUid uid, NPCMeleeCombatComponent component, ref ComponentShutdown args)
    {
        if (TryComp<CombatModeComponent>(uid, out var combatMode))
        {
            _combat.SetInCombatMode(uid, false, combatMode);
        }

        _steering.Unregister(uid);
    }

    private void OnMeleeStartup(EntityUid uid, NPCMeleeCombatComponent component, ComponentStartup args)
    {
        if (TryComp<CombatModeComponent>(uid, out var combatMode))
        {
            _combat.SetInCombatMode(uid, true, combatMode);
        }
    }

    private void UpdateMelee(float frameTime)
    {
        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<NPCMeleeCombatComponent, ActiveNPCComponent>();

        while (query.MoveNext(out var uid, out var comp, out _))
        {
            if (!_combatQuery.TryGetComponent(uid, out var combat) || !combat.IsInCombatMode)
            {
                RemComp<NPCMeleeCombatComponent>(uid);
                continue;
            }

            Attack(uid, comp, curTime);
        }
    }

    private void Attack(EntityUid uid, NPCMeleeCombatComponent component, TimeSpan curTime)
    {
        component.Status = CombatStatus.Normal;

        if (!_melee.TryGetWeapon(uid, out var weaponUid, out var weapon))
        {
            component.Status = CombatStatus.NoWeapon;
            return;
        }

        if (!TryComp(uid, out TransformComponent? xform) ||
            !TryComp(component.Target, out TransformComponent? targetXform))
        {
            component.Status = CombatStatus.TargetUnreachable;
            return;
        }

        if (!xform.Coordinates.TryDistance(EntityManager, targetXform.Coordinates, out var distance))
        {
            component.Status = CombatStatus.TargetUnreachable;
            return;
        }

        if (distance > TargetMeleeLostRange)
        {
            component.Status = CombatStatus.TargetUnreachable;
            return;
        }

        if (TryComp<NPCSteeringComponent>(uid, out var steering) &&
            steering.Status == SteeringStatus.NoPath &&
            // CMU14: a swarm member that cannot reach its place around the target still claws at who is next to it.
            (!component.ExternalSteering || distance > _rmcMeleeWeapon.GetUserLightAttackRange(uid, component.Target, weapon)))
        {
            component.Status = CombatStatus.TargetUnreachable;
            return;
        }

        // TODO: When I get parallel operators move this as NPC combat shouldn't be handling this.
        // CMU14: _steering.Register(uid, new EntityCoordinates(component.Target, Vector2.Zero), steering);
        if (!component.ExternalSteering)
            _steering.Register(uid, new EntityCoordinates(component.Target, Vector2.Zero), steering);

        if (distance > _rmcMeleeWeapon.GetUserLightAttackRange(uid, component.Target, weapon))
        {
            component.Status = CombatStatus.TargetOutOfRange;
            return;
        }

        if (weapon.NextAttack > curTime || !Enabled)
            return;

        // CMU14: a swing through a wall, a window or a closed door always misses, and still costs the cooldown.
        if (component.ExternalSteering && !_interaction.InRangeUnobstructed(uid, component.Target,
                _rmcMeleeWeapon.GetUserLightAttackRange(uid, component.Target, weapon)))
        {
            component.Status = CombatStatus.NotInSight;
            return;
        }

        if (_random.Prob(component.MissChance) &&
            _physicsQuery.TryGetComponent(component.Target, out var targetPhysics) &&
            targetPhysics.LinearVelocity.LengthSquared() != 0f)
        {
            _melee.AttemptLightAttackMiss(uid, weaponUid, weapon, targetXform.Coordinates.Offset(_random.NextVector2(0.5f)));
        }
        // CMU14: a click reaches farther than a swing right after a leap, and needs no direction.
        else if (component.WideSwings && weapon.WideAttackAllowed && distance > 0.05f && distance <= weapon.Range &&
                 HasComp<MobStateComponent>(component.Target))
        {
            SwingAt(uid, weaponUid, weapon, component.Target, distance);
        }
        else
        {
            _melee.AttemptLightAttack(uid, weaponUid, weapon, component.Target);
        }
    }

    // CMU14
    private void SwingAt(EntityUid uid, EntityUid weaponUid, MeleeWeaponComponent weapon, EntityUid target, float distance)
    {
        var from = _transform.GetMapCoordinates(uid);
        var direction = _transform.GetMapCoordinates(target).Position - from.Position;
        var targets = _melee.ArcRayCast(from.Position, direction.ToWorldAngle(), weapon.Angle, distance, from.MapId, uid).ToList();

        // The ray misses a mob that it stands on or that lies down, and others in front are not whom it wants.
        // Barricades still take the hit.
        var aimed = targets.Remove(target);
        if (aimed || !targets.Any(hit => HasComp<DirectionalAttackBlockerComponent>(hit)))
        {
            if (!aimed)
                targets.Clear();
            targets.Insert(0, target);
        }

        _melee.AttemptHeavyAttack(uid, weaponUid, weapon, Transform(target).Coordinates, targets);
    }
}
