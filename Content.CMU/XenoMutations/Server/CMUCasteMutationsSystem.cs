using System.Numerics;
using Content.Server._RMC14.Atmos;
using Content.Server._RMC14.Xenonids.Parasite;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Evasion;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stamina;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.AcidSlash;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.CriticalGrace;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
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
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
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
    [Dependency] private XenoChargeSystem _charge = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private RMCDazedSystem _daze = default!;
    [Dependency] private XenoDodgeSystem _dodge = default!;
    [Dependency] private DamageEvasionSystem _evasion = default!;
    [Dependency] private EvasionSystem _evasionModifiers = default!;
    [Dependency] private RMCFlammableSystem _flammable = default!;
    [Dependency] private XenoFlingSystem _fling = default!;
    [Dependency] private XenoFortifySystem _fortify = default!;
    [Dependency] private XenoHideSystem _hide = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private XenoInvisibilitySystem _invisibility = default!;
    [Dependency] private XenoLeapSystem _leap = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private XenoParasiteThrowerSystem _parasites = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private XenoSentinelSystem _sentinel = default!;
    [Dependency] private RMCSlowSystem _slow = default!;
    [Dependency] private XenoSpitSystem _spit = default!;
    [Dependency] private XenoSprayAcidSystem _spray = default!;
    [Dependency] private RMCStaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private XenoStompSystem _stomp = default!;
    [Dependency] private XenoTailSweepSystem _sweep = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;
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

        SubscribeLocalEvent<CMUMutationSpeedDemonComponent, ComponentStartup>((uid, comp, _) =>
            ChangeCharge(uid, 0, comp.SpeedPerStage, comp.PlasmaPerStep));
        SubscribeLocalEvent<CMUMutationSpeedDemonComponent, ComponentShutdown>((uid, comp, _) =>
            ChangeCharge(uid, 0, -comp.SpeedPerStage, -comp.PlasmaPerStep));

        SubscribeLocalEvent<CMUMutationRailgunComponent, ComponentStartup>((uid, comp, _) => ChangeCharge(uid, comp.Stages, 0, 0));
        SubscribeLocalEvent<CMUMutationRailgunComponent, ComponentShutdown>((uid, comp, _) => ChangeCharge(uid, -comp.Stages, 0, 0));

        SubscribeLocalEvent<CMUMutationAcidReleaseComponent, MobStateChangedEvent>(OnAcidReleaseState);
        SubscribeLocalEvent<CMUMutationAcidReleaseComponent, DamageChangedEvent>(OnAcidReleaseDamaged);
        SubscribeLocalEvent<CMUMutationFullyAcidComponent, MeleeHitEvent>(OnFullyAcidHit, after: [typeof(XenoAcidSlashSystem)]);
        SubscribeLocalEvent<CMUMutationWetClawsComponent, MeleeHitEvent>(OnWetClawsHit);

        SubscribeLocalEvent<CMUMutationFarStingComponent, ComponentStartup>((uid, comp, _) => ChangeStingRange(uid, comp.Range));
        SubscribeLocalEvent<CMUMutationFarStingComponent, ComponentShutdown>((uid, comp, _) => ChangeStingRange(uid, -comp.Range));
        SubscribeLocalEvent<CMUMutationAutomaticStingComponent, MeleeHitEvent>(OnAutomaticStingHit);

        SubscribeLocalEvent<CMUMutationRejuvenatingBuildComponent, XenoSecreteStructureDoAfterEvent>(OnRejuvenatingBuild,
            after: [typeof(SharedXenoConstructionSystem)]);
        SubscribeLocalEvent<CMUMutationResinSplashComponent, MeleeHitEvent>(OnResinSplashHit);

        SubscribeLocalEvent<CMUMutationLeapfrogComponent, ComponentStartup>((uid, comp, _) => ScaleParasiteStun(uid, comp.DelayMultiplier));
        SubscribeLocalEvent<CMUMutationLeapfrogComponent, ComponentShutdown>((uid, comp, _) => ScaleParasiteStun(uid, 1 / comp.DelayMultiplier));

        SubscribeLocalEvent<CMUMutationBorrowedTimeComponent, ComponentShutdown>(OnBorrowedShutdown);
        SubscribeLocalEvent<CMUMutationIngrainedEvasionComponent, ComponentStartup>((uid, _, _) => _evasionModifiers.RefreshEvasionModifiers(uid));
        SubscribeLocalEvent<CMUMutationIngrainedEvasionComponent, ComponentShutdown>(OnIngrainedShutdown);

        SubscribeLocalEvent<CMUMutationDebilitatingStrikeComponent, XenoLeapHitEvent>(OnDebilitatingHit);
        SubscribeLocalEvent<CMUMutationAmbushComponent, ComponentStartup>((uid, comp, _) => ChangeInvisibilityCost(uid, comp.ExtraCost));
        SubscribeLocalEvent<CMUMutationAmbushComponent, ComponentShutdown>((uid, comp, _) => ChangeInvisibilityCost(uid, -comp.ExtraCost));
        SubscribeLocalEvent<CMUMutationAmbushComponent, CMGetArmorPiercingEvent>(OnAmbushGetPiercing);
        SubscribeLocalEvent<CMUMutationMaulComponent, ComponentStartup>((uid, comp, _) => ScaleDelay<XenoLeapActionEvent>(uid, comp.CooldownMultiplier));
        SubscribeLocalEvent<CMUMutationMaulComponent, ComponentShutdown>((uid, comp, _) => ScaleDelay<XenoLeapActionEvent>(uid, 1 / comp.CooldownMultiplier));
        SubscribeLocalEvent<CMUMutationMaulComponent, XenoLeapHitEvent>(OnMaulHit);

        SubscribeLocalEvent<CMUMutationOnslaughtComponent, ComponentStartup>((uid, comp, _) => ScaleDelay<XenoLeapActionEvent>(uid, comp.CooldownMultiplier));
        SubscribeLocalEvent<CMUMutationOnslaughtComponent, ComponentShutdown>((uid, comp, _) => ScaleDelay<XenoLeapActionEvent>(uid, 1 / comp.CooldownMultiplier));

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
        UpdateTravel();
        UpdateBorrowedTime();
        UpdateGlances();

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

    private void ChangeCharge(EntityUid uid, int stages, float speedPerStage, FixedPoint2 plasmaPerStep)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoToggleChargingComponent? charging))
            _charge.CMUChangeCharge((uid, charging), stages, speedPerStage, plasmaPerStep);
    }

    private void OnAcidReleaseState(Entity<CMUMutationAcidReleaseComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Critical || ent.Comp.Spent)
            return;

        ent.Comp.Spent = true;
        var center = _transform.GetMoverCoordinates(ent).SnapToGrid(EntityManager);
        foreach (var coordinates in OpenTiles(ent, center, ent.Comp.Range))
        {
            _spray.CMUSplatter(ent, coordinates, ent.Comp.Acid);
        }
    }

    private void OnAcidReleaseDamaged(Entity<CMUMutationAcidReleaseComponent> ent, ref DamageChangedEvent args)
    {
        if (_damageable.GetTotalDamage(ent.Owner) <= 0)
            ent.Comp.Spent = false;
    }

    /// <summary>The unblocked tiles within a circle around the center that can be reached from it in a straight line.</summary>
    private List<EntityCoordinates> OpenTiles(EntityUid origin, EntityCoordinates center, int range)
    {
        var tiles = new List<EntityCoordinates>();
        for (var x = -range; x <= range; x++)
        {
            for (var y = -range; y <= range; y++)
            {
                var coordinates = center.Offset(new Vector2(x, y));
                if (x * x + y * y > (range + 0.5f) * (range + 0.5f) || _turf.GetTileRef(coordinates) is not { } tile ||
                    tile.Tile.IsEmpty || _turf.IsTileBlocked(tile, CollisionGroup.Impassable) ||
                    !_interaction.InRangeUnobstructed(origin, coordinates, range + 1))
                    continue;

                tiles.Add(coordinates);
            }
        }

        return tiles;
    }

    private void OnFullyAcidHit(Entity<CMUMutationFullyAcidComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var target in args.HitEntities)
        {
            if (!_xeno.CanAbilityAttackTarget(ent, target) || HasComp<XenoComponent>(target))
                continue;

            // Each slash applies its acid anew, and only to the first target.
            if (TryComp(target, out UserAcidedComponent? acided))
                _spit.CMUScaleAcid((target, acided), ent.Comp.AcidMultiplier);
            break;
        }
    }

    private void OnWetClawsHit(Entity<CMUMutationWetClawsComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var target in args.HitEntities)
        {
            if (_flammable.IsOnFire(target))
                _flammable.AdjustStacks(target, -ent.Comp.FireStacks);
        }
    }

    private void ChangeStingRange(EntityUid uid, float range)
    {
        if (TerminatingOrDeleted(uid))
            return;

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoDrainStingActionEvent>(uid))
        {
            _actions.CMUAddRange(action.Owner, range);
        }
    }

    private void OnAutomaticStingHit(Entity<CMUMutationAutomaticStingComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var target in args.HitEntities)
        {
            if (!TryComp(target, out XenoIntoxicatedComponent? intoxicated) || intoxicated.Stacks < ent.Comp.MinStacks)
                continue;

            foreach (var action in _rmcActions.GetActionsWithEvent<XenoDrainStingActionEvent>(ent))
            {
                var cost = CompOrNull<XenoActionPlasmaComponent>(action)?.Cost ?? 0;
                if (!action.Comp.Enabled || _actions.IsCooldownActive(action.Comp) ||
                    !TryComp(ent, out XenoPlasmaComponent? plasma) || plasma.Plasma < cost)
                    return;

                _actions.PerformAction(ent.Owner, action, new XenoDrainStingActionEvent { Target = target });
                return;
            }
        }
    }

    private void UpdateTravel()
    {
        var travels = EntityQueryEnumerator<CMUMutationCostlyTravelComponent, XenoResinWalkerComponent, XenoPlasmaComponent>();
        while (travels.MoveNext(out var uid, out var travel, out var walker, out var plasma))
        {
            if (!walker.Active)
            {
                travel.LastTile = null;
                continue;
            }

            var tile = _transform.GetMoverCoordinates(uid).SnapToGrid(EntityManager);
            if (travel.LastTile == tile)
                continue;

            travel.LastTile = tile;
            if (_mobState.IsIncapacitated(uid) || _transform.GetGrid(tile) is not { } gridId ||
                !TryComp(gridId, out MapGridComponent? grid) || _weeds.IsOnWeeds((gridId, grid), tile) ||
                !_weeds.CanSpreadWeedsPopup((gridId, grid), _map.LocalToTile(gridId, grid, tile), null, null) ||
                !_plasma.TryRemovePlasma((uid, plasma), travel.PlasmaCost))
                continue;

            _hive.SetSameHive(uid, Spawn(travel.Weeds, tile));
        }
    }

    private void OnRejuvenatingBuild(Entity<CMUMutationRejuvenatingBuildComponent> ent, ref XenoSecreteStructureDoAfterEvent args)
    {
        if (args.Handled && !args.Cancelled && _thresholds.TryGetIncapThreshold(ent, out var health))
            _xeno.HealDamage((ent, null), health.Value * ent.Comp.Heal);
    }

    private void OnResinSplashHit(Entity<CMUMutationResinSplashComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || _timing.CurTime < ent.Comp.NextSplash)
            return;

        foreach (var target in args.HitEntities)
        {
            if (!_xeno.CanAbilityAttackTarget(ent, target) || HasComp<XenoComponent>(target))
                continue;

            if (!_plasma.TryRemovePlasma(ent.Owner, ent.Comp.PlasmaCost))
                return;

            ent.Comp.NextSplash = _timing.CurTime + ent.Comp.Cooldown;
            var center = _transform.GetMoverCoordinates(target).SnapToGrid(EntityManager);
            foreach (var coordinates in OpenTiles(target, center, 1))
            {
                if (!_rmcMap.HasAnchoredEntityEnumerator<XenoConstructComponent>(coordinates))
                    _hive.SetSameHive(ent.Owner, Spawn(ent.Comp.Resin, coordinates));
            }

            return;
        }
    }

    private void ScaleParasiteStun(EntityUid uid, float multiplier)
    {
        if (TerminatingOrDeleted(uid) || !TryComp(uid, out XenoParasiteThrowerComponent? thrower))
            return;

        thrower.ThrownParasiteStunDuration *= multiplier;
        Dirty(uid, thrower);
    }

    private void UpdateBorrowedTime()
    {
        var borrows = EntityQueryEnumerator<CMUMutationBorrowedTimeComponent>();
        while (borrows.MoveNext(out var uid, out var borrowed))
        {
            if (borrowed.Active && !HasComp<InCriticalGraceComponent>(uid))
            {
                borrowed.Active = false;
                Dirty(uid, borrowed);
                _movementSpeed.RefreshMovementSpeedModifiers((uid, null));
            }

            if (borrowed.Spent && !borrowed.Active && _damageable.GetTotalDamage(uid) <= 0)
            {
                borrowed.Spent = false;
                Dirty(uid, borrowed);
            }
        }
    }

    private void OnBorrowedShutdown(Entity<CMUMutationBorrowedTimeComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Active = false;
        if (!TerminatingOrDeleted(ent))
            _movementSpeed.RefreshMovementSpeedModifiers((ent.Owner, null));
    }

    private void OnIngrainedShutdown(Entity<CMUMutationIngrainedEvasionComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Evasion = 0;
        if (!TerminatingOrDeleted(ent))
            _evasionModifiers.RefreshEvasionModifiers(ent.Owner);
    }

    private void UpdateGlances()
    {
        var glances = EntityQueryEnumerator<CMUMutationPassingGlanceComponent, DamageEvasionComponent>();
        while (glances.MoveNext(out var uid, out var glance, out var evasion))
        {
            if (!evasion.EvasionActive || _mobState.IsIncapacitated(uid))
            {
                glance.Dazed.Clear();
                continue;
            }

            _mobs.Clear();
            _lookup.GetEntitiesInRange(Transform(uid).Coordinates, glance.Range, _mobs);
            foreach (var mob in _mobs)
            {
                if (_xeno.CanAbilityAttackTarget(uid, mob) && !_standing.IsDown(mob.Owner) && glance.Dazed.Add(mob))
                    _daze.TryDaze(mob, glance.Daze, true);
            }
        }
    }

    private void OnDebilitatingHit(Entity<CMUMutationDebilitatingStrikeComponent> ent, ref XenoLeapHitEvent args)
    {
        if (HasComp<XenoActiveInvisibleComponent>(ent))
            Slash(ent, args.Hit, ent.Comp.SlashMultiplier);
    }

    private void ChangeInvisibilityCost(EntityUid uid, FixedPoint2 cost)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoTurnInvisibleComponent? invisible))
            _invisibility.CMUAddCost((uid, invisible), cost);
    }

    private void OnAmbushGetPiercing(Entity<CMUMutationAmbushComponent> ent, ref CMGetArmorPiercingEvent args)
    {
        // An attack ends the invisibility, but only once it has done its damage.
        if (TryComp(ent, out XenoActiveInvisibleComponent? active) && TryComp(ent, out XenoTurnInvisibleComponent? invisible) &&
            invisible.Duration - (active.ExpiresAt - _timing.CurTime) >= ent.Comp.Delay)
            args.Piercing += ent.Comp.ArmorPiercing;
    }

    private void OnMaulHit(Entity<CMUMutationMaulComponent> ent, ref XenoLeapHitEvent args)
    {
        Slash(ent, args.Hit, ent.Comp.SlashMultiplier);
    }

    private void SetMobileFortify(EntityUid uid, bool mobile)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out XenoFortifyComponent? fortify))
            _fortify.CMUSetMobile((uid, fortify), mobile);
    }
}
