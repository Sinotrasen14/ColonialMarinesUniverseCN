using Content.Client._RMC14.Water;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Standing;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.CMU14.Water;

public sealed class CMUWaterWakeTest : GameTest
{
    [Test]
    public async Task WakeStaysLevelAsMarineFallsAndStandsUp()
    {
        var map = await Pair.CreateTestMap();
        EntityUid marine = default;
        NetEntity marineNet = default;
        await Server.WaitPost(() =>
        {
            SSpawnAtPosition("CMFloorShallowWaterEntity", map.GridCoords);
            marine = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            marineNet = SEntMan.GetNetEntity(marine);
            Server.System<SharedTransformSystem>().SetLocalRotation(marine, Direction.East.ToAngle());
            Server.PlayerMan.SetAttachedEntity(ServerSession!, map.Grid.Owner);
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => AssertWake("shallow", Angle.Zero));

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<StandingStateSystem>().Down(marine, playSound: false, force: true), Is.True));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(marineNet);
            Assert.That(Client.System<StandingStateSystem>().IsDown(uid), Is.True);
            // The networked posture changes before the client finishes rotating the body.
            Client.System<AppearanceSystem>().FrameUpdate(0);
            AssertWake("shallow", Angle.Zero);
            Client.System<AnimationPlayerSystem>().FrameUpdate(1f);
            Assert.That(CComp<SpriteComponent>(uid).Rotation, Is.EqualTo(Angle.FromDegrees(90)));
            AssertWake("human_resting_deep_w", Angle.FromDegrees(90));

            Client.System<SpriteSystem>().SetRotation(uid, Angle.FromDegrees(-90));
            AssertWake("human_resting_deep_e", Angle.FromDegrees(-90));
        });

        await Server.WaitAssertion(() =>
            Assert.That(Server.System<StandingStateSystem>().Stand(marine, force: true), Is.True));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Client.System<AppearanceSystem>().FrameUpdate(0);
            Client.System<AnimationPlayerSystem>().FrameUpdate(1f);
            AssertWake("shallow", Angle.Zero);
        });

        void AssertWake(string state, Angle rotation)
        {
            Client.System<RMCWaterVisualsSystem>().FrameUpdate(0.1f);
            var visual = CComp<RMCWaterVisualsComponent>(CEntMan.GetEntity(marineNet));
            Assert.That(visual.Splash, Is.Not.Null);
            var wake = CComp<SpriteComponent>(visual.Splash!.Value);
            Assert.That(wake[0].RsiState.ToString(), Is.EqualTo(state));
            Assert.That(wake.Rotation, Is.EqualTo(rotation));
        }
    }
}
