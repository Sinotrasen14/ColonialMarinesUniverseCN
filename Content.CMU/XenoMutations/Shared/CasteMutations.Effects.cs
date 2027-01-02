using Content.Shared.CMU14.Movement;
using Content.Shared.Damage;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Charge;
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
        SubscribeLocalEvent<CMUMutationFullyAcidComponent, GetMeleeDamageEvent>(OnFullyAcidGetDamage);
        SubscribeLocalEvent<CMUMutationUnstoppableComponent, KnockDownAttemptEvent>(OnUnstoppableKnockdown);
        SubscribeLocalEvent<CMUMutationUnstoppableComponent, BeforeStatusEffectAddedEvent>(OnUnstoppableStatus);
        SubscribeLocalEvent<CMUMutationUnstoppableComponent, CMUGetSlowDurationMultiplierEvent>(OnUnstoppableSlow);
    }

    private void OnEbbPreventCollide(Entity<CMUMutationEbbAndFlowComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<XenoActiveDodgeComponent>(ent) && HasComp<ClimbableComponent>(args.OtherEntity) &&
            !HasComp<BarricadeComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnFullyAcidGetDamage(Entity<CMUMutationFullyAcidComponent> ent, ref GetMeleeDamageEvent args)
    {
        args.Damage = new DamageSpecifier { DamageDict = { ["Heat"] = args.Damage.GetTotal() } };
    }

    private bool IsUnstoppable(Entity<CMUMutationUnstoppableComponent> ent)
    {
        return TryComp(ent, out ActiveXenoToggleChargingComponent? active) &&
               TryComp(ent, out XenoToggleChargingComponent? charging) &&
               active.Stage >= charging.MaxStage - ent.Comp.StagesBelowMax;
    }

    private void OnUnstoppableKnockdown(Entity<CMUMutationUnstoppableComponent> ent, ref KnockDownAttemptEvent args)
    {
        if (IsUnstoppable(ent))
            args.Cancelled = true;
    }

    private void OnUnstoppableStatus(Entity<CMUMutationUnstoppableComponent> ent, ref BeforeStatusEffectAddedEvent args)
    {
        if ((args.Effect == SharedStunSystem.StunId || args.Effect == RMCDazedSystem.StatusEffectDazed) && IsUnstoppable(ent))
            args.Cancelled = true;
    }

    private void OnUnstoppableSlow(Entity<CMUMutationUnstoppableComponent> ent, ref CMUGetSlowDurationMultiplierEvent args)
    {
        if (IsUnstoppable(ent))
            args.Multiplier = 0;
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
