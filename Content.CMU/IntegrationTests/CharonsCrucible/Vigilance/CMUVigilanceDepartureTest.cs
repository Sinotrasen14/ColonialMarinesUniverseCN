using System;
using System.Numerics;
using System.Linq;
using Content.Server.CMU14.CharonsCrucible.Vigilance;
using Robust.Shared.Audio.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CMU14.CharonsCrucible.Vigilance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.CharonsCrucible.Vigilance;

[TestFixture]
public sealed class CMUVigilanceDepartureTest : GameTest
{
    [Test]
    public async Task TransitLoopUsesTheDeckWithoutResolvingGridPhysics()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SSpawnAtPosition("CMUComputerVigilanceNavigation", map.GridCoords);
            var state = SComp<CMUVigilanceDepartureConsoleComponent>(console);
            state.TravelAt = SGameTiming.CurTime;
            Server.System<CMUVigilanceSystem>().Update(0.1f);

            Assert.That(state.InTransit, Is.True);
            var audio = SEntMan.QueryEntities<AudioComponent>()
                .Single(a => a.Comp.Params.Loop && SComp<TransformComponent>(a.Owner).MapUid == map.MapUid);
            Assert.That(SComp<TransformComponent>(audio.Owner).ParentUid, Is.EqualTo(map.MapUid));
            Assert.That(audio.Comp.Flags.HasFlag(AudioFlags.GridAudio), Is.False);
#pragma warning disable RA0002 // Check the map audio setting applied by the engine.
            Assert.That(audio.Comp.Global, Is.True);
#pragma warning restore RA0002
        });
    }

    [Test]
    public async Task OnlyTheSameOperatorCanConfirmAnOpenOrder()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SSpawnAtPosition("CMUComputerVigilanceNavigation", map.GridCoords);
            var state = SComp<CMUVigilanceDepartureConsoleComponent>(console);
            var operatorPos = map.GridCoords.Offset(new Vector2(0.5f, 0));
            var first = SSpawnAtPosition("CMMobHuman", operatorPos);
            var second = SSpawnAtPosition("CMMobHuman", operatorPos);
            var ui = Server.System<SharedUserInterfaceSystem>();
            const CMUVigilanceNavigationUiKey key = CMUVigilanceNavigationUiKey.Key;

            void Press(EntityUid user, bool confirm)
            {
                var message = new CMUVigilanceEngageFtlBuiMsg(confirm) { Actor = user, UiKey = key };
                SEntMan.EventBus.RaiseLocalEvent(console, message);
            }

            Press(first, false);
            Assert.That(state.ArmedBy, Is.Null);
            ui.OpenUi(console, key, first);
            Press(first, true);
            Assert.That(state.Departed, Is.False);
            Press(first, false);
            Assert.That(state.ArmedBy, Is.EqualTo(first));
            ui.OpenUi(console, key, second);
            Press(second, true);
            Assert.That(state.Departed, Is.False);
            ui.CloseUi(console, key, first);
            Assert.That(state.ArmedBy, Is.Null);

            Press(second, false);
            Assert.That(state.ArmedBy, Is.EqualTo(second));
            state.ConfirmUntil = TimeSpan.Zero;
            Press(second, true);
            Assert.That(state.Departed, Is.False);
            Press(second, false);
            Press(second, true);
            Assert.That(state.Departed, Is.True);
            Assert.That(state.TravelAt, Is.Not.Null);
        });
    }
}
