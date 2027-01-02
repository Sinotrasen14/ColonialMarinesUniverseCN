using System.Linq;
using Content.Server._RMC14.Rules;
using Content.Server.CMU14.Eord;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.GameTicking.Rules;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Sensor;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.CMU14.Threats;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.AiNuclearWar;

public sealed partial class CMUAiHiveRuleSystem : GameRuleSystem<CMUAiHiveRuleComponent>
{
    [Dependency] private CMDistressSignalRuleSystem _distress = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private RMCPlanetSystem _planet = default!;
    [Dependency] private CMUQueenSwarmSystem _swarm = default!;
    [Dependency] private SharedTransformSystem _xforms = default!;

    /// <summary>Another floor counts as this much farther away.</summary>
    private const float FloorDistance = 40;

    /// <summary>Whether the hive of this round is run without players.</summary>
    public bool Active => QueryActiveRules().MoveNext(out _, out _, out _, out _);

    /// <summary>Whether the AI hive can still send xenos, so killing the ones alive does not wipe it out.</summary>
    public bool HoldsOut()
    {
        var query = QueryActiveRules();
        return query.MoveNext(out _, out _, out var rule, out _) && !rule.Failed && !CoreGone(rule);
    }

    private bool CoreGone(CMUAiHiveRuleComponent rule) => rule.Grown is { } core && TerminatingOrDeleted(core);

    protected override void ActiveTick(EntityUid uid, CMUAiHiveRuleComponent rule, GameRuleComponent gameRule, float frameTime)
    {
        if (rule.Failed)
            return;

        if (Timing.CurTime >= rule.NextAbilities)
        {
            rule.NextAbilities = Timing.CurTime + rule.AbilityInterval;
            UseAbilities(rule);
        }

        if (rule.Grown != null && !CoreGone(rule))
        {
            if (rule.Growing)
                rule.AddProgress(rule.ProgressRate * frameTime / 60);
            OrderFastBuilders(rule);
        }

        if (Timing.CurTime < rule.NextOrders)
            return;

        rule.NextOrders = Timing.CurTime + rule.OrderInterval;
        // The war picks its sites once the planet is there.
        var wars = EntityQueryEnumerator<CMUNuclearWarRuleComponent, ActiveGameRuleComponent>();
        if (!wars.MoveNext(out var war, out _) || war.Finished || war.Target == null)
            return;

        if (rule.Grown == null && !GrowCore(rule, war))
            return;

        foreach (var xeno in rule.Xenos.Keys.ToArray())
        {
            if (!TerminatingOrDeleted(xeno) && _mobState.IsAlive(xeno))
                continue;

            rule.Xenos.Remove(xeno);
            rule.PatrolLegs.Remove(xeno);
            rule.Growing = true;
        }

        foreach (var printer in war.Printers)
        {
            if (TryComp(printer, out CMUNuclearPrinterComponent? disk))
                rule.CountStages(printer, disk.Completed);
        }

        if (rule.Growing && !CoreGone(rule))
            RaiseNetworkEvent(new CMUAiHiveProgressEvent(rule.Progress));

        rule.Nodes.RemoveAll(node => TerminatingOrDeleted(node));
        var humans = Humans();
        if (CoreGone(rule))
        {
            if (!rule.CoreLost)
            {
                rule.CoreLost = true;
                // Nothing is left to guard, so everyone attacks.
                foreach (var xeno in rule.Xenos.Keys.ToArray())
                {
                    rule.Xenos[xeno] = CMUAiHiveRole.Raider;
                    _swarm.AvoidCombat(xeno, false);
                }

                ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-ai-nw-core-lost"));
            }
        }
        else if (Timing.CurTime >= rule.NextWave)
        {
            rule.NextWave = Timing.CurTime + rule.WaveInterval;
            SpawnWave(rule, rule.Grown!.Value, humans.Count);
        }

        GiveOrders(rule, war, Prey());
    }

