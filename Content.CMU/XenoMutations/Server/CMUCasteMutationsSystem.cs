using Content.Server._RMC14.Atmos;
using Content.Server._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stamina;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Dodge;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Fortify;
using Content.Shared._RMC14.Xenonids.Hide;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Parasite;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Sentinel;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared._RMC14.Xenonids.TailTrip;
using Content.Shared._RMC14.Xenonids.Walker;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared._RMC14.Xenonids.Zoom;
using Content.Shared.Actions;
using Content.Shared.Atmos.Components;
using Content.Shared.CMU;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Warlock;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.XenoMutations;

/// <summary>
///     The mutations of single castes. Most change the numbers of an ability when bought and put them back when lost;
///     the abilities send those numbers to the client themselves.
/// </summary>
public sealed partial class CMUCasteMutationsSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CMArmorSystem _armor = default!;
    [Dependency] private XenoBombardSystem _bombard = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private RMCDazedSystem _daze = default!;
    [Dependency] private XenoDodgeSystem _dodge = default!;
    [Dependency] private DamageEvasionSystem _evasion = default!;
    [Dependency] private RMCFlammableSystem _flammable = default!;
    [Dependency] private XenoFlingSystem _fling = default!;
    [Dependency] private XenoFortifySystem _fortify = default!;
    [Dependency] private XenoHideSystem _hide = default!;
    [Dependency] private XenoLeapSystem _leap = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private XenoParasiteThrowerSystem _parasites = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private XenoSentinelSystem _sentinel = default!;
    [Dependency] private RMCSlowSystem _slow = default!;
    [Dependency] private XenoSprayAcidSystem _spray = default!;
    [Dependency] private RMCStaminaSystem _stamina = default!;
    [Dependency] private XenoStompSystem _stomp = default!;
    [Dependency] private XenoTailSweepSystem _sweep = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoZoomSystem _zoom = default!;

    private readonly HashSet<Entity<XenoIntoxicatedComponent>> _intoxicated = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUMutationFlingComponent, ComponentStartup>((uid, comp, _) => ChangeFling(uid, comp.Range));
        SubscribeLocalEvent<CMUMutationFlingComponent, ComponentShutdown>((uid, comp, _) => ChangeFling(uid, -comp.Range));

        SubscribeLocalEvent<CMUMutationEvasionComponent, ComponentStartup>((uid, comp, _) => ChangeEvasion(uid, comp.Duration));
        SubscribeLocalEvent<CMUMutationEvasionComponent, ComponentShutdown>((uid, comp, _) => ChangeEvasion(uid, -comp.Duration));

        SubscribeLocalEvent<CMUMutationHeadSlamComponent, ComponentStartup>((uid, comp, _) => ScaleKnockdown(uid, comp.StunMultiplier));
        SubscribeLocalEvent<CMUMutationHeadSlamComponent, ComponentShutdown>((uid, comp, _) => ScaleKnockdown(uid, 1 / comp.StunMultiplier));
        SubscribeLocalEvent<CMUMutationHeadSlamComponent, XenoLeapHitEvent>(OnHeadSlamHit);

        SubscribeLocalEvent<CMUMutationPounceSlashComponent, XenoLeapHitEvent>(OnPounceSlashHit);

        SubscribeLocalEvent<CMUMutationSneakAttackComponent, ComponentStartup>((_, comp, _) => comp.Since = _timing.CurTime);
        SubscribeLocalEvent<CMUMutationSneakAttackComponent, XenoLeapHitEvent>(OnSneakAttackHit);

        SubscribeLocalEvent<CMUMutationHitAndRunComponent, ComponentStartup>((uid, comp, _) => ScaleDelay<XenoChargeSpitActionEvent>(uid, comp.CooldownMultiplier));
        SubscribeLocalEvent<CMUMutationHitAndRunComponent, ComponentShutdown>((uid, comp, _) => ScaleDelay<XenoChargeSpitActionEvent>(uid, 1 / comp.CooldownMultiplier));

        SubscribeLocalEvent<CMUMutationHipFireComponent, ComponentStartup>((uid, comp, _) => ScaleBombardDelay(uid, comp.DelayMultiplier));
        SubscribeLocalEvent<CMUMutationHipFireComponent, ComponentShutdown>((uid, comp, _) => ScaleBombardDelay(uid, 1 / comp.DelayMultiplier));

        SubscribeLocalEvent<CMUMutationBinocularsComponent, ComponentStartup>((uid, comp, _) =>
            ChangeSight(uid, comp.Range, comp.SightDelayMultiplier));
        SubscribeLocalEvent<CMUMutationBinocularsComponent, ComponentShutdown>((uid, comp, _) =>
            ChangeSight(uid, -comp.Range, 1 / comp.SightDelayMultiplier));

        SubscribeLocalEvent<CMUMutationEarthquakeComponent, ComponentStartup>((uid, comp, _) =>
            ChangeStomp(uid, comp.Range, comp.DamageMultiplier));
        SubscribeLocalEvent<CMUMutationEarthquakeComponent, ComponentShutdown>((uid, comp, _) =>
            ChangeStomp(uid, -comp.Range, 1 / comp.DamageMultiplier));

        SubscribeLocalEvent<CMUMutationPowerSpinComponent, ComponentStartup>((uid, comp, _) => ChangeSweep(uid, comp.Knockback));
        SubscribeLocalEvent<CMUMutationPowerSpinComponent, ComponentShutdown>((uid, comp, _) => ChangeSweep(uid, -comp.Knockback));
        SubscribeLocalEvent<CMUMutationPowerSpinComponent, CMUTailSweepHitEvent>(OnPowerSpinHit);

        SubscribeLocalEvent<CMUMutationMobileFortifyComponent, ComponentStartup>((uid, _, _) => SetMobileFortify(uid, true));
        SubscribeLocalEvent<CMUMutationMobileFortifyComponent, ComponentShutdown>((uid, _, _) => SetMobileFortify(uid, false));

        SubscribeLocalEvent<CMUMutationBreathtakingSpinComponent, ComponentStartup>(OnBreathtakingStartup);
        SubscribeLocalEvent<CMUMutationBreathtakingSpinComponent, ComponentShutdown>(OnBreathtakingShutdown);
        SubscribeLocalEvent<CMUMutationBreathtakingSpinComponent, CMUTailSweepHitEvent>(OnBreathtakingHit);

        SubscribeLocalEvent<CMUMutationWidePheromonesComponent, ComponentStartup>((uid, comp, _) =>
            ChangeAura(uid, comp.Range, -comp.StrengthLoss));
        SubscribeLocalEvent<CMUMutationWidePheromonesComponent, ComponentShutdown>((uid, comp, _) =>
            ChangeAura(uid, -comp.Range, comp.StrengthLoss));

        SubscribeLocalEvent<CMUMutationAcidicSlasherComponent, MeleeHitEvent>(OnSlasherHit);
        SubscribeLocalEvent<CMUMutationToxicBloodComponent, DamageChangedEvent>(OnToxicBloodDamaged);
        SubscribeLocalEvent<CMUMutationHuggerOverflowComponent, StunnedEvent>(OnOverflowStunned);

        SubscribeLocalEvent<CMUMutationDrainingBlastComponent, ComponentStartup>((uid, comp, _) =>
            ScaleDelay<CMUXenoPsychicBlastActionEvent>(uid, comp.CooldownMultiplier));
        SubscribeLocalEvent<CMUMutationDrainingBlastComponent, ComponentShutdown>((uid, comp, _) =>
            ScaleDelay<CMUXenoPsychicBlastActionEvent>(uid, 1 / comp.CooldownMultiplier));

        SubscribeLocalEvent<CMUMutationEbbAndFlowComponent, ComponentStartup>((uid, comp, _) => ScaleDodgeCost(uid, comp.CostMultiplier));
        SubscribeLocalEvent<CMUMutationEbbAndFlowComponent, ComponentShutdown>((uid, comp, _) => ScaleDodgeCost(uid, 1 / comp.CostMultiplier));

        SubscribeLocalEvent<CMUMutationFlameDanceComponent, XenoTailTripActionEvent>(OnFlameDanceTrip, after: [typeof(XenoTailTripSystem)]);
        SubscribeLocalEvent<CMUMutationFireproofComponent, GetIgnitionImmunityEvent>(OnFireproofIgnition);
        SubscribeLocalEvent<CMUMutationFireproofComponent, RMCGetFireImmunityEvent>(OnFireproofTile);

        SubscribeLocalEvent<CMUMutationConditionalArmorComponent, ComponentStartup>(OnArmorStartup);
        SubscribeLocalEvent<CMUMutationConditionalArmorComponent, ComponentShutdown>(OnArmorShutdown);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var armors = EntityQueryEnumerator<CMUMutationConditionalArmorComponent>();
        while (armors.MoveNext(out var uid, out var armor))
        {
            var active = ArmorActive(uid, armor, now);
            if (active == armor.Active)
                continue;

            armor.Active = active;
            Dirty(uid, armor);
            _armor.UpdateArmorValue((uid, null));
        }

        UpdateComfort(now);
        UpdateTrails();

        var fireproofs = EntityQueryEnumerator<CMUMutationFireproofComponent>();
        while (fireproofs.MoveNext(out var uid, out var fireproof))
        {
            if (now >= fireproof.Until)
                RemCompDeferred<CMUMutationFireproofComponent>(uid);
        }

        var sneaks = EntityQueryEnumerator<CMUMutationSneakAttackComponent>();
        while (sneaks.MoveNext(out var uid, out var sneak))
        {
            if (!TryComp(uid, out XenoHideComponent? hide) || !hide.Hiding)
                sneak.Since = now;
        }

        var sweats = EntityQueryEnumerator<CMUMutationAcidSweatComponent>();
        while (sweats.MoveNext(out var uid, out var sweat))
        {
            if (now < sweat.NextCheck)
                continue;

            sweat.NextCheck = now + sweat.Interval;
            if (!_mobState.IsDead(uid) && _flammable.IsOnFire(uid) && _plasma.TryRemovePlasma(uid, sweat.PlasmaCost))
                _flammable.Extinguish(uid);
        }
    }

    private void UpdateComfort(TimeSpan now)
    {
        var comforts = EntityQueryEnumerator<CMUMutationComfortingAcidComponent>();
        while (comforts.MoveNext(out var uid, out var comfort))
        {
            if (now < comfort.NextHeal)
                continue;

            comfort.NextHeal = now + comfort.Interval;
            if (_mobState.IsDead(uid))
                continue;

            _intoxicated.Clear();
            _lookup.GetEntitiesInRange(Transform(uid).Coordinates, comfort.Range, _intoxicated);
            var stacks = 0;
            foreach (var target in _intoxicated)
            {
                if (_xeno.CanGainRewardsFromTarget(uid, target))
                    stacks += target.Comp.Stacks;
            }

            if (stacks > 0)
                _xeno.HealDamage((uid, null), stacks * comfort.HealPerStack);
        }
    }

    private void UpdateTrails()
    {
        var trails = EntityQueryEnumerator<CMUMutationAcidTrailComponent, XenoPlasmaComponent>();
        while (trails.MoveNext(out var uid, out var trail, out var plasma))
        {
            var tile = _transform.GetMoverCoordinates(uid).SnapToGrid(EntityManager);
            if (trail.LastTile == tile)
                continue;

            var left = trail.LastTile;
            trail.LastTile = tile;
            if (left is not { } last || !last.IsValid(EntityManager) || _mobState.IsIncapacitated(uid) ||
                plasma.Plasma < plasma.MaxPlasma * trail.MinPlasma || !_plasma.TryRemovePlasma((uid, plasma), trail.PlasmaCost))
                continue;

            _spray.CMUSplatter(uid, last, trail.Acid);
        }
    }

    private bool ArmorActive(EntityUid uid, CMUMutationConditionalArmorComponent armor, TimeSpan now)
    {
        switch (armor.Condition)
        {
            case CMUMutationArmorCondition.StandingStill:
                var position = Transform(uid).LocalPosition;
                if (!position.EqualsApprox(armor.LastPosition))
                {
                    armor.LastPosition = position;
                    armor.Since = now;
                }

                return now - armor.Since >= armor.Delay;
            case CMUMutationArmorCondition.OffWeeds:
                if (!TryComp(uid, out AffectableByWeedsComponent? weeds) || !weeds.OnXenoWeeds)
                    armor.Since = now;
                return now - armor.Since < armor.Delay;
            case CMUMutationArmorCondition.ResinWalking:
                return TryComp(uid, out XenoResinWalkerComponent? walker) && walker.Active;
            default:
                return false;
        }
    }

    private void OnArmorStartup(Entity<CMUMutationConditionalArmorComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Since = _timing.CurTime;
    }

    private void OnArmorShutdown(Entity<CMUMutationConditionalArmorComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Active = false;
        if (!TerminatingOrDeleted(ent))
            _armor.UpdateArmorValue((ent, null));
    }

    private void ChangeFling(EntityUid uid, float range)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoFlingComponent? fling))
            _fling.CMUAddRange((uid, fling), range);
    }

    private void ChangeEvasion(EntityUid uid, TimeSpan duration)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out DamageEvasionComponent? evasion))
            _evasion.CMUAddDuration((uid, evasion), duration);
    }

    private void ScaleKnockdown(EntityUid uid, float multiplier)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoLeapComponent? leap))
            _leap.CMUScaleKnockdown((uid, leap), multiplier);
    }

    private void OnHeadSlamHit(Entity<CMUMutationHeadSlamComponent> ent, ref XenoLeapHitEvent args)
    {
        _daze.TryDaze(args.Hit, ent.Comp.Daze, true);
    }

    private void OnPounceSlashHit(Entity<CMUMutationPounceSlashComponent> ent, ref XenoLeapHitEvent args)
    {
        var origin = args.Leaping.Origin;
        if (!origin.TryDistance(EntityManager, _transform, Transform(args.Hit).Coordinates, out var distance))
            return;

        var tiles = Math.Max(0, MathF.Floor(distance) - 1);
        var multiplier = ent.Comp.SlashMultiplier * (1 - ent.Comp.LossPerTile * tiles);
        if (multiplier > 0)
            Slash(ent, args.Hit, multiplier);
    }

    private void OnSneakAttackHit(Entity<CMUMutationSneakAttackComponent> ent, ref XenoLeapHitEvent args)
    {
        if (!TryComp(ent, out XenoHideComponent? hide) || !hide.Hiding || _timing.CurTime - ent.Comp.Since < ent.Comp.Delay)
            return;

        Slash(ent, args.Hit, ent.Comp.SlashMultiplier);
        _hide.CMUReveal((ent, hide));
    }

    private void Slash(EntityUid xeno, EntityUid target, float multiplier)
    {
        var damage = _xeno.TryApplyXenoSlashDamageMultiplier(target, _melee.GetDamage(xeno, xeno) * multiplier);
        _damageable.TryChangeDamage(target, damage, origin: xeno, tool: xeno);
    }

    private void ScaleDelay<T>(EntityUid uid, float multiplier) where T : BaseActionEvent
    {
        if (TerminatingOrDeleted(uid))
            return;

        foreach (var action in _rmcActions.GetActionsWithEvent<T>(uid))
        {
            if (action.Comp.UseDelay is { } delay)
                _actions.SetUseDelay(action.AsNullable(), delay * multiplier);
        }
    }

    private void ScaleBombardDelay(EntityUid uid, float multiplier)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoBombardComponent? bombard))
            _bombard.CMUScaleDelay((uid, bombard), multiplier);
    }

    private void ChangeSight(EntityUid uid, int range, float delayMultiplier)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (TryComp(uid, out XenoBombardComponent? bombard))
            _bombard.CMUAddRange((uid, bombard), range);
        if (TryComp(uid, out XenoZoomComponent? zoom))
            _zoom.CMUChangeSight((uid, zoom), range, delayMultiplier);
    }

    private void ChangeStomp(EntityUid uid, float range, float damageMultiplier)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoStompComponent? stomp))
            _stomp.CMUChangeStomp((uid, stomp), range, damageMultiplier);
    }

    private void ChangeSweep(EntityUid uid, float knockback)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoTailSweepComponent? sweep))
            _sweep.CMUAddKnockback((uid, sweep), knockback);
    }

    private void OnPowerSpinHit(Entity<CMUMutationPowerSpinComponent> ent, ref CMUTailSweepHitEvent args)
    {
        _slow.TrySlowdown(args.Target, ent.Comp.Slow);
    }

    private void OnBreathtakingStartup(Entity<CMUMutationBreathtakingSpinComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp(ent, out XenoTailSweepComponent? sweep))
            return;

        ent.Comp.Damage = sweep.Damage;
        ent.Comp.Paralyze = sweep.ParalyzeTime;
        _sweep.CMUSetDamage((ent, sweep), null, TimeSpan.Zero);
    }

    private void OnBreathtakingShutdown(Entity<CMUMutationBreathtakingSpinComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp(ent, out XenoTailSweepComponent? sweep))
            _sweep.CMUSetDamage((ent, sweep), ent.Comp.Damage, ent.Comp.Paralyze);
    }

    private void OnBreathtakingHit(Entity<CMUMutationBreathtakingSpinComponent> ent, ref CMUTailSweepHitEvent args)
    {
        if (ent.Comp.Damage is { } damage)
            _stamina.DoStaminaDamage(args.Target, damage.GetTotal().Double() * ent.Comp.DamageMultiplier);
    }

    private void ChangeAura(EntityUid uid, int range, FixedPoint2 strength)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoPheromonesComponent? pheromones))
            _pheromones.CMUChangeAura((uid, pheromones), range, strength);
    }

    private void OnSlasherHit(Entity<CMUMutationAcidicSlasherComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var target in args.HitEntities)
        {
            _sentinel.TryAddIntoxicated(ent, target, ent.Comp.Stacks);
        }
    }

    private void OnToxicBloodDamaged(Entity<CMUMutationToxicBloodComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || _mobState.IsDead(ent))
            return;

        ent.Comp.Damage += FixedPoint2.Max(delta.GetTotal(), 0);
        var stacks = (int) (ent.Comp.Damage.Float() / ent.Comp.DamagePerStack.Float());
        if (stacks <= 0)
            return;

        ent.Comp.Damage -= ent.Comp.DamagePerStack * stacks;
        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _mobs);
        foreach (var mob in _mobs)
        {
            _sentinel.TryAddIntoxicated(ent, mob, stacks);
        }
    }

    private void OnOverflowStunned(Entity<CMUMutationHuggerOverflowComponent> ent, ref StunnedEvent args)
    {
        if (_timing.CurTime < ent.Comp.NextDrop || _mobState.IsDead(ent) ||
            !TryComp(ent, out XenoParasiteThrowerComponent? thrower) || thrower.CurParasites < ent.Comp.MinParasites)
            return;

        ent.Comp.NextDrop = _timing.CurTime + ent.Comp.Cooldown;
        _parasites.CMUDropParasite((ent, thrower));
    }

    private void ScaleDodgeCost(EntityUid uid, float multiplier)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoDodgeComponent? dodge))
            _dodge.CMUScaleCost((uid, dodge), multiplier);
    }

    private void OnFlameDanceTrip(Entity<CMUMutationFlameDanceComponent> ent, ref XenoTailTripActionEvent args)
    {
        if (!args.Handled || !_flammable.IsOnFire(ent.Owner) || !TryComp(ent, out FlammableComponent? flammable) ||
            !TryComp(ent, out OnFireComponent? fire))
            return;

        var stacks = (int) MathF.Ceiling(flammable.FireStacks);
        var intensity = fire.Intensity;
        _flammable.Extinguish(ent.Owner);
        if (stacks <= 0)
            return;

        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _mobs);
        foreach (var mob in _mobs)
        {
            if (!_mobState.IsDead(mob) && _xeno.CanAbilityAttackTarget(ent, mob) && _flammable.CanBeIgnited(mob, ent, intensity))
                _flammable.Ignite(mob.Owner, intensity, stacks, null);
        }
    }

    private void OnFireproofIgnition(Entity<CMUMutationFireproofComponent> ent, ref GetIgnitionImmunityEvent args)
    {
        args.Ignite = false;
    }

    private void OnFireproofTile(Entity<CMUMutationFireproofComponent> ent, ref RMCGetFireImmunityEvent args)
    {
        args.Ignite = false;
        args.Immune = true;
    }

    private void SetMobileFortify(EntityUid uid, bool mobile)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoFortifyComponent? fortify))
            _fortify.CMUSetMobile((uid, fortify), mobile);
    }
}
