using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.XenoMutations;

/// <summary>The mutation effects only the server runs: healing, plasma and pheromones.</summary>
public sealed partial class CMUMutationServerEffectsSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private XenoSystem _xeno = default!;

    private const string PheromonesAction = "CMUActionMutationPheromones";

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUMutationRegenerationComponent, DamageChangedEvent>(OnRegenerationDamaged);
        SubscribeLocalEvent<CMUMutationVampirismComponent, MeleeHitEvent>(OnVampirismMeleeHit);

        SubscribeLocalEvent<CMUMutationIonizeComponent, ComponentStartup>(OnIonizeStartup);
        SubscribeLocalEvent<CMUMutationIonizeComponent, ComponentShutdown>(OnIonizeShutdown);

        SubscribeLocalEvent<CMUMutationPheromonesComponent, ComponentStartup>(OnPheromonesStartup);
        SubscribeLocalEvent<CMUMutationPheromonesComponent, ComponentShutdown>(OnPheromonesShutdown);
        SubscribeLocalEvent<CMUMutationPheromonesComponent, MobStateChangedEvent>(OnPheromonesMobStateChanged);
        SubscribeLocalEvent<CMUMutationPheromonesComponent, CMUMutationPheromonesActionEvent>(OnPheromonesAction);
        SubscribeLocalEvent<CMUMutationPheromonesComponent, CMUMutationPheromonesChosenEvent>(OnPheromonesChosen);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var regens = EntityQueryEnumerator<CMUMutationRegenerationComponent>();
        while (regens.MoveNext(out var uid, out var regen))
        {
            if (now < regen.NextHeal)
                continue;

            regen.NextHeal = now + regen.Interval;
            if (!_mobState.IsDead(uid))
                HealShare(uid, regen.HealFraction, 0);
        }
    }

    private void OnRegenerationDamaged(Entity<CMUMutationRegenerationComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            ent.Comp.NextHeal = _timing.CurTime + ent.Comp.DamagePause;
    }

    /// <summary>
    ///     Heals a share of TGMC's max health: the point a xeno goes down, or for castes that die outright, the
    ///     point they die.
    /// </summary>
    private void HealShare(EntityUid xeno, float fraction, float minimum)
    {
        if (!_xeno.CanHeal(xeno) ||
            !_thresholds.TryGetThresholdForState(xeno, MobState.Critical, out var health) &&
            !_thresholds.TryGetThresholdForState(xeno, MobState.Dead, out health))
            return;

        var amount = FixedPoint2.Max(health.Value * fraction, minimum);
        var heal = _rmcDamageable.DistributeTypes(xeno, -amount);
        _damageable.TryChangeDamage(xeno, heal, true, origin: xeno, tool: xeno);
    }

    private void OnVampirismMeleeHit(Entity<CMUMutationVampirismComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (HasComp<InfectableComponent>(hit) && !_mobState.IsDead(hit) &&
                _xeno.CanGainRewardsFromTarget(ent.Owner, hit))
            {
                HealShare(ent, ent.Comp.HealFraction, ent.Comp.MinHeal);
                return;
            }
        }
    }

    private void OnIonizeStartup(Entity<CMUMutationIonizeComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp(ent, out XenoPlasmaComponent? plasma) || plasma.MaxPlasma <= 0)
            return;

        ent.Comp.BaseMaxPlasma = plasma.MaxPlasma;
        _plasma.CMUSetMaxPlasma((ent, plasma),
            (int) MathF.Round(plasma.MaxPlasma * ent.Comp.MaxPlasmaMultiplier));
    }

    private void OnIonizeShutdown(Entity<CMUMutationIonizeComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || ent.Comp.BaseMaxPlasma is not { } max ||
            !TryComp(ent, out XenoPlasmaComponent? plasma))
            return;

        _plasma.CMUSetMaxPlasma((ent, plasma), max);
    }

    private void OnPheromonesStartup(Entity<CMUMutationPheromonesComponent> ent, ref ComponentStartup args)
    {
        var emitter = SpawnAttachedTo(ent.Comp.Emitter, new EntityCoordinates(ent, Vector2.Zero));
        _hive.SetSameHive(ent.Owner, emitter);
        ent.Comp.EmitterUid = emitter;
        ent.Comp.Action = _actions.AddAction(ent, PheromonesAction);
    }

    private void OnPheromonesShutdown(Entity<CMUMutationPheromonesComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.EmitterUid);
        if (ent.Comp.Action is { } action && !TerminatingOrDeleted(ent))
            _actions.RemoveAction(action);
    }

    private void OnPheromonesMobStateChanged(Entity<CMUMutationPheromonesComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive && ent.Comp.EmitterUid is { } emitter)
            RemComp<XenoActivePheromonesComponent>(emitter);
    }

    private void OnPheromonesAction(Entity<CMUMutationPheromonesComponent> ent, ref CMUMutationPheromonesActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var options = Enum.GetValues<XenoPheromones>()
            .Select(type => new DialogOption(Loc.GetString("cmu-mutation-pheromones-" + type),
                new CMUMutationPheromonesChosenEvent(type)))
            .Append(new DialogOption(Loc.GetString("cmu-mutation-pheromones-stop"),
                new CMUMutationPheromonesChosenEvent(null)))
            .ToList();
        _dialog.OpenOptions(ent, Loc.GetString("cmu-mutation-pheromones-title"), options);
    }

    private void OnPheromonesChosen(Entity<CMUMutationPheromonesComponent> ent, ref CMUMutationPheromonesChosenEvent args)
    {
        if (ent.Comp.EmitterUid is not { } emitter || !TryComp(emitter, out XenoPheromonesObjectComponent? obj))
            return;

        if (args.Pheromones is not { } type || !Enum.IsDefined(type))
        {
            RemComp<XenoActivePheromonesComponent>(emitter);
            _popup.PopupEntity(Loc.GetString("cmu-mutation-pheromones-stopped"), ent, ent);
            return;
        }

        if (_mobState.IsIncapacitated(ent))
            return;

        _pheromones.CMUSetObjectPheromones((emitter, obj), type);
        _popup.PopupEntity(Loc.GetString("cmu-mutation-pheromones-started",
            ("pheromones", Loc.GetString("cmu-mutation-pheromones-" + type))), ent, ent);
    }
}
