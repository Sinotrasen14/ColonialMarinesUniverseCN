using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Xenonids.Dodge;
using Content.Shared._RMC14.Xenonids.Sentinel;
using Content.Shared.Climbing.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Physics.Events;

namespace Content.Shared.CMU14.XenoMutations;

/// <summary>The caste mutations that change a xeno's own attacks, which both sides predict.</summary>
public sealed partial class CMUCasteMutationEffectsSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUMutationAcidicSlasherComponent, GetMeleeDamageEvent>(OnSlasherGetDamage);
        SubscribeLocalEvent<CMUMutationAcidicSlasherComponent, GetMeleeAttackRateEvent>(OnSlasherGetRate);
        SubscribeLocalEvent<CMUMutationImbuedClawsComponent, GetMeleeDamageEvent>(OnImbuedGetDamage);
        SubscribeLocalEvent<CMUMutationEbbAndFlowComponent, PreventCollideEvent>(OnEbbPreventCollide);
    }

    private void OnEbbPreventCollide(Entity<CMUMutationEbbAndFlowComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<XenoActiveDodgeComponent>(ent) && HasComp<ClimbableComponent>(args.OtherEntity) &&
            !HasComp<BarricadeComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnSlasherGetDamage(Entity<CMUMutationAcidicSlasherComponent> ent, ref GetMeleeDamageEvent args)
    {
        args.Damage = args.Damage * ent.Comp.DamageMultiplier;
    }

    private void OnSlasherGetRate(Entity<CMUMutationAcidicSlasherComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        var delay = 1 / args.Rate - ent.Comp.DelayReduction;
        if (delay > 0)
            args.Rate = 1 / delay;
    }

    private void OnImbuedGetDamage(Entity<CMUMutationImbuedClawsComponent> ent, ref GetMeleeDamageEvent args)
    {
        if (TryComp(ent, out XenoDrainSurgeComponent? surge))
            args.Damage = args.Damage * (1 + surge.Armor / 100f + ent.Comp.ExtraDamage);
    }
}
