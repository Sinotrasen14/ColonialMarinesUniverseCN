using Content.Shared.CCVar;
using Content.Shared.CMU14.Diagnostics;
using Robust.Client.GameStates;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Diagnostics;

/// <summary>Reports state-application callbacks, independently of receipt ACKs and predicted simulation ticks.</summary>
public sealed partial class CMUClientStateHealthSystem : EntitySystem
{
    [Dependency] private IClientGameStateManager _states = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;

    private GameTick _appliedTick;
    private TimeSpan _appliedAt;
    private TimeSpan _nextReport;
    private bool _enabled;
    private TimeSpan _nextCheck;
    private TimeSpan _nextRecovery;
    private int _blockedCount;
    private bool _requestedRecovery;

    public override void Initialize()
    {
        base.Initialize();
        _states.GameStateApplied += OnStateApplied;
        _net.ClientConnectStateChanged += OnConnectionChanged;
        Subs.CVar(_config, CCVars.CMUClientStateHealthEnabled, value => _enabled = value, true);
    }

    public override void Shutdown()
    {
        _states.GameStateApplied -= OnStateApplied;
        _net.ClientConnectStateChanged -= OnConnectionChanged;
        base.Shutdown();
    }

    private void OnConnectionChanged(ClientConnectionState state)
    {
        _appliedTick = GameTick.Zero;
        _blockedCount = 0;
        _requestedRecovery = false;
        _nextCheck = _nextRecovery = TimeSpan.Zero;
        _nextReport = _timing.RealTime + TimeSpan.FromSeconds(5);
    }

    private void OnStateApplied(GameStateAppliedArgs args)
    {
        // Reapplying the same state is not forward progress.
        if (args.AppliedState.ToSequence <= _appliedTick)
            return;
        _appliedTick = args.AppliedState.ToSequence;
        _appliedAt = _timing.RealTime;
        _blockedCount = 0;
        _requestedRecovery = false;
    }

    public override void FrameUpdate(float frameTime)
    {
        if (!_net.IsConnected)
            return;

        var now = _timing.RealTime;
        CheckBlockedBuffer(now);
        if (_enabled && now >= _nextReport)
            ReportHealth();
    }

    // Receipt ACKs can keep advancing even though every buffered delta needs a missing tick.
    // Let normal reordering settle and require continued arrivals across two real-time samples.
    internal void CheckBlockedBuffer(TimeSpan now)
    {
        if (_appliedTick == GameTick.Zero || _requestedRecovery || now < _nextRecovery ||
            now < _nextCheck || now - _appliedAt < TimeSpan.FromSeconds(2))
            return;

        _nextCheck = now + TimeSpan.FromSeconds(1);
        var count = _states.StateCount;
        // Stock 299.1.1 resets timing adjustment to zero while waiting for a full state.
        // Leave its existing request and timeout alone, including after native overflow.
        if (_timing.TickTimingAdjustment >= 0 || count < Math.Max(8, 2 * _states.TargetBufferSize) ||
            _states.GetApplicableStateCount() != 0)
        {
            _blockedCount = 0;
            return;
        }

        var previous = _blockedCount;
        _blockedCount = count;
        if (previous == 0 || count <= previous)
            return;

        // Request once per stalled tick. Only a newer applied state can rearm this.
        _requestedRecovery = true;
        _nextRecovery = now + TimeSpan.FromSeconds(10);
        _states.RequestFullState();
    }

    internal void ReportHealth()
    {
        _nextReport = _timing.RealTime + TimeSpan.FromSeconds(5);
        var fps = _timing.FramesPerSecondAvg;
        RaiseNetworkEvent(new CMUClientStateHealthEvent
        {
            AppliedTick = _appliedTick,
            AppliedAgeSeconds = _appliedTick == GameTick.Zero ? -1 : (_timing.RealTime - _appliedAt).TotalSeconds,
            BufferedStates = _states.StateCount,
            ApplicableStates = _states.GetApplicableStateCount(),
            TargetBuffer = _states.TargetBufferSize,
            EntityCount = EntityManager.EntityCount,
            CachedServerEntities = _states.GetFullRep().Count,
            // No completed frame samples can produce infinity. Keep application evidence usable.
            AverageFps = double.IsFinite(fps) && fps is >= 0 and <= 10000 ? fps : -1,
        });
    }
}
