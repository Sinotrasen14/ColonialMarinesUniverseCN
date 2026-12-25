using Robust.Shared.GameStates;

namespace Content.Shared.Flash.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class FlashHitCounterComponent : Component
{
    public int Count;
    public TimeSpan ExpiresAt;
}
