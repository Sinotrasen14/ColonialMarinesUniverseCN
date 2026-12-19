using System.Numerics;
using System.Reflection;
using Content.Client.CMU14.Diagnostics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CCVar;
using Robust.Client.GameStates;
using Robust.Server.GameStates;
using Robust.Shared;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;

namespace Content.IntegrationTests.CMU14.Diagnostics;

[TestFixture]
public sealed class CMUBlockedBufferTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task PendingNativeFullRequestIsNotRestartedByLaterDeltas()
    {
        var net = Server.ResolveDependency<IServerNetManager>();
        var drop = net.GetType().GetField("DropOutgoing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var serverStates = Server.ResolveDependency<IServerGameStateManager>();
        var states = Client.ResolveDependency<IClientGameStateManager>();
        var requests = 0;
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPvsAsync, false));
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() =>
        {
            serverStates.ClientRequestFull += (_, _, _) => requests++;
            drop.SetValue(net, (Func<NetMessage, bool>)(message =>
                message is MsgState state && state.ShouldSendReliably()));
        });
        await Client.WaitPost(() => states.RequestFullState());
        await Pair.RunTicksSync(20);
        var now = CGameTiming.RealTime + TimeSpan.FromSeconds(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(states.StateCount, Is.GreaterThanOrEqualTo(8));
            Assert.That(states.GetApplicableStateCount(), Is.Zero);
            Assert.That(CGameTiming.TickTimingAdjustment, Is.Zero);
            Client.System<CMUClientStateHealthSystem>().CheckBlockedBuffer(now);
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Client.System<CMUClientStateHealthSystem>().CheckBlockedBuffer(now + TimeSpan.FromSeconds(1));
            Assert.That(states.StateCount, Is.Positive, "A pending native recovery must keep its deltas.");
        });
        await Server.WaitPost(() => drop.SetValue(net, null));
        await Pair.RunTicksSync(1);
        Assert.That(requests, Is.EqualTo(1));
    }

    [Test]
    public async Task MissingForcedDeltaRecoversOnceBeforeOverflow()
    {
        var map = await Pair.CreateTestMap();
        var net = Server.ResolveDependency<IServerNetManager>();
        var drop = net.GetType().GetField("DropOutgoing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var serverStates = Server.ResolveDependency<IServerGameStateManager>();
        var states = Client.ResolveDependency<IClientGameStateManager>();
        var requests = 0;
        EntityUid other = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CVars.NetPvsAsync, false);
            Server.CfgMan.SetCVar(CCVars.CMUClientStateHealthEnabled, false);
            var viewer = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            SEntMan.EnsureComponent<EyeComponent>(viewer);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, viewer);
            Server.PlayerMan.SetStatus(ServerSession!, SessionStatus.InGame);
            other = SEntMan.SpawnAttachedTo(null, map.GridCoords);
        });
        await Pair.RunTicksSync(20);
        var clientOther = Pair.ToClientUid(other);
        var position = map.GridCoords.Position + Vector2.One;
        var lost = false;
        await Server.WaitPost(() =>
        {
            serverStates.ClientRequestFull += (_, _, _) => requests++;
            // Hold back exactly the state whose synthetic ACK advances the server's baseline.
            Server.CfgMan.SetCVar(CVars.NetForceAckThreshold, 0);
            drop.SetValue(net, (Func<NetMessage, bool>)(message =>
            {
                if (message is not MsgState state || !state.ShouldSendReliably())
                    return false;
                lost = true;
                return true;
            }));
            Server.System<SharedTransformSystem>().SetLocalPosition(other, position);
        });
        await Pair.RunTicksSync(1);
        await Server.WaitPost(() =>
        {
            drop.SetValue(net, null);
            Server.CfgMan.SetCVar(CVars.NetForceAckThreshold, 60);
        });
        Assert.That(lost, Is.True);
        await Pair.RunTicksSync(20);

        var now = CGameTiming.RealTime + TimeSpan.FromSeconds(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(states.StateCount, Is.GreaterThanOrEqualTo(8));
            Assert.That(states.GetApplicableStateCount(), Is.Zero);
            Assert.That(CGameTiming.TickTimingAdjustment, Is.Negative);
            var health = Client.System<CMUClientStateHealthSystem>();
            health.CheckBlockedBuffer(now);
            health.CheckBlockedBuffer(now + TimeSpan.FromSeconds(1));
            Assert.That(states.StateCount, Is.Positive, "An idle connection should not request a reset.");
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var health = Client.System<CMUClientStateHealthSystem>();
            health.CheckBlockedBuffer(now + TimeSpan.FromSeconds(2));
            Assert.That(states.StateCount, Is.Zero, "Growing unusable buffers should trigger recovery.");
            health.CheckBlockedBuffer(now + TimeSpan.FromSeconds(20));
        });
        await Pair.RunTicksSync(20);
        Assert.That(requests, Is.EqualTo(1));
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<TransformComponent>(clientOther).LocalPosition, Is.EqualTo(position));
            Assert.That(states.GetApplicableStateCount(), Is.Positive);
        });
    }
}
