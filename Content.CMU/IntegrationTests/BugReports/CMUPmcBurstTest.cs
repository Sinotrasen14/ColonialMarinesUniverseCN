using Content.IntegrationTests.Fixtures;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUPmcBurstTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestCase("CMU14WeaponRifleM41AMK1PMC", 2)]
    [TestCase("RMCWeaponRifleM54C2", 2)]
    [TestCase("RMCWeaponRifleM54CMK1", 4)]
    public async Task RiflesKeepAdvertisedBurstLength(string prototype, int rounds)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var rifle = SSpawnAtPosition(prototype, map.GridCoords);
            var gun = SComp<GunComponent>(rifle);
            Assert.That(gun.AvailableModes & SelectiveFire.Burst, Is.EqualTo(SelectiveFire.Burst));
            Assert.That(gun.ShotsPerBurstModified, Is.EqualTo(rounds));
        });
    }
}