    private void UseAbilities(CMUAiHiveRuleComponent rule)
    {
        var bomb = ArmedBomb();
        List<EntityUid>? prey = null;
        foreach (var (xeno, role) in rule.Xenos)
        {
            if (TerminatingOrDeleted(xeno) || !_mobState.IsAlive(xeno))
                continue;

            var rushes = bomb != null && Rushes(role);
            var mayRetreat = !rushes && !CoreGone(rule) && role != CMUAiHiveRole.Builder;
            _swarm.SetRecharge(xeno, mayRetreat);
            if (!mayRetreat)
                _swarm.StopRetreat(xeno);
            else if (_swarm.NeedsRefuge(xeno, _retreatHealth) && Refuge(rule, xeno, prey ??= Prey()) is { } refuge)
                _swarm.Retreat(xeno, refuge);
            else if (_swarm.NeedsRechargeRefuge(xeno) && Refuge(rule, xeno, prey ??= Prey()) is { } wait && IsClose(xeno, wait))
                _swarm.Retreat(xeno, wait, true);

            _swarm.SetMelting(xeno, rushes ? CMUMeltTargets.Barricades | CMUMeltTargets.Blocking : MeltTargets(role));
            // Weapons near the bomb would keep interrupting whoever defuses it.
            _swarm.SetWeaponArea(xeno, rushes ? bomb : null);
            _swarm.UseAbility(xeno);
            if (role == CMUAiHiveRole.Weeder && rule.Nodes.Count < (NodeLimit ?? rule.MaxNodes) &&
                _swarm.PlantNode(_distress.TheHive, xeno, rule.NodeSpacing) is { } node)
                rule.Nodes.Add(node);
        }
    }

    /// <summary>Those who drop everything for an armed bomb. Guards stay with the core.</summary>
    private static bool Rushes(CMUAiHiveRole role) => role is CMUAiHiveRole.Raider or CMUAiHiveRole.Patrol;

    private EntityUid? ArmedBomb()
    {
        var wars = EntityQueryEnumerator<CMUNuclearWarRuleComponent, ActiveGameRuleComponent>();
        return wars.MoveNext(out var war, out _) && war.Deadline != null && war.Target is { } bomb && !TerminatingOrDeleted(bomb)
            ? bomb
            : null;
    }

    /// <summary>Whether a boiler gets there and back while it cannot bombard anyway.</summary>
    private bool IsClose(EntityUid xeno, EntityUid refuge)
    {
        var from = _xforms.GetMapCoordinates(xeno);
        var to = _xforms.GetMapCoordinates(refuge);
        return from.MapId == to.MapId && (to.Position - from.Position).Length() <= RechargeRefugeRange;
    }

    /// <summary>The closest weed node without humans around, or else the core.</summary>
    private EntityUid? Refuge(CMUAiHiveRuleComponent rule, EntityUid xeno, List<EntityUid> prey)
    {
        var enemies = prey.ConvertAll(human => _xforms.GetMapCoordinates(human));
        var safe = rule.Nodes.FindAll(node =>
        {
            if (TerminatingOrDeleted(node))
                return false;

            var at = _xforms.GetMapCoordinates(node);
            return !enemies.Exists(enemy => enemy.MapId == at.MapId && (enemy.Position - at.Position).Length() < RefugeDistance);
        });
        return Nearest(xeno, safe) ?? rule.Grown;
    }

    private bool GrowCore(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war)
    {
        if (!TryComp(_distress.TheHive, out HiveComponent? hive) || FindSite() is not { } site)
        {
            rule.Failed = true;
            Log.Error("The AI hive needs a xeno spawn marker on the planet.");
            return false;
        }

        var core = Spawn(rule.Core, site);
        // Nobody plays for this hive, lesser drones and burrowed larva included.
        RemComp<HiveLesserSpawnerComponent>(core);
        RemComp<GhostRoleMobSpawnerComponent>(core);
        RemComp<GhostRoleComponent>(core);
        _hive.SetHive(core, _distress.TheHive);
        _hive.SetBurrowedLarvaEnabled((_distress.TheHive, hive), false);
        // The King's cocoon waits for a player.
        war.CocoonSpawned = true;
        rule.Grown = core;
        Log.Info($"The AI hive grew its core at {site}.");
        return true;
    }

