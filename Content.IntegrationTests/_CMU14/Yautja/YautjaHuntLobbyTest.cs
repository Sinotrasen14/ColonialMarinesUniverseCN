using System.Collections.Generic;
using Content.Client.CMU14.Yautja.Lobby;
using Content.Server.Administration.Managers;
using Content.Server.CMU14.Yautja;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Commands;
using Content.Server.Mind;
using Content.Server.Players.JobWhitelist;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Yautja;
using Content.Shared.GameTicking;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.Yautja;

[TestFixture]
public sealed class YautjaHuntLobbyTest
{
    [Test]
    public async Task WhitelistedPlayerCanReadyForQueuedHuntAndStartsOnHunterShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var player = pair.Player!;
        var ticker = server.System<GameTicker>();
        var round = server.System<YautjaPredatorRoundSystem>();
        var jobWhitelist = server.ResolveDependency<JobWhitelistManager>();

        await server.WaitPost(() => server.CfgMan.SetCVar(YautjaPredatorRoundCVars.RandomEnabled, false));

        // the hunt gets queued while the lobby is still open, not once the round is running
        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(round.TryInitializePredatorRound(out _), Is.True);
            Assert.That(round.HuntActive, Is.True);

            // no whitelist yet, so no hunt for you
            Assert.That(round.TrySetHuntReady(player, true, out var refused), Is.False);
            Assert.That(refused, Is.EqualTo(Loc.GetString("cmu-yautja-hunt-ready-not-whitelisted")));
        });
        await pair.RunTicksSync(10);

        // the hunt is on, but a client without the whitelist isn't even told
        await pair.Client.WaitAssertion(() =>
        {
            var lobby = pair.Client.System<YautjaHuntLobbySystem>();
            Assert.That(lobby.HuntActive, Is.False);
            Assert.That(lobby.HuntWhitelisted, Is.False);
        });

        var db = server.ResolveDependency<IServerDbManager>();
        await db.SetYautjaWhitelistFlagsAsync(player.UserId.UserId, (int) YautjaWhitelistFlags.Yautja);
        await jobWhitelist.RefreshYautjaWhitelist(player.UserId);
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(round.TrySetHuntReady(player, true, out _), Is.True);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.ReadyToPlay));
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var lobby = pair.Client.System<YautjaHuntLobbySystem>();
            Assert.That(lobby.HuntActive, Is.True);
            Assert.That(lobby.HuntWhitelisted, Is.True);
            Assert.That(lobby.HuntReady, Is.True);
        });

        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.JoinedGame));
            Assert.That(player.AttachedEntity, Is.Not.Null);

            var mob = player.AttachedEntity!.Value;
            Assert.That(server.EntMan.HasComponent<YautjaComponent>(mob), Is.True);

            var mind = server.System<MindSystem>().GetMind(mob);
            Assert.That(mind, Is.Not.Null);
            Assert.That(server.System<SharedJobSystem>().MindTryGetJobId(mind!.Value, out var job), Is.True);
            Assert.That(job?.Id, Is.EqualTo("CMUYautjaHunter"));
        });

        await pair.CleanReturnAsync();
    }

    // bug 1867: "no hunt is running" vs "not whitelisted" told anyone who tried whether it was a pred round
    [Test]
    public async Task PlayerWithoutTheWhitelistGetsTheSameAnswerWithAndWithoutAHunt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var player = pair.Player!;
        var ticker = server.System<GameTicker>();
        var round = server.System<YautjaPredatorRoundSystem>();
        var expected = string.Empty;

        void AssertAnswers(string when)
        {
            foreach (var ready in new[] { true, false })
            {
                Assert.That(round.TrySetHuntReady(player, ready, out var message), Is.False);
                Assert.That(message, Is.EqualTo(expected), $"ready={ready} {when}");
            }
        }

        // a station id that doesn't exist and one that does have to look the same too
        async Task AssertJoinGame(string when)
        {
            await server.WaitAssertion(() =>
            {
                var command = new JoinGameCommand();
                var stations = new List<string> { "999999" };
                var query = server.EntMan.EntityQueryEnumerator<StationJobsComponent>();
                while (query.MoveNext(out var uid, out _))
                    stations.Add(server.EntMan.GetNetEntity(uid).ToString());

                foreach (var job in new[] { "CMUYautjaHunter", "CMUYautjaStranded" })
                foreach (var station in stations)
                {
                    var shell = new RecordingShell(player, server.ResolveDependency<IConsoleHost>());
                    command.Execute(shell, "", [job, station]);
                    Assert.That(shell.Lines, Is.EqualTo(new[] { expected }), $"{job} at {station} {when}");
                }
            });
        }

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(YautjaPredatorRoundCVars.RandomEnabled, false);
            expected = Loc.GetString("cmu-yautja-hunt-ready-not-whitelisted");

            Assert.That(round.HuntActive, Is.False);
            AssertAnswers("in the lobby, no hunt");
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() => AssertAnswers("in a round, no hunt"));
        await AssertJoinGame("with no hunt");

        await server.WaitAssertion(() => Assert.That(round.TryInitializePredatorRound(out _), Is.True));
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() => AssertAnswers("in a hunt round"));
        await AssertJoinGame("with a hunt");

        await pair.CleanReturnAsync();
    }

    private sealed class RecordingShell(ICommonSession player, IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => false;
        public bool IsServer => true;
        public ICommonSession Player => player;
        public void ExecuteCommand(string command) { }
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Lines.Add(text);
        public void Clear() { }
    }

    [Test]
    public async Task AncientSlotIsStaffOrAncientOnlyAndSpawnsAtAncientRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var player = pair.Player!;
        var ticker = server.System<GameTicker>();
        var round = server.System<YautjaPredatorRoundSystem>();
        var admin = (AdminManager) server.ResolveDependency<IAdminManager>();

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(YautjaPredatorRoundCVars.RandomEnabled, false);
            ticker.StartRound();
        });
        await pair.RunTicksSync(10);

        // the test client logs in as a local admin
        await server.WaitAssertion(() =>
        {
            Assert.That(admin.GetAdminData(player, includeDeAdmin: true), Is.Not.Null);
            Assert.That(round.IsAncientSlotEligible(player), Is.True);
            Assert.That(round.TryInitializePredatorRound(out _), Is.True);
        });
        await pair.RunTicksSync(30);

        var ancientStation = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var jobs = server.System<StationJobsSystem>();
            var stations = server.EntMan.EntityQueryEnumerator<StationJobsComponent>();
            while (stations.MoveNext(out var station, out var stationJobs))
            {
                if (!jobs.TryGetJobSlot(station, "CMUYautjaAncient", out var slots, stationJobs) || slots == 0)
                    continue;

                Assert.That(slots, Is.EqualTo(1));
                ancientStation = station;
                break;
            }

            Assert.That(ancientStation, Is.Not.EqualTo(EntityUid.Invalid));
            ticker.MakeJoinGame(player, ancientStation, "CMUYautjaAncient", silent: true);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            var mob = player.AttachedEntity!.Value;
            Assert.That(server.EntMan.GetComponent<YautjaComponent>(mob).ClanRank, Is.EqualTo(YautjaRank.Ancient));

            // the ancient slot is its own job, and the racks only knew the hunter one
            var racks = server.System<YautjaGearRackAccessSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(racks.GetOpenDenial(mob, YautjaGearRackKind.Elder), Is.Null);
                Assert.That(racks.GetOpenDenial(mob, YautjaGearRackKind.Adult), Is.Null);
                Assert.That(racks.GetOpenDenial(mob, YautjaGearRackKind.Youngblood), Is.Null);
            });

            // the overseer reaches a living pred on the hunting party net
            var sent = server.System<YautjaOverseerSystem>()
                .SendOverseerMessage("test", YautjaOverseerNetwork.HuntingParty, "test");
            Assert.That(sent, Is.EqualTo(1));
            Assert.That(server.System<YautjaOverseerSystem>()
                .SendOverseerMessage("test", YautjaOverseerNetwork.Stranded, "test"), Is.Zero);
        });

        // drop admin: no longer eligible
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false));
        await server.WaitPost(() => admin.ReloadAdmin(player));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(round.IsAncientSlotEligible(player), Is.False));

        // a clan leader whitelist is not an Ancient, only the council ones open the slot
        var db = server.ResolveDependency<IServerDbManager>();
        var ranks = server.ResolveDependency<YautjaRankManager>();
        await db.SetYautjaWhitelistFlagsAsync(player.UserId.UserId,
            (int) (YautjaWhitelistFlags.Yautja | YautjaWhitelistFlags.Leader));
        await ranks.Refresh(player.UserId);
        await server.WaitAssertion(() => Assert.That(round.IsAncientSlotEligible(player), Is.False));

        await db.SetYautjaWhitelistFlagsAsync(player.UserId.UserId, (int) YautjaWhitelistFlags.Council);
        await ranks.Refresh(player.UserId);
        await server.WaitAssertion(() => Assert.That(round.IsAncientSlotEligible(player), Is.True));

        await db.SetYautjaWhitelistFlagsAsync(player.UserId.UserId, 0);
        await ranks.Refresh(player.UserId);
        await pair.CleanReturnAsync();
    }
}
