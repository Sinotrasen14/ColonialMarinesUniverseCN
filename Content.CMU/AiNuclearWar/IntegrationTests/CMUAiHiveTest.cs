using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.GameTicking.Presets;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.Actions;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.AiNuclearWar;

[TestFixture]
public sealed class CMUAiHiveTest : GameTest
{
    [Test]
    public async Task ModeIsNuclearWarWithoutXenoPlayers()
    {
        await Server.WaitAssertion(() =>
        {
            var ai = SProtoMan.Index<GamePresetPrototype>(NuclearRules.AiPreset);
            var war = SProtoMan.Index<GamePresetPrototype>(NuclearRules.Preset);
            Assert.That(ai.SupportedPlanets, Is.EqualTo(war.SupportedPlanets));
            var rules = ai.Rules.Select(rule => rule.ToString()).ToList();
            Assert.That(rules, Does.Contain("CMUNuclearWarRule"));
            Assert.That(rules, Does.Contain("CMUAiHiveRule"));
            Assert.That(rules, Does.Not.Contain("CMURequireXenoRule"));
            Assert.That(AuRoundSystem.IsPostRoundstartThreatVotePreset(NuclearRules.AiPreset), Is.False);
        });
    }

    [Test]
    public async Task WavesGrowWithHumansAndTime()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.GetComponent<CMUAiHiveRuleComponent>(SEntMan.SpawnEntity("CMUAiHiveRule", map.GridCoords));
            Assert.That(rule.Wanted(CMUAiHiveRole.Raider, 12), Is.EqualTo(9));
            Assert.That(rule.Wanted(CMUAiHiveRole.Guard, 12), Is.EqualTo(3));
            Assert.That(rule.Wanted(CMUAiHiveRole.Patrol, 12), Is.EqualTo(3));
            Assert.That(rule.WantedXenos(0), Is.EqualTo(rule.Weeders));
            Assert.That(rule.WantedXenos(12), Is.EqualTo(15 + rule.Weeders));
            Assert.That(rule.WantedXenos(500), Is.EqualTo(50 + rule.Weeders));

            while (rule.NextRole(12) is { } role && rule.Xenos.Count < 100)
                rule.Xenos[SEntMan.SpawnEntity(null, map.GridCoords)] = role;
            Assert.That(rule.Xenos, Has.Count.EqualTo(rule.WantedXenos(12)));
            Assert.That(rule.Xenos.Values.Count(role => role == CMUAiHiveRole.Raider), Is.EqualTo(9));
            Assert.That(rule.Health, Is.EqualTo(0.3f));
            Assert.That(rule.WaveSize(20, 0), Is.EqualTo(6));
            Assert.That(rule.WaveSize(20, 18), Is.EqualTo(2));
            Assert.That(rule.WaveSize(20, 25), Is.Zero);

            Assert.That(rule.Castes(TimeSpan.Zero, 0), Is.SameAs(rule.TierOne));
            Assert.That(rule.Castes(TimeSpan.FromMinutes(15), 0), Is.SameAs(rule.TierTwo));
            Assert.That(rule.Castes(TimeSpan.FromMinutes(40), 0), Is.SameAs(rule.TierThree));
            Assert.That(rule.Castes(TimeSpan.FromMinutes(40), 0.5f), Is.SameAs(rule.TierTwo));
            Assert.That(rule.Castes(TimeSpan.FromMinutes(40), 0.9f), Is.SameAs(rule.TierOne));

