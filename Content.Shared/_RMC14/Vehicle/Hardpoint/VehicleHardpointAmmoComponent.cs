using System.Collections.Generic;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes; // CMU14

namespace Content.Shared._RMC14.Vehicle;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VehicleHardpointAmmoComponent : Component
{
    [DataField, AutoNetworkedField]
    public int MagazineSize = 1;

    [DataField, AutoNetworkedField]
    public int MaxStoredMagazines = 0;

    [DataField, AutoNetworkedField]
    public int StoredMagazines = 0;

    [DataField, AutoNetworkedField]
    public int StoredRounds = 0;

    [DataField, AutoNetworkedField]
    public List<int> StoredRoundSlots = new();

    // CMU14 - track the ammo variant in each reserve magazine alongside its count.
    [DataField, AutoNetworkedField]
    public Dictionary<int, EntProtoId> ReserveAmmo = new();
}
