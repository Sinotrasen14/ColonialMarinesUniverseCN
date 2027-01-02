#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaOrder;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaPhase;

namespace Content.IntegrationTests.CMU.Ship;

[TestFixture]
public sealed class CMUSericaNuclearTest : CMUSericaMapTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    private static readonly EntProtoId WarRule = "CMUNuclearWarRule";

    private CMUNuclearWarRuleComponent StartWar()
    {
        Server.System<GameTicker>().StartGameRule(WarRule);
        return SEntMan.QueryEntities<CMUNuclearWarRuleComponent>().Single().Comp;
    }

    [TestCase("CMUNuclearTarget", "cmu-serica-nuclear-site")]
    [TestCase("CMUNuclearPrinterRed", "cmu-serica-nuclear-site")]
    [TestCase("CMUNuclearDrill", "cmu-serica-nuclear-site")]
    [TestCase("HiveCoreXeno", "cmu-serica-unstable-ground")]
    [TestCase("CMUHiveLarvaSilo", "cmu-serica-unstable-ground")]
    public async Task ShipKeepsOffWhatTheWarNeeds(string prototype, string reason)
    {
        await Server.WaitAssertion(() =>
        {
            StartWar();
            var ship = Load();
            Assert.That(Flight.ValidateSite(ship, Target), Is.Null);
            var spot = SEntMan.SpawnAttachedTo(prototype,
                new EntityCoordinates(ship.Comp.Surface, Target + new Vector2(0.5f)));
            Assert.That(Flight.ValidateSite(ship, Target), Is.EqualTo(reason));
            SEntMan.DeleteEntity(spot);
            Assert.That(Flight.ValidateSite(ship, Target), Is.Null);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyTheCrewLaunchesAndTheBombDecidesTheRound(bool detonates)
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<GameTicker>();
            var rule = StartWar();
            var ship = Load();
            var now = TimeSpan.FromMinutes(16);
            Assert.That(Flight.Order(ship, Designate, Target, now), Is.Null);
            Assert.That(Flight.Order(ship, Descend, Target, now), Is.Null);
            Flight.Advance(ship, now = ship.Comp.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Landed));

            rule.Target = SEntMan.SpawnAttachedTo("CMUNuclearTarget", new EntityCoordinates(ship.Comp.Surface, 35.5f, 45.5f));
            rule.Deadline = Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromSeconds(30);
            Flight.Advance(ship, now += TimeSpan.FromSeconds(1));
            Assert.That(Phase(ship), Is.EqualTo(Landed), "The bomb does not launch the ship");

            ship.Comp.ForceRelaunch = true;
            Flight.Advance(ship, now += TimeSpan.FromSeconds(1));
            Assert.That(Phase(ship), Is.EqualTo(Liftoff));
            Flight.Advance(ship, now = ship.Comp.Deadline);
            Assert.That(Phase(ship), Is.EqualTo(Withdrawn));

            // The round waits for the bomb.
            Flight.Advance(ship, now += TimeSpan.FromSeconds(1));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ship.Comp.Resolved, Is.False);

            rule.Deadline = null;
            rule.BombDetonated = detonates;
            Flight.Advance(ship, now + TimeSpan.FromSeconds(1));
            Assert.That(ship.Comp.Resolved, Is.True);
            Assert.That(ticker.RunLevel, Is.EqualTo(detonates ? GameRunLevel.InRound : GameRunLevel.PostRound));
        });
    }
}
