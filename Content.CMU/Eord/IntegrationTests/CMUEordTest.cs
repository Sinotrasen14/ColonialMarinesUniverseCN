using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Eord;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.GameTicking.Presets;
using Content.Shared.CMU14.Eord;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Roles;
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