    /// <summary>Where players would have started as xenos.</summary>
    private EntityCoordinates? FindSite()
    {
        var leaders = new List<EntityCoordinates>();
        var others = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<ThreatSpawnMarkerComponent, TransformComponent>();
        while (query.MoveNext(out _, out var marker, out var xform))
        {
            if (marker.ThirdParty || marker.ID != string.Empty || !_planet.IsOnPlanetLevel(xform))
                continue;

            (marker.ThreatMarkerType == ThreatMarkerType.Leader ? leaders : others).Add(xform.Coordinates);
        }

        var sites = leaders.Count > 0 ? leaders : others;
        return sites.Count > 0 ? RobustRandom.Pick(sites) : null;
    }

    private void SpawnWave(CMUAiHiveRuleComponent rule, EntityUid core, int humans)
    {
        if (rule.FirstWave == null)
        {
            rule.FirstWave = Timing.CurTime;
            for (var i = 0; rule.Builders > 0 && i < rule.StartBuilders; i++)
            {
                if (!SpawnXeno(rule, core, CMUAiHiveRole.Builder))
                    return;
            }
        }

        var size = rule.WaveSize(humans, Living(rule), rule.Swing(Timing.CurTime - rule.FirstWave.Value));
        for (var i = 0; i < size; i++)
        {
            if (rule.NextRole(humans) is not { } role || !SpawnXeno(rule, core, role))
                return;
        }
    }

    private bool SpawnXeno(CMUAiHiveRuleComponent rule, EntityUid core, CMUAiHiveRole role)
    {
        var caste = role switch
        {
            CMUAiHiveRole.Weeder => rule.Weeder,
            CMUAiHiveRole.Builder => rule.Progress < CMUAiHiveProgress.Starts[(int) CMUAiHiveStage.TierTwo] ? rule.Builder : rule.MasterBuilder,
            _ => PickStrain(rule, RobustRandom.Pick(NextCastes(rule))),
        };
        if (_swarm.SpawnMember(_distress.TheHive, core, caste) is not { } xeno)
            return false;

        rule.Xenos[xeno] = role;
        _swarm.AttackAllHumans(xeno);
        _swarm.AvoidCombat(xeno, role == CMUAiHiveRole.Builder);
        ScaleHealth(xeno, rule.Health);
        MarkAiXeno(xeno);
        return true;
    }

    /// <summary>What comes next if nothing changes until then. Null when nothing will.</summary>
    private CMUAiHiveWave? NextWave(CMUAiHiveRuleComponent rule)
    {
        if (rule.Failed || rule.Grown == null || CoreGone(rule))
            return null;

        var at = rule.NextWave > Timing.CurTime ? rule.NextWave : Timing.CurTime;
        var (ones, twos, threes) = LivingTiers(rule);
        return rule.PlanWave((int) Math.Ceiling((at - Timing.CurTime).TotalSeconds), Humans().Count, Living(rule),
            ones, twos, threes, rule.Swing(at - (rule.FirstWave ?? at)));
    }

    /// <summary>Living xenos of each role.</summary>
    private int[] Living(CMUAiHiveRuleComponent rule)
    {
        var living = new int[Enum.GetValues<CMUAiHiveRole>().Length];
        foreach (var (xeno, role) in rule.Xenos)
        {
            if (!TerminatingOrDeleted(xeno) && _mobState.IsAlive(xeno))
                living[(int) role]++;
        }

        return living;
    }

    private EntProtoId PickStrain(CMUAiHiveRuleComponent rule, EntProtoId caste) =>
        rule.Strains.TryGetValue(caste, out var strains) && strains.Count > 0 && RobustRandom.Prob(rule.StrainChance)
            ? RobustRandom.Pick(strains)
            : caste;

    /// <summary>The caste whose place a strain took, or the caste itself.</summary>
    public static string? BaseCaste(CMUAiHiveRuleComponent rule, string? caste)
    {
        foreach (var (normal, strains) in rule.Strains)
        {
            if (strains.Exists(strain => strain.Id == caste))
                return normal.Id;
        }

        return caste;
    }

