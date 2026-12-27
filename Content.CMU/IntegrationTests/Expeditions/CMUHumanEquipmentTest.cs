using System.Reflection;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Expeditions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.NPC.Systems;
using Content.Shared.Storage;
using Content.Shared.Timing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.CMU14.Expeditions;

[TestFixture]
public sealed class CMUHumanEquipmentTest : GameTest
{
    private CMUExpeditionAgentSystem Agents => Server.System<CMUExpeditionAgentSystem>();
    private InventorySystem Inventory => Server.System<InventorySystem>();

    private async Task<EntityCoordinates> Arena()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var floor = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 26; x++)
            for (var y = 0; y < 18; y++)
                floor.Add((new Vector2i(x, y), map.Tile.Tile));
            Server.System<SharedMapSystem>().SetTiles(map.Grid, SEntMan.GetComponent<MapGridComponent>(map.Grid), floor);
        });
        return new EntityCoordinates(map.Grid, 6.5f, 8.5f);
    }

    private EntityUid Equipped(EntityUid uid, string slot)
    {
        Assert.That(Inventory.TryGetSlotEntity(uid, slot, out var item), Is.True, slot);
        return item!.Value;
    }

    private string? Prototype(EntityUid item) => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID;

    [TestCase("regular", "back=CMBackpackMarine,pocket1=Pen,pocket2=RMCPouchExplosive,pack=Pen")]
    [TestCase("rocketeer", "back=CMBackpackMarine,pocket2=RMCPouchExplosive,pack=Pen")]
    [TestCase("regular", "pocket2=RMCPouchExplosive")]
    [TestCase("regular", "back=CMBackpackMarine,pack=Pen")]
    [TestCase("rocketeer", "pack=Pen,pack=Pen")]
    public async Task CustomStorageEquipsTheRequestedItems(string role, string kit)
    {
        var start = await Arena();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agents.SpawnSquad(start, 2, role, out _, "uscm", kits: [kit, kit]), Is.EqualTo(2));
            var squad = Agents.SquadPanelState(null, "").Members;
            Assert.That(squad, Has.Count.EqualTo(2));
            foreach (var member in squad)
            {
                var soldier = SEntMan.GetEntity(member.Entity);
                foreach (var edit in kit.Split(','))
                {
                    var pair = edit.Split('=');
                    if (pair[0] == "pack")
                    {
                        var bag = SEntMan.GetComponent<StorageComponent>(Equipped(soldier, "back"));
                        Assert.That(bag.Container.ContainedEntities.Select(Prototype), Does.Contain(pair[1]));
                    }
                    else
                        Assert.That(Prototype(Equipped(soldier, pair[0])), Is.EqualTo(pair[1]));
                }
            }
        });
    }

    private EntityUid Enemy(string proto, EntityCoordinates point)
    {
        var enemy = SEntMan.SpawnAtPosition(proto, point);
        if (proto == "CMMobHuman")
        {
            var pistol = SEntMan.SpawnAtPosition("CMUExpeditionSidearm", point);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(enemy, pistol), Is.True);
        }
        Server.System<NpcFactionSystem>().AddFaction(enemy, "GOVFOR");
        return enemy;
    }

    [Test]
    public async Task VehiclePreemptsInfantryAndReceivesAnActualRocket()
    {
        var start = await Arena();
        EntityUid soldier = default, vehicle = default;
        CMUExpeditionAgentComponent agent = default!;
        await Server.WaitAssertion(() =>
        {
            soldier = SEntMan.SpawnAtPosition("CMUExpeditionScavengerRocketeer", start);
            agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(soldier);
            agent.DarkSightRange = 20;
            agent.NextThink = TimeSpan.MaxValue;
            var infantry = Enemy("CMMobHuman", start.Offset(new Vector2(0, 5)));
            agent.Target = infantry;
            agent.LastSeen = SEntMan.GetComponent<TransformComponent>(infantry).Coordinates;
            agent.LastContact = SGameTiming.CurTime;
            agent.ForgetAt = agent.NextTargetSwitch = agent.NextWeaponChoice = SGameTiming.CurTime + TimeSpan.FromSeconds(12);
            agent.NextRocket = SGameTiming.CurTime + TimeSpan.FromSeconds(20);
            vehicle = Enemy("VehicleAPC", start.Offset(new Vector2(8, 0)));
            agent.NextThink = SGameTiming.CurTime;
        });
        await Pair.RunSeconds(0.45f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(agent.Target, Is.EqualTo(vehicle), $"{agent.VisionDecision}, {agent.DecisionReason}");
        });
        await AssertFirstRocket(agent, vehicle);
    }

    [Test]
    public async Task ExtraDisposableCanFireAtARecentShooterWithoutArmor()
    {
        var start = await Arena();
        EntityUid infantry = default;
        CMUExpeditionAgentComponent agent = default!;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agents.SpawnSquad(start, 1, "rocketeer", out _,
                kits: ["hand=RuMCWeaponLauncherDisposable"]), Is.EqualTo(1));
            var soldier = SEntMan.GetEntity(Agents.SquadPanelState(null, "").Members.Single().Entity);
            agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(soldier);
            agent.DarkSightRange = 20;
            infantry = Enemy("CMMobHuman", SEntMan.GetComponent<TransformComponent>(soldier).Coordinates.Offset(new Vector2(5, 0)));
            agent.RecentShooters[infantry] = SGameTiming.CurTime + TimeSpan.FromSeconds(10);
        });
        await AssertFirstRocket(agent, infantry);
    }

    private async Task AssertFirstRocket(CMUExpeditionAgentComponent agent, EntityUid target)
    {
        var trace = new List<string>();
        for (var i = 0; i < 12 && agent.RocketsFired == 0; i++)
        {
            await Pair.RunSeconds(0.5f);
            await Server.WaitAssertion(() =>
            {
                var gun = agent.Rifle!.Value;
                var wield = SEntMan.TryGetComponent<WieldableComponent>(gun, out var grip) && grip.Wielded;
                var delay = Server.System<UseDelaySystem>().IsDelayed((gun, null), "RMCWieldDelay");
                var rate = SEntMan.GetComponent<GunComponent>(gun).NextFire - SGameTiming.CurTime;
                trace.Add($"{i} {agent.State} {agent.RocketDecision} {agent.WeaponDecision} {agent.LastFireCheck} {Prototype(gun)} wield={wield} delay={delay} next={rate.TotalSeconds:F2}");
            });
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(agent.RocketsFired, Is.EqualTo(1),
                string.Join("\n", trace));
            Assert.That(agent.LastFireControlShotTarget, Is.EqualTo(target));
        });
    }

    [TestCase("")]
    [TestCase("hand=CMUExpeditionDisposableLauncher")]
    [TestCase("hand=RuMCWeaponLauncherDisposable")]
    public async Task RecentShooterRequiresASurplusRocket(string kit)
    {
        var start = await Arena();
        await Server.WaitAssertion(() =>
        {
            var extra = kit.Length > 0;
            Assert.That(Agents.SpawnSquad(start, 1, "rocketeer", out _, kits: [kit]), Is.EqualTo(1));
            var soldier = SEntMan.GetEntity(Agents.SquadPanelState(null, "").Members.Single().Entity);
            var agent = SEntMan.GetComponent<CMUExpeditionAgentComponent>(soldier);
            if (extra)
                Assert.That(SEntMan.GetComponent<CMUExpeditionWeaponRoleComponent>(agent.Rifle!.Value).Rocket, Is.True);
            var point = start.Offset(new Vector2(5, 0));
            var infantry = Enemy("CMMobHuman", point);
            agent.Target = infantry;
            agent.RecentShooters[infantry] = SGameTiming.CurTime + TimeSpan.FromSeconds(5);
            var opportunity = typeof(CMUExpeditionAgentSystem).GetMethod("RocketOpportunity",
                BindingFlags.Instance | BindingFlags.NonPublic, [typeof(EntityUid), typeof(CMUExpeditionAgentComponent),
                    typeof(EntityUid), typeof(EntityCoordinates)])!
                .CreateDelegate<Func<EntityUid, CMUExpeditionAgentComponent, EntityUid, EntityCoordinates, bool>>(Agents);
            Assert.That(opportunity(soldier, agent, infantry, point), Is.EqualTo(extra));
            if (!extra)
                return;
            var vehicle = Enemy("VehicleAPC", start.Offset(new Vector2(0, 7)));
            agent.ContactRecognition[vehicle] = new CMUContactRecognition
            {
                RecognizedUntil = SGameTiming.CurTime + TimeSpan.FromSeconds(4),
            };
            Assert.That(opportunity(soldier, agent, infantry, point), Is.False, "A known vehicle takes priority over a recent shooter.");
            agent.ContactRecognition.Clear();
            Assert.That(opportunity(soldier, agent, infantry, point), Is.True);
            SEntMan.DeleteEntity(Equipped(soldier, "suitstorage"));
            Assert.That(opportunity(soldier, agent, infantry, point), Is.False, "Losing a spare must cancel infantry use.");
        });
    }
}
