using Robust.Shared.GameStates;
using Robust.Shared.GameObjects;

namespace Content.Shared._RMC14.Vehicle;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VehicleTurretVisualComponent : Component
{
    [AutoNetworkedField]
    public NetEntity Turret;

    // CMU14: nested hardpoints may be outside the viewer's PVS.
    [AutoNetworkedField] public string OverlayRsi = string.Empty;
    [AutoNetworkedField] public string OverlayState = string.Empty;
    [AutoNetworkedField] public bool EnclosedHull;
    [AutoNetworkedField] public bool Attachment;
    // CMU14 End
}
