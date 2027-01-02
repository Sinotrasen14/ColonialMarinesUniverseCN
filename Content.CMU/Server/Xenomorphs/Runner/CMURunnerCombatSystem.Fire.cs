using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Heatshield;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos.Components;
using Content.Shared.Interaction;
using Content.Shared.Whitelist;
using Content.Shared.DoAfter;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CMU14.Xenomorphs.Runner;

public sealed partial class CMURunnerCombatComponent
{
    public TimeSpan NextFireCheck;
}

public sealed partial class CMURunnerCombatSystem
{
    [Dependency] private FlammableSystem _nativeFire = default!;

    [Dependency] private ActionBlockerSystem _fireActions = default!;
    [Dependency] private EntityWhitelistSystem _fireWhitelist = default!;

    // A player-controlled patient may have no AI component. Keep the
    // incoming spray reservation only for the lifetime of this burn.
    private readonly Dictionary<EntityUid, TimeSpan> _incomingSprays = new();

    private void OnBurnEnded(Entity<OnFireComponent> ent, ref ComponentShutdown args)
    {
        _incomingSprays.Remove(ent.Owner);
    }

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

        if (HasComp<ActiveDoAfterComponent>(uid) || HasComp<StunnedComponent>(uid) ||
            HasComp<XenoRestingComponent>(uid) || brain.Disengaging || brain.EscapePoint != null ||
            TryComp<CMUCasteCoordinationComponent>(uid, out var a) && (a.Withdrawing || a.Bombarding)) return false;

        var patter = CompOrNull<FirePatterComponent>(uid);
        var canPat = patter != null && now >= patter.LastPat + patter.Cooldown;
        var spray = CompOrNull<XenoSprayAcidComponent>(uid);
        if (!canPat && spray == null) return false;

        var here = _xform.GetMapCoordinates(uid);
        var range = Math.Max(SharedInteractionSystem.InteractionRange, spray?.Range ?? 0);
        EntityUid? sprayTarget = null;
        foreach (var ally in _lookup.GetEntitiesInRange<OnFireComponent>(here, range))
        {
            var id = ally.Owner;
            if (uid == id || !HasComp<XenoComponent>(id) || !_mob.IsAlive(id) ||
                !_coordinationHive.FromSameHive(uid, id) || !SevereFire(id) ||
                !Comp<FlammableComponent>(id).CanExtinguish) continue;

            // A pat can finish a burn without spending plasma. If it takes
            // several pats, a ready spray can intervene during the cooldown.
            if (canPat && TryPatAlly(uid, id, patter!))
            {
                CountAbility(brain, "PatFire");
                brain.PlanReason = "Pat out a burning hive mate with an empty hand";
                return true;
            }
            if (sprayTarget == null && spray != null && _incomingSprays.GetValueOrDefault(id) <= now &&
                _interaction.InRangeUnobstructed(uid, id, spray.Range) &&
                !HasBallisticCover(here, _xform.GetMapCoordinates(id)))
                sprayTarget = id;
        }

        if (sprayTarget is not {} target || spray == null || !TryComp<CMUCasteCombatComponent>(uid, out var kit))
            return false;
        foreach (var action in kit.Attacks.Keys)
        {
            if (action.Id is not ("ActionXenoSprayAcid" or "ActionXenoSprayAcidBoiler" or
                "ActionXenoSprayAcidPraetorian" or "ActionXenoSprayAcidWarden") ||
                !TryCasteAction(uid, brain, target, action.Id, _xform.GetMoverCoordinates(target))) continue;
            var distance = Vector2.Distance(here.Position, _xform.GetWorldPosition(target));
            _incomingSprays[target] = now + spray.DoAfter + spray.Delay * Math.Ceiling(distance) + TimeSpan.FromSeconds(.5);
            brain.PlanReason = "Spray acid to extinguish a burning ally";
            return true;
        }
        return false;
    }

    private bool TryPatAlly(EntityUid uid, EntityUid target, FirePatterComponent patter)
    {
        if (!HasComp<CanBeFirePattedComponent>(target) || _fireWhitelist.IsWhitelistPass(patter.Blacklist, target) ||
            !_interaction.InRangeUnobstructed(uid, target) || !_fireActions.CanComplexInteract(uid) ||
            !_fireActions.CanInteract(uid, target)) return false;

        var original = _casteHands.GetActiveHand(uid);
        var harm = _combat.IsInCombatMode(uid);
        try
        {
            foreach (var hand in _casteHands.EnumerateHands(uid))
            {
                if (_casteHands.TryGetHeldItem(uid, hand, out _)) continue;
                if (hand != original && !_casteHands.TrySetActiveHand(uid, hand)) continue;
                if (harm) _combat.SetInCombatMode(uid, false);
                var previous = patter.LastPat;
                _interaction.InteractHand(uid, target);
                return patter.LastPat > previous;
            }
            return false;
        }
        finally
        {
            if (harm) _combat.SetInCombatMode(uid, true);
            if (_casteHands.GetActiveHand(uid) != original) _casteHands.TrySetActiveHand(uid, original);
        }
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
