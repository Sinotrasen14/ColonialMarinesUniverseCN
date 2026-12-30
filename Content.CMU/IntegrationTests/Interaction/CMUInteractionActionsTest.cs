using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Verbs;
using Content.Shared.CMU14.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.CMU14.Interaction;

[TestFixture]
public sealed class CMUInteractionActionsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task PlayerHumanoidsExposeAndExecuteInteractionActions()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        EntityUid target = default;

        await Server.WaitPost(() =>
        {
            user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            target = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
        });

        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<CMUInteractionActionsComponent>(target), Is.True,
                "CMMobHuman should inherit the interaction actions component.");

            var verbSystem = Server.System<VerbSystem>();
            var verbs = verbSystem.GetLocalVerbs(target, user, typeof(Verb));

            var expectedNames = new[]
            {
                Loc.GetString("cmu-interaction-spank-name"),
                Loc.GetString("cmu-interaction-slap-name"),
                Loc.GetString("cmu-interaction-kiss-name"),
                Loc.GetString("cmu-interaction-knockdown-name"),
                Loc.GetString("cmu-interaction-pat-name"),
                Loc.GetString("cmu-interaction-harm-twist"),
                Loc.GetString("cmu-interaction-harm-cauterize"),
            };

            var actualNames = verbs
                .Where(verb => verb.Category == CMUVerbCategory.Interaction)
                .Select(verb => verb.Text)
                .ToArray();

            Assert.That(actualNames, Is.EquivalentTo(expectedNames));

            var pat = verbs.Single(verb =>
                verb.Category == CMUVerbCategory.Interaction &&
                verb.Text == Loc.GetString("cmu-interaction-pat-name"));

            verbSystem.ExecuteVerb(pat, user, target);

            var interaction = SEntMan.GetComponent<CMUInteractionActionsComponent>(target);
            Assert.That(interaction.Cooldowns, Is.Not.Empty,
                "Executing an interaction action should start its cooldown.");
        });
    }
}
