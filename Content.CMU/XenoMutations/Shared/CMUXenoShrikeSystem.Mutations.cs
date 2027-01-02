using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Actions;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Warlock;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

// What the caste mutations change in the Shrike's abilities.
// ReSharper disable CheckNamespace
namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;

public sealed partial class CMUXenoShrikeSystem
{
    [Dependency] private SharedActionsSystem _cmuActions = default!;
    [Dependency] private CMUMutationFlungSystem _cmuFlung = default!;
    [Dependency] private SharedPhysicsSystem _cmuPhysics = default!;
    [Dependency] private IGameTiming _cmuTiming = default!;

    private readonly HashSet<Entity<ProjectileComponent>> _cmuProjectiles = new();

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var now = _cmuTiming.CurTime;
        var tides = EntityQueryEnumerator<CMUMutationGravityTideComponent, CMUXenoShrikeComponent>();
        while (tides.MoveNext(out var uid, out var tide, out var shrike))
        {
            if (tide.PushAt is not { } pushAt || now < pushAt)
                continue;

            tide.PushAt = null;
            if (!_mobState.IsIncapacitated(uid))
                DoForce((uid, shrike), shrike.ForceDistance + tide.ExtraDistance);
        }

        var deflecting = EntityQueryEnumerator<CMUMutationDeflectiveForceComponent, CMUXenoShrikeComponent>();
        while (deflecting.MoveNext(out var uid, out var deflect, out var shrike))
        {
            if (now < deflect.Until)
                Deflect((uid, shrike), deflect);
        }
    }

    private bool CMUCanFlingAlly(EntityUid xeno, EntityUid target)
    {
        return xeno != target && HasComp<CMUMutationBodyFlingComponent>(xeno) && HasComp<XenoComponent>(target) &&
               _hive.FromSameHive(xeno, target) && !_mobState.IsDead(target);
    }

    private bool CMUTryFling(Entity<CMUXenoShrikeComponent> xeno, EntityUid target)
    {
        var from = _transform.GetMapCoordinates(xeno);
        var distance = xeno.Comp.FlingDistance;
        if (CMUCanFlingAlly(xeno, target) && TryComp(xeno, out CMUMutationBodyFlingComponent? body))
        {
            _rmcPulling.TryStopAllPullsFromAndOn(target);
            _size.KnockBack(target, from, distance, distance, xeno.Comp.ThrowSpeed);
            _cmuFlung.Mark(target, xeno, body.SlashMultiplier, body.Paralyze);
            return true;
        }

        if (!TryComp(xeno, out CMUMutationSmashingFlingComponent? smash))
            return false;

        _cmuFlung.Slash(xeno, target, smash.SlashMultiplier);
        _rmcPulling.TryStopAllPullsFromAndOn(target);
        _size.KnockBack(target, from, distance, distance, xeno.Comp.ThrowSpeed);
        _cmuFlung.Mark(target, xeno, smash.SlashMultiplier, smash.Paralyze);
        return true;
    }

    /// <summary>Starts what the mutations add to Unrelenting Force. True if the push has to wait for a pull.</summary>
    private bool CMUStartForce(Entity<CMUXenoShrikeComponent> xeno)
    {
        if (TryComp(xeno, out CMUMutationDeflectiveForceComponent? deflect))
        {
            deflect.Until = _cmuTiming.CurTime + deflect.Duration;
            deflect.Damage = FixedPoint2.Zero;
            deflect.Refunded = false;
        }

        if (!TryComp(xeno, out CMUMutationGravityTideComponent? tide))
            return false;

        tide.PushAt = _cmuTiming.CurTime + tide.PullTime;
        var forward = _transform.GetWorldRotation(xeno).ToWorldVec();
        var origin = _transform.GetMapCoordinates(xeno);
        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(xeno).Coordinates, xeno.Comp.ForceLength + xeno.Comp.ForceHalfWidth, _mobs);
        foreach (var mob in _mobs)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, mob) || TooBig(mob) || !InForce(xeno, mob, forward))
                continue;

            _rmcPulling.TryStopAllPullsFromAndOn(mob);
            _stun.TryParalyze(mob, _xeno.TryApplyXenoDebuffMultiplier(mob, tide.PullTime), true);

            // Stop in front of the Shrike, so that the push still goes forward.
            var pull = (_transform.GetMapCoordinates(mob).Position - origin.Position).Length() - 1;
            if (pull > 0)
                _size.KnockBack(mob, origin, -pull, -pull, xeno.Comp.ThrowSpeed);
        }

        return true;
    }

    /// <summary>Sends back the projectiles ahead of the Shrike. A bullet crosses the area in a few ticks, so this runs for a moment.</summary>
    private void Deflect(Entity<CMUXenoShrikeComponent> xeno, CMUMutationDeflectiveForceComponent deflect)
    {
        var forward = _transform.GetWorldRotation(xeno).ToWorldVec();
        _cmuProjectiles.Clear();
        _lookup.GetEntitiesInRange(Transform(xeno).Coordinates, xeno.Comp.ForceLength + xeno.Comp.ForceHalfWidth,
            _cmuProjectiles);
        foreach (var projectile in _cmuProjectiles)
        {
            var comp = projectile.Comp;
            if (comp.ProjectileSpent || HasComp<CMUXenoFrozenProjectileComponent>(projectile) ||
                comp.Shooter is { } shooter && (shooter == xeno.Owner || _hive.FromSameHive(xeno.Owner, shooter)) ||
                !TryComp(projectile, out PhysicsComponent? physics) || !InForce(xeno, projectile, forward))
                continue;

            comp.Shooter = xeno;
            comp.Weapon = xeno;
            comp.WhenToStopIgnoringShooter = _cmuTiming.CurTime + comp.DelayToAcknowledgeShooter;
            Dirty(projectile, comp);

            _cmuPhysics.SetLinearVelocity(projectile, -physics.LinearVelocity, body: physics);
            _transform.SetWorldRotationNoLerp(projectile.Owner, _transform.GetWorldRotation(projectile) + Angle.FromDegrees(180));

            // The shooter's client no longer decides what it hits.
            RemComp<PredictedProjectileServerComponent>(projectile);
            deflect.Damage += comp.Damage.GetTotal();
        }

        if (deflect.Refunded || deflect.Damage < deflect.RefundDamage)
            return;

        deflect.Refunded = true;
        foreach (var action in _rmcActions.GetActionsWithEvent<CMUXenoUnrelentingForceActionEvent>(xeno))
        {
            if (action.Comp.UseDelay is { } delay)
                _cmuActions.SetCooldown(action.AsNullable(), delay * deflect.CooldownMultiplier);
        }
    }

    private void CMUAfterCure(Entity<CMUXenoShrikeComponent> xeno, EntityUid target, FixedPoint2 healed)
    {
        if (TryComp(xeno, out CMUMutationSharedCureComponent? shared) && target != xeno.Owner && !_flammable.IsOnFire(xeno.Owner))
            _heal.Heal(xeno, healed * shared.Share);

        if (!TryComp(xeno, out CMUMutationResistantCureComponent? resistant))
            return;

        var until = _cmuTiming.CurTime + resistant.Duration;
        EnsureComp<CMUMutationFireproofComponent>(target).Until = until;
        EnsureComp<CMUMutationFireproofComponent>(xeno).Until = until;
    }

    private FixedPoint2 CMUMissingHealth(EntityUid target, FixedPoint2 amount)
    {
        return TryComp(target, out DamageableComponent? damageable) ? FixedPoint2.Min(amount, damageable.TotalDamage) : amount;
    }
}
