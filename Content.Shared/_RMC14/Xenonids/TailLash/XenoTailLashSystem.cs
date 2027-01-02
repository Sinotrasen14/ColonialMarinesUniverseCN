using System.Numerics;
using Content.Shared.CMU14.XenoMutations; // CMU14
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Slow;
using Content.Shared.CMU14.Yautja.Slow; // CMU14
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared._RMC14.Xenonids.TailLash;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;

namespace Content.Shared._RMC14.Xenonids.Tail_Lash;

public sealed partial class XenoTailLashSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private RMCSlowSystem _slow = default!;
    [Dependency] private CMUYautjaSlowSystem _yautjaSlow = default!; // CMU14
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private CMUMutationFlungSystem _cmuFlung = default!; // CMU14
    [Dependency] private RMCPullingSystem _pulling = default!;

    private readonly HashSet<EntityUid> _areaHits = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoTailLashComponent, XenoTailLashActionEvent>(OnTailLashAction);
        SubscribeLocalEvent<XenoTailLashComponent, XenoTailLashDoAfterEvent>(OnTailLashDoAfter);
    }

    private void OnTailLashAction(Entity<XenoTailLashComponent> xeno, ref XenoTailLashActionEvent args)
    {
        if (args.Handled)
            return;

        if (!_plasma.HasPlasmaPopup(xeno.Owner, xeno.Comp.Cost))
            return;

        // CMU14: Keep the telegraph in the attacker's deck frame throughout windup.
        if (Transform(xeno).GridUid is not { } gridId ||
            !TryComp(gridId, out MapGridComponent? grid) ||
            _transform.GetMapId(args.Target) != Transform(xeno).MapID)
            return;

        var xenoCoord = _transform.WithEntityId(Transform(xeno).Coordinates, gridId);
        var delta = _transform.WithEntityId(args.Target, gridId).Position - xenoCoord.Position;
        if (delta.LengthSquared() < 0.000001f)
            return;

        var direction = delta.ToAngle() - Angle.FromDegrees(90);
        var area = Box2.CenteredAround(xenoCoord.Position, new(xeno.Comp.Width, xeno.Comp.Height)).Translated(new(0, (xeno.Comp.Height / 2) + 0.5f));
        var rot = new Box2Rotated(area, direction, xenoCoord.Position); // Correct the angle

        bool valid = false;

        var bounds = rot.CalcBoundingBox();

        foreach (var tile in _map.GetLocalTilesIntersecting(gridId, grid, rot)) // CMU14
        {
            if (!_interaction.InRangeUnobstructed(xeno.Owner, _turf.GetTileCenter(tile), xeno.Comp.Width * xeno.Comp.Height, collisionMask:CollisionGroup.MobMask)) //Range arbitiary, just needs to reach
                continue;

            valid = true;

            if (_net.IsClient)
                continue;

            var spawn = xeno.Comp.Effect;
            if (!bounds.Encloses(Box2.CenteredAround(_turf.GetTileCenter(tile).Position, Vector2.One)))
                spawn = xeno.Comp.EffectEdge;
            SpawnAtPosition(spawn, _turf.GetTileCenter(tile));
        }

        if (!valid)
        {
            _popup.PopupEntity(Loc.GetString("rmc-xeno-tail-lash-no-room"), xeno, xeno, PopupType.MediumCaution);
            return;
        }

        xeno.Comp.Area = rot;
        xeno.Comp.AreaGrid = gridId; // CMU14

        var ar = new DoAfterArgs(EntityManager, xeno, xeno.Comp.Windup, new XenoTailLashDoAfterEvent(), xeno)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent
        };

        _doAfter.TryStartDoAfter(ar);
    }

    private void OnTailLashDoAfter(Entity<XenoTailLashComponent> xeno, ref XenoTailLashDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || xeno.Comp.Area == null ||
            Transform(xeno).GridUid is not { } gridId || gridId != xeno.Comp.AreaGrid || // CMU14
            !_plasma.TryRemovePlasmaPopup(xeno.Owner, xeno.Comp.Cost))
        {
            xeno.Comp.Area = null;
            return;
        }

        EnsureComp<XenoSweepingComponent>(xeno);

        DoCooldown(xeno);

        if (_net.IsClient)
            return;

        args.Handled = true;
        // CMU14: EntityLookup expects world bounds, including any ship motion since the warning.
        var local = xeno.Comp.Area.Value;
        var worldOrigin = Vector2.Transform(local.Origin, _transform.GetWorldMatrix(gridId));
        var world = new Box2Rotated(local.Box.Translated(worldOrigin - local.Origin),
            local.Rotation + _transform.GetWorldRotation(gridId), worldOrigin);
        _areaHits.Clear();
        _lookup.GetEntitiesIntersecting(gridId, world, _areaHits, LookupFlags.Dynamic | LookupFlags.Static);
        foreach (var ent in _areaHits)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, ent))
                continue;

            if (!_interaction.InRangeUnobstructed(xeno.Owner, ent, xeno.Comp.Width * xeno.Comp.Height, collisionMask: CollisionGroup.MobMask)) //Ditto
                continue;

            if (_size.TryGetSize(ent, out var size) && size >= RMCSizes.Big)
                continue;

            _stun.TryParalyze(ent, _xeno.TryApplyXenoDebuffMultiplier(ent, xeno.Comp.StunTime), true);
            if (!_yautjaSlow.TryApply(ent, xeno.Comp.YautjaSlow)) // CMU14
                _slow.TrySlowdown(ent, _xeno.TryApplyXenoDebuffMultiplier(ent, xeno.Comp.SlowTime));

            _pulling.TryStopAllPullsFromAndOn(ent);

            var origin = _transform.GetMapCoordinates(xeno);
            _size.KnockBack(ent, origin, xeno.Comp.FlingDistance, xeno.Comp.FlingDistance, 10);
            _cmuFlung.TryWallBang(xeno, ent); // CMU14: mutations
        }

        xeno.Comp.Area = null;
        Dirty(xeno);
    }

    private void DoCooldown(Entity<XenoTailLashComponent> xeno)
    {
        foreach (var (actionId, action) in _rmcActions.GetActionsWithEvent<XenoTailLashActionEvent>(xeno))
        {
            _actions.SetCooldown(actionId, xeno.Comp.Cooldown);
        }
    }
}