            Assert.That(SProtoMan.Index(rule.Core).HasComp<HiveCoreComponent>(SEntMan.ComponentFactory), Is.True);
            foreach (var caste in rule.TierOne.Concat(rule.TierTwo).Concat(rule.TierThree).Append(rule.Weeder))
                Assert.That(SProtoMan.Index(caste).HasComp<XenoComponent>(SEntMan.ComponentFactory), Is.True, caste.Id);
        });
    }

    [Test]
    public async Task WeederPlantsSpacedNodes()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            var drone = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;

            Assert.That(swarm.HasNodePlasma(drone), Is.True);
            Assert.That(swarm.PlantNode(hive, drone, 7), Is.Not.Null);
            Assert.That(swarm.NearbyNode(hive, map.GridCoords, 7), Is.Not.Null);
            Assert.That(swarm.PlantNode(hive, drone, 7), Is.Null, "A node is too close.");
        });
    }

    [Test]
    public async Task FightersUseTheirAbilities()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var actions = Server.System<SharedActionsSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(1, 0)));
            var warrior = swarm.SpawnMember(hive, home, "CMXenoWarrior")!.Value;

            swarm.UseAbility(warrior);
            Assert.That(actions.GetActions(warrior).Any(action => actions.IsCooldownActive(action.Comp)), Is.False, "It is not fighting.");

            SEntMan.EnsureComponent<NPCMeleeCombatComponent>(warrior).Target = human;
            swarm.UseAbility(warrior);
            Assert.That(actions.GetActions(warrior).Any(action => actions.IsCooldownActive(action.Comp)), Is.True);
        });
    }

    [Test]
    public async Task PlayableCastesCanMoveWithoutAPlayer()
    {
        var map = await Pair.CreateTestMap();
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            xeno = Server.System<CMUQueenSwarmSystem>().SpawnMember(hive, home, "CMXenoRunner")!.Value;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<InputMoverComponent>(xeno), Is.True);
            Assert.That(SEntMan.HasComponent<ActiveNPCComponent>(xeno), Is.True);
        });
    }

    [Test]
    public async Task MembersAreNotAttachedToTheirSpawnPoint()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var person = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, new EntityCoordinates(person, Vector2.Zero));
            var xeno = Server.System<CMUQueenSwarmSystem>().SpawnMember(hive, home, "CMXenoDrone")!.Value;
            Assert.That(SEntMan.GetComponent<TransformComponent>(xeno).ParentUid, Is.EqualTo(map.Grid.Owner));
        });
    }

    [Test]
    public async Task RoutesReachAcrossTheMap()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            for (var x = 0; x <= 60; x++)
            {
                for (var y = -2; y <= 2; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(58.5f, 0.5f)));
            xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.GiveHunt(xeno, swarm.HuntMob(human));
        });
        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            var transform = Server.System<SharedTransformSystem>();
            Assert.That(transform.GetWorldPosition(xeno).X, Is.GreaterThan(transform.GetWorldPosition(human).X - 45));
        });
    }

    [TestCase("CMMobHuman")]
    [TestCase("CMMobReptilian")]
    public async Task DronesAttackHumansOfAnyFaction(string species)
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            for (var x = 0; x <= 8; x++)
            {
                for (var y = -2; y <= 2; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = SEntMan.SpawnEntity(species, map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            Server.System<NpcFactionSystem>().ClearFactions(human);
            var drone = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            swarm.AttackAllHumans(drone);
            swarm.GiveHunt(drone, swarm.HuntMob(human));
        });
        await Pair.RunSeconds(8);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(human).Float(), Is.Positive));
    }

    [Test]
    public async Task HuntersShareAnOrderUntilTheHuntEnds()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(2, 0)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            var agent = SEntMan.GetComponent<CMUSwarmAgentComponent>(xeno);

            var order = swarm.HuntMob(human);
            swarm.GiveHunt(xeno, order);
            Assert.That(agent.Order, Is.SameAs(order));
            Assert.That(swarm.IsValidHunt(order), Is.True);

            swarm.EndHunt(xeno);
            Assert.That(agent.Order!.Kind, Is.EqualTo(Content.Shared.CMU14.Xenomorphs.Swarm.CMUSwarmOrderKind.Idle));

            SEntMan.DeleteEntity(human);
            Assert.That(swarm.IsValidHunt(order), Is.False);
        });
    }
}
