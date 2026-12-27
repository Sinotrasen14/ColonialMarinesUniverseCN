using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids.Heatshield;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared.Atmos.Components;
using Content.Shared.DoAfter;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed partial class CMURunnerCombatComponent
{
    public TimeSpan NextFireCheck, SprayExpected;
}

public sealed partial class CMURunnerCombatSystem
{
    [Dependency] private FlammableSystem _nativeFire = default!;

    private bool SevereFire(EntityUid uid)
    {
        if (!TryComp<FlammableComponent>(uid, out var burning) || !burning.OnFire ||
            !TryComp<OnFireComponent>(uid, out var fire) || HasComp<XenoHeatshieldComponent>(uid)) return false;

        // Compare the next two ticks to remaining health. Small burns can
        // wait until recovery without spending a stun in the firing lane.
        var tick = FlammableSystem.XenoBurnTickScale(fire.Intensity, burning.FireStacks, fire.Duration) *
                   burning.Damage.GetTotal().Float() / 2;
        return tick >= 6 || _thresholds.TryGetIncapThreshold(uid, out var hp) &&
            tick * 2 >= (hp.Value.Float() - _damage.GetTotalDamage(uid).Float()) * .1;
    }

    private bool RespondToFire(EntityUid uid, CMURunnerCombatComponent brain, TimeSpan now)
    {
        if (now < brain.NextFireCheck || HasComp<XenoLeapingComponent>(uid) ||
            HasComp<XenoActiveLungeComponent>(uid)) return false;
        brain.NextFireCheck = now + TimeSpan.FromSeconds(.2);
        if (SevereFire(uid))
        {
            if (HasComp<StunnedComponent>(uid)) return true;
            if (brain.RestingInCover) LeaveRest(uid, brain);
            if (HasComp<SteppingOnFireComponent>(uid) && LeaveFlames(uid, brain)) return true;
            if (!_nativeFire.Resist(uid)) return false;
            _flames.DoStopDropRollAnimation(uid);
            _steering.Unregister(uid);
            CountAbility(brain, "StopDropRoll");
            brain.PlanReason = "Roll to extinguish a dangerous burn";
            return true;
        }

        if (!TryComp<XenoSprayAcidComponent>(uid, out var spray) || HasComp<ActiveDoAfterComponent>(uid) ||
            HasComp<StunnedComponent>(uid) || HasComp<XenoRestingComponent>(uid) ||
            !TryComp<CMUCasteCombatComponent>(uid, out var kit) ||
            TryComp<CMUCasteCoordinationComponent>(uid, out var a) && (a.Withdrawing || a.Bombarding)) return false;
        var here = _xform.GetMapCoordinates(uid);
        foreach (var ally in _lookup.GetEntitiesInRange<CMURunnerCombatComponent>(here, spray.Range))
        {
            var id = ally.Owner;
            if (uid == id || ally.Comp.SprayExpected > now || !_mob.IsAlive(id) ||
                !SevereFire(id) || !_coordinationHive.FromSameHive(uid, id) ||
                !_interaction.InRangeUnobstructed(uid, id, spray.Range) ||
                HasBallisticCover(here, _xform.GetMapCoordinates(id))) continue;
            foreach (var action in kit.Attacks.Keys)
            {
                if (action.Id is not ("ActionXenoSprayAcid" or "ActionXenoSprayAcidBoiler" or
                    "ActionXenoSprayAcidPraetorian" or "ActionXenoSprayAcidWarden") ||
                    !TryCasteAction(uid, brain, id, action.Id, _xform.GetMoverCoordinates(id))) continue;
                var distance = Vector2.Distance(here.Position, _xform.GetWorldPosition(id));
                ally.Comp.SprayExpected = now + spray.DoAfter + spray.Delay * Math.Ceiling(distance) +
                                          TimeSpan.FromSeconds(.5);
                brain.PlanReason = "Spray acid to extinguish a burning ally";
                return true;
            }
        }
        return false;
    }

    private bool LeaveFlames(EntityUid uid, CMURunnerCombatComponent brain)
    {
        var here = _xform.GetMoverCoordinates(uid);
        if (!TryComp<MapGridComponent>(here.EntityId, out var map)) return false;
        var (layer, mask) = _physics.GetHardCollision(uid);
        var posts = NearbyPosts(uid, here);
        EntityCoordinates? best = null;
        var score = float.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var angle = MathF.Tau * i / 8;
            var tile = (here.Position.Floored() + new Vector2(.5f) +
                        new Vector2(MathF.Cos(angle), MathF.Sin(angle))).Floored();
            var floor = new EntityCoordinates(here.EntityId, tile.X + .5f, tile.Y + .5f);
            var hot = false;
            foreach (var id in _exitMaps.GetAnchoredEntities(here.EntityId, map, tile))
                if (HasComp<TileFireComponent>(id)) hot = true;
            if (hot || !ClearReturnStep(uid, here, floor, layer, mask)) continue;
            var cost = Vector2.Distance(here.Position, floor.Position) + Crowding(posts, floor.Position);
            if (cost >= score) continue;
            score = cost;
            best = floor;
        }
        if (best is not {} exit) return false;
        Move(uid, exit, .12f, immediate: true);
        brain.PlanReason = "Leave burning floor before rolling";
        return true;
    }
}
