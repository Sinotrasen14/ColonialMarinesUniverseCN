using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Requisitions.Airdrop;

/// <summary>An ASRS console that parachutes its orders onto a beacon instead of using a cargo elevator.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUAirdropConsoleComponent : Component
{
    [DataField]
    public EntProtoId Beacon = "CMUAirdropBeacon";

    [DataField]
    public int BeaconCost = 500;

    /// <summary>Everything that fits is delivered in one of these.</summary>
    [DataField]
    public EntProtoId Crate = "CMUAirdropCrate";

    [DataField]
    public EntProtoId HoldPrototype = "CMUAirdropHold";

    [DataField]
    public TimeSpan LaunchCooldown = TimeSpan.FromSeconds(30);

    [DataField]
    public SoundSpecifier PrintSound = new SoundPathSpecifier("/Audio/Machines/printer.ogg");

    /// <summary>Off-map stand-in for the elevator. Holds paid orders until they are launched.</summary>
    [ViewVariables]
    public EntityUid? Hold;

    /// <summary>Set while the launched cargo is being unpacked.</summary>
    [ViewVariables]
    public MapCoordinates? Target;

    [ViewVariables]
    public TimeSpan NextLaunch;
}

/// <summary>Marks the off-map elevator stand-in, so consoles with real elevators ignore it.</summary>
[RegisterComponent]
public sealed partial class CMUAirdropHoldComponent : Component;

/// <summary>A reusable landing marker. Works while switched on and lying on the ground.</summary>
[RegisterComponent]
public sealed partial class CMUAirdropBeaconComponent : Component
{
    [DataField]
    public string Faction = "none";

    [DataField]
    public int Number;

    /// <summary>Shared by every console, so two shipments can't fall on the same spot at once.</summary>
    [ViewVariables]
    public TimeSpan NextLaunch;
}

/// <summary>Cargo that was airdropped. Later shipments land next to it instead of crushing it.</summary>
[RegisterComponent]
public sealed partial class CMUAirdropCargoComponent : Component;

[Serializable, NetSerializable]
public sealed record CMUAirdropPrintBeaconEvent(NetEntity Console, NetEntity User);

[Serializable, NetSerializable]
public sealed record CMUAirdropLaunchEvent(NetEntity Console, NetEntity User, NetEntity Beacon);
