using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared.CMU14.Movement;
using Content.Shared.Coordinates;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.Eord;

public sealed partial class CMUUltimateHunterSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _targets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUUltimateHunterComponent, BeforeStatusEffectAddedEvent>(OnBeforeStatus);
        SubscribeLocalEvent<CMUUltimateHunterComponent, BeforeOldStatusEffectAddedEvent>(OnBeforeOldStatus);
        SubscribeLocalEvent<CMUUltimateHunterComponent, KnockDownAttemptEvent>(OnKnockdownAttempt);
        SubscribeLocalEvent<CMUUltimateHunterComponent, CMUGetSlowDurationMultiplierEvent>(OnGetSlowDuration);
        SubscribeLocalEvent<CMUUltimateHunterComponent, CMUHunterWhirlwindActionEvent>(OnWhirlwind);
        SubscribeLocalEvent<CMUHunterBladeComponent, GetMeleeAttackRateEvent>(OnGetAttackRate);
    }

    // Every status effect goes, like in god mode: they are all stuns, slows, blindness and the like.
    private void OnBeforeStatus(Entity<CMUUltimateHunterComponent> ent, ref BeforeStatusEffectAddedEvent args)
    {
        args.Cancelled = true;
    }

    private void OnBeforeOldStatus(Entity<CMUUltimateHunterComponent> ent, ref BeforeOldStatusEffectAddedEvent args)
    {
        args.Cancelled = true;
    }

    private void OnKnockdownAttempt(Entity<CMUUltimateHunterComponent> ent, ref KnockDownAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnGetSlowDuration(Entity<CMUUltimateHunterComponent> ent, ref CMUGetSlowDurationMultiplierEvent args)
    {
        args.Multiplier = 0f;
    }

    private void OnGetAttackRate(Entity<CMUHunterBladeComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        foreach (var held in _hands.EnumerateHeld(args.User))
        {
            if (held == ent.Owner || !HasComp<CMUHunterBladeComponent>(held))
                continue;

            args.Multipliers *= ent.Comp.PairedAttackRate;
            return;
        }
    }

    private void OnWhirlwind(Entity<CMUUltimateHunterComponent> ent, ref CMUHunterWhirlwindActionEvent args)
    {
        if (args.Handled)
            return;

        if (GetBlade(ent) == null)
        {
            _popup.PopupClient(Loc.GetString("cmu-ultimate-hunter-whirlwind-no-blade"), ent, ent);
            return;
        }

        args.Handled = true;
        if (_net.IsClient)
            return;

        ent.Comp.TurnsLeft = ent.Comp.WhirlwindTurns;
        ent.Comp.NextTurn = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<CMUUltimateHunterComponent>();
        while (query.MoveNext(out var uid, out var hunter))
        {
            if (hunter.TurnsLeft <= 0 || _timing.CurTime < hunter.NextTurn)
                continue;

            // Dying or losing both blades ends it.
            if (!_mobState.IsAlive(uid) || GetBlade(uid) is not { } blade)
            {
                hunter.TurnsLeft = 0;
                continue;
            }

            hunter.TurnsLeft--;
            hunter.NextTurn = _timing.CurTime + hunter.WhirlwindInterval;
            Turn((uid, hunter), blade);
        }
    }

    private void Turn(Entity<CMUUltimateHunterComponent> ent, EntityUid blade)
    {
        // Spins the body around once.
        EnsureComp<XenoSweepingComponent>(ent);
        _audio.PlayPvs(ent.Comp.WhirlwindSound, ent);

        _targets.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(ent.Owner), ent.Comp.WhirlwindRange, _targets);
        foreach (var target in _targets)
        {
            if (target.Owner == ent.Owner || _mobState.IsDead(target) ||
                !_interaction.InRangeUnobstructed(ent.Owner, target.Owner, ent.Comp.WhirlwindRange))
            {
                continue;
            }

            _damageable.TryChangeDamage(target, ent.Comp.WhirlwindDamage, origin: ent, tool: blade);
            if (TerminatingOrDeleted(target))
                continue;

            _stun.TryParalyze(target, ent.Comp.WhirlwindKnockdown, true);
            _audio.PlayPvs(ent.Comp.WhirlwindHitSound, target);
            SpawnAttachedTo(ent.Comp.WhirlwindHitEffect, target.Owner.ToCoordinates());
        }
    }

    private EntityUid? GetBlade(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<CMUHunterBladeComponent>(held))
                return held;
        }

        return null;
    }
}
