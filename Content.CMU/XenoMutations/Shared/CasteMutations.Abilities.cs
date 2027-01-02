using Content.Shared.Actions.Components;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

// What the caste mutations change in the abilities. Each ability only lets its own system write its component.
// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.Fling
{
    public sealed partial class XenoFlingSystem
    {
        [Dependency] private SharedActionsSystem _cmuActions = default!;
        [Dependency] private SharedXenoHiveSystem _cmuHive = default!;
        [Dependency] private MobStateSystem _cmuMobState = default!;
        [Dependency] private RMCObstacleSlammingSystem _cmuSlamming = default!;

        public void CMUAddRange(Entity<XenoFlingComponent> xeno, float range)
        {
            xeno.Comp.Range += range;
            Dirty(xeno);
        }

        /// <summary>Whether the xeno has a mutation to throw hivemates with and the target is a living one.</summary>
        public bool CMUCanFlingAlly(EntityUid xeno, EntityUid target)
        {
            return xeno != target && HasComp<CMUMutationFriendlyFlingComponent>(xeno) && HasComp<XenoComponent>(target) &&
                   _cmuHive.FromSameHive(xeno, target) && !_cmuMobState.IsDead(target);
        }

        private void CMUFlingAlly(Entity<XenoFlingComponent> xeno, XenoFlingActionEvent args)
        {
            if (!TryComp(xeno, out CMUMutationFriendlyFlingComponent? friendly))
                return;

            var attempt = new XenoFlingAttemptEvent();
            RaiseLocalEvent(xeno, ref attempt);
            if (attempt.Cancelled)
                return;

            var target = args.Target;
            if (_size.TryGetSize(target, out var size) && size >= RMCSizes.Big)
            {
                _popup.PopupEntity(Loc.GetString("rmc-xeno-fling-too-big", ("target", target)), xeno, xeno,
                    PopupType.MediumCaution);
                return;
            }

            // The action is left unhandled, as handling it starts the full cooldown.
            if (args.Action.Comp.UseDelay is { } delay)
                _cmuActions.SetCooldown(args.Action.AsNullable(), delay * friendly.CooldownMultiplier);

            _rmcPulling.TryStopAllPullsFromAndOn(target);
            _rmcMelee.DoLunge(xeno, target);
            if (!_net.IsServer)
                return;

            _audio.PlayPvs(xeno.Comp.Sound, xeno);
            _cmuSlamming.MakeImmune(target);
            _size.KnockBack(target, _transform.GetMapCoordinates(xeno), xeno.Comp.Range, xeno.Comp.Range, xeno.Comp.ThrowSpeed);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Hide
{
    public sealed partial class XenoHideSystem
    {
        public void CMUReveal(Entity<XenoHideComponent> xeno)
        {
            if (!xeno.Comp.Hiding)
                return;

            xeno.Comp.Hiding = false;
            Dirty(xeno);
            foreach (var action in _rmcActions.GetActionsWithEvent<XenoHideActionEvent>(xeno))
            {
                _actions.SetToggled(action.AsNullable(), false);
            }

            _appearance.SetData(xeno, XenoVisualLayers.Hide, false);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Construction
{
    public sealed partial class SharedXenoConstructionSystem
    {
        private FixedPoint2 CMUWeedCost(EntityUid xeno, FixedPoint2 cost)
        {
            return TryComp(xeno, out CMUMutationWeedCostComponent? weeds) ? cost * weeds.CostMultiplier : cost;
        }
    }
}

namespace Content.Shared.CMU
{
    public sealed partial class DamageEvasionSystem
    {
        public void CMUAddDuration(Entity<DamageEvasionComponent> ent, TimeSpan duration)
        {
            ent.Comp.EvasionDuration += duration;
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Leap
{
    public sealed partial class XenoLeapSystem
    {
        public void CMUScaleKnockdown(Entity<XenoLeapComponent> xeno, double multiplier)
        {
            xeno.Comp.KnockdownTime *= multiplier;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Bombard
{
    public sealed partial class XenoBombardSystem
    {
        public void CMUScaleDelay(Entity<XenoBombardComponent> xeno, double multiplier)
        {
            xeno.Comp.Delay *= multiplier;
            Dirty(xeno);
        }

        public void CMUAddRange(Entity<XenoBombardComponent> xeno, int range)
        {
            xeno.Comp.Range += range;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Zoom
{
    public sealed partial class XenoZoomSystem
    {
        public void CMUChangeSight(Entity<XenoZoomComponent> xeno, int offset, double delayMultiplier)
        {
            xeno.Comp.OffsetLength += offset;
            xeno.Comp.DoAfter *= delayMultiplier;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Stomp
{
    public sealed partial class XenoStompSystem
    {
        public void CMUChangeStomp(Entity<XenoStompComponent> xeno, float range, float damageMultiplier)
        {
            xeno.Comp.Range += range;
            xeno.Comp.DirectionalRange += range;
            xeno.Comp.Damage = xeno.Comp.Damage * damageMultiplier;
            if (xeno.Comp.DirectionalMinDamage is { } min)
                xeno.Comp.DirectionalMinDamage = min * damageMultiplier;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Sweep
{
    public sealed partial class XenoTailSweepSystem
    {
        public void CMUAddKnockback(Entity<XenoTailSweepComponent> xeno, float distance)
        {
            xeno.Comp.KnockBackDistance += distance;
            Dirty(xeno);
        }

        public void CMUSetDamage(Entity<XenoTailSweepComponent> xeno, DamageSpecifier? damage, TimeSpan paralyze)
        {
            xeno.Comp.Damage = damage;
            xeno.Comp.ParalyzeTime = paralyze;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Spray
{
    public sealed partial class XenoSprayAcidSystem
    {
        /// <summary>Sprays a circle instead of a line if the xeno has the mutation. Walls still stop the acid.</summary>
        private bool CMUTrySprayCircle(Entity<XenoSprayAcidComponent> xeno, EntityCoordinates start)
        {
            if (!TryComp(xeno, out CMUMutationCircularAcidComponent? circle))
                return false;

            const int directions = 24;
            var tiles = new List<LineTile> { new(_transform.ToMapCoordinates(start.SnapToGrid(EntityManager)), _timing.CurTime) };
            for (var i = 0; i < directions; i++)
            {
                var end = start.Offset(Angle.FromDegrees(360.0 / directions * i).ToVec() * circle.Range);
                foreach (var tile in _line.DrawLine(start, end, xeno.Comp.Delay, circle.Range, out _))
                {
                    if (!tiles.Exists(t => t.Coordinates.Position.EqualsApprox(tile.Coordinates.Position)))
                        tiles.Add(tile);
                }
            }

            var active = EnsureComp<ActiveAcidSprayingComponent>(xeno);
            active.Blocker = null;
            active.Acid = xeno.Comp.Acid;
            active.Spawn = tiles;
            Dirty(xeno, active);
            return true;
        }

        public void CMUSplatter(EntityUid xeno, EntityCoordinates coordinates, EntProtoId acid)
        {
            var spawned = Spawn(acid, coordinates);
            var splatter = EnsureComp<XenoAcidSplatterComponent>(spawned);
            _hive.SetSameHive(xeno, spawned);
            splatter.Xeno = xeno;
            Dirty(spawned, splatter);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Dodge
{
    public sealed partial class XenoDodgeSystem
    {
        public void CMUScaleCost(Entity<XenoDodgeComponent> xeno, float multiplier)
        {
            xeno.Comp.PlasmaCost = (int) MathF.Round(xeno.Comp.PlasmaCost * multiplier);
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Pheromones
{
    public abstract partial class SharedXenoPheromonesSystem
    {
        public void CMUChangeAura(Entity<XenoPheromonesComponent> xeno, int range, FixedPoint2 strength)
        {
            xeno.Comp.PheromonesRange += range;
            xeno.Comp.PheromonesMultiplier += strength;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Sentinel
{
    public sealed partial class XenoSentinelSystem
    {
        [Dependency] private SharedTransformSystem _cmuTransform = default!;

        private bool CMUDrainSurges(Entity<XenoDrainStingComponent> xeno, int stacks)
        {
            return stacks >= xeno.Comp.SurgeThreshold || HasComp<CMUMutationConstantSurgeComponent>(xeno);
        }

        private float CMUDrainPotency(Entity<XenoDrainStingComponent> xeno, EntityUid target, float potency)
        {
            return TryComp(xeno, out CMUMutationFarStingComponent? far) &&
                   !_cmuTransform.InRange(xeno.Owner, target, far.FullPotencyRange)
                ? potency * far.FarPotency
                : potency;
        }

        private int CMUSurgeArmor(Entity<XenoDrainStingComponent> xeno, int stacks)
        {
            return TryComp(xeno, out CMUMutationConstantSurgeComponent? surge)
                ? (int) MathF.Round(stacks * surge.ArmorPerStack)
                : xeno.Comp.SurgeArmor;
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Fortify
{
    public sealed partial class XenoFortifySystem
    {
        /// <summary>Lets a xeno walk while fortified, or not. It stops fortifying first: the two kinds start and end differently.</summary>
        public void CMUSetMobile(Entity<XenoFortifyComponent> xeno, bool mobile)
        {
            if (xeno.Comp.Fortified)
                Unfortify(xeno);

            xeno.Comp.CanMoveFortified = mobile;
            Dirty(xeno);
        }
    }
}

namespace Content.Shared._RMC14.Xenonids
{
    public sealed partial class XenoSystem
    {
        /// <summary>Hardened Travel pays for its armor with the plasma a xeno regains by itself.</summary>
        private bool CMUCanRegenPlasma(EntityUid xeno)
        {
            return !TryComp(xeno, out CMUMutationConditionalArmorComponent? armor) || !armor.Active ||
                   armor.Condition != CMUMutationArmorCondition.ResinWalking;
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Charge
{
    public sealed partial class XenoChargeSystem
    {
        public void CMUChangeCharge(Entity<XenoToggleChargingComponent> xeno, int stages, float speedPerStage, FixedPoint2 plasmaPerStep)
        {
            xeno.Comp.MaxStage += stages;
            xeno.Comp.SpeedPerStage += speedPerStage;
            xeno.Comp.PlasmaPerStep += plasmaPerStep;
            Dirty(xeno);
            _movementSpeed.RefreshMovementSpeedModifiers((xeno.Owner, null));
        }
    }
}

namespace Content.Shared._RMC14.Xenonids.Projectile.Spit
{
    public sealed partial class XenoSpitSystem
    {
        public void CMUScaleAcid(Entity<UserAcidedComponent> acided, float multiplier)
        {
            acided.Comp.Damage = acided.Comp.Damage * multiplier;
            Dirty(acided);
        }
    }
}

namespace Content.Shared.Actions
{
    public abstract partial class SharedActionsSystem
    {
        public void CMUAddRange(Entity<TargetActionComponent?> action, float range)
        {
            if (!Resolve(action, ref action.Comp, false))
                return;

            action.Comp.Range += range;
            Dirty(action, action.Comp);
        }
    }
}
