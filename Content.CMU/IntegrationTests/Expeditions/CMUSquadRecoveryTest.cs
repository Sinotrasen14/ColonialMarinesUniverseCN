using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Expeditions;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Mobs;
using Content.Shared.Stunnable;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.CMU14.Expeditions;

[TestFixture]
public sealed class CMUSquadRecoveryTest : GameTest
{
    private readonly EntityUid[] _squad = new EntityUid[6];
    private CMUExpeditionAgentSystem Agents => Server.System<CMUExpeditionAgentSystem>();

    private CMUExpeditionAgentComponent Agent(int i) => SEntMan.GetComponent<CMUExpeditionAgentComponent>(_squad[i]);
    private EntityCoordinates Position(int i) => SEntMan.GetComponent<TransformComponent>(_squad[i]).Coordinates;

    private async Task Deploy()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var floor = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 26; x++)
            for (var y = 0; y < 21; y++)
                floor.Add((new Vector2i(x, y), map.Tile.Tile));
            Server.System<SharedMapSystem>().SetTiles(map.Grid, SEntMan.GetComponent<MapGridComponent>(map.Grid), floor);
            for (var i = 0; i < _squad.Length; i++)
            {
                _squad[i] = SEntMan.SpawnAtPosition("CMUExpeditionScavenger", new EntityCoordinates(map.Grid, 7.5f, 4.5f + 2 * i));
                Agent(i).Squad = 3703;
                // Keep the test grid effectively lit. Preparing a flare for the old
                // travel destination would occupy the rifle hand during regroup.
                Agent(i).MinimumSightLight = 0;
            }
        });
        await Pair.RunSeconds(1.5f);
    }

    private void Lose(int i, MobState state = MobState.Dead) =>
        Server.System<MobStateSystem>().ChangeMobState(_squad[i], state);

    [TestCase(false)]
    [TestCase(true)]
    public async Task FourSurvivorsFinishAssaultWithoutAnotherOrder(bool lossesDuringAssault)
    {
        await Deploy();
        var goals = new EntityCoordinates[4];
        await Server.WaitAssertion(() =>
        {
            if (!lossesDuringAssault)
            {
                Lose(4);
                Lose(5);
            }
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            if (!lossesDuringAssault)
                Assert.That(Agent(0).SquadPhase, Is.EqualTo("withdraw"));
            for (var i = 0; i < (lossesDuringAssault ? 6 : 4); i++)
            {
                var goal = new EntityCoordinates(Position(i).EntityId, 18.5f, 4.5f + 2 * i);
                if (i < goals.Length)
                    goals[i] = goal;
                Assert.That(Agents.OrderAssault(_squad[i], goal), Is.True);
                Assert.That(Agent(i).NextThink, Is.LessThanOrEqualTo(SGameTiming.CurTime));
            }
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            if (lossesDuringAssault)
            {
                Lose(4);
                Lose(5);
            }
        });
        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < goals.Length; i++)
            {
                Assert.That(Agent(i).SquadPhase, Is.EqualTo("assault-advance"));
                Assert.That(Position(i).X, Is.GreaterThan(9.5f), $"Member {i} stalled: {Agent(i).AssaultDecision}");
            }
        });
        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < goals.Length; i++)
            {
                Assert.That(Agent(i).AssaultDestination, Is.EqualTo(goals[i]));
                Assert.That(Agent(i).AssaultObjectiveSecured, Is.True,
                    $"Member {i} at {Position(i)}: {Agent(i).AssaultDecision}, {Agent(i).DecisionReason}");
            }
        });
    }

    [Test]
    public async Task IndividualAssaultBreaksAwayWhileSquadRegroups()
    {
        await Deploy();
        await Server.WaitAssertion(() =>
        {
            Lose(4);
            Lose(5);
        });
        await Pair.RunSeconds(0.25f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(0).SquadPhaseReason, Is.EqualTo("casualty-withdrawal"));
            var goal = Position(0).Offset(new Vector2(11, 0));
            Assert.That(Agents.OrderAssault(_squad[0], goal), Is.True);
            // A report with no visible opponent must not stop ordered travel.
            Agent(0).LastSeen = goal;
            Agent(0).LastContact = SGameTiming.CurTime - TimeSpan.FromSeconds(2);
            Agent(0).ForgetAt = SGameTiming.CurTime + TimeSpan.FromSeconds(10);
            Assert.That(Agents.OrderAssault(_squad[0], goal), Is.True);
            Assert.That(Agent(0).LastSeen, Is.EqualTo(goal));
        });
        await Pair.RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(0).SquadPhase, Is.EqualTo("assault"));
            Assert.That(Agent(3).SquadPhase, Is.EqualTo("withdraw"));
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Position(0).X, Is.GreaterThan(10.5f), Agent(0).DecisionReason);
            Assert.That(Agent(0).AssaultDecision, Is.Not.EqualTo("recovering-before-advance"));
        });
    }

    [TestCase(8f)]
    [TestCase(12f)]
    public async Task BlockedLaneYieldsTheAdvanceToAnotherSurvivor(float danger)
    {
        await Deploy();
        await Server.WaitAssertion(() =>
        {
            for (var i = 4; i < 6; i++)
            {
                Assert.That(Agents.OrderAssault(_squad[i], Position(i)), Is.True);
                Agent(i).PreferredFireRange = 5;
                Agent(i).NextReposition = TimeSpan.MaxValue;
                // A smoke throw starts a separate withdrawal and obscures the second lane.
                // Keep both rifles ready so this exercises the blocked route handoff.
                Agent(i).NextGrenade = TimeSpan.MaxValue;
            }
        });
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            // Losing the leader requests an immediate reassessment. The two
            // survivors have secured positions and remember the same contact.
            for (var i = 0; i < 4; i++)
                Lose(i);
            var now = SGameTiming.CurTime;
            var contact = Position(4).Offset(new Vector2(11, 0));
            for (var i = 4; i < 6; i++)
            {
                Assert.That(Agent(i).AssaultObjectiveSecured, Is.True);
                Agent(i).LastSeen = contact;
                Agent(i).LastContact = now;
                Agent(i).ForgetAt = now + TimeSpan.FromSeconds(8);
            }
            Agent(5).AssaultBoundsCompleted = 1;
            Agents.SquadPanelState(null, "");
            Assert.That(Agent(4).Duty, Is.EqualTo(CMUSquadDuty.Advance));
            // Isolate one hazard on the cached route. Both weights reject the
            // step, but only the stronger one triggers corner containment first.
            Agent(4).KnownDanger.Clear();
            Agent(4).NextCornerSearch = now + TimeSpan.FromSeconds(3);
            Agent(4).OrderRoute.Enqueue(Position(4).Offset(new Vector2(4, 0)));
            Agent(4).KnownDanger.Add(new CMUExpeditionDanger(Position(4).Offset(new Vector2(1.5f, 0)),
                now + TimeSpan.FromSeconds(5), danger, 1.3f));
        });
        var handedOff = false;
        for (var tick = 0; tick < 20 && !handedOff; tick++)
        {
            await Pair.RunSeconds(0.1f);
            await Server.WaitAssertion(() =>
            {
                handedOff = Agent(4).AssaultNextBound > SGameTiming.CurTime + TimeSpan.FromSeconds(1) &&
                    Agent(5).Duty == CMUSquadDuty.Advance && Agent(5).AssaultBoundDestination != null;
            });
        }
        await Pair.RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(handedOff, Is.True,
                $"First {Agent(4).Duty}, {Agent(4).AssaultDecision}, {Agent(4).DecisionReason}, {Position(4)}. " +
                $"Second {Agent(5).Duty}, {Agent(5).AssaultDecision}, {Agent(5).DecisionReason}, {Position(5)}.");
            Assert.That(Position(4).X, Is.LessThan(8f));
            Assert.That(Position(5).X, Is.GreaterThan(8f));
        });
    }

    [Test]
    public async Task PanelAssaultSurvivesKnockdownAndRecovery()
    {
        await Deploy();
        await Server.WaitAssertion(() =>
        {
            Lose(4);
            Lose(5);
            var selected = Agents.SquadPanelState(null, "").Selected;
            var goal = Server.System<SharedTransformSystem>().ToMapCoordinates(Position(0).Offset(new Vector2(9, 0)));
            var message = new CMUSquadPanelMessage
            {
                Root = selected,
                Action = CMUSquadPanelAction.Assault,
                Here = false,
                Map = (int) goal.MapId,
                X = goal.Position.X,
                Y = goal.Position.Y,
            };
            Agents.ControlSquad(ServerSession!, message, ref selected);
            Assert.That(Agent(0).AssaultDestination, Is.Not.Null);
            Assert.That(Agent(4).AssaultDestination, Is.Null);
            Assert.That(Server.System<SharedStunSystem>().TryKnockdown(_squad[0], TimeSpan.FromSeconds(1), true), Is.True);
            Agent(1).RecoveryUntil = SGameTiming.CurTime + TimeSpan.FromSeconds(2);
        });
        await Pair.RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(0).State, Is.EqualTo(CMUExpeditionAgentState.Incapacitated));
            Assert.That(Agent(0).AssaultDestination, Is.Not.Null);
            Assert.That(Agent(1).DecisionReason, Is.EqualTo("recovering"));
            var member = Agents.SquadPanelState(null, "").Members.Single(m => m.Entity == SEntMan.GetNetEntity(_squad[1]));
            Assert.That(member.Status, Does.Contain("Recovering"));
        });
        await Pair.RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 4; i++)
                Assert.That(Position(i).X, Is.GreaterThan(10f),
                    $"Member {i} at {Position(i)}: {Agent(i).State}, {Agent(i).AssaultDecision}, {Agent(i).DecisionReason}");
        });
    }

    [Test]
    public async Task RegroupRetainsTravelAndDoesNotRenewForTheSameBodies()
    {
        await Deploy();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agents.OrderPosition(_squad[0], Position(0).Offset(new Vector2(10, 0)), false), Is.True);
            Agent(1).LastSeen = Position(1).Offset(new Vector2(8, 0));
            Agent(1).LastContact = SGameTiming.CurTime;
            Agent(1).ForgetAt = SGameTiming.CurTime + TimeSpan.FromSeconds(3);
            Lose(4);
            Lose(5);
        });
        await Pair.RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(0).SquadPhase, Is.EqualTo("withdraw"));
            Assert.That(Agent(0).DutyPoint?.X, Is.LessThan(7.5f));
            Assert.That(Agent(0).OrderedDestination?.X, Is.EqualTo(17.5f));
        });
        await Pair.RunSeconds(0.8f);
        await Server.WaitAssertion(() => Assert.That(Position(0).X, Is.LessThan(7.4f), Agent(0).DecisionReason));
        await Pair.RunSeconds(6.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(4).CasualtyPressureUntil, Is.GreaterThan(SGameTiming.CurTime));
            Assert.That(Agent(0).SquadPhase, Is.Not.EqualTo("withdraw"));
        });
        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Agent(4).CasualtyPressureUntil, Is.LessThan(SGameTiming.CurTime));
            Assert.That(Position(0).X, Is.GreaterThan(16.5f), Agent(0).DecisionReason);
            Assert.That(Agent(0).SquadPhase, Is.Not.EqualTo("withdraw"));
        });
    }

    [Test]
    public async Task CriticalToDeadCountsOnceAndOldLossDoesNotStackWithNewOne()
    {
        await Deploy();
        await Server.WaitAssertion(() => Lose(4, MobState.Critical));
        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            var expiry = Agent(4).CasualtyPressureUntil;
            Lose(4);
            Assert.That(Agent(4).CasualtyPressureUntil, Is.EqualTo(expiry));
            Assert.That(Agent(0).SquadPhase, Is.Not.EqualTo("withdraw"));
        });
        await Pair.RunSeconds(11);
        await Server.WaitAssertion(() => Lose(5));
        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(Agent(0).SquadPhase, Is.Not.EqualTo("withdraw")));
    }
}
