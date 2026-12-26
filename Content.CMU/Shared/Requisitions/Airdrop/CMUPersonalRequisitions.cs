using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Requisitions.Airdrop;

/// <summary>Lets the holder switch this ASRS terminal to their own bank account. Those items appear at their feet.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUPersonalRequisitionsComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(20);

    /// <summary>Most crate loads one purchase may add up to, although no crates are delivered.</summary>
    [DataField]
    public int MaxSlots = 10;

    [DataField]
    public SoundSpecifier DeliverSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg");

    /// <summary>Whoever opened the terminal last. The personal account is theirs.</summary>
    [ViewVariables]
    public EntityUid? User;

    [ViewVariables]
    public bool Active;
}

/// <summary>Remembers when someone may buy with their own money again, whichever terminal they use.</summary>
[RegisterComponent]
public sealed partial class CMUPersonalRequisitionsBuyerComponent : Component
{
    [ViewVariables]
    public TimeSpan NextPurchase;
}

[Serializable, NetSerializable]
public sealed class CMUPersonalAccountState(bool active, bool hasCard, int cooldownSeconds)
{
    public bool Active = active;
    public bool HasCard = hasCard;
    public int CooldownSeconds = cooldownSeconds;
}

[Serializable, NetSerializable]
public sealed class CMUPersonalAccountMsg(bool active) : BoundUserInterfaceMessage
{
    public bool Active = active;
}
