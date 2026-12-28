using Content.IntegrationTests.Fixtures;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.IntegrationTests.CMU14.Movement;

[TestFixture]
public sealed class CMUDispenserGapTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [TestCase("CMVendorCigs", "CMU14XenoSprinter", true)]
    [TestCase("RMCVendorCigsSPP", "CMU14XenoSprinter", false)]
    [TestCase("CMVendorCigs", "CMU14XenoNeomorph", false)]
    public async Task VendorGapRespectsBodySizeAndAllowsRetreat(string cigaretteMachine, string caste, bool backedByWall)
    {
        var map = await Pair.CreateTestMap();
        var between = new EntityCoordinates(map.Grid, 2f, 8.5f);
        EntityUid xeno = default;
        NetEntity netXeno = default;

        void Move(Direction direction, bool pressed)
        {
            var mover = SEntMan.GetComponent<InputMoverComponent>(xeno);
            Server.System<SharedMoverController>().SetVelocityDirection((xeno, mover), direction, 0, pressed);
        }

        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 14; y++)
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);

            var left = between.Offset(new Vector2(-0.5f, 0));
            var right = between.Offset(new Vector2(0.5f, 0));
            // Hope's Retreat has a wall behind this pair. Sorokyne has an open passage.
            SEntMan.SpawnAtPosition(cigaretteMachine, left);
            SEntMan.SpawnAtPosition("CMVendorSodaSoviet", right);
            if (backedByWall)
            {
                SEntMan.SpawnAtPosition("RMCWallHybrisa", left.Offset(Vector2.UnitY));
                SEntMan.SpawnAtPosition("RMCWallHybrisa", right.Offset(Vector2.UnitY));
            }
            xeno = SEntMan.SpawnAtPosition(caste, between.Offset(new Vector2(0, -1.5f)));
            netXeno = SEntMan.GetNetEntity(xeno);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, xeno);
            Move(Direction.North, true);
        });

        await Server.WaitRunTicks((int) Math.Ceiling(SGameTiming.TickRate * 0.4));
        await Server.WaitAssertion(() =>
        {
            var pos = SComp<TransformComponent>(xeno).LocalPosition;
            if (caste == "CMU14XenoNeomorph")
                Assert.That(pos.Y, Is.LessThan(between.Y - 0.45f), "A full-size Neomorph must not pass through.");
            else if (backedByWall)
                Assert.That(pos.Y - between.Y, Is.InRange(-0.4f, 0.4f), "Sprinter should reach the recess but stop at the wall.");
            else
                Assert.That(pos.Y - between.Y, Is.GreaterThan(0.8f), "Sprinter should clear the open gap.");
            Move(Direction.North, false);
            Move(Direction.South, true);
        });

        await Server.WaitRunTicks((int) Math.Ceiling(SGameTiming.TickRate * 0.65));
        await Server.WaitAssertion(() =>
        {
            Move(Direction.South, false);
            Assert.That(SComp<TransformComponent>(xeno).LocalPosition.Y, Is.LessThan(between.Y - 0.8f));
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<TransformComponent>(CEntMan.GetEntity(netXeno)).LocalPosition.Y,
                Is.LessThan(between.Y - 0.8f)));
    }
}
