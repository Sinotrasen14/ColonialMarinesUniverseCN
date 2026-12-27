using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body.Systems;
using Content.Shared.CMU14.Ghost;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Inventory;
using Content.Shared.Explosion.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Yautja;

[TestFixture]
public sealed class YautjaSelfDestructGhostStandInTest : GameTest
{
    [Test]
    public void BigBlastHasMoreReachThanSmallBlast()
    {
        static float Radius(YautjaSelfDestructExplosionType mode)
        {
            var bracer = new YautjaBracerComponent { SelfDestructExplosionType = mode };
            return SharedExplosionSystem.CalculateBlastRadius(
                YautjaSelfDestructSystem.SelfDestructTotalIntensity(bracer),
                bracer.SelfDestructIntensitySlope,
                YautjaSelfDestructSystem.SelfDestructMaxIntensity(bracer));
        }

        Assert.That(Radius(YautjaSelfDestructExplosionType.Big),
            Is.GreaterThan(Radius(YautjaSelfDestructExplosionType.Small)));
    }

    // observers from the lobby carry a hidden body dressed in their job. a pred SD next to them gibbed it and
    // dropped the gear on the floor
    [Test]
    public async Task SelfDestructLeavesGhostStandInsAlone()
    {
        var map = await Pair.CreateTestMap();
        EntityUid pred = default;
        EntityUid standIn = default;
        EntityUid[] remains = [];

        await Server.WaitAssertion(() =>
        {
            pred = SSpawnAtPosition("CMUMobYautja", map.GridCoords);
            standIn = SSpawnAtPosition("AppearanceCMUHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            SEntMan.EnsureComponent<CMUGhostAppearanceStandInComponent>(standIn);

            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(pred, "gloves", out var worn), Is.True);
            var bracer = worn!.Value;
            remains = Server.System<SharedBodySystem>().GetBodyChildren(pred)
                .Select(part => part.Id).Append(bracer).ToArray();
            Assert.That(remains.Length, Is.GreaterThan(1));
            Assert.That(Server.System<YautjaSelfDestructSystem>().TryArmSelfDestruct(
                (bracer, SEntMan.GetComponent<YautjaBracerComponent>(bracer)), pred, TimeSpan.Zero), Is.True);
        });

        await Pair.RunTicksSync(30);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(pred), Is.True, "the self-destruct never went off");
            foreach (var part in remains)
                Assert.That(SEntMan.Deleted(part), Is.True, "the wearer's gear or remains survived");
            Assert.That(SEntMan.Deleted(standIn), Is.False, "a ghost's stand-in got gibbed");
        });
    }
}
