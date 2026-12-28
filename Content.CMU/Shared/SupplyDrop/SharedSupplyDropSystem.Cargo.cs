using Content.Shared._RMC14.CrashLand;
using Content.Shared.ParaDrop;

namespace Content.Shared._RMC14.SupplyDrop;

public abstract partial class SharedSupplyDropSystem
{
    private bool CMUIsDropCargo(EntityUid item, EntityUid drop)
    {
        while (item != drop)
        {
            if (!_container.TryGetContainingContainer(item, out var container))
                return false;

            item = container.Owner;
            if (HasComp<ParaDroppingComponent>(item) || HasComp<CrashLandingComponent>(item))
                return true;
        }

        return true;
    }
}
