using Content.Shared.CMU14.XenoMutations;

// What the caste mutations change in the abilities. Each ability only lets its own system write its component.
// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.Fling
{
    public sealed partial class XenoFlingSystem
    {
        public void CMUAddRange(Entity<XenoFlingComponent> xeno, float range)
        {
            xeno.Comp.Range += range;
            Dirty(xeno);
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