    private List<EntProtoId> NextCastes(CMUAiHiveRuleComponent rule)
    {
        var (ones, twos, threes) = LivingTiers(rule);
        return rule.Castes(rule.Progress, ones, twos, threes);
    }

    /// <summary>Living xenos of each tier that fight.</summary>
    private (int Ones, int Twos, int Threes) LivingTiers(CMUAiHiveRuleComponent rule)
    {
        var (ones, twos, threes) = (0, 0, 0);
        foreach (var (xeno, role) in rule.Xenos)
        {
            // Those have castes of their own.
            if (role is CMUAiHiveRole.Weeder or CMUAiHiveRole.Builder || TerminatingOrDeleted(xeno) || !_mobState.IsAlive(xeno))
                continue;

            var caste = BaseCaste(rule, Prototype(xeno)?.ID);
            if (rule.TierThree.Exists(id => id.Id == caste))
                threes++;
            else if (rule.TierTwo.Exists(id => id.Id == caste))
                twos++;
            else
                ones++;
        }

        return (ones, twos, threes);
    }

    private void ScaleHealth(EntityUid xeno, float health)
    {
        foreach (var state in new[] { MobState.Critical, MobState.Dead })
        {
            if (_thresholds.TryGetThresholdForState(xeno, state, out var damage))
                _thresholds.SetMobStateThreshold(xeno, damage.Value * health, state);
        }
    }

    /// <summary>Humans of any species to attack, players or not, on the planet or anywhere.</summary>
    private List<EntityUid> Prey(bool planetOnly = true)
    {
        var prey = new List<EntityUid>();
        var query = EntityQueryEnumerator<HumanoidProfileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (_swarm.IsPrey(uid) && !HasComp<CMUEordFighterComponent>(uid) &&
                (!planetOnly || _planet.IsOnPlanetLevel(xform)))
                prey.Add(uid);
        }

