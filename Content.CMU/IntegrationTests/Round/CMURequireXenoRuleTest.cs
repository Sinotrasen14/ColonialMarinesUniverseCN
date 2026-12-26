using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Threats;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared.Roles;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Round;

[TestFixture]
public sealed class CMURequireXenoRuleTest : GameTest
{
    private static readonly EntProtoId Rule = "CMURequireXenoRule";

    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Connected = true, DummyTicker = false };

    [Test]
    public async Task CountdownWaitsForAReadyXeno([Values("NuclearWar", "Crash")] string presetId,
        [Values("AU14JobThreatLeader", "AU14JobThreatMember")] string job)
    {
        var ticker = Server.System<GameTicker>();
        await Server.WaitAssertion(() =>
        {
            var preset = SProtoMan.Index<GamePresetPrototype>(presetId);
            Assert.That(preset.Rules.Any(rule => rule.Id == Rule.Id), Is.True, "The mode must use the rule.");

            var round = Server.System<AuRoundSystem>();
            round.SetPreset(preset);
            Assert.That(round.SetPlanet("CMUPlanetLV624Nuclear"), Is.True);
            Assert.That(CountdownDelay(), Is.Null, "Modes without the rule start as before.");

            ticker.AddGameRule(Rule);
            Assert.That(CountdownDelay(), Is.EqualTo(TimeSpan.FromMinutes(1)), "Nobody is ready.");
            ticker.ToggleReady(ServerSession!, true);
            Assert.That(CountdownDelay(), Is.EqualTo(TimeSpan.FromMinutes(1)), "The ready player is no xeno.");
        });

        await Pair.SetJobPriority(job, JobPriority.High);
        await Server.WaitAssertion(() =>
        {
            Assert.That(CountdownDelay(), Is.Null, "A ready xeno lets the round start.");
            var user = ServerSession!.UserId;
            Assert.That(Server.System<ThreatVoteSystem>().TryPrepareThreatVote(
                new() { [user] = ticker.GetPlayerProfile(ServerSession) }, MapId.Nullspace), Is.True);
            Assert.That(Server.System<AuJobSelectionSystem>().ForcedJobAssignments[user], Is.EqualTo(job),
                "The only volunteer must hold a xeno seat.");
            ticker.ToggleReady(ServerSession!, false);
            Assert.That(CountdownDelay(), Is.EqualTo(TimeSpan.FromMinutes(1)), "The xeno is not ready.");
        });

        TimeSpan? CountdownDelay()
        {
            var ev = new CMURoundCountdownEndedEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            return ev.Delay;
        }
    }
}
