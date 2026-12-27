using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.TacticalMap;
using Content.Server.CMU14.TacticalMap;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.CMU14.TacticalMap;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.TacticalMap;

[TestFixture]
public sealed class CMUPreyTrackingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task StationaryPreyRecoversOnLateMapAndExpires()
    {
        var lower = await Pair.CreateTestMap();
        var upper = await Pair.CreateTestMap();
        EntityUid prey = default;
        await Server.WaitAssertion(() =>
        {
            var before = SEntMan.EnsureComponent<TacticalMapComponent>(lower.Grid.Owner);
            prey = SSpawnAtPosition("CMMobHuman", lower.GridCoords);
            Server.System<YautjaPreyTrackingSystem>().Track(prey, TimeSpan.FromSeconds(4));
            Assert.That(TacticalMapSystem.HasYautjaBlip(before, prey), Is.True);
            Server.System<SharedTransformSystem>().SetCoordinates(prey, upper.GridCoords);
            Assert.That(TacticalMapSystem.HasYautjaBlip(before, prey), Is.False);
            SEntMan.EnsureComponent<TacticalMapComponent>(upper.Grid.Owner);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(TacticalMapSystem.HasYautjaBlip(SComp<TacticalMapComponent>(upper.Grid.Owner), prey), Is.True);
            Assert.That(SComp<YautjaTrackedPreyComponent>(prey).Map, Is.EqualTo(upper.Grid.Owner));
        });

        await RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(TacticalMapSystem.HasYautjaBlip(SComp<TacticalMapComponent>(upper.Grid.Owner), prey), Is.False);
            Assert.That(SEntMan.HasComponent<YautjaTrackedPreyComponent>(prey), Is.False);
        });
    }
}
