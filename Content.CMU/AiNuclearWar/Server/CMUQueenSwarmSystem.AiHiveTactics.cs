using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Shields;
using Content.Shared._RMC14.Xenonids.AcidShroud;
using Content.Shared._RMC14.Xenonids.Blitz;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Crippling;
using Content.Shared._RMC14.Xenonids.Empower;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Paralyzing;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Bone;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Slowing;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Standard;
using Content.Shared._RMC14.Xenonids.Punch;
using Content.Shared._RMC14.Xenonids.Rage;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.ScissorCut;
using Content.Shared._RMC14.Xenonids.Soak;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.FixedPoint;
using Content.Shared.Stunnable;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Picks which caste ability a member of the AI hive uses, and at whom.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;

    /// <summary>The farthest abilities are used from, except the boiler's glob.</summary>
    private const float AbilityRange = 7;

    /// <summary>A leap away from an enemy covers this much, and is used when one is this close.</summary>
    private const float EscapeLeap = 5;
    private const float EscapeDistance = 4;

    /// <summary>How close to each other enemies have to be for one glob to catch them.</summary>
    private const float GlobRadius = 2.5f;

    /// <summary>A ravager that empowered itself waits this long for more enemies to come close.</summary>
    private static readonly TimeSpan EmpowerPatience = TimeSpan.FromSeconds(3);

    /// <summary>The shares of their plasma at which drones start and stop emitting pheromones.</summary>
    private const float PheromonesStart = 0.6f;
    private const float PheromonesStop = 0.3f;

    private readonly List<(EntityUid Uid, Vector2 Position)> _abilityEnemies = new();
    private readonly List<(Entity<ActionComponent> Action, BaseActionEvent Event, int Priority)> _abilityChoices = new();

    /// <param name="Distance">To the enemy it fights, or the nearest one when it falls back.</param>
    /// <param name="Down">That enemy cannot fight back right now.</param>
    /// <param name="Health">The share of its own health that is left.</param>
    private readonly record struct AbilityMoment(EntityUid Target, MapCoordinates Here, MapCoordinates Enemy,
        float Distance, bool Down, float Health);

    /// <summary>Uses the ready ability that does the most in this moment of a fight, or helps a hurt member get away.</summary>
    public void UseAbility(EntityUid member)
    {
        RegenRangedPlasma(member);
        RegenBuilderPlasma(member);
        UpdatePheromones(member);
        if (GoOnAttacking(member) || IsCasting(member) || TryHelpAlly(member) || !TryComp(member, out CMUSwarmAgentComponent? agent))
            return;

        EntityUid target;
        var escaping = false;
        if (!agent.ClawsInPassing && TryComp(member, out NPCMeleeCombatComponent? combat))
        {
            target = combat.Target;
        }
        else if (agent.RangedTarget is { } ranged && agent.RangedUntil > _timing.CurTime)
        {
            target = ranged;
        }
        else if (agent.Refuge != null && !agent.RefugeToRecharge && !HasComp<XenoRestingComponent>(member))
        {
            FindAbilityEnemies(member, agent, AbilityRange);
            if (NearestAbilityEnemy(member) is not { } nearest)
                return;

            target = nearest;
            escaping = true;
        }
        else
        {
            StandDown(member);
            return;
        }

        var reach = AbilityReach(member);
        if (TerminatingOrDeleted(target) || !_mobState.IsAlive(target) || IsProtectedCapture(target))
            return;

        var here = _transform.GetMapCoordinates(member);
        var there = _transform.GetMapCoordinates(target);
        var distance = (there.Position - here.Position).Length();
        if (here.MapId != there.MapId || distance > reach || !_actionBlocker.CanAttack(member, target) ||
            !_interaction.InRangeUnobstructed(member, target, reach))
            return;

        if (!escaping)
            FindAbilityEnemies(member, agent, reach);

        var moment = new AbilityMoment(target, here, there, distance, IsDown(target), HealthShare(member));
        _abilityChoices.Clear();
        foreach (var action in _actions.GetActions(member))
        {
            if (!_actions.ValidAction(action) || _actions.GetEvent(action) is not { } ev)
                continue;

            var priority = escaping ? EscapePriority(member, ev, moment) : FightPriority(member, ev, moment);
            if (priority > 0)
                _abilityChoices.Add((action, ev, priority));
        }

        _abilityChoices.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        foreach (var (action, ev, _) in _abilityChoices)
        {
            if (TryPerform(member, action, ev, moment, escaping))
                return;
        }
    }

    /// <returns>False when nothing happened, so another one may still work.</returns>
    private bool TryPerform(EntityUid member, Entity<ActionComponent> action, BaseActionEvent ev, AbilityMoment moment, bool escaping)
    {
        if ((ev is XenoBombardActionEvent ? BestGlobTarget(member, moment) : AbilityTarget(member, ev, moment)) is not { } target)
            return false;

        // Those who spit only ever leap to get away.
        EntityCoordinates? away = null;
        if (ev is XenoLeapActionEvent && (escaping || IsRanged(member)))
        {
            away = FindRetreat(member, moment.Here, moment.Enemy, EscapeLeap);
            if (away == null)
                return false;
        }

        var attempt = new ActionAttemptEvent(member);
        RaiseLocalEvent(action, ref attempt);
        if (attempt.Cancelled || !_rmcActions.CanUseActionPopup(member, action, target))
            return false;

        _actions.SetEventTarget(action, target);
        if (away is { } spot && ev is WorldTargetActionEvent world)
        {
            world.Target = spot;
            world.Entity = null;
        }

        _actions.PerformAction(member, action, ev, predicted: false);
        if (TryHoldAttack(member, ev, moment))
            return true;

        // The vanguard's blitz has no cooldown until its second half.
        if (!IsCasting(member))
            return HasComp<XenoLeapingComponent>(member) || _actions.IsCooldownActive(action.Comp);

        _steering.Unregister(member);
        return true;
    }

    /// <summary>How much an ability would do now. Zero for nothing.</summary>
    private int FightPriority(EntityUid member, BaseActionEvent ev, AbilityMoment moment)
    {
        var distance = moment.Distance;
        var up = !moment.Down;
        switch (ev)
        {
            // Protection first, but not before it is needed.
            case XenoDefensiveShieldActionEvent:
                return distance <= 3 || moment.Health < 0.8f ? 90 : 0;
            case XenoSoakActionEvent:
                return distance <= 5 && moment.Health < 0.85f ? 80 : 0;
            case XenoAcidShroudActionEvent:
                // It cannot bombard for a while afterwards.
                return distance <= 3 ? 85 : 0;
            case XenoEmpowerActionEvent:
                return EmpowerPriority(member, moment);

            // Getting to the enemy. Whoever is down already needs no second knock.
            case XenoTurnInvisibleActionEvent:
                return distance > 2 && !HasComp<XenoActiveInvisibleComponent>(member) ? 75 : 0;
            case XenoLeapActionEvent:
                if (!TryComp(member, out XenoLeapComponent? leap))
                    return 0;
                // The second half of a blitz hits everyone around it.
                if (TryComp(member, out XenoBlitzComponent? blitz) && blitz.Dashed)
                    return blitz.SlashReady && distance <= blitz.Range ? 76 : 0;
                if (IsRanged(member))
                    return distance <= 2.5f ? 88 : 0;
                return distance > 1.5f && (up || distance > 3) && leap.Range >= FixedPoint2.New(distance) &&
                       (!leap.KnockdownRequiresInvisibility || HasComp<XenoActiveInvisibleComponent>(member))
                    ? 70
                    : 0;
            case XenoLungeActionEvent:
                return distance is > 1.5f and <= 5 && up ? 70 : 0;
            case XenoChargeActionEvent:
                return distance is > 2.5f and <= 6 ? 70 : 0;

            // Hitting several at once.
            case XenoTailSweepActionEvent:
                return distance > 1.5f ? 0 : EnemiesAround(moment.Here.Position, 1.5f) > 1 ? 78 : up ? 40 : 0;
            case XenoDirectionalStompActionEvent:
                return distance > 2.5f ? 0 : EnemiesAround(moment.Enemy.Position, 2) > 1 ? 78 : up ? 45 : 0;
            case XenoScissorCutActionEvent:
                return distance > 3 ? 0 : HasComp<XenoSuperEmpoweredComponent>(member) ? 65 : 35;
            case XenoBombardActionEvent:
                return distance > 3 ? 60 : 0;
            case XenoAcidBallActionEvent:
                // It falls short of anyone farther away.
                return distance > 2 && distance <= (CompOrNull<XenoAcidBallComponent>(member)?.MaxRange ?? 6)
                    ? EnemiesAround(moment.Enemy.Position, 2) > 1 ? 62 : 50
                    : 0;
            case XenoSprayAcidActionEvent:
                return distance <= 5 ? 55 : 0;

            // The next slash stuns or hurts more, so these come before other ways to hurt.
            case XenoParalyzingSlashActionEvent:
                return distance <= 2 && up && !HasComp<VictimBeingParalyzedComponent>(moment.Target) ? 68 : 0;
            case XenoCripplingStrikeActionEvent:
                // It makes a berserker faster as well.
                return distance <= (HasComp<XenoRageComponent>(member) ? 5 : 2) ? 66 : 0;

            case XenoPunchActionEvent:
                return distance <= 1.5f ? 55 : 0;
            case XenoHeadbuttActionEvent:
                return distance <= 3 && up ? 50 : 0;
            case XenoFlingActionEvent:
                // This takes the enemy out of its own reach, which only helps when it is outnumbered or hurt.
                // A berserker heals by it.
                return distance <= 1.5f && up && (HasComp<XenoRageComponent>(member) || moment.Health < 0.6f || EnemiesAround(moment.Here.Position, 3) > 1) ? 58 : 0;

            case XenoScatteredSpitActionEvent:
                return distance is > 1 and <= 6 && up ? 48 : 0;
            case XenoChargeSpitActionEvent:
                return distance <= 6 ? 46 : 0;
            case XenoBoneChipsActionEvent:
                return distance > 1.5f ? 40 : 0;
            case XenoTailStabEvent:
                return distance <= 2.5f ? 30 : 0;
            case XenoSlowingSpitActionEvent:
                return distance > 1.5f && up ? 25 : 0;
            case XenoSpitActionEvent:
                return 20;
            default:
                return StrainPriority(member, ev, moment);
        }
    }

    /// <summary>The same for a hurt member on its way to heal: it hides, leaps off, or shakes off who is on it.</summary>
    private int EscapePriority(EntityUid member, BaseActionEvent ev, AbilityMoment moment)
    {
        return ev switch
        {
            XenoTurnInvisibleActionEvent => HasComp<XenoActiveInvisibleComponent>(member) ? 0 : 90,
            XenoDefensiveShieldActionEvent => 85,
            XenoTailSweepActionEvent when moment is { Distance: <= 1.5f, Down: false } => 80,
            XenoFlingActionEvent when moment is { Distance: <= 1.5f, Down: false } => 75,
            XenoDirectionalStompActionEvent when moment is { Distance: <= 2.5f, Down: false } => 70,
            XenoLeapActionEvent when moment is { Distance: <= EscapeDistance, Down: false } && CompOrNull<XenoBlitzComponent>(member)?.Dashed != true => 60,
            _ => StrainEscapePriority(member, ev, moment),
        };
    }

    private int EmpowerPriority(EntityUid member, AbilityMoment moment)
    {
        if (!TryComp(member, out XenoEmpowerComponent? empower))
            return 0;

        var around = EnemiesAround(moment.Here.Position, empower.Range);
        if (!empower.ActivatedOnce)
            return moment.Distance <= 4 ? 83 : 0;

        // Every enemy in range when it is used again adds to the shield, and a few of them to its strength.
        return around >= empower.SuperThreshold || around > 0 && empower.FirstActivationAt + EmpowerPatience <= _timing.CurTime ? 83 : 0;
    }

    private void FindAbilityEnemies(EntityUid member, CMUSwarmAgentComponent agent, float range)
    {
        _abilityEnemies.Clear();
        foreach (var enemy in NearbyEnemies(member, agent, range))
        {
            if (_mobState.IsAlive(enemy) && !IsProtectedCapture(enemy) && !_hive.FromSameHive(member, enemy))
                _abilityEnemies.Add((enemy, _transform.GetMapCoordinates(enemy).Position));
        }
    }

    private int EnemiesAround(Vector2 position, float range)
    {
        var count = 0;
        foreach (var (_, at) in _abilityEnemies)
        {
            if ((at - position).LengthSquared() <= range * range)
                count++;
        }

        return count;
    }

    private EntityUid? NearestAbilityEnemy(EntityUid member)
    {
        var here = _transform.GetMapCoordinates(member).Position;
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var (enemy, at) in _abilityEnemies)
        {
            var distance = (at - here).LengthSquared();
            if (distance >= best)
                continue;

            nearest = enemy;
            best = distance;
        }

        return nearest;
    }

    /// <summary>The enemy in the thickest crowd a boiler can hit, or the one it fights if none stands in a bigger one.</summary>
    private EntityUid BestGlobTarget(EntityUid member, AbilityMoment moment)
    {
        var target = moment.Target;
        var most = EnemiesAround(moment.Enemy.Position, GlobRadius);
        foreach (var (enemy, at) in _abilityEnemies)
        {
            var distance = (at - moment.Here.Position).Length();
            if (enemy == target || distance is <= 3 or > BombardRange)
                continue;

            var crowd = EnemiesAround(at, GlobRadius);
            if (crowd <= most || !_interaction.InRangeUnobstructed(member, enemy, BombardRange))
                continue;

            target = enemy;
            most = crowd;
        }

        return target;
    }

    private bool IsDown(EntityUid target) => HasComp<KnockedDownComponent>(target) || HasComp<StunnedComponent>(target);

    /// <summary>Has one drone among those that fight together make the others faster and stronger.</summary>
    private void UpdatePheromones(EntityUid member)
    {
        if (!HasComp<XenoPheromonesComponent>(member) || HasComp<CMUSwarmBuilderComponent>(member) ||
            !TryComp(member, out XenoPlasmaComponent? plasma) || plasma.MaxPlasma <= 0)
            return;

        if (_pheromones.ActiveMode(member) != null)
        {
            // The rest is for weeds.
            if (!_plasma.HasPlasma((member, plasma), plasma.MaxPlasma * PheromonesStop))
                _pheromones.DeactivatePheromones(member);
        }
        else if (_plasma.HasPlasma((member, plasma), plasma.MaxPlasma * PheromonesStart) && HasComp<NPCMeleeCombatComponent>(member) &&
                 !HasComp<XenoFrenzyPheromonesComponent>(member))
        {
            _pheromones.TryStartFrenzy(member);
        }
    }
}
