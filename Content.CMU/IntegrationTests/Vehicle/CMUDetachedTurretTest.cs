using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;

namespace Content.IntegrationTests.CMU14.Vehicle;

[TestFixture]
public sealed class CMUDetachedTurretTest : GameTest
{
    [Test]
    public async Task DetachedHumveeTurretCanBePickedUp()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var turret = SEntMan.SpawnEntity("VehicleHumveeTurret", map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(turret, new InteractHandEvent(user, turret));
            Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(user, turret), Is.True);
        });
    }
}
