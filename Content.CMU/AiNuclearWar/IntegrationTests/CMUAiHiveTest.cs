using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Server.GameTicking.Presets;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Gibbing;
using Content.Shared._RMC14.Sensor;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Bulwark;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Charge.CursorCharge;
using Content.Shared._RMC14.Xenonids.Cleave;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Despoiler;
using Content.Shared._RMC14.Xenonids.Dodge;
using Content.Shared._RMC14.Xenonids.Flurry;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.HighGallop;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Reaper;
using Content.Shared._RMC14.Xenonids.Sentinel;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared._RMC14.Xenonids.TailSeize;
using Content.Shared._RMC14.Xenonids.Venator;
using Content.Shared.Actions;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Bull;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Stunnable;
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
            Assert.That(rule.Swing(TimeSpan.Zero), Is.EqualTo(1).Within(0.001));
            Assert.That(rule.Swing(TimeSpan.FromSeconds(75)), Is.EqualTo(1.5).Within(0.001));
            Assert.That(rule.Swing(TimeSpan.FromSeconds(225)), Is.EqualTo(0.5).Within(0.001));
            Assert.That(rule.Swing(TimeSpan.FromSeconds(300)), Is.EqualTo(1).Within(0.001));
            Assert.That(rule.WaveSize(20, 0, 1.5f), Is.EqualTo(9));
            Assert.That(rule.WaveSize(20, 0, 0.5f), Is.EqualTo(3));

            Assert.That(rule.Castes(0, 0, 0, 0), Is.SameAs(rule.Starters));
            Assert.That(rule.Castes(5, 30, 0, 0), Is.SameAs(rule.TierOne));
            // The tier that is furthest below its share comes next.
            Assert.That(rule.Castes(50, 8, 8, 3), Is.SameAs(rule.TierThree));
            Assert.That(rule.Castes(50, 8, 7, 4), Is.SameAs(rule.TierTwo));
            Assert.That(rule.Castes(50, 2, 8, 9), Is.SameAs(rule.TierOne));
            foreach (var (progress, shares) in new[] { (5f, (20, 0, 0)), (20f, (12, 8, 0)), (50f, (8, 8, 4)), (80f, (4, 8, 8)) })
            {
                var (ones, twos, threes) = (0, 0, 0);
                for (var i = 0; i < 20; i++)
                {
                    var castes = rule.Castes(progress, ones, twos, threes);
                    if (castes == rule.TierThree)
                        threes++;
                    else if (castes == rule.TierTwo)
                        twos++;
                    else
                        ones++;
                }

                Assert.That((ones, twos, threes), Is.EqualTo(shares), $"At {progress}");
            }

            Assert.That(SProtoMan.Index(rule.Core).HasComp<HiveCoreComponent>(SEntMan.ComponentFactory), Is.True);
            foreach (var caste in rule.Starters.Concat(rule.TierOne).Concat(rule.TierTwo).Concat(rule.TierThree).Append(rule.Weeder).Append(rule.Builder).Append(rule.MasterBuilder))
                Assert.That(SProtoMan.Index(caste).HasComp<XenoComponent>(SEntMan.ComponentFactory), Is.True, caste.Id);

            foreach (var (caste, strains) in rule.Strains)
            {
                Assert.That(rule.TierOne.Concat(rule.TierTwo).Concat(rule.TierThree).Contains(caste), Is.True, caste.Id);
                foreach (var strain in strains)
                {
                    Assert.That(SProtoMan.Index(strain).HasComp<XenoComponent>(SEntMan.ComponentFactory), Is.True, strain.Id);
                    Assert.That(CMUAiHiveRuleSystem.BaseCaste(rule, strain), Is.EqualTo(caste.Id));
                }
            }

            Assert.That(CMUAiHiveRuleSystem.BaseCaste(rule, "CMXenoBull"), Is.EqualTo("CMXenoBull"));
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
    public async Task AiSoldiersFightTheHive()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var soldier = SEntMan.SpawnEntity("CMUExpeditionScavenger", map.GridCoords);
            var xeno = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords);
            Assert.That(Server.System<NpcFactionSystem>().GetNearbyHostiles(soldier, 5), Does.Contain(xeno));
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

    // A crowd is swept, one alone is headbutted, and one that is down already is only hurt.
    [TestCase(2, false, typeof(XenoTailSweepActionEvent))]
    [TestCase(1, false, typeof(XenoHeadbuttActionEvent))]
    [TestCase(1, true, typeof(XenoTailStabEvent))]
    public async Task DefendersPickWhatSuitsTheFight(int humans, bool down, Type expected)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(3, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var defender = swarm.SpawnMember(hive, home, "CMXenoDefender")!.Value;
            swarm.AttackAllHumans(defender);

            for (var i = 0; i < humans; i++)
            {
                var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(i == 0 ? 1.5f : -0.5f, 0.5f)));
                if (down)
                    SEntMan.EnsureComponent<StunnedComponent>(human);
                SEntMan.EnsureComponent<NPCMeleeCombatComponent>(defender).Target = human;
            }

            swarm.UseAbility(defender);
            Assert.That(UsedAbilities(defender), Is.EqualTo(new[] { expected }));
        });
    }

    // At a distance from one enemy, each does what its caste is for.
    [TestCase("CMXenoReaper", 1, typeof(XenoRaptureActionEvent))]
    [TestCase("RMCXenoDespoiler", 1, typeof(XenoDespoilerOozingWoundsActionEvent))]
    [TestCase("RMCXenoSentinelToxic", 1, typeof(XenoToxicSlashActionEvent))]
    [TestCase("CMXenoWarriorBulwark", 1, typeof(XenoPlateBashActionEvent))]
    [TestCase("RMCXenoLurkerVampire", 1, typeof(XenoFlurryActionEvent))]
    [TestCase("CMXenoSpitterVenator", 5, typeof(XenoVenatorSpitActionEvent))]
    [TestCase("RMCXenoPraetorianValkyrie", 1, typeof(XenoHighGallopActionEvent))]
    [TestCase("RMCXenoPraetorianDancer", 1, typeof(XenoDodgeActionEvent))]
    [TestCase("RMCXenoPraetorianVanguard", 1, typeof(XenoCleaveActionEvent))]
    [TestCase("RMCXenoPraetorianOppressor", 2.5f, typeof(XenoTailSeizeActionEvent))]
    [TestCase("RMCXenoBoilerSapper", 5, typeof(XenoDeployTrapsActionEvent))]
    public async Task StrainsUseTheirOwnAbilities(string caste, float distance, Type expected)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(8, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, caste)!.Value;
            swarm.AttackAllHumans(xeno);
            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(0.5f + distance, 0.5f)));
            SEntMan.EnsureComponent<NPCMeleeCombatComponent>(xeno).Target = human;

            swarm.UseAbility(xeno);
            Assert.That(UsedAbilities(xeno), Does.Contain(expected));
        });
    }

    [Test]
    public async Task ChargersAndBullsCharge()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(8, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var charger = swarm.SpawnMember(hive, home, "RMCXenoCrusherCharger")!.Value;
            var bull = swarm.SpawnMember(hive, home, "CMXenoBull")!.Value;
            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(6.5f, 0.5f)));
            foreach (var xeno in new[] { charger, bull })
            {
                swarm.AttackAllHumans(xeno);
                SEntMan.EnsureComponent<NPCMeleeCombatComponent>(xeno).Target = human;
                // The bull picks how it charges first.
                swarm.UseAbility(xeno);
                swarm.UseAbility(xeno);
            }

            var charge = SEntMan.GetComponent<XenoChargerStateComponent>(charger);
            Assert.That(charge.MoveState, Is.EqualTo(XenoChargerMoveState.Charging));
            Assert.That(charge.TargetHeading.Theta, Is.EqualTo(0).Within(0.01));
            Assert.That(SEntMan.GetComponent<CMUXenoBullChargeComponent>(bull).Mode, Is.EqualTo(CMUXenoBullChargeMode.Headbutt));
            Assert.That(SEntMan.HasComponent<ActiveXenoToggleChargingComponent>(bull), Is.True);
        });
    }

    [Test]
    public async Task HurtLurkersHideOnTheWayToHeal()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(6, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var lurker = swarm.SpawnMember(hive, home, "CMXenoLurker")!.Value;
            swarm.AttackAllHumans(lurker);
            SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));

            swarm.UseAbility(lurker);
            Assert.That(SEntMan.HasComponent<XenoActiveInvisibleComponent>(lurker), Is.False, "It is not fighting.");

            swarm.Retreat(lurker, home);
            swarm.UseAbility(lurker);
            Assert.That(SEntMan.HasComponent<XenoActiveInvisibleComponent>(lurker), Is.True);
        });
    }

    private Type[] UsedAbilities(EntityUid xeno)
    {
        var actions = Server.System<SharedActionsSystem>();
        return actions.GetActions(xeno)
            .Where(action => actions.IsCooldownActive(action.Comp))
            .Select(action => actions.GetEvent(action)!.GetType())
            .ToArray();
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

    [Test]
    public async Task BodiesOfTheAiHiveGoAway()
    {
        var map = await Pair.CreateTestMap();
        EntityUid body = default;
        EntityUid other = default;
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-2, -2), new Vector2i(6, 2));
            body = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            other = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            var boiler = SEntMan.SpawnEntity("RMCXenoBoiler", map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            var hive = Server.System<CMUAiHiveRuleSystem>();
            hive.MarkAiXeno(body);
            hive.MarkAiXeno(boiler);
            Assert.That(SEntMan.GetComponent<RMCGibOnDeathComponent>(body).GibChance, Is.EqualTo(CMUAiHiveRuleSystem.CorpseGibChance));
            Assert.That(SEntMan.GetComponent<RMCGibOnDeathComponent>(boiler).GibChance, Is.EqualTo(1));

            // Not left to chance here.
            foreach (var xeno in new[] { body, other })
            {
                SEntMan.RemoveComponent<RMCGibOnDeathComponent>(xeno);
                Server.System<MobStateSystem>().ChangeMobState(xeno, MobState.Dead);
            }
        });
        var time = (float) CMUAiHiveRuleSystem.CorpseTime.TotalSeconds;
        await Pair.RunSeconds(time - 20);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(body), Is.True));
        await Pair.RunSeconds(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(body), Is.False);
            Assert.That(SEntMan.EntityExists(other), Is.True, "Other xenos stay.");
        });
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
    public async Task BuildersCloseNarrowWaysFirst()
    {
        var map = await Pair.CreateTestMap();
        var buildings = new CMUHiveBuildings();
        EntityUid hive = default;
        EntityUid builder = default;
        var nodes = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            // A corridor three tiles wide, with nothing beside it.
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-9, -1), new Vector2i(9, 1));
            for (var x = -5; x <= 5; x++)
            {
                for (var y = -1; y <= 1; y++)
                    SEntMan.SpawnEntity("XenoWeeds", map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
            }

            hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            nodes.Add(SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f))));
            builder = Server.System<CMUQueenSwarmSystem>().SpawnMember(hive, nodes[0], "CMXenoHivelord")!.Value;
        });
        for (var i = 0; i < 20; i++)
        {
            await Server.WaitPost(() => Server.System<CMUQueenSwarmSystem>()
                .Build(hive, builder, nodes, new List<EntityUid>(), buildings, 80, 0, around: Server.System<SharedTransformSystem>().GetMapCoordinates(nodes[0])));
            await Pair.RunSeconds(3);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(buildings.Narrow[nodes[0]].Middles, Is.Not.Empty);
            var planned = buildings.Narrow[nodes[0]].Plan.Select(plot => plot.Tile).ToList();
            Assert.That(buildings.Blocks, Is.Not.Empty);
            // The wall around the node only follows after these.
            foreach (var block in buildings.Blocks.Take(2))
            {
                var at = SEntMan.GetComponent<TransformComponent>(block).LocalPosition;
                Assert.That(planned, Does.Contain(new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y))));
            }
        });
    }

    [Test]
    public async Task BuildersWallInAPrinterAndStillGetThrough()
    {
        var map = await Pair.CreateTestMap();
        var buildings = new CMUHiveBuildings();
        EntityUid hive = default;
        EntityUid builder = default;
        EntityUid printer = default;
        EntityUid walker = default;
        var nodes = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-12, -12), new Vector2i(12, 12));
            for (var x = -7; x <= 7; x++)
            {
                for (var y = -7; y <= 7; y++)
                    SEntMan.SpawnEntity("XenoWeeds", map.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f)));
            }

            hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            printer = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            // The node is beside what they protect.
            nodes.Add(SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(2.5f, 0.5f))));
            builder = Server.System<CMUQueenSwarmSystem>().SpawnMember(hive, nodes[0], "CMXenoHivelord")!.Value;
        });
        for (var i = 0; i < 150; i++)
        {
            await Server.WaitPost(() =>
            {
                Server.System<XenoPlasmaSystem>().RegenPlasma(builder, 1000);
                Server.System<CMUQueenSwarmSystem>().Build(hive, builder, nodes, new List<EntityUid>(), buildings, 80, 0,
                    around: Server.System<SharedTransformSystem>().GetMapCoordinates(printer));
            });
            await Pair.RunSeconds(1.5f);
        }

        await Server.WaitAssertion(() =>
        {
            var ring = buildings.Blocks.Select(block => SEntMan.GetComponent<TransformComponent>(block).LocalPosition)
                .Count(at => Math.Max(Math.Abs(MathF.Floor(at.X)), Math.Abs(MathF.Floor(at.Y))) == CMUQueenSwarmSystem.CoreWallRadius);
            Assert.That(ring, Is.GreaterThan(30), "Most of the 40 tiles around it.");

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var outside = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-10.5f, 0.5f)));
            walker = swarm.SpawnMember(hive, outside, "CMXenoWarrior")!.Value;
            swarm.GiveHunt(walker, swarm.HuntMob(printer));
        });
        await Pair.RunSeconds(20);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(walker).LocalPosition.Length(), Is.LessThan(4)));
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

    [Test]
    public async Task ThoseWithAcidComeToHelp()
    {
        var map = await Pair.CreateTestMap();
        var windows = new List<EntityUid>();
        EntityUid drone = default;
        EntityUid runner = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-12, -2), new Vector2i(9, 2));
            for (var y = -2; y <= 2; y++)
            {
                var window = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", map.GridCoords.Offset(new Vector2(2.5f, y + 0.5f)));
                Server.System<SharedTransformSystem>().AnchorEntity(window);
                // Too tough for claws.
                SEntMan.EnsureComponent<GodmodeComponent>(window);
                windows.Add(window);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var away = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-10.5f, 0.5f)));
            runner = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.AttackAllHumans(runner);
            swarm.SetMelting(runner, CMUMeltTargets.Blocking);
            swarm.GiveHunt(runner, swarm.HuntMob(SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(8.5f, 0.5f)))));
            // A builder with acid, which has nothing to do with that target.
            drone = swarm.SpawnMember(hive, away, "CMXenoDrone")!.Value;
            swarm.AttackAllHumans(drone);
            swarm.AvoidCombat(drone, true);
            swarm.SetMelting(drone, CMUMeltTargets.Climbed | CMUMeltTargets.Blocking);
        });

        var called = false;
        var melted = false;
        var trace = new List<string>();
        for (var i = 0; i < 40 && !melted; i++)
        {
            await Pair.RunSeconds(1.5f);
            await Server.WaitPost(() =>
            {
                var agent = SEntMan.GetComponent<CMUSwarmAgentComponent>(drone);
                called |= agent.AcidCall != null;
                trace.Add($"drone {SEntMan.GetComponent<TransformComponent>(drone).LocalPosition} called {agent.AcidCall != null} " +
                          $"stand {agent.AcidCallStand.Position} melts {agent.MeltTarget != null} " +
                          $"plasma {SEntMan.GetComponent<XenoPlasmaComponent>(drone).Plasma} " +
                          $"runner {SEntMan.GetComponent<TransformComponent>(runner).LocalPosition}");
                melted = windows.Any(window => Server.System<SharedXenoAcidSystem>().IsMelted(window));
            });
        }

        Assert.That(called, Is.True, "Nobody was called.");
        Assert.That(melted, Is.True, "The one that was called did not melt anything.\n" + string.Join("\n", trace));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task BreaksThroughWhenNoWayIsLeft(bool avoids)
    {
        var map = await Pair.CreateTestMap();
        var windows = new List<EntityUid>();
        CMUSwarmOrder order = default!;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -2), new Vector2i(9, 2));
            for (var y = -2; y <= 2; y++)
            {
                var window = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", map.GridCoords.Offset(new Vector2(3.5f, y + 0.5f)));
                Server.System<SharedTransformSystem>().AnchorEntity(window);
                windows.Add(window);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-1.5f, 0.5f)));
            // A runner has no acid, so it has to claw.
            var xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.AttackAllHumans(xeno);
            order = swarm.HuntMob(SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(8.5f, 0.5f))));
            swarm.AvoidCombat(xeno, avoids);
            swarm.GiveHunt(xeno, order);
        });

        for (var i = 0; i < 20 && !Hurt(); i++)
            await Pair.RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Hurt(), Is.EqualTo(!avoids));
            Assert.That(Server.System<CMUQueenSwarmSystem>().IsUnreachable(order), Is.EqualTo(avoids));
        });

        bool Hurt() => windows.Any(window => !SEntMan.EntityExists(window) ||
                                             Server.System<DamageableSystem>().GetTotalDamage(window) > FixedPoint2.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ClawsBeforeItUsesAcidOnWhatBlocksIt(bool avoids)
    {
        var map = await Pair.CreateTestMap();
        var windows = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -2), new Vector2i(9, 2));
            for (var y = -2; y <= 2; y++)
            {
                var window = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", map.GridCoords.Offset(new Vector2(2.5f, y + 0.5f)));
                Server.System<SharedTransformSystem>().AnchorEntity(window);
                windows.Add(window);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoSpitter")!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.AvoidCombat(xeno, avoids);
            swarm.SetMelting(xeno, CMUMeltTargets.Blocking);
            swarm.GiveHunt(xeno, swarm.HuntMob(SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(8.5f, 0.5f)))));
        });

        await Pair.RunSeconds(25);
        await Server.WaitAssertion(() =>
        {
            var melted = windows.Any(window => SEntMan.EntityExists(window) && Server.System<SharedXenoAcidSystem>().IsMelted(window));
            var clawed = windows.Any(window => !SEntMan.EntityExists(window) ||
                                               Server.System<DamageableSystem>().GetTotalDamage(window) > FixedPoint2.Zero);
            Assert.That(melted, Is.EqualTo(avoids), "Those that avoid combat only use acid.");
            if (!avoids)
                Assert.That(clawed, Is.True);
        });
    }

    [TestCase(CMUMeltTargets.Blocking, true)]
    [TestCase(CMUMeltTargets.Climbed, false)]
    public async Task MeltsWhatBlocksItForLong(CMUMeltTargets targets, bool melts)
    {
        var map = await Pair.CreateTestMap();
        var windows = new List<EntityUid>();
        int Melted() => windows.Count(window => Server.System<SharedXenoAcidSystem>().IsMelted(window));
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -2), new Vector2i(9, 2));
            var transform = Server.System<SharedTransformSystem>();
            for (var y = -2; y <= 2; y++)
            {
                var window = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", map.GridCoords.Offset(new Vector2(2.5f, y + 0.5f)));
                transform.AnchorEntity(window);
                // Too tough for claws.
                SEntMan.EnsureComponent<GodmodeComponent>(window);
                windows.Add(window);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var goal = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(8.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoSpitter")!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.SetMelting(xeno, targets);
            swarm.GiveHunt(xeno, swarm.HuntMob(goal));
        });

        await Pair.RunSeconds(30);
        await Server.WaitAssertion(() => Assert.That(Melted() > 0, Is.EqualTo(melts)));
    }

    [TestCase(CMUMeltTargets.Climbed, true)]
    [TestCase(CMUMeltTargets.Items, false)]
    public async Task MeltsWhatItClimbsOver(CMUMeltTargets targets, bool melts)
    {
        var map = await Pair.CreateTestMap();
        var frames = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-5, -3), new Vector2i(6, 3));
            var transform = Server.System<SharedTransformSystem>();
            for (var y = -3; y <= 3; y++)
            {
                var frame = SEntMan.SpawnEntity("RMCWindowFrameWhite", map.GridCoords.Offset(new Vector2(2.5f, y + 0.5f)));
                transform.AnchorEntity(frame);
                frames.Add(frame);
            }

            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var goal = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(5.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoSpitter")!.Value;
            swarm.AttackAllHumans(xeno);
            swarm.SetMelting(xeno, targets);
            swarm.GiveHunt(xeno, swarm.HuntMob(goal));
        });

        await Pair.RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            var acid = Server.System<SharedXenoAcidSystem>();
            Assert.That(frames.Count(frame => acid.IsMelted(frame)), Is.EqualTo(melts ? 1 : 0));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ClawsAtMountedGunsUnlessItMayNot(bool avoids, bool elsewhere)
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
            // As when it is needed at the bomb, far from this gun.
            if (elsewhere)
                swarm.SetWeaponArea(xeno, SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-15, 0))));
        });

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<CMUSwarmAgentComponent>(xeno).WeaponTarget == gun, Is.EqualTo(!avoids && !elsewhere)));

        await Pair.RunSeconds(40);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.Deleted(gun), Is.EqualTo(!avoids && !elsewhere)));
    }

    [Test]
    public async Task HurtXenosHealOnWeedsBeforeTheyReturn()
    {
        var map = await Pair.CreateTestMap();
        EntityUid node = default;
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-14, -3), new Vector2i(6, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var far = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-9.5f, 0.5f)));
            var drone = swarm.SpawnMember(hive, far, "CMXenoDrone")!.Value;
            node = swarm.PlantNode(hive, drone, 7)!.Value;
            SEntMan.DeleteEntity(drone);

            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.AttackAllHumans(xeno);
            Assert.That(swarm.NeedsRefuge(xeno, 0.3f), Is.False);

            Server.System<MobThresholdSystem>().TryGetIncapThreshold(xeno, out var limit);
            var hurt = new DamageSpecifier { DamageDict = { ["Blunt"] = limit!.Value * 0.75f } };
            Server.System<DamageableSystem>().TryChangeDamage(xeno, hurt, ignoreResistances: true);
            Assert.That(swarm.NeedsRefuge(xeno, 0.3f), Is.True);
            swarm.Retreat(xeno, node);
        });

        await Pair.RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            var transform = Server.System<SharedTransformSystem>();
            Assert.That((transform.GetWorldPosition(xeno) - transform.GetWorldPosition(node)).Length(), Is.LessThan(4));
            Assert.That(Server.System<CMUQueenSwarmSystem>().IsRetreating(xeno), Is.True);

            Server.System<DamageableSystem>().ClearAllDamage(xeno);
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<CMUQueenSwarmSystem>().IsRetreating(xeno), Is.False));
    }

    [Test]
    public async Task HurtXenosClawAtWhoIsInTheirWay()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(12, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoDrone")!.Value;
            swarm.AttackAllHumans(xeno);
            // So that it stays within reach on its way to heal.
            Server.System<SharedTransformSystem>().AnchorEntity(xeno);

            Server.System<MobThresholdSystem>().TryGetIncapThreshold(xeno, out var limit);
            var hurt = new DamageSpecifier { DamageDict = { ["Blunt"] = limit!.Value * 0.6f } };
            Server.System<DamageableSystem>().TryChangeDamage(xeno, hurt, ignoreResistances: true);
            swarm.Retreat(xeno, SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(10.5f, 0.5f))));
        });
        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(human).Float(), Is.Positive));
    }

    // Claws do not reach through a window, so swinging at it would only waste the cooldown.
    [TestCase(false, 1.4f)]
    [TestCase(true, 1.4f)]
    // Standing on someone, the swing starts inside of them.
    [TestCase(false, 0.1f)]
    public async Task ClawsOnlyAtWhomItCanHit(bool window, float distance)
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid xeno = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(3, 3));
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(0.55f + distance, 0.5f)));
            xeno = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords.Offset(new Vector2(0.55f, 0.5f)));
            Server.System<SharedXenoHiveSystem>().SetHive(xeno, hive);
            if (window)
            {
                var glass = SEntMan.SpawnEntity("RMCWindowCorsatReinforced", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
                Server.System<SharedTransformSystem>().AnchorEntity(glass);
            }

            SEntMan.EnsureComponent<ActiveNPCComponent>(xeno);
            var combat = SEntMan.EnsureComponent<NPCMeleeCombatComponent>(xeno);
            combat.Target = human;
            combat.ExternalSteering = true;
            combat.WideSwings = true;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<NPCMeleeCombatComponent>(xeno).Status,
                Is.EqualTo(window ? CombatStatus.NotInSight : CombatStatus.Normal));
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(human) > FixedPoint2.Zero, Is.EqualTo(!window));
        });
    }

    [Test]
    public async Task BoilersKeepAwayUntilTheyCanBombard()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        EntityUid boiler = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-16, -3), new Vector2i(6, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-4.5f, 0.5f)));
            human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            boiler = swarm.SpawnMember(hive, home, "RMCXenoBoiler")!.Value;
            swarm.AttackAllHumans(boiler);
            swarm.SetRecharge(boiler, true);
            swarm.GiveHunt(boiler, swarm.HuntMob(human));

            var actions = Server.System<SharedActionsSystem>();
            foreach (var action in actions.GetActions(boiler).ToArray())
            {
                if (actions.GetEvent(action) is XenoBombardActionEvent)
                    actions.SetCooldown(action.Owner, TimeSpan.FromSeconds(30));
            }

            Assert.That(swarm.NeedsRechargeRefuge(boiler), Is.True);
        });

        // Usually it stays 7 to 9.5 tiles away.
        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var transform = Server.System<SharedTransformSystem>();
            var distance = (transform.GetWorldPosition(boiler) - transform.GetWorldPosition(human)).Length();
            Assert.That(distance, Is.GreaterThan(10.5f));
        });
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
        var rule = new CMUAiHiveRuleComponent { TotalXenos = 50 };
        Assert.That(rule.WantedXenos(0), Is.EqualTo(62));
        Assert.That(rule.WantedXenos(40), Is.EqualTo(62));
        Assert.That(rule.Wanted(CMUAiHiveRole.Weeder, 0), Is.EqualTo(2));
        Assert.That(rule.Wanted(CMUAiHiveRole.Builder, 0), Is.EqualTo(10));
        Assert.That(rule.Wanted(CMUAiHiveRole.Raider, 0), Is.EqualTo(30));
        Assert.That(rule.Wanted(CMUAiHiveRole.Guard, 0), Is.EqualTo(10));
        Assert.That(rule.Wanted(CMUAiHiveRole.Patrol, 0), Is.EqualTo(10));

        rule.TotalXenos = 1;
        Assert.That(rule.WantedXenos(40), Is.EqualTo(1 + rule.Weeders + rule.Builders));

        // A tenth of the builders for each printer, but at least one.
        Assert.That(rule.BuildersPerDisk, Is.EqualTo(1));
        rule.Set(CMUAiHiveSetting.Builders, 20);
        Assert.That(rule.BuildersPerDisk, Is.EqualTo(2));
        rule.Set(CMUAiHiveSetting.DiskBuilderShare, 0);
        Assert.That(rule.BuildersPerDisk, Is.Zero);

        rule.Set(CMUAiHiveSetting.Builders, 7);
        Assert.That(rule.Wanted(CMUAiHiveRole.Builder, 0), Is.EqualTo(7));
        rule.Set(CMUAiHiveSetting.Builders, 0);
        Assert.That(rule.WantedXenos(0), Is.EqualTo(1 + rule.Weeders));
    }

    [Test]
    public void PanelForetellsTheNextWave()
    {
        var rule = new CMUAiHiveRuleComponent
        {
            TotalXenos = 50,
            Progress = 50,
            TierOne = ["CMXenoRunner"],
            TierTwo = ["CMXenoWarrior"],
            TierThree = ["CMXenoRavager"],
        };
        var alive = new int[Enum.GetValues<CMUAiHiveRole>().Length];

        // The starting builders come on top of the first wave, which is at most 30% of 62.
        Assert.That(rule.PlanWave(0, 0, alive, 0, 0, 0, 1), Is.EqualTo(new CMUAiHiveWave(0, 7, 7, 3, 25, 2)));
        Assert.That(alive.Sum(), Is.Zero);

        // Later they take nobody's place, and only builders below the usual number are replaced.
        rule.FirstWave = TimeSpan.Zero;
        alive[(int) CMUAiHiveRole.Weeder] = 2;
        alive[(int) CMUAiHiveRole.Builder] = 25;
        alive[(int) CMUAiHiveRole.Raider] = 30;
        alive[(int) CMUAiHiveRole.Guard] = 10;
        Assert.That(rule.WaveSize(0, alive, 1), Is.EqualTo(10));
        alive[(int) CMUAiHiveRole.Patrol] = 10;
        Assert.That(rule.WaveSize(0, alive, 1), Is.Zero);
        alive[(int) CMUAiHiveRole.Builder] = 8;
        Assert.That(rule.PlanWave(30, 0, alive, 20, 20, 10, 1), Is.EqualTo(new CMUAiHiveWave(30, 0, 0, 0, 2, 0)));
    }

    [Test]
    public async Task XenosWreckSensorTowers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid tower = default;
        await Server.WaitPost(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-3, -3), new Vector2i(3, 3));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            tower = SEntMan.SpawnEntity("RMCSensorTowerOn", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            var xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.TryUseObject(new[] { xeno }, tower);
        });
        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<SensorTowerComponent>(tower).State, Is.EqualTo(SensorTowerState.Weld)));
    }

    [Test]
    public void SquadsAttackFromDifferentSides()
    {
        Assert.That(CMUAttackAngles.Squads(2, 3, 3), Is.EqualTo(1));
        Assert.That(CMUAttackAngles.Squads(7, 3, 3), Is.EqualTo(2));
        Assert.That(CMUAttackAngles.Squads(40, 3, 3), Is.EqualTo(3));
        Assert.That(CMUAttackAngles.Between(0.1f, MathF.Tau - 0.1f), Is.EqualTo(0.2f).Within(0.001f));

        const float front = 1;
        var sides = Enumerable.Range(0, 8).Select(i => front + i * MathF.Tau / 8).ToList();
        var used = new List<float>();
        for (var i = 0; i < 3; i++)
            used.Add(CMUAttackAngles.Pick(used, sides, front)!.Value);

        Assert.That(CMUAttackAngles.Between(used[0], front), Is.EqualTo(0).Within(0.001f));
        Assert.That(CMUAttackAngles.Between(used[1], front), Is.EqualTo(MathF.PI).Within(0.001f));
        Assert.That(CMUAttackAngles.Between(used[2], front), Is.EqualTo(MathF.PI / 2).Within(0.001f));
        Assert.That(CMUAttackAngles.Pick(used, new List<float>(), front), Is.Null);
    }

    [Test]
    public void HopelessTilesAreTriedEverMoreRarely()
    {
        var buildings = new CMUHiveBuildings();
        var plot = (new EntityUid(1), new Vector2i(3, 3));
        foreach (var seconds in new[] { 45, 90, 180, 360, 720, 720 })
        {
            buildings.Postpone(plot, TimeSpan.Zero);
            Assert.That(buildings.Retry[plot], Is.EqualTo(TimeSpan.FromSeconds(seconds)));
        }

        // A wall next to it may be what a door waited for.
        buildings.Built((new EntityUid(1), new Vector2i(3, 4)));
        Assert.That(buildings.Retry, Is.Empty);
        buildings.Postpone(plot, TimeSpan.Zero);
        Assert.That(buildings.Retry[plot], Is.EqualTo(TimeSpan.FromSeconds(45)));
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

        foreach (var setting in CMUAiHiveSettings.All.Where(setting =>
                     setting is not (CMUAiHiveSetting.BuildSpeed or CMUAiHiveSetting.MeltItems or CMUAiHiveSetting.RetreatHealth or
                         CMUAiHiveSetting.DeathCost)))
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
    public async Task HuntersFindAFreeSideBetweenLockers()
    {
        var map = await Pair.CreateTestMap();
        EntityUid xeno = default;
        EntityUid printer = default;
        await Server.WaitAssertion(() =>
        {
            LayFloor(map.Grid, map.Tile.Tile, new Vector2i(-4, -4), new Vector2i(10, 4));
            var swarm = Server.System<CMUQueenSwarmSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var home = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(-2.5f, 0.5f)));
            printer = SEntMan.SpawnEntity(null, map.GridCoords.Offset(new Vector2(6.5f, 0.5f)));
            Vector2 Side(CMUSwarmOrder hunt) =>
                transform.GetWorldPosition(hunt.Flags[0]) - transform.GetWorldPosition(printer);

            // The sides it tries first.
            SEntMan.SpawnEntity("CMLockerCommander", map.GridCoords.Offset(new Vector2(7.5f, 0.5f)));
            var order = swarm.HuntObject(hive, printer)!;
            Assert.That(Side(order).X, Is.EqualTo(-1).Within(0.1f));

            // Put there later.
            SEntMan.SpawnEntity("CMLockerCommander", map.GridCoords.Offset(new Vector2(5.5f, 0.5f)));
            swarm.RefreshSides(hive, order);
            Assert.That(Side(order).Y, Is.EqualTo(1).Within(0.1f));

            xeno = swarm.SpawnMember(hive, home, "CMXenoRunner")!.Value;
            swarm.GiveHunt(xeno, order);
        });
        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            var transform = Server.System<SharedTransformSystem>();
            Assert.That((transform.GetWorldPosition(xeno) - transform.GetWorldPosition(printer)).Length(), Is.LessThan(3.5f));
        });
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
