using System.Linq;
using System.Numerics;
using Content.Server._RMC14.Xenonids.Despoiler;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Abduct;
using Content.Shared._RMC14.Xenonids.AcidMine;
using Content.Shared._RMC14.Xenonids.Alchemist;
using Content.Shared._RMC14.Xenonids.Bulwark;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Charge.CursorCharge;
using Content.Shared._RMC14.Xenonids.Cleave;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Despoiler;
using Content.Shared._RMC14.Xenonids.Dislocate;
using Content.Shared._RMC14.Xenonids.Dodge;
using Content.Shared._RMC14.Xenonids.Energy;
using Content.Shared._RMC14.Xenonids.Eviscerate;
using Content.Shared._RMC14.Xenonids.FightOrFlight;
using Content.Shared._RMC14.Xenonids.Finesse;
using Content.Shared._RMC14.Xenonids.Flurry;
using Content.Shared._RMC14.Xenonids.ForTheHive;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Heatshield;
using Content.Shared._RMC14.Xenonids.Hedgehog;
using Content.Shared._RMC14.Xenonids.HighGallop;
using Content.Shared._RMC14.Xenonids.Impale;
using Content.Shared._RMC14.Xenonids.Pierce;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Shotgun;
using Content.Shared._RMC14.Xenonids.Rage;
using Content.Shared._RMC14.Xenonids.Reaper;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Sentinel;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.TailFountain;
using Content.Shared._RMC14.Xenonids.TailJab;
using Content.Shared._RMC14.Xenonids.TailSeize;
using Content.Shared._RMC14.Xenonids.TailTrip;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
using Content.Shared._RMC14.Xenonids.Tantrum;
using Content.Shared._RMC14.Xenonids.Venator;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Bull;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Gambler;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>What the strains, the bull, the reaper and the despoiler of the AI hive do with abilities only they have.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private SharedRMCFlammableSystem _flammable = default!;
    [Dependency] private XenoChargerMovementSystem _charger = default!;
    [Dependency] private XenoDespoilerAcidBarrageSystem _barrage = default!;
    [Dependency] private XenoHeatshieldSystem _heatshield = default!;

    /// <summary>How far those that help others look for one.</summary>
    private const float AllyRange = 4;

    /// <summary>Healing costs a healer much of its own health, so only a healthy one heals those that need it badly.</summary>
    private const float HealerHealth = 0.9f;
    private const float PatientHealth = 0.5f;

    /// <summary>A despoiler holds its barrage this long. Longer adds projectiles, but it is slow meanwhile.</summary>
    private static readonly TimeSpan BarrageHold = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<XenoComponent>> _abilityAllies = new();

    private int StrainPriority(EntityUid member, BaseActionEvent ev, AbilityMoment moment)
    {
        var distance = moment.Distance;
        var up = !moment.Down;
        switch (ev)
        {
            // Bull: it charges for as long as it has plasma, and knocks down whoever it runs into.
            case CMUXenoBullChargeActionEvent mode:
                return mode.Mode == CMUXenoBullChargeMode.Headbutt && TryComp(member, out CMUXenoBullChargeComponent? bull) &&
                       bull.Mode != mode.Mode
                    ? 92
                    : 0;
            case XenoToggleChargingActionEvent:
                return distance > 3 && !HasComp<ActiveXenoToggleChargingComponent>(member) ? 72 : 0;

            // Reaper
            case XenoCarrionMantleActionEvent:
                return moment.Health < 0.75f && FleshResin(member) >= 100 ? 82 : 0;
            case XenoFleshBloomActionEvent:
                // It stands still for three seconds, so not with an enemy on it.
                return distance > 3 && FleshResin(member) >= 100 && EnemiesAround(moment.Enemy.Position, 2) > 1 ? 57 : 0;
            case XenoRaptureActionEvent:
                return distance <= 3 ? 56 : 0;
            case XenoReaperRedGasActionEvent:
                return distance > 1.5f && FleshResin(member) >= 60 ? 45 : 0;

            // Despoiler
            case XenoDespoilerCatalyzeActionEvent:
                return distance <= 5 && TryComp(member, out XenoDespoilerComponent? despoiler) && !despoiler.NextAbilityEmpowered &&
                       CompOrNull<XenoDespoilerHypertensionComponent>(member)?.Stacks > 0
                    ? 80
                    : 0;
            case XenoDespoilerCausticEmbraceActionEvent:
                // The plain leap always covers three tiles, and the empowered one reaches five.
                var embrace = CompOrNull<XenoDespoilerComponent>(member)?.NextAbilityEmpowered == true ? 5 : 3.5f;
                return distance > 1.5f && distance <= embrace ? 70 : 0;
            case XenoDespoilerOozingWoundsActionEvent:
                return distance > 2 ? 0 : EnemiesAround(moment.Here.Position, 2) > 1 ? 78 : 60;
            case XenoDespoilerAcidBarrageActionEvent:
                return distance > 2 ? 52 : 0;

            // Drones
            case XenoResinSurgeActionEvent:
                return distance > 2 && distance <= 6 ? 35 : 0;
            case CMUXenoGambleActionEvent:
                return TryComp(member, out CMUXenoGamblerComponent? gambler) && gambler.SpinStart == null ? 65 : 0;
            case CMUXenoGambleExplodeActionEvent:
                return distance <= 2 && EnemiesAround(moment.Here.Position, 2) > 1 ? 60 : 0;

            // Acider: it blows up once the time is over, and keeps fighting until then. Using it again would stop it.
            case XenoForTheHiveActionEvent:
                return distance <= 4 && !HasComp<ActiveForTheHiveComponent>(member) && TryComp(member, out ForTheHiveComponent? last) &&
                       Energy(member) is var acid && acid >= last.Minimum && (acid >= 350 || moment.Health < 0.7f)
                    ? 76
                    : 0;

            // Heatshield: it only uses the heat of fires set by others. Setting itself alight could kill it.
            case XenoAbsorbActionEvent:
                return TryComp(member, out XenoHeatshieldComponent? heat) && heat.Absorbing != _flammable.IsOnFire(member) ? 86 : 0;
            case XenoFireSweepActionEvent:
                return distance <= 4 && _heatshield.CanSweepTarget(member, Transform(moment.Target).Coordinates) ? 72 : 0;
            case XenoFuelJumpActionEvent:
                return distance is > 3 and <= 6 && TryComp(member, out XenoHeatshieldComponent? fuel) && fuel.Heat >= fuel.FuelJumpHeatCost
                    ? 68
                    : 0;
            case XenoThermoregulationActionEvent:
                return distance <= 2.5f && _flammable.IsOnFire(member) ? 62 : 0;

            // Toxic sentinel
            case XenoToxicSlashActionEvent:
                return distance <= 2 ? 66 : 0;
            case XenoDrainStingActionEvent:
                return distance <= 1.5f && Intoxication(moment.Target) >= 10 ? 67 : 0;
            case XenoToxicSpitActionEvent:
                return distance > 1.5f ? 45 : 0;

            // Bulwark: the plates protect it while it is shot at, and come down where it can hit back.
            case XenoEncasedPlatesActionEvent:
                if (!TryComp(member, out XenoBulwarkComponent? plates))
                    return 0;
                return plates.Encased ? distance <= 1.5f ? 79 : 0 : distance > 2 && moment.Health < 0.8f ? 83 : 0;
            case XenoReflectiveShieldActionEvent:
                return TryComp(member, out XenoBulwarkComponent? shield) && shield.Encased && !shield.Reflecting && distance > 1.5f ? 84 : 0;
            case XenoPlateBashActionEvent:
                return up && distance <= (CompOrNull<XenoBulwarkComponent>(member)?.Encased == true ? 1.5f : 3) ? 68 : 0;
            case XenoBulwarkTailSwingActionEvent:
                return distance > 1.5f || CompOrNull<XenoBulwarkComponent>(member)?.Encased == true ? 0 :
                    EnemiesAround(moment.Here.Position, 1.75f) > 1 ? 78 : up ? 45 : 0;

            // Vampire
            case XenoFlurryActionEvent:
                return distance <= 2 ? 57 : 0;
            case XenoTailJabActionEvent:
                return distance <= 2.5f ? 56 : 0;

            // Venator: each stored charge has it take more damage, so it stores no more than two.
            case XenoVenatorSpitActionEvent { StopAtTarget: true }:
                return distance <= 6 && !up ? 54 : 30;
            case XenoVenatorSpitActionEvent { Shots: > 1 }:
                return distance <= 3.5f ? 56 : 0;
            case XenoVenatorSpitActionEvent:
                return 50;
            case XenoStoreAcidActionEvent:
                return distance > 3 && TryComp(member, out XenoVenatorComponent? venator) && venator.AcidCharges < 2 &&
                       venator.StoreAcidLockedUntil <= _timing.CurTime
                    ? 20
                    : 0;

            // Alchemist: its claws make chemicals too, so it only stops to make some on the way.
            case XenoTailInjectionActionEvent:
                return distance <= 2 && Chemicals(member) >= 6 ? 64 : 0;
            case XenoProduceChemicalActionEvent:
                return distance > 4 && Chemicals(member) < 6 && CompOrNull<XenoAlchemistComponent>(member)?.Producing == false ? 40 : 0;

            // Berserker: it is rooted while it prepares this, and more rage makes that shorter and the hit harder.
            case XenoEviscerateActionEvent:
                return distance <= 1.5f && TryComp(member, out XenoRageComponent? rage) && rage.Rage > (up ? 2 : 0) ? 74 : 0;

            // Hedgehog: shards are its armor, and shedding them stops new ones from growing for a while.
            case ActionXenoSpikeShieldEvent:
                return distance <= 4 && moment.Health < 0.85f && TryComp(member, out XenoSpikeShieldComponent? spikes) &&
                       Energy(member) >= spikes.ShardCost
                    ? 86
                    : 0;
            case ActionXenoSpikeShedEvent:
                return Energy(member) >= 200 && EnemiesAround(moment.Here.Position, 3) > 1 ? 76 : 0;

            // Charger
            case XenoCursorChargingActionEvent:
                return distance > 3 && !HasComp<XenoChargerStateComponent>(member) ? 72 : 0;
            case XenoStompActionEvent:
                return distance > 2.5f ? 0 : EnemiesAround(moment.Here.Position, 2.5f) > 1 ? 78 : up ? 50 : 0;

            // Valkyrie
            case XenoFightOrFlightActionEvent:
                return AnyAllyDown(member) ? 81 : 0;
            case XenoHighGallopActionEvent:
                return distance > 2.5f ? 0 : EnemiesAround(moment.Enemy.Position, 1.5f) > 1 ? 78 : up ? 58 : 0;
            case XenoTantrumActionEvent:
                return distance <= 4 && !HasComp<TantrumingComponent>(member) && TryComp(member, out XenoTantrumComponent? tantrum) &&
                       Energy(member) >= tantrum.FuryCost && TantrumAlly(member) != null
                    ? 77
                    : 0;

            // Dancer: what it marked with its claws is hit twice, or stunned.
            case XenoDodgeActionEvent:
                return distance <= 5 ? 82 : 0;
            case XenoTailTripActionEvent:
                return distance <= 2 && up ? HasComp<XenoMarkedComponent>(moment.Target) ? 68 : 62 : 0;
            case XenoImpaleActionEvent:
                return distance > 2 ? 0 : HasComp<XenoMarkedComponent>(moment.Target) ? 66 : 60;

            // Vanguard
            case XenoPierceActionEvent:
                return distance <= 3 ? 56 : 0;
            case XenoCleaveActionEvent cleave:
                if (distance > 1.5f || !up)
                    return 0;
                // Both share a cooldown. It throws away who it cannot take on, and holds on to everyone else.
                var outmatched = moment.Health < 0.6f || EnemiesAround(moment.Here.Position, 3) > 1;
                return cleave.Flings == outmatched ? 58 : 0;

            // Oppressor
            case XenoTailSeizeActionEvent:
                return distance is > 1.5f and <= 3 && up ? 71 : 0;
            case XenoAbductActionEvent:
                return distance is > 2 and <= 6 && up ? EnemiesAround(moment.Enemy.Position, 1.5f) > 1 ? 74 : 64 : 0;
            case XenoTailLashActionEvent:
                return distance <= 2.5f && up && (moment.Health < 0.6f || EnemiesAround(moment.Enemy.Position, 1.5f) > 1) ? 73 : 0;
            case XenoDislocateActionEvent:
                // It roots who is down, and knocks back who is not.
                return distance > 1.5f ? 0 : up ? 40 : 60;

            // Sapper
            case XenoDeployTrapsActionEvent:
                return distance > 2.5f && up ? 64 : 0;
            case XenoAcidMineActionEvent:
                return distance <= 1.5f ? 0 : EnemiesAround(moment.Enemy.Position, 1.5f) > 1 || !up ? 62 : 50;
            case XenoAcidShotgunActionEvent:
                return distance <= 5 ? 55 : 0;
            default:
                return 0;
        }
    }

    private int StrainEscapePriority(EntityUid member, BaseActionEvent ev, AbilityMoment moment)
    {
        var (distance, up) = (moment.Distance, !moment.Down);
        switch (ev)
        {
            case XenoEncasedPlatesActionEvent:
                // They slow it down.
                return CompOrNull<XenoBulwarkComponent>(member)?.Encased == true ? 95 : 0;
            case XenoDodgeActionEvent:
                return 88;
            case XenoToggleChargingActionEvent:
                return HasComp<ActiveXenoToggleChargingComponent>(member) ? 0 : 86;
            case XenoCarrionMantleActionEvent:
                return FleshResin(member) >= 100 ? 85 : 0;
            case ActionXenoSpikeShieldEvent:
                return TryComp(member, out XenoSpikeShieldComponent? spikes) && Energy(member) >= spikes.ShardCost ? 84 : 0;
            case ActionXenoSpikeShedEvent:
                // It is faster without them.
                return distance <= 4 && Energy(member) >= 50 ? 70 : 0;
            case XenoHighGallopActionEvent:
                return distance <= 2.5f && up ? 80 : 0;
            case XenoBulwarkTailSwingActionEvent:
                return distance <= 1.5f && up ? 80 : 0;
            case XenoTailTripActionEvent:
                return distance <= 2 && up ? 79 : 0;
            case XenoTailLashActionEvent:
                return distance <= 2.5f && up ? 78 : 0;
            case XenoCleaveActionEvent { Flings: true }:
                return distance <= 1.5f && up ? 76 : 0;
            case XenoDrainStingActionEvent:
                return distance <= 1.5f && Intoxication(moment.Target) >= 10 ? 75 : 0;
            case XenoDislocateActionEvent:
                return distance <= 1.5f ? 74 : 0;
            case XenoTailJabActionEvent:
                return distance <= 2.5f && up ? 73 : 0;
            case XenoDespoilerOozingWoundsActionEvent:
                return distance <= 2.5f ? 72 : 0;
            case XenoDeployTrapsActionEvent:
                return distance > 1.5f && up ? 71 : 0;
            default:
                return 0;
        }
    }

    /// <summary>Who an ability is used on. Null when there is nobody it would help.</summary>
    private EntityUid? AbilityTarget(EntityUid member, BaseActionEvent ev, AbilityMoment moment) => ev switch
    {
        XenoCarrionMantleActionEvent => member,
        XenoTantrumActionEvent => TantrumAlly(member),
        _ => moment.Target,
    };

    /// <summary>Goes on with an attack that its caste aims or holds: the despoiler's barrage and the charger's charge.</summary>
    private bool GoOnAttacking(EntityUid member)
    {
        if (TryComp(member, out XenoDespoilerChargingBarrageComponent? barrage))
        {
            if (barrage.StartedAt + BarrageHold > _timing.CurTime)
                return true;

            var at = CompOrNull<NPCMeleeCombatComponent>(member)?.Target is { } enemy && !TerminatingOrDeleted(enemy)
                ? GetNetCoordinates(_transform.GetMoverCoordinates(enemy))
                : barrage.Target;
            _barrage.ReleaseCharge(member, at);
            return true;
        }

        if (!TryComp(member, out XenoChargerStateComponent? charge))
            return false;

        if (charge.MoveState == XenoChargerMoveState.Charging &&
            (CompOrNull<NPCMeleeCombatComponent>(member)?.Target is not { } target || !AimCharge(member, charge, target)))
            _charger.ResetToIdle(member);

        return true;
    }

    /// <returns>False when there is nothing to charge at any more, or it has run past.</returns>
    private bool AimCharge(EntityUid member, XenoChargerStateComponent charge, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || !_mobState.IsAlive(target))
            return false;

        var from = _transform.GetMapCoordinates(member);
        var to = _transform.GetMapCoordinates(target);
        var way = to.Position - from.Position;
        if (from.MapId != to.MapId || way.LengthSquared() < 0.01f)
            return false;

        var heading = new Angle(way);
        if (!charge.HeadingInitialized)
        {
            charge.CurrentHeading = heading;
            charge.HeadingInitialized = true;
        }
        else if (Vector2.Dot(charge.CurrentHeading.ToVec(), way) < 0)
        {
            return false;
        }

        charge.TargetHeading = heading;
        Dirty(member, charge);
        return true;
    }

    /// <summary>Starts what has to be held or aimed once its action was used.</summary>
    private bool TryHoldAttack(EntityUid member, BaseActionEvent ev, AbilityMoment moment)
    {
        switch (ev)
        {
            case XenoDespoilerAcidBarrageActionEvent when HasComp<XenoDespoilerArmedBarrageComponent>(member):
                _barrage.StartCharge(member, GetNetCoordinates(_transform.GetMoverCoordinates(moment.Target)));
                return true;
            case XenoCursorChargingActionEvent when TryComp(member, out XenoChargerStateComponent? charge):
                if (!AimCharge(member, charge, moment.Target))
                    _charger.ResetToIdle(member);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Heals a badly hurt ally beside it, or puts out one that burns. It does so in a fight or not.</summary>
    private bool TryHelpAlly(EntityUid member)
    {
        foreach (var action in _actions.GetActions(member).ToArray())
        {
            if (_actions.GetEvent(action) is not { } ev || ev is not (XenoApplySalveActionEvent or XenoTailFountainActionEvent) ||
                !_actions.ValidAction(action))
                continue;

            var heals = ev is XenoApplySalveActionEvent;
            if (heals && HealthShare(member) < HealerHealth)
                continue;

            FindAllies(member, 2);
            EntityUid? neediest = null;
            var worst = PatientHealth;
            foreach (var ally in _abilityAllies)
            {
                var health = heals ? HealthShare(ally) : 0;
                if (health >= worst || _flammable.IsOnFire(ally.Owner) == heals || heals && HasComp<XenoBeingHealedComponent>(ally) ||
                    !_interaction.InRangeUnobstructed(member, ally.Owner, 2))
                    continue;

                neediest = ally.Owner;
                worst = health;
            }

            if (neediest is not { } patient)
                continue;

            var attempt = new ActionAttemptEvent(member);
            RaiseLocalEvent(action, ref attempt);
            if (attempt.Cancelled || !_rmcActions.CanUseActionPopup(member, action, patient))
                continue;

            _actions.SetEventTarget(action, patient);
            _actions.PerformAction(member, action, ev, predicted: false);
            if (_actions.IsCooldownActive(action.Comp))
                return true;
        }

        return false;
    }

    /// <summary>Ends the stances that make it slow once nobody is there to fight.</summary>
    private void StandDown(EntityUid member)
    {
        if (CompOrNull<XenoBulwarkComponent>(member)?.Encased == true)
            Toggle<XenoEncasedPlatesActionEvent>(member);
        else if (CompOrNull<XenoHeatshieldComponent>(member)?.Absorbing == true && !_flammable.IsOnFire(member))
            Toggle<XenoAbsorbActionEvent>(member);
    }

    private void Toggle<T>(EntityUid member) where T : BaseActionEvent
    {
        foreach (var action in _rmcActions.GetActionsWithEvent<T>(member).ToArray())
        {
            if (_actions.ValidAction(action))
                _actions.PerformAction(member, action, predicted: false);
        }
    }

    private void FindAllies(EntityUid member, float range)
    {
        _abilityAllies.Clear();
        _lookup.GetEntitiesInRange(Transform(member).Coordinates, range, _abilityAllies);
        _abilityAllies.RemoveWhere(ally => ally.Owner == member || !_mobState.IsAlive(ally) || !_hive.FromSameHive(member, ally.Owner));
    }

    private bool AnyAllyDown(EntityUid member)
    {
        FindAllies(member, AllyRange);
        return _abilityAllies.Any(ally => IsDown(ally));
    }

    /// <summary>An ally that would fight better for it. Valkyries cannot enrage each other.</summary>
    private EntityUid? TantrumAlly(EntityUid member)
    {
        FindAllies(member, AllyRange);
        foreach (var ally in _abilityAllies)
        {
            if (!HasComp<XenoTantrumComponent>(ally) && !HasComp<TantrumingComponent>(ally) && HasComp<NPCMeleeCombatComponent>(ally))
                return ally.Owner;
        }

        return null;
    }

    private int Energy(EntityUid member) => CompOrNull<XenoEnergyComponent>(member)?.Current ?? 0;

    private int FleshResin(EntityUid member) => CompOrNull<XenoReaperComponent>(member)?.FleshResin ?? 0;

    private int Intoxication(EntityUid target) => CompOrNull<XenoIntoxicatedComponent>(target)?.Stacks ?? 0;

    private int Chemicals(EntityUid member) =>
        TryComp(member, out XenoAlchemistComponent? stock) ? stock.Sagunine + stock.Cholinine + stock.Noctine : 0;
}
