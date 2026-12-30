using System.Reflection;
using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.Rules;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.GameTicking.Components;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.AiNuclearWar;

/// <summary>What still works once the war has been decided.</summary>
[TestFixture]
public sealed class CMUAiHiveRegrowTest : GameTest
{
    [Test]
    public async Task DestroyedCoreGrowsBackWithTheProgressKept()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<CMUAiHiveRuleSystem>();
            var distress = Server.System<CMDistressSignalRuleSystem>();
            var oldHive = distress.TheHive;
            distress.TheHive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            SEntMan.EnsureComponent<RMCPlanetComponent>(map.Grid);
            SEntMan.SpawnEntity("threatleaderspawnmarker", map.GridCoords);

            var warRule = SEntMan.SpawnEntity("CMUNuclearWarRule", map.GridCoords);
            var hiveRule = SEntMan.SpawnEntity("CMUAiHiveRule", map.GridCoords);
            SEntMan.EnsureComponent<ActiveGameRuleComponent>(warRule);
            SEntMan.EnsureComponent<ActiveGameRuleComponent>(hiveRule);
            var war = SEntMan.GetComponent<CMUNuclearWarRuleComponent>(warRule);
            var rule = SEntMan.GetComponent<CMUAiHiveRuleComponent>(hiveRule);
            war.Target = SEntMan.SpawnEntity(null, map.GridCoords);

            var core = SEntMan.SpawnEntity(rule.Core, map.GridCoords);
            rule.Grown = core;
            rule.Set(CMUAiHiveSetting.Progress, 42);
            Assert.That(hives.TryRegrow(), Is.False, "The core still stands.");

            SEntMan.DeleteEntity(core);
            rule.CoreLost = true;
            war.Finished = true;
            Assert.That(hives.PanelState().Fallen, Is.True);
            Assert.That(hives.HoldsOut(), Is.False);

            Assert.That(hives.TryRegrow(), Is.True);
            Assert.That(SEntMan.HasComponent<HiveCoreComponent>(rule.Grown), Is.True);
            Assert.That(hives.HoldsOut(), Is.True);
            Assert.That(rule.CoreLost, Is.False);
            Assert.That(war.Finished, Is.False);
            Assert.That(rule.Progress, Is.EqualTo(42));
            Assert.That(hives.PanelState().Fallen, Is.False);

            SEntMan.DeleteEntity(hiveRule);
            SEntMan.DeleteEntity(warRule);
            distress.TheHive = oldHive;
        });
    }

    [Test]
    public async Task BombStillTakesDisksOnceTheRoundIsDecided()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var level = typeof(GameTicker).GetField("_runLevel", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var ticker = Server.System<GameTicker>();
            var oldLevel = level.GetValue(ticker);
            level.SetValue(ticker, GameRunLevel.PostRound);

            var warRule = SEntMan.SpawnEntity("CMUNuclearWarRule", map.GridCoords);
            SEntMan.EnsureComponent<ActiveGameRuleComponent>(warRule);
            var war = SEntMan.GetComponent<CMUNuclearWarRuleComponent>(warRule);
            var bomb = SEntMan.SpawnEntity("CMUNuclearTarget", map.GridCoords);
            war.Target = bomb;
            war.Finished = true;
            foreach (var channel in NuclearRules.Channels)
                war.Printers.Add(SEntMan.SpawnEntity("CMUNuclearPrinter" + channel, map.GridCoords));

            var human = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var disk = SEntMan.SpawnEntity("CMUNuclearDisk" + NuclearRules.Channels[0], map.GridCoords);
            var use = new InteractUsingEvent(human, disk, bomb, map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(bomb, use);
            Assert.That(use.Handled, Is.True);
            Assert.That(SEntMan.GetComponent<CMUNuclearPrinterComponent>(war.Printers[0]).Submitted, Is.True);

            SEntMan.DeleteEntity(warRule);
            level.SetValue(ticker, oldLevel);
        });
    }
}
