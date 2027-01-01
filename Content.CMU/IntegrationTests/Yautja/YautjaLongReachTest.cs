using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Yautja;

[TestFixture]
public sealed class YautjaLongReachTest : GameTest
{
    private const string Grinder = "CMUHunterShipPlacedRMCKitchenReagentGrinderJuicer1SouthOffsetNeg9x16";

    // bug 1878: the grinder sits at the back of a table
    [Test]
    public async Task YautjaReachTheBoneGrinderOverATableButNotThroughAWall()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var interaction = Server.System<SharedInteractionSystem>();
            // the grinder is anchored and snaps to the middle of its tile, measure from there
            var center = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var grinder = SEntMan.SpawnEntity(Grinder, center);
            var hunter = SEntMan.SpawnEntity("CMUMobYautja", center.Offset(new Vector2(0, -2.2f)));
            var human = SEntMan.SpawnEntity("CMMobHuman", center.Offset(new Vector2(0, -2.2f)));
            var far = SEntMan.SpawnEntity("CMUMobYautja", center.Offset(new Vector2(0, -2.8f)));

            var transform = Server.System<SharedTransformSystem>();
            Assert.That((transform.GetWorldPosition(hunter) - transform.GetWorldPosition(grinder)).Length(),
                Is.EqualTo(2.2f).Within(0.01f));

            Assert.That(interaction.InRangeUnobstructed(hunter, grinder), Is.True);
            Assert.That(interaction.InRangeUnobstructed(human, grinder), Is.False, "only yautja reach further");
            Assert.That(interaction.InRangeUnobstructed(far, grinder), Is.False);

            SEntMan.SpawnEntity("WallSolid", center.Offset(new Vector2(0, -1)));
            Assert.That(interaction.InRangeUnobstructed(hunter, grinder), Is.False, "walls still block it");
        });
    }
}
