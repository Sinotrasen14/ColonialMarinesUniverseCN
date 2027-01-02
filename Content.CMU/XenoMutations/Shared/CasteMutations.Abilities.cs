using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;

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
