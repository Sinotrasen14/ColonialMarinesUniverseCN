using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Dropship;

/// <summary>Marks Omaha transport grids that support the Nuclear War shuttle service.</summary>
[RegisterComponent]
public sealed partial class OmahaAutoShuttleComponent : Component
{
    public bool Enabled;
    public int DelaySeconds = 30;
    public EntityUid? Console;
    public TimeSpan? CountdownStart;
    public TimeSpan? DepartureAt;
    public TimeSpan? OpenRampAt;
    public bool Retrying;
    public bool WarningIssued;
    public bool Committed;
}

[Serializable, NetSerializable]
public sealed record OmahaAutoShuttleUiState(
    bool Enabled,
    bool HasPrimary,
    int DelaySeconds,
    TimeSpan? CountdownStart,
    TimeSpan? DepartureAt,
    bool Retrying);

[Serializable, NetSerializable]
public sealed class OmahaAutoShuttleToggleMsg(bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class OmahaAutoShuttleDelayMsg(int seconds) : BoundUserInterfaceMessage
{
    public readonly int Seconds = seconds;
}