        return prey;
    }

    /// <summary>Living human players on the planet, who decide how many xenos there are.</summary>
    private List<EntityUid> Humans()
    {
        var humans = new List<EntityUid>();
        var query = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mob, out var xform))
        {
            if (_mobState.IsAlive(uid, mob) && !HasComp<XenoComponent>(uid) && !HasComp<CMUEordFighterComponent>(uid) &&
                _planet.IsOnPlanetLevel(xform))
                humans.Add(uid);
        }

        return humans;
    }

    /// <summary>Raiders go for the armed bomb, then for running disk printers, drills and sensor towers, then for the nearest human.</summary>
    private void GiveOrders(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war, List<EntityUid> humans)
    {
        var objectives = new List<EntityUid>();
        if (war.Deadline != null)
        {
            if (war.Target is { } bomb && !TerminatingOrDeleted(bomb))
                objectives.Add(bomb);
        }
        else
        {
            objectives.AddRange(war.Printers.Where(printer =>
                TryComp(printer, out CMUNuclearPrinterComponent? comp) && comp.StageEnd != null));
            AddSabotage(rule, objectives);
        }

        foreach (var target in rule.Hunts.Keys.ToArray())
        {
            if (TerminatingOrDeleted(target) || !_swarm.IsValidHunt(rule.Hunts[target]))
                rule.Hunts.Remove(target);
            else
                _swarm.RefreshSides(_distress.TheHive, rule.Hunts[target]);
        }

        if (rule.PatrolOrder is { } patrol)
            _swarm.RefreshSides(_distress.TheHive, patrol);

        AssignDiskBuilders(rule, war);
        var raiders = new List<EntityUid>();
        foreach (var (xeno, role) in rule.Xenos)
        {
            // Guards keep the idle order they start with, which roams around the core.
            if (role == CMUAiHiveRole.Guard || role == CMUAiHiveRole.Weeder && !_swarm.IsBuilding(xeno) && OrderWeeder(rule, war, xeno))
                continue;

            if (role is CMUAiHiveRole.Weeder or CMUAiHiveRole.Builder && !CoreGone(rule))
            {
                OrderBuilder(rule, war, xeno, role == CMUAiHiveRole.Builder);
                continue;
            }

            if (role == CMUAiHiveRole.Patrol && war.Deadline == null)
            {
                OrderPatrol(rule, war, xeno);
                continue;
            }

            // Patrols start over once the bomb is defused.
            rule.PatrolLegs.Remove(xeno);
            raiders.Add(xeno);
        }

        OrderRaiders(rule, raiders, objectives.Count > 0 ? objectives : humans, humans, objectives.Count > 0, war.Deadline != null);
        foreach (var objective in objectives)
            _swarm.TryUseObject(rule.Xenos.Keys, objective);
    }

    /// <summary>Adds the drills and sensor towers that work for the humans.</summary>
    private void AddSabotage(CMUAiHiveRuleComponent rule, List<EntityUid> objectives)
    {
        var drills = EntityQueryEnumerator<CMUNuclearDrillComponent, TransformComponent>();
        while (drills.MoveNext(out var uid, out var drill, out var xform))
        {
            if (drill.Running)
                Add(uid, xform);
        }

        var towers = EntityQueryEnumerator<SensorTowerComponent, TransformComponent>();
        while (towers.MoveNext(out var uid, out var tower, out var xform))
        {
            if (tower.State == SensorTowerState.On)
                Add(uid, xform);
        }

        void Add(EntityUid uid, TransformComponent xform)
        {
            if (!rule.Unusable.Contains(uid) && _planet.IsOnPlanetLevel(xform))
                objectives.Add(uid);
        }
    }

    /// <returns>Whether there was a target to reach.</returns>
    private bool Send(CMUAiHiveRuleComponent rule, EntityUid xeno, EntityUid target, bool anchored)
    {
        if (!rule.Hunts.TryGetValue(target, out var order))
        {
            var made = anchored ? _swarm.HuntObject(_distress.TheHive, target) : _swarm.HuntMob(target);
            if (made == null)
            {
                rule.Unusable.Add(target);
                return false;
            }

            rule.Hunts[target] = order = made;
        }

        _swarm.GiveHunt(xeno, order);
        return true;
    }

    /// <summary>Builders faster than usual get their next piece of work before everyone's next orders.</summary>
    private void OrderFastBuilders(CMUAiHiveRuleComponent rule)
    {
        if (_buildSpeed <= 1 || Timing.CurTime < rule.NextBuild)
            return;

        rule.NextBuild = Timing.CurTime + BuildInterval(rule.OrderInterval);
        var wars = EntityQueryEnumerator<CMUNuclearWarRuleComponent, ActiveGameRuleComponent>();
        if (!wars.MoveNext(out var war, out _) || war.Finished || war.Target == null)
            return;

        foreach (var (xeno, role) in rule.Xenos)
        {
            if (TerminatingOrDeleted(xeno) || !_mobState.IsAlive(xeno))
                continue;

            if (role == CMUAiHiveRole.Builder || role == CMUAiHiveRole.Weeder && _swarm.IsBuilding(xeno))
                OrderBuilder(rule, war, xeno, role == CMUAiHiveRole.Builder);
        }
    }

    private void OrderBuilder(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war, EntityUid xeno, bool expand)
    {
        _swarm.SetBuildSpeed(xeno, _buildSpeed);
        if (rule.DiskBuilders.TryGetValue(xeno, out var printer) && OrderDiskBuilder(rule, war, xeno, printer))
            return;

        var core = rule.Grown!.Value;
        var anchors = CoreAnchors(rule);
        var result = _swarm.Build(_distress.TheHive, xeno, anchors, KeepClear(war), rule.Buildings,
            BlockLimit ?? rule.MaxBlocks, TrapLimit ?? rule.MaxTraps);
        if (result == CMUBuildResult.Busy)
            return;

        if (result == CMUBuildResult.Idle && expand && rule.Nodes.Count < (NodeLimit ?? rule.MaxNodes) &&
            _swarm.Expand(_distress.TheHive, xeno, anchors, Unweeded(rule, war), rule.Buildings, out var planted))
        {
            if (planted is { } node)
                rule.Nodes.Add(node);
            return;
        }

        // Nothing to build or to pay with. Plasma comes back on weeds.
        if (_swarm.OnOwnWeeds(xeno))
            _swarm.HoldStill(xeno, rule.OrderInterval * 2);
        else
            Send(rule, xeno, core, true);
    }

    /// <summary>Objectives without a weed node near them that one may still get to.</summary>
    private List<EntityUid> Unweeded(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war)
    {
        var goals = KeepClear(war);
        goals.RemoveAll(goal => TerminatingOrDeleted(goal) || rule.Unweedable.Contains(goal) ||
                                _swarm.NearbyNode(_distress.TheHive, Transform(goal).Coordinates, rule.NodeSpacing) != null);
        return goals;
    }

    /// <summary>Objectives xenos need a free side of.</summary>
    private static List<EntityUid> KeepClear(CMUNuclearWarRuleComponent war)
    {
        var keepClear = war.Printers.ToList();
        if (war.Target is { } bomb)
            keepClear.Add(bomb);
        return keepClear;
    }

    /// <summary>Weeders walk to the nearest printer or bomb without a node, planting on the way.</summary>
    /// <returns>False once there is nothing left to grow towards, when they raid like the others.</returns>
    private bool OrderWeeder(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war, EntityUid xeno)
    {
        if (CoreGone(rule) || rule.Nodes.Count >= (NodeLimit ?? rule.MaxNodes))
            return false;

        if (Nearest(xeno, Unweeded(rule, war)) is not { } target)
            return false;

        if (!_swarm.HasNodePlasma(xeno))
        {
            // Plasma only comes back on weeds.
            if (!_swarm.OnOwnWeeds(xeno))
                return Send(rule, xeno, rule.Grown!.Value, true);

            _swarm.HoldStill(xeno, rule.OrderInterval * 2);
            return true;
        }

        // It plants as it walks, so being this close without a node nearby means it could not.
        if (_xforms.InRange(Transform(xeno).Coordinates, Transform(target).Coordinates, 4) &&
            !HasComp<NPCMeleeCombatComponent>(xeno) ||
            !Send(rule, xeno, target, true))
        {
            rule.Unweedable.Add(target);
            return false;
        }

        return true;
    }

    /// <summary>Patrols walk from stop to stop for as long as they live, fighting whoever they meet.</summary>
    private void OrderPatrol(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war, EntityUid xeno)
    {
        if (rule.PatrolOrder is not { } order || !_swarm.IsValidHunt(order))
        {
            var stops = new List<EntityUid> { rule.Grown!.Value };
            stops.AddRange(war.Printers);
            if (war.Target is { } bomb)
                stops.Add(bomb);
            stops.RemoveAll(stop => TerminatingOrDeleted(stop));
            if (_swarm.PatrolObjects(_distress.TheHive, stops) is not { } made)
                return;

            rule.PatrolOrder = order = made;
        }

        if (_swarm.GivePatrol(xeno, order, rule.NextPatrolStop))
            rule.NextPatrolStop++;

        var stopNow = _swarm.PatrolStop(xeno);
        if (!rule.PatrolLegs.TryGetValue(xeno, out var leg) || leg.Stop != stopNow)
            rule.PatrolLegs[xeno] = (stopNow, Timing.CurTime);
        else if (Timing.CurTime >= leg.Since + rule.PatrolTimeout)
            _swarm.SkipPatrolStop(xeno);
    }

    private EntityUid? Nearest(EntityUid xeno, List<EntityUid> targets)
    {
        EntityUid? nearest = null;
        var best = float.MaxValue;
        var from = _xforms.GetMapCoordinates(xeno);
        foreach (var target in targets)
        {
            var to = _xforms.GetMapCoordinates(target);
            var distance = (to.Position - from.Position).Length() + (to.MapId == from.MapId ? 0 : FloorDistance);
            if (distance >= best)
                continue;

            nearest = target;
            best = distance;
        }

        return nearest;
    }
}
