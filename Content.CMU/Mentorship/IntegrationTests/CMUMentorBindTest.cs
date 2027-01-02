using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Mentorship;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Mentorship;

[TestFixture]
public sealed class CMUMentorBindTest : GameTest
{
    private static readonly ProtoId<NpcFactionPrototype> Govfor = "GOVFOR";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task AdminPairsSeparatedPlayersAgain()
    {
        var map = await Pair.CreateTestMap();
        var players = await Server.AddDummySessions(3);
        var (mentor, apprentice, xeno) = (players[0].UserId, players[1].UserId, players[2].UserId);

        await Server.WaitAssertion(() =>
        {
            var mentorship = Server.System<CMUMentorshipSystem>();
            Assert.That(mentorship.TryBind(mentor, apprentice), Is.EqualTo(CMUMentorBindResult.NotPlaying));

            for (var i = 0; i < 3; i++)
            {
                var body = SEntMan.SpawnEntity(i == 2 ? "CMXenoDrone" : "CMMobHuman", map.GridCoords);
                if (i != 2)
                    Server.System<NpcFactionSystem>().AddFaction(body, Govfor);
                Server.PlayerMan.SetAttachedEntity(players[i], body);
            }

            Assert.That(mentorship.TryBind(mentor, apprentice), Is.EqualTo(CMUMentorBindResult.Bound));
            Assert.That(mentorship.TryBind(mentor, apprentice), Is.EqualTo(CMUMentorBindResult.AlreadyPaired));
            Assert.That(mentorship.TryRemove(mentor, false), Is.True);
            Assert.That(mentorship.TryGetBinding(mentor, out _), Is.False);

            Assert.That(mentorship.TryBind(mentor, apprentice), Is.EqualTo(CMUMentorBindResult.Bound));
            Assert.That(mentorship.TryBind(mentor, xeno), Is.EqualTo(CMUMentorBindResult.OtherSide));
            Assert.That(mentorship.TryGetBinding(mentor, out var binding), Is.True, "a refused pair must not end the old one");
            Assert.That(binding!.Apprentice, Is.EqualTo(apprentice));
        });
    }
}
