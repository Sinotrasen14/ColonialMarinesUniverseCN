using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.GameTicking.Presets;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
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
            Assert.That(rule.WantedXenos(0), Is.EqualTo(rule.Weeders + rule.Builders));
            Assert.That(rule.WantedXenos(12), Is.EqualTo(15 + rule.Weeders + rule.Builders));
            Assert.That(rule.WantedXenos(500), Is.EqualTo(50 + rule.Weeders + rule.Builders));

            while (rule.NextRole(12) is { } role && rule.Xenos.Count < 100)
                rule.Xenos[SEntMan.SpawnEntity(null, map.GridCoords)] = role;
            Assert.That(rule.Xenos, Has.Count.EqualTo(rule.WantedXenos(12)));
            Assert.That(rule.Xenos.Values.Count(role => role == CMUAiHiveRole.Raider), Is.EqualTo(9));
            Assert.That(rule.Health, Is.EqualTo(0.3f));
            Assert.That(rule.WaveSize(20, 0), Is.EqualTo(6));
            Assert.That(rule.WaveSize(20, 18), Is.EqualTo(2));
            Assert.That(rule.WaveSize(20, 25), Is.Zero);

            Assert.That(rule.Castes(0, 0), Is.SameAs(rule.Starters));
            Assert.That(rule.Castes(5, 0), Is.SameAs(rule.TierOne));
            Assert.That(rule.Castes(20, 0), Is.SameAs(rule.TierTwo));
            Assert.That(rule.Castes(20, 0.5f), Is.SameAs(rule.TierOne));
            Assert.That(rule.Castes(50, 0), Is.SameAs(rule.TierThree));
            Assert.That(rule.Castes(50, 0.3f), Is.SameAs(rule.TierTwo));
            Assert.That(rule.Castes(80, 0.3f), Is.SameAs(rule.TierThree));
            Assert.That(rule.Castes(100, 0.9f), Is.SameAs(rule.TierOne));

            Assert.That(SProtoMan.Index(rule.Core).HasComp<HiveCoreComponent>(SEntMan.ComponentFactory), Is.True);
            foreach (var caste in rule.Starters.Concat(rule.TierOne).Concat(rule.TierTwo).Concat(rule.TierThree).Append(rule.Weeder).Append(rule.Builder).Append(rule.MasterBuilder))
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
        await Pair.RunSeconds(10);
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

    [TestCase("CMXenoSpitter", 3)]
    [TestCase("CMXenoPraetorian", 3)]
    [TestCase("RMCXenoBoiler", 5)]
    public async Task RangedCastesAttackFromAfar(string caste, float minDistance)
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
            for (var x = -10; x <= 6; x++)
            {
                for (var y = -4; y <= 4; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            xeno = swarm.SpawnMember(hive, home, caste)!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.GiveHunt(xeno, swarm.HuntMob(human));
        });

        // It starts too close, so it backs off first.
        await Pair.RunSeconds(4);
        var plasma = FixedPoint2.Zero;
        await Server.WaitAssertion(() =>
        {
            var transform = Server.System<SharedTransformSystem>();
            var distance = (transform.GetWorldPosition(xeno) - transform.GetWorldPosition(human)).Length();
            Assert.That(distance, Is.GreaterThan(minDistance));
            plasma = SEntMan.GetComponent<XenoPlasmaComponent>(xeno).Plasma;
        });
        for (var i = 0; i < 24; i++)
        {
            await Server.WaitPost(() => Server.System<CMUQueenSwarmSystem>().UseAbility(xeno));
            await Pair.RunSeconds(0.5f);
        }

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<XenoPlasmaComponent>(xeno).Plasma, Is.LessThan(plasma)));
    }

    [TestCase("CMXenoWarrior")]
    [TestCase("RMCXenoCrusher")]
    [TestCase("CMXenoHivelord")]
    public async Task AnyCasteOpensResinDoors(string caste)
    {
        var map = await Pair.CreateTestMap();
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-1, -1), new Vector2i(9, 1));
            for (var x = -1; x <= 9; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (y != 0 || x is -1 or 9)
                        SEntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
                }
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var goal = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(7.5f, 0.5f)));
            var door = SEntMan.SpawnEntity("DoorXenoResin", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            Server.System<SharedXenoHiveSystem>().SetHive(door, hive);
            xeno = swarm.SpawnMember(hive, home, caste)!.Value;
            swarm.GiveHunt(xeno, swarm.HuntMob(goal));
        });
        await Pair.RunSeconds(15);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(xeno).LocalPosition.X, Is.GreaterThan(4.5f)));
    }

    [TestCase("CMXenoDrone")]
    [TestCase("CMXenoHivelord")]
    public async Task BuildersWallInTheCore(string caste)
    {
        var map = await Pair.CreateTestMap();
        var buildings = new CMUHiveBuildings();
        EntityUid hive = default;
        EntityUid core = default;
        EntityUid builder = default;
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-8, -8), new Vector2i(8, 8));
            for (var x = -7; x <= 7; x++)
            {
                for (var y = -7; y <= 7; y++)
                    SEntMan.SpawnEntity("XenoWeeds", map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
            }

            hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            core = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            builder = swarm.SpawnMember(hive, core, caste)!.Value;

            Assert.That(swarm.CanWall(hive, map.Grid, new Vector2i(3, 0)), Is.True);
            SEntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(new Vector2(3.5f, 1.5f)));
            Assert.That(swarm.CanWall(hive, map.Grid, new Vector2i(3, 0)), Is.True);
            SEntMan.SpawnEntity("WallSolid", map.GridCoords.Offset(new Vector2(3.5f, -0.5f)));
            Assert.That(swarm.CanWall(hive, map.Grid, new Vector2i(3, 0)), Is.False);
        });
        for (var i = 0; i < 20; i++)
        {
            await Server.WaitPost(() => Server.System<CMUQueenSwarmSystem>()
                .Build(hive, builder, new List<EntityUid> { core }, new List<EntityUid>(), buildings, 80, 60));
            await Pair.RunSeconds(3);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(buildings.Blocks.Count + buildings.Traps.Count, Is.GreaterThan(3));
            Assert.That(buildings.Blocks, Is.Not.Empty);
        });
    }

    [Test]
    public async Task BuildersPlantFurtherNodes()
    {
        var map = await Pair.CreateTestMap();
        var buildings = new CMUHiveBuildings();
        EntityUid hive = default;
        EntityUid builder = default;
        EntityUid goal = default;
        var nodes = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-12, -12), new Vector2i(12, 12));
            hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            goal = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(11.5f, 0.5f)));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            builder = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            nodes.Add(swarm.PlantNode(hive, builder, 7)!.Value);
        });
        for (var i = 0; i < 10 && nodes.Count == 1; i++)
        {
            await Server.WaitPost(() =>
            {
                Server.System<CMUQueenSwarmSystem>()
                    .Expand(hive, builder, nodes, new List<EntityUid> { goal }, buildings, out var planted);
                if (planted is { } node)
                    nodes.Add(node);
            });
            await Pair.RunSeconds(3);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(nodes, Has.Count.EqualTo(2));
            Assert.That(SEntMan.GetComponent<TransformComponent>(nodes[1]).LocalPosition.X, Is.GreaterThan(6), "It grows towards the goal.");
        });
    }

    [Test]
    public async Task BuildersRunInsteadOfFighting()
    {
        var map = await Pair.CreateTestMap();
        EntityUid builder = default;
        EntityUid human = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-14, -4), new Vector2i(4, 4));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            builder = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            swarm.AttackAllHumans(builder);
            swarm.AvoidCombat(builder, true);
        });
        for (var i = 0; i < 6; i++)
        {
            await Pair.RunSeconds(1);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.HasComponent<NPCMeleeCombatComponent>(builder), Is.False, "It must not attack."));
        }

        await Server.WaitAssertion(() =>
        {
            var distance = SEntMan.GetComponent<TransformComponent>(human).LocalPosition.X -
                           SEntMan.GetComponent<TransformComponent>(builder).LocalPosition.X;
            Assert.That(distance, Is.GreaterThan(5), "It must run away.");
        });
    }

    [TestCase("CMMagazineRifleM54C", CMUMeltTargets.All, true)]
    [TestCase("CMMagazineRifleM54C", CMUMeltTargets.Weapons, false)]
    [TestCase("CMCrowbar", CMUMeltTargets.All, false)]
    public async Task MeltsOnlySuppliesItMay(string item, CMUMeltTargets targets, bool melts)
    {
        var map = await Pair.CreateTestMap();
        EntityUid target = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-5, -5), new Vector2i(5, 5));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            target = SEntMan.SpawnEntity(item, map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoSpitter")!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.SetMelting(xeno, targets);
        });

        await Pair.RunSeconds(12);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<SharedXenoAcidSystem>().IsMelted(target), Is.EqualTo(melts)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ClawsAtMountedGunsUnlessItAvoidsCombat(bool avoids)
    {
        var map = await Pair.CreateTestMap();
        EntityUid gun = default;
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-5, -5), new Vector2i(5, 5));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            gun = SEntMan.SpawnEntity("RMCML66DNestSandbag", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            Server.System<SharedTransformSystem>().AnchorEntity(gun);
            xeno = swarm.SpawnMember(hive, home, "CMXenoWarrior")!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.AvoidCombat(xeno, avoids);
        });

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CMUSwarmAgentComponent>(xeno).WeaponTarget == gun, Is.EqualTo(!avoids)));

        await Pair.RunSeconds(40);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.Deleted(gun), Is.EqualTo(!avoids)));
    }

    [Test]
    public async Task OverlayTellsWhatXenosDo()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(3, 0)));
            var drone = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            var idle = swarm.DescribeWork(drone, null, out var nowhere);
            Assert.That(nowhere, Is.Null);

            swarm.GiveHunt(drone, swarm.HuntMob(human));
            Assert.That(swarm.DescribeWork(drone, "Target", out var goal), Does.Contain("Target").And.Not.EqualTo(idle));
            Assert.That(goal, Is.Not.Null);
        });
    }

    [Test]
    public void FixedTotalReplacesTheHumanCount()
    {
        var rule = new CMUAiHiveRuleComponent { TotalXenos = 56 };
        Assert.That(rule.WantedXenos(0), Is.EqualTo(56));
        Assert.That(rule.WantedXenos(40), Is.EqualTo(56));
        Assert.That(rule.Wanted(CMUAiHiveRole.Weeder, 0), Is.EqualTo(2));
        Assert.That(rule.Wanted(CMUAiHiveRole.Builder, 0), Is.EqualTo(4));
        Assert.That(rule.Wanted(CMUAiHiveRole.Raider, 0), Is.EqualTo(30));
        Assert.That(rule.Wanted(CMUAiHiveRole.Guard, 0), Is.EqualTo(10));
        Assert.That(rule.Wanted(CMUAiHiveRole.Patrol, 0), Is.EqualTo(10));

        rule.TotalXenos = 1;
        Assert.That(rule.WantedXenos(40), Is.EqualTo(rule.Weeders + rule.Builders));
    }

    [Test]
    public void DiskStagesAddProgressOnce()
    {
        var rule = new CMUAiHiveRuleComponent();
        var printer = new EntityUid(1);
        rule.CountStages(printer, 2);
        rule.CountStages(printer, 2);
        rule.CountStages(printer, 1);
        rule.CountStages(printer, 3);
        rule.CountStages(new EntityUid(2), 5);
        Assert.That(rule.Progress, Is.EqualTo(8));
        rule.AddProgress(1000);
        Assert.That(rule.Progress, Is.EqualTo(CMUAiHiveProgress.Max));

        foreach (var setting in CMUAiHiveSettings.All.Where(setting => setting != CMUAiHiveSetting.BuildSpeed))
        {
            var value = CMUAiHiveSettings.Range(setting).Max;
            rule.Set(setting, value);
            Assert.That(rule.Get(setting), Is.EqualTo(value), setting.ToString());
        }
    }

    [Test]
    public async Task FastBuildersSecreteSooner()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords);
            var drone = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            var construction = SEntMan.GetComponent<XenoConstructionComponent>(drone);
            var normal = construction.BuildDelay;
            swarm.SetBuildSpeed(drone, 4);
            Assert.That(construction.BuildDelay.TotalSeconds, Is.EqualTo(normal.TotalSeconds / 4).Within(0.01));
            swarm.SetBuildSpeed(drone, 1);
            Assert.That(construction.BuildDelay, Is.EqualTo(normal));
        });
    }

    [Test]
    public async Task BuildersSpreadOut()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-12, -12), new Vector2i(12, 12));
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var builders = Enumerable.Range(0, 3).Select(_ => swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value).ToList();
            var nodes = new List<EntityUid> { swarm.PlantNode(hive, builders[0], 7)!.Value };
            var buildings = new CMUHiveBuildings();
            foreach (var builder in builders.Skip(1))
                Assert.That(swarm.Expand(hive, builder, nodes, new List<EntityUid>(), buildings, out _), Is.True);

            var plots = builders.Skip(1).Select(builder => SEntMan.GetComponent<CMUSwarmBuilderComponent>(builder).Tile).ToList();
            Assert.That((plots[0] - plots[1]).Length, Is.GreaterThan(6), "They head for different ground.");
        });
    }

    private void LayFloor(Entity<MapGridComponent> grid, Tile tile, Vector2i from, Vector2i to)
    {
        var maps = Server.System<SharedMapSystem>();
        var gravity = SEntMan.EnsureComponent<GravityComponent>(grid);
        gravity.Enabled = true;
        gravity.Inherent = true;
        for (var x = from.X; x <= to.X; x++)
        {
            for (var y = from.Y; y <= to.Y; y++)
                maps.SetTile(grid, new Vector2i(x, y), tile);
        }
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
