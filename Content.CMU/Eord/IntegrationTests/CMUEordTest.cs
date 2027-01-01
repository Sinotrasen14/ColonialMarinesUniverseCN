using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Eord;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.GameTicking.Presets;
using Content.Server.Ghost;
using Content.Shared.CMU14.Eord;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Eord;

[TestFixture]
public sealed class CMUEordTest : GameTest
{
    [Test]
    public async Task IsMountedButOffByDefault()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(CMUEordCCVars.Enabled.DefaultValue, Is.False);
            foreach (var preset in new[] { "NuclearWar", "Crash" })
            {
                Assert.That(SProtoMan.Index<GamePresetPrototype>(preset).Rules.Select(rule => rule.ToString()),
                    Does.Contain("CMUEordRule"), preset);
            }
        });
    }

    [Test]
    public async Task EveryOutfitCanBeWorn()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.GetComponent<CMUEordRuleComponent>(SEntMan.SpawnEntity("CMUEordRule", map.GridCoords));
            var outfits = rule.Outfits.ToArray();
            rule.Heroes.Clear();
            foreach (var outfit in outfits)
            {
                rule.Outfits = [outfit];
                var (body, weapon) = Server.System<CMUEordRuleSystem>().SpawnBody(rule, map.GridCoords);
                foreach (var slot in SProtoMan.Index(outfit).Equipment.Keys)
                {
                    Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(body, slot, out _), Is.True,
                        $"{outfit} leaves {slot} empty");
                }

                Assert.That(Server.System<SharedHandsSystem>().IsHolding(body, weapon), Is.True, $"{outfit} has no weapon");
            }
        });
    }

    /// <summary>A casualty keeps their body while they fight in the arena; an observer has none to keep.</summary>
    [Test]
    public async Task CasualtiesKeepTheirBody()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var eord = Server.System<CMUEordRuleSystem>();
            var minds = Server.System<SharedMindSystem>();

            var casualty = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, casualty);
            foreach (var _ in new[] { 1, 2 })
            {
                var fighter = SEntMan.SpawnEntity("CMUEordFighter", map.GridCoords);
                eord.MoveMind(mind, fighter);
                Assert.That(mind.Comp.CurrentEntity, Is.EqualTo(fighter));
                Assert.That(mind.Comp.OwnedEntity, Is.EqualTo(casualty));
            }

            var observer = minds.CreateMind(null);
            var body = SEntMan.SpawnEntity("CMUEordFighter", map.GridCoords);
            eord.MoveMind(observer, body);
            Assert.That(observer.Comp.OwnedEntity, Is.EqualTo(body));
        });
    }

    /// <summary>Ghosting out of the arena must not cost a drafted player the body they left alive.</summary>
    [Test]
    public async Task GhostingReturnsToALivingBody()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var minds = Server.System<SharedMindSystem>();
            var marine = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, marine);
            Server.System<CMUEordRuleSystem>().MoveMind(mind, SEntMan.SpawnEntity("CMUEordFighter", map.GridCoords));

            Assert.That(Server.System<GhostSystem>().OnGhostAttempt(mind, true), Is.True);
            Assert.That(mind.Comp.CurrentEntity, Is.EqualTo(marine));
        });
    }

    /// <summary>He keeps standing, gets his blades back and hurts those around him.</summary>
    [Test]
    public async Task UltimateHunterFights()
    {
        var map = await Pair.CreateTestMap();
        EntityUid hunter = default;
        EntityUid victim = default;
        EntityUid[] blades = [];
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.GetComponent<CMUEordRuleComponent>(SEntMan.SpawnEntity("CMUEordRule", map.GridCoords));
            rule.Outfits.Clear();
            (hunter, _) = Server.System<CMUEordRuleSystem>().SpawnBody(rule, map.GridCoords);
            foreach (var slot in SProtoMan.Index<StartingGearPrototype>("CMUEordGearUltimateHunter").Equipment.Keys)
            {
                Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(hunter, slot, out _), Is.True, slot);
            }

            var hands = Server.System<SharedHandsSystem>();
            blades = hands.EnumerateHeld(hunter).ToArray();
            Assert.That(blades, Has.Length.EqualTo(2));

            Assert.That(Server.System<SharedStunSystem>().TryParalyze(hunter, TimeSpan.FromSeconds(5), true), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(hunter), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(hunter), Is.False);

            victim = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(hunter, new CMUHunterWhirlwindActionEvent());
        });

        await RunTicksSync(90);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(victim).Float(), Is.GreaterThan(0));
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(hunter).Float(), Is.Zero);
            Server.System<SharedHandsSystem>().DropAll(hunter, checkActionBlocker: false);
        });

        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(hunter, "back", out var scabbards), Is.True);
            foreach (var blade in blades)
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(blade).ParentUid, Is.EqualTo(scabbards!.Value));
            }
        });
    }

    [Test]
    public async Task ArenaHasRoomForEveryone()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.GetComponent<CMUEordRuleComponent>(SEntMan.SpawnEntity("CMUEordRule", map.GridCoords));
            Assert.That(Server.System<CMUEordRuleSystem>().PrepareArena(rule), Is.True);
            Assert.That(rule.Spawns, Has.Count.GreaterThan(200));

            var arena = SEntMan.GetComponent<TransformComponent>(rule.Spawns[0].EntityId).MapUid!.Value;
            foreach (var above in Server.System<CMUZLevelsSystem>()
                         .GetAllMapsAbove((arena, SEntMan.GetComponent<CMUZLevelMapComponent>(arena))))
            {
                SEntMan.DeleteEntity(above);
            }

            SEntMan.DeleteEntity(arena);
        });
    }
}
