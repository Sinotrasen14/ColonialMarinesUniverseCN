using System.Linq;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>AI xenos an admin spawned by command. They hunt the nearest human on any map, without the rule.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    /// <summary>The share of its usual health a test xeno gets while the AI hive is not in play.</summary>
    private const float TestHealth = 0.3f;

    private static readonly EntProtoId TestBuilder = "CMXenoDrone";

    /// <summary>Weeds of a node reach 4 tiles, those of a core 6, so the wall is closer than a core's.</summary>
    private const int TestWallRadius = 3;

    /// <summary>What admins set by command, for this and later rounds until the server restarts.</summary>
    public int? BlockLimit;
    public int? TrapLimit;
    public int? NodeLimit;

    private readonly List<EntityUid> _testXenos = new();
    private readonly Dictionary<EntityUid, TestSite> _testBuilders = new();
    private readonly List<TestSite> _testSites = new();
    private TimeSpan _nextTestAbilities;
    private TimeSpan _nextTestOrders;
    private TimeSpan _nextTestBuild;

    /// <param name="health">The share of its usual health each gets, or as many as xenos of the AI hive get.</param>
    public int SpawnTestXenos(EntityUid admin, EntProtoId caste, int count, float? health = null)
    {
        if (!HasComp<HiveComponent>(_distress.TheHive))
            return 0;

        // On the ground where the admin is, not attached to the admin.
        var home = Spawn(null, _xforms.GetMoverCoordinates(admin));
        var share = health ?? HiveHealth();
        var spawned = 0;
        for (; spawned < count; spawned++)
        {
            if (_swarm.SpawnMember(_distress.TheHive, home, caste) is not { } xeno)
                break;

            _swarm.AttackAllHumans(xeno);
            ScaleHealth(xeno, share);
            MarkAiXeno(xeno);
            _testXenos.Add(xeno);
        }

        return spawned;
    }

    /// <summary>Spawns drones that plant a weed node where the admin is and build around it, then ever further out.</summary>
    public int SpawnTestBuilders(EntityUid admin, int count, float? health = null)
    {
        var first = _testXenos.Count;
        var spawned = SpawnTestXenos(admin, TestBuilder, count, health);
        if (spawned == 0)
            return 0;

        var site = new TestSite();
        _testSites.Add(site);
        foreach (var xeno in _testXenos.GetRange(first, spawned))
            _testBuilders[xeno] = site;
        foreach (var xeno in _testBuilders.Keys)
            _swarm.AvoidCombat(xeno, true);
        return spawned;
    }

    private float HiveHealth()
    {
        var rules = EntityQueryEnumerator<CMUAiHiveRuleComponent, ActiveGameRuleComponent>();
        return rules.MoveNext(out var rule, out _) ? rule.Health : TestHealth;
    }

    /// <summary>The most walls with doors, the most traps and the most weed nodes the AI hive keeps standing.</summary>
    public (int Blocks, int Traps, int Nodes) BuildLimits()
    {
        var blocks = CMUAiHiveRuleComponent.DefaultMaxBlocks;
        var traps = CMUAiHiveRuleComponent.DefaultMaxTraps;
        var nodes = CMUAiHiveRuleComponent.DefaultMaxNodes;
        var rules = EntityQueryEnumerator<CMUAiHiveRuleComponent, ActiveGameRuleComponent>();
        if (rules.MoveNext(out var rule, out _))
            (blocks, traps, nodes) = (rule.MaxBlocks, rule.MaxTraps, rule.MaxNodes);
        return (BlockLimit ?? blocks, TrapLimit ?? traps, NodeLimit ?? nodes);
    }

    /// <summary>Removes the test xenos and what the builders among them made.</summary>
    public int ClearTestXenos()
    {
        var cleared = 0;
        foreach (var xeno in _testXenos)
        {
            if (TerminatingOrDeleted(xeno))
                continue;

            QueueDel(xeno);
            cleared++;
        }

        _testXenos.Clear();
        _testBuilders.Clear();
        foreach (var site in _testSites)
        {
            foreach (var built in site.Buildings.Blocks.Concat(site.Buildings.Traps))
                QueueDel(built);
            foreach (var planted in site.Expansion)
                QueueDel(planted);
            if (site.Planted)
                QueueDel(site.Node);
        }

        _testSites.Clear();
        return cleared;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateOverlay();
        UpdateCorpses();
        if (_testXenos.Count == 0 || Timing.CurTime < _nextTestAbilities)
            return;

        _nextTestAbilities = Timing.CurTime + TimeSpan.FromSeconds(0.5);
        // Dead ones stay listed, so clearing removes the bodies too.
        _testXenos.RemoveAll(xeno => TerminatingOrDeleted(xeno));
        var order = Timing.CurTime >= _nextTestOrders;
        if (order)
            _nextTestOrders = Timing.CurTime + TimeSpan.FromSeconds(3);

        var build = Timing.CurTime >= _nextTestBuild;
        if (build)
            _nextTestBuild = Timing.CurTime + BuildInterval(TimeSpan.FromSeconds(3));

        var humans = order ? Prey(planetOnly: false) : new List<EntityUid>();
        foreach (var xeno in _testXenos)
        {
            if (!_mobState.IsAlive(xeno))
                continue;

            if (!_testBuilders.ContainsKey(xeno) && _swarm.NeedsRefuge(xeno, _retreatHealth) &&
                _swarm.NearbyNode(_distress.TheHive, Transform(xeno).Coordinates, 20) is { } refuge)
                _swarm.Retreat(xeno, refuge);
            _swarm.SetRecharge(xeno, true);
            // Test xenos do what patrols do.
            _swarm.SetMelting(xeno, MeltTargets(_testBuilders.ContainsKey(xeno) ? CMUAiHiveRole.Builder : CMUAiHiveRole.Patrol));
            _swarm.UseAbility(xeno);
            if (_testBuilders.TryGetValue(xeno, out var site))
            {
                PlantTestNode(xeno, site);
                if (build)
                    OrderTestBuilder(xeno, site);
                continue;
            }

            if (!order)
                continue;

            var map = Transform(xeno).MapUid;
            if (Nearest(xeno, humans.FindAll(human => Transform(human).MapUid == map)) is { } target)
                _swarm.HuntOnly(xeno, target);
            else
                _swarm.EndHunt(xeno);
        }
    }

    private void PlantTestNode(EntityUid xeno, TestSite site)
    {
        if (site.Node is { } old && !TerminatingOrDeleted(old))
            return;

        site.Node = _swarm.PlantNode(_distress.TheHive, xeno, TestWallRadius);
        site.Planted = site.Node != null;
        // It may stand on weeds of the hive already.
        site.Node ??= _swarm.NearbyNode(_distress.TheHive, Transform(xeno).Coordinates, TestWallRadius);
    }

    private void OrderTestBuilder(EntityUid xeno, TestSite site)
    {
        // Without a node it roams, and tries to plant one wherever it is.
        if (site.Node is not { } node || TerminatingOrDeleted(node))
            return;

        _swarm.SetBuildSpeed(xeno, _buildSpeed);
        var keepClear = new List<EntityUid>();
        var wars = EntityQueryEnumerator<CMUNuclearWarRuleComponent, ActiveGameRuleComponent>();
        while (wars.MoveNext(out var war, out _))
            keepClear.AddRange(KeepClear(war));

        var (blocks, traps, maxNodes) = BuildLimits();
        site.Expansion.RemoveAll(other => TerminatingOrDeleted(other));
        var nodes = new List<EntityUid> { node };
        nodes.AddRange(site.Expansion);
        var result = _swarm.Build(_distress.TheHive, xeno, nodes, keepClear, site.Buildings, blocks, traps, TestWallRadius);
        if (result == CMUBuildResult.Busy)
            return;

        var goals = keepClear.FindAll(goal => !TerminatingOrDeleted(goal) &&
            _swarm.NearbyNode(_distress.TheHive, Transform(goal).Coordinates, 7) == null);
        if (result == CMUBuildResult.Idle && nodes.Count < maxNodes &&
            _swarm.Expand(_distress.TheHive, xeno, nodes, goals, site.Buildings, out var planted))
        {
            if (planted is { } added)
                site.Expansion.Add(added);
            return;
        }

        if (_swarm.OnOwnWeeds(xeno))
            _swarm.HoldStill(xeno, TimeSpan.FromSeconds(6));
        else
            _swarm.HuntOnly(xeno, node);
    }

    private sealed class TestSite
    {
        public EntityUid? Node;

        /// <summary>The node is the builders' own, not one that was there.</summary>
        public bool Planted;
        /// <summary>Nodes they planted beyond the first.</summary>
        public readonly List<EntityUid> Expansion = new();
        public readonly CMUHiveBuildings Buildings = new();
    }
}
