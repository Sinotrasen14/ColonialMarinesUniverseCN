using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Threats;
using Content.Server.GameTicking;
using Content.Server.Voting.Managers;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.IntegrationTests.CMU14.Threats;

[TestFixture]
public sealed class CMUCancelledPresetVoteTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    [TestCase("DistressSignal", true)]
    [TestCase("Insurgency", false)]
    public async Task CancelledLobbyVoteKeepsThePresetForThreatSelection(string mode, bool hasThreatVote)
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<GameTicker>();
            var round = Server.System<AuRoundSystem>();
            var votes = Server.ResolveDependency<IVoteManager>();
            round.StopVoteSequence();
            ticker.SetGamePreset(mode);
            // Main round 3808. The minimum-player gate opened after the admin set the preset.
            var existing = votes.ActiveVotes.Select(v => v.Id).ToHashSet();
            round.StartVoteSequence();
            var vote = votes.ActiveVotes.Single(v => !existing.Contains(v.Id));
            Assert.That(round.IsAwaitingPresetVote(), Is.True);
            vote.Cancel();
            Assert.That(round.IsVoteSequenceRunning(), Is.False);
            Assert.That(round.SelectedPreset?.ID, Is.EqualTo(mode));
            round.SetGovforShip("CMUSerica");
            Assert.That(round.SetPlanet("CMUPlanetSolarisRidge"), Is.True);
            round.StopVoteSequence();
            Assert.That(round.UsesPostRoundstartThreatVote(), Is.EqualTo(hasThreatVote));
            if (!hasThreatVote)
                return;

            var player = ServerSession!.UserId;
            var willing = HumanoidCharacterProfile.DefaultWithSpecies()
                .WithGamemodeJobPriority(mode, "AU14JobThreatMember", JobPriority.High)
                .WithGamemodeThreatPreference(mode, "XenoThreat", true);
            var profiles = Enumerable.Range(0, 62).ToDictionary(_ => new NetUserId(Guid.NewGuid()),
                _ => HumanoidCharacterProfile.DefaultWithSpecies());
            profiles[player] = willing;
            var threats = Server.System<ThreatVoteSystem>();
            Assert.That(threats.TryPrepareThreatVote(profiles, ticker.DefaultMap), Is.True);
            Assert.That(threats.IsRoundJoinBlocked(player), Is.True);
            Assert.That(Server.System<AuJobSelectionSystem>().ForcedJobAssignments[player], Is.EqualTo("AU14JobThreatMember"));
        });
    }
}
