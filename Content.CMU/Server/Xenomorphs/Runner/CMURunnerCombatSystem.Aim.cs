using System.Numerics;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Xenonids.Projectile.Bone;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Queen;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Slowing;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Standard;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed partial class CMURunnerCombatSystem
{
    [Dependency] private IPrototypeManager _ammo = default!;

    internal float EffectiveReach(EntityUid uid, string action, float configured)
    {
        var speed = 0f;
        return Math.Min(configured, SpitRange(uid, action, ref speed));
    }

    private float FiringPostDistance(EntityUid uid, CMUCasteCombatComponent kit)
    {
        if (kit.Opener is not {} action) return kit.FiringDistance;
        return Math.Min(kit.FiringDistance, EffectiveReach(uid, action.Id, float.PositiveInfinity) - .4f);
    }

    private float SpitRange(EntityUid uid, string action, ref float speed)
    {
        EntProtoId projectile;
        switch (action)
        {
            case "ActionXenoSpit" or "ActionXenoSpitPraetorian" when TryComp<XenoSpitComponent>(uid, out var spit):
                var selected = new XenoGetSpitProjectileEvent(spit.ProjectileId);
                RaiseLocalEvent(uid, ref selected);
                projectile = selected.Id;
                speed = spit.Speed;
                break;
            case "ActionXenoSlowingSpit" or "ActionXenoToxicSpit" when TryComp<XenoSlowingSpitComponent>(uid, out var slow):
                projectile = slow.ProjectileId;
                speed = slow.Speed;
                break;
            case "ActionXenoScatteredSpit" when TryComp<XenoScatteredSpitComponent>(uid, out var scatter):
                projectile = scatter.ProjectileId;
                speed = scatter.Speed;
                break;
            case "ActionXenoQueenSpit" when TryComp<XenoQueenSpitComponent>(uid, out var queen):
                projectile = queen.ProjectileId;
                speed = queen.Speed;
                break;
            case "ActionXenoBoneChips" when TryComp<XenoBoneChipsComponent>(uid, out var chips):
                projectile = chips.ProjectileId;
                speed = chips.Speed;
                break;
            default:
                return float.PositiveInfinity;
        }
        return _ammo.Index(projectile).TryComp<ProjectileMaxRangeComponent>(out var limit, EntityManager.ComponentFactory)
            ? limit.Max : float.PositiveInfinity;
    }

    // Solve |offset + velocity*t| = speed*t using the first positive root.
    internal static bool Intercept(Vector2 offset, Vector2 velocity, float speed, float range, out Vector2 lead)
    {
        lead = default;
        var distance = offset.LengthSquared();
        var dot = Vector2.Dot(offset, velocity);
        var det = dot * dot + (speed * speed - velocity.LengthSquared()) * distance;
        if (det < 0 || speed <= 0) return false;
        var denominator = MathF.Sqrt(det) - dot;
        if (denominator <= 0) return false;
        var seconds = distance / denominator;
        if (seconds * speed > range) return false;
        lead = velocity * seconds;
        return true;
    }
}
