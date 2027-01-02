using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Coordinates;
using Content.Shared.Examine;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;

public sealed partial class CMUXenoShrikeSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedRMCFlammableSystem _flammable = default!;
    [Dependency] private SharedXenoHealSystem _heal = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly HashSet<Entity<ItemComponent>> _items = new();
    private readonly HashSet<Entity<TileFireComponent>> _fires = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUXenoShrikeComponent, MobStateChangedEvent>(OnShrikeMobStateChanged);
        SubscribeLocalEvent<CMUXenoShrikeComponent, CMUXenoPsychicFlingActionEvent>(OnFling);
        SubscribeLocalEvent<CMUXenoShrikeComponent, CMUXenoUnrelentingForceActionEvent>(OnForce);
        SubscribeLocalEvent<CMUXenoShrikeComponent, CMUXenoPsychicCureActionEvent>(OnCure);
    }

    private void OnFling(Entity<CMUXenoShrikeComponent> xeno, ref CMUXenoPsychicFlingActionEvent args)
    {
        if (args.Handled || !_xeno.CanAbilityAttackTarget(xeno, args.Target) && !CMUCanFlingAlly(xeno, args.Target))
            return;

        if (TooBig(args.Target))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-fling-too-big", ("target", args.Target)), xeno, xeno,
                PopupType.MediumCaution);
            return;
        }

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        _audio.PlayPvs(xeno.Comp.PsychicSound, xeno);
        _popup.PopupEntity(Loc.GetString("cmu-xeno-shrike-flung"), args.Target, args.Target, PopupType.MediumCaution);
        if (!CMUTryFling(xeno, args.Target))
            Fling(xeno, args.Target, _transform.GetMapCoordinates(xeno), xeno.Comp.FlingParalyze, xeno.Comp.FlingDistance);
    }

    private void OnForce(Entity<CMUXenoShrikeComponent> xeno, ref CMUXenoUnrelentingForceActionEvent args)
    {
        if (args.Handled || !_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        _audio.PlayPvs(xeno.Comp.ForceSound, xeno);
        _popup.PopupEntity(Loc.GetString("cmu-xeno-shrike-force", ("xeno", xeno)), xeno, PopupType.MediumCaution);
        if (!CMUStartForce(xeno))
            DoForce(xeno, xeno.Comp.ForceDistance);
    }

    private void DoForce(Entity<CMUXenoShrikeComponent> xeno, float distance)
    {
        var forward = _transform.GetWorldRotation(xeno).ToWorldVec();
        var coords = xeno.Owner.ToCoordinates();
        var range = xeno.Comp.ForceLength + xeno.Comp.ForceHalfWidth;

        _mobs.Clear();
        _lookup.GetEntitiesInRange(coords, range, _mobs);
        foreach (var mob in _mobs)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, mob) || TooBig(mob) || !InForce(xeno, mob, forward))
                continue;

            // Everyone goes the way the Shrike faces, not outwards from it.
            var target = _transform.GetMapCoordinates(mob);
            Fling(xeno, mob, new MapCoordinates(target.Position - forward, target.MapId), xeno.Comp.ForceParalyze,
                distance);
        }

        _items.Clear();
        _lookup.GetEntitiesInRange(coords, range, _items, LookupFlags.Uncontained);
        foreach (var item in _items)
        {
            // Parasites are items too.
            if (HasComp<MobStateComponent>(item) || Transform(item).Anchored || !InForce(xeno, item, forward))
                continue;

            _throwing.TryThrow(item, forward * distance, xeno.Comp.ThrowSpeed, xeno, pushbackRatio: 0,
                compensateFriction: true, recoil: false, playSound: false);
        }

        _fires.Clear();
        _lookup.GetEntitiesInRange(coords, range, _fires);
        foreach (var fire in _fires)
        {
            if (InForce(xeno, fire, forward))
                _flammable.ScaleTileFireDuration(fire.AsNullable(), xeno.Comp.ForceFireMultiplier);
        }
    }

    private void OnCure(Entity<CMUXenoShrikeComponent> xeno, ref CMUXenoPsychicCureActionEvent args)
    {
        var target = args.Target;
        if (args.Handled || !HasComp<XenoComponent>(target) ||
            target != xeno.Owner && !_hive.FromSameHive(xeno.Owner, target))
        {
            return;
        }

        if (_mobState.IsDead(target))
        {
            _popup.PopupClient(Loc.GetString("cmu-xeno-shrike-cure-dead"), xeno, xeno, PopupType.MediumCaution);
            return;
        }

        // Like every other xeno heal, it does nothing for someone burning.
        if (_flammable.IsOnFire(target))
        {
            _popup.PopupClient(Loc.GetString("cmu-xeno-shrike-cure-fire"), xeno, xeno, PopupType.MediumCaution);
            return;
        }

        if (!_xeno.CanHeal(target) || !_thresholds.TryGetIncapThreshold(target, out var threshold))
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var healed = CMUMissingHealth(target, threshold.Value * xeno.Comp.CurePercentage);
        _heal.Heal(target, threshold.Value * xeno.Comp.CurePercentage);
        CMUAfterCure(xeno, target, healed);

        // A xeno still in critical condition stays down.
        if (_mobState.IsAlive(target))
        {
            _stun.TryClearStunAndKnockdown(target);
            RemComp<RMCSlowdownComponent>(target);
            RemComp<RMCSuperSlowdownComponent>(target);
        }

        _audio.PlayPvs(xeno.Comp.PsychicSound, target);
        SpawnAttachedTo(xeno.Comp.CureEffect, target.ToCoordinates());
        _popup.PopupEntity(Loc.GetString("cmu-xeno-shrike-cured"), target, target, PopupType.Medium);
    }

    private bool TooBig(EntityUid target)
    {
        return _size.TryGetSize(target, out var size) && size >= RMCSizes.Big;
    }

    /// <summary>Whether the target is in the rectangle ahead of the Shrike with no wall between them.</summary>
    private bool InForce(Entity<CMUXenoShrikeComponent> xeno, EntityUid target, Vector2 forward)
    {
        var offset = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(xeno);
        var ahead = Vector2.Dot(offset, forward);
        var aside = MathF.Abs(offset.X * forward.Y - offset.Y * forward.X);
        return ahead >= 0 && ahead <= xeno.Comp.ForceLength && aside <= xeno.Comp.ForceHalfWidth &&
               _examine.InRangeUnOccluded(xeno, target);
    }

    private void Fling(EntityUid xeno, EntityUid target, MapCoordinates from, TimeSpan paralyze, float distance)
    {
        _rmcPulling.TryStopAllPullsFromAndOn(target);
        _stun.TryParalyze(target, _xeno.TryApplyXenoDebuffMultiplier(target, paralyze), true);
        _size.KnockBack(target, from, distance, distance, Comp<CMUXenoShrikeComponent>(xeno).ThrowSpeed);
    }
}
