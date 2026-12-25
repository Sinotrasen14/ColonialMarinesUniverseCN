using System.Linq;
using Content.Server._RMC14.Dropship;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.CMU14.Threats;
using Content.Shared.Coordinates.Helpers;
using Robust.Shared.Map;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.RoundStatistics;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem
{
    [Dependency] private DropshipSystem _crashDropship = default!;
    [Dependency] private XenoEvolutionSystem _crashEvolution = default!;
    [Dependency] private AccessReaderSystem _crashAccess = default!;
    private EntityUid? _crashOmaha;

    public bool CrashEvacuationStarted => Active() is { Crash: true, CrashShip: { } ship } &&
        TryComp<CrashOmahaComponent>(ship, out var crash) && crash.Evacuating;

    private bool UpdateCrashRoute(CMUNuclearWarRuleComponent rule)
    {
        if (rule.CrashShip == null)
        {
            if (_crashOmaha is not { } ship || _surface is not { } surface ||
                !_crashDropship.StartCrashRoute(ship, surface))
            {
                Finish(rule, CMURoundStatisticsWinner.Draw, "cmu-crash-route-error");
                return false;
            }
            rule.CrashShip = ship;
        }

        if (!TryComp<CrashOmahaComponent>(rule.CrashShip, out var crash))
        {
            Finish(rule, CMURoundStatisticsWinner.Xeno, "cmu-crash-ship-lost");
            return false;
        }

        _crashDropship.RefreshCrashUi(rule.CrashShip.Value);
        if (!crash.Landed)
            PrepareCrashHive(rule);
        return crash.Landed;
    }

    private void SetupCrashFunds(CMUNuclearWarRuleComponent rule)
    {
        _requisitions.ChangeBudget(NuclearRules.CrashStartingFunds - _requisitions.GetFunds("govfor"), "govfor");
        rule.CrashNextIncome = Timing.CurTime + TimeSpan.FromSeconds(NuclearRules.CrashIncomeSeconds);
    }

    /// <summary>Crash has no requisitions crew, so anyone may use its airdrop consoles and tablets.</summary>
    private void UnlockCrashAirdrops()
    {
        var query = AllEntityQuery<CMUAirdropConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
            UnlockCrashAirdrop(uid);
    }

    private void OnAirdropConsoleInit(Entity<CMUAirdropConsoleComponent> ent, ref MapInitEvent args)
    {
        if (Active() is { Crash: true })
            UnlockCrashAirdrop(ent);
    }

    private void UnlockCrashAirdrop(EntityUid console)
    {
        if (TryComp(console, out AccessReaderComponent? access))
            _crashAccess.SetActive((console, access), false);
    }

    private void PayCrashIncome(CMUNuclearWarRuleComponent rule)
    {
        if (Timing.CurTime < rule.CrashNextIncome)
            return;

        rule.CrashNextIncome += TimeSpan.FromSeconds(NuclearRules.CrashIncomeSeconds);
        _requisitions.ChangeBudget(NuclearRules.CrashIncome(_players.PlayerCount), "govfor");
    }

    private void PrepareCrashHive(CMUNuclearWarRuleComponent rule)
    {
        EntityCoordinates? hiveLocation = null;
        var occupied = new List<EntityCoordinates>();
        var larvae = EntityQueryEnumerator<XenoComponent, MobStateComponent, TransformComponent>();
        while (larvae.MoveNext(out var uid, out _, out var mob, out var transform))
        {
            if (mob.CurrentState == MobState.Dead || !IsHiveFighter(uid) || !_planet.IsOnPlanetLevel(transform))
                continue;
            hiveLocation ??= transform.Coordinates;
            occupied.Add(transform.Coordinates);
            if (MetaData(uid).EntityPrototype?.ID == "CMXenoLarva" &&
                TryComp<XenoEvolutionComponent>(uid, out var evolution) && rule.CrashInitialLarvae.Add(uid))
                _crashEvolution.SetPoints((uid, evolution), evolution.Max);
        }

        if (rule.CrashHivePrepared || hiveLocation is not { } location || MainHive() is not { } hive)
            return;
        rule.CrashHivePrepared = true;
        _boons.CMUAddRoyalResin(hive, StartingResin);

        // Use existing threat deployment sites near the hive as the initial defended positions.
        var sites = new List<EntityCoordinates>();
        var markers = EntityQueryEnumerator<ThreatSpawnMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var transform))
        {
            if (marker.ThirdParty || !string.IsNullOrEmpty(marker.ID) ||
                !_xforms.InRange(location, transform.Coordinates, 60f) ||
                occupied.Any(coordinates => _xforms.InRange(coordinates, transform.Coordinates, 2f)))
                continue;
            var site = transform.Coordinates.SnapToGrid(EntityManager);
            if (!sites.Contains(site))
                sites.Add(site);
        }

        string[] structures = ["CMUHiveLarvaSilo", "CMUHiveLarvaSilo", "CMUHivePheromoneTower", "CMUHiveMinionSpawner"];
        for (var index = 0; index < Math.Min(sites.Count, structures.Length); index++)
        {
            var site = sites[index];
            _hive.SetHive(Spawn("XenoHiveWeedsSource", site), hive);
            var structure = Spawn(structures[index], site);
            _hive.SetHive(structure, hive);
            if (TryComp<XenoPheromonesObjectComponent>(structure, out var pheromones))
                SetTowerPheromones((structure, pheromones), pheromones.Pheromones);
        }
    }

    private void CheckCrashPopulation(CMUNuclearWarRuleComponent rule, bool checkVictory = true)
    {
        var livingMarines = 0;
        var livingXenos = 0;
        var query = EntityQueryEnumerator<MobStateComponent>();
        while (query.MoveNext(out var uid, out var mob))
        {
            if (mob.CurrentState == MobState.Dead)
                continue;
            if (IsHiveFighter(uid))
                livingXenos++;
            else if (Marine(uid) && !_threat.IsEliminated(uid, mob))
                livingMarines++;
        }

        rule.HadMarines |= livingMarines > 0;
        rule.HadXenos |= livingXenos > 0;
        if (checkVictory && rule.Deadline == null && rule.HadMarines && livingMarines == 0)
        {
            Finish(rule, CMURoundStatisticsWinner.Xeno, "cmu-crash-xeno-major");
            return;
        }

        if (checkVictory && rule.Deadline == null && TryComp<CrashOmahaComponent>(rule.CrashShip, out var crash) && crash.Evacuated)
        {
            Finish(rule, CMURoundStatisticsWinner.Xeno, "cmu-crash-xeno-minor");
            return;
        }

        if (Timing.CurTime < rule.CrashNextLarvaCheck || !TryComp<HiveComponent>(_distress.TheHive, out var hive))
            return;
        rule.CrashNextLarvaCheck = Timing.CurTime + TimeSpan.FromMinutes(2);
        var desired = Math.Max(2, (int) Math.Ceiling(livingMarines / 2.46));
        if (livingXenos + hive.BurrowedLarva < desired)
            _hive.ChangeBurrowedLarva((_distress.TheHive, hive), 1);
    }

    private void FinishCrashDetonation(CMUNuclearWarRuleComponent rule)
    {
        if (rule.Target is not { } bomb || !Exists(bomb) || !_planet.IsOnPlanetLevel(Transform(bomb)))
        {
            Detonate(rule);
            Finish(rule, CMURoundStatisticsWinner.Xeno, "cmu-crash-wrong-nuke");
            return;
        }

        var escaped = false;
        if (rule.CrashShip is { } ship && TryComp<CrashOmahaComponent>(ship, out var crash) &&
            crash.Evacuating && !_planet.IsOnPlanetLevel(Transform(ship)))
        {
            var marines = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
            while (marines.MoveNext(out var uid, out var mob, out var transform))
            {
                if (transform.GridUid != ship || !Marine(uid) || _threat.IsEliminated(uid, mob))
                    continue;
                escaped = true;
                break;
            }
        }
        Detonate(rule);
        Finish(rule, CMURoundStatisticsWinner.Govfor, escaped ? "cmu-crash-marine-major" : "cmu-crash-marine-minor");
    }
}
