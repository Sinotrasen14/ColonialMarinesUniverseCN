using Content.Shared.Containers.ItemSlots;

namespace Content.Shared._RMC14.Vehicle;

public sealed partial class HardpointSystem
{
    /// <summary>
    ///     CMU14: the vehicle's installed armor plating while it still has integrity, for rules that react to a hit
    ///     landing on the plate itself.
    /// </summary>
    public bool CMUTryGetIntactArmor(EntityUid vehicle, out EntityUid armor)
    {
        armor = default;
        if (!TryComp(vehicle, out HardpointSlotsComponent? slots) || !TryComp(vehicle, out ItemSlotsComponent? itemSlots))
            return false;

        foreach (var mounted in _topology.GetMountedSlots(vehicle, slots, itemSlots))
        {
            if (mounted.Item is { } item && HasComp<VehicleArmorHardpointComponent>(item) &&
                TryComp(item, out HardpointIntegrityComponent? integrity) && integrity.Integrity > 0f)
            {
                armor = item;
                return true;
            }
        }

        return false;
    }
}
