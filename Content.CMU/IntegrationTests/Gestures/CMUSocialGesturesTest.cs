using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Verbs;
using Content.Shared._RMC14.Stamina;
using Content.Shared.CMU14.Gestures;
using Content.Shared.CMU14.Verbs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Smoking;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.CMU14.Gestures;

[TestFixture]
public sealed class CMUSocialGesturesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    [TestCase("spank")]
    [TestCase("slap")]
    [TestCase("kiss")]
    [TestCase("push")]
    [TestCase("pat")]
    [TestCase("burn")]
    public async Task GestureIsListedAndHarmless(string gesture)
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid target = default;
        EntityUid xeno = default;

        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            target = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            xeno = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var verbs = Server.System<VerbSystem>();
            var text = Loc.GetString($"cmu-gesture-{gesture}-perform");

            bool Matches(Verb verb) => verb.Category == CMUVerbCategories.Gestures && verb.Text == text;

            Assert.That(verbs.GetLocalVerbs(target, xeno, typeof(InteractionVerb)).Any(Matches), Is.False,
                "Xenos should not get the human gestures.");

            if (gesture == "burn")
            {
                var cigarette = SEntMan.SpawnEntity("Cigarette", map.GridCoords);
                Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, cigarette, checkActionBlocker: false, animate: false));
                Assert.That(verbs.GetLocalVerbs(target, user, typeof(InteractionVerb)).Any(Matches), Is.False,
                    "An unlit cigarette should not burn.");
                SEntMan.EnsureComponent<BurningComponent>(cigarette);
            }

            var stamina = SEntMan.GetComponent<RMCStaminaComponent>(target).Current;
            var verb = verbs.GetLocalVerbs(target, user, typeof(InteractionVerb)).Single(Matches);
            verbs.ExecuteVerb(verb, user, target);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<CMUSocialGesturesComponent>(user).NextGesture,
                    Is.GreaterThan(TimeSpan.Zero));
                Assert.That(SEntMan.GetComponent<RMCStaminaComponent>(target).Current, Is.EqualTo(stamina));
                Assert.That(Server.System<StandingStateSystem>().IsDown(target), Is.False);
            });
        });
    }
}
