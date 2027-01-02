using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared.Buckle.Components;
using Content.Shared.CMU14.Vehicle.Open;

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    // The gun sits inside the turret inside the vehicle. Riders are buckled to
    // separate seat entities, so the usual hull exclusion misses them.
    private bool CMUIsOwnTurretRider(EntityUid? weapon, EntityUid target)
    {
        if (weapon is not { } gun ||
            !HasComp<VehicleTurretAttachmentComponent>(gun) ||
            !HasComp<GunIgnoreContainerOwnerCollisionComponent>(gun) ||
            !HasComp<CMUVehicleSeatedComponent>(target) ||
            !TryComp(target, out BuckleComponent? buckle) ||
            !TryComp(buckle.BuckledTo, out CMUVehicleSeatComponent? seat) ||
            seat.Vehicle is not { } vehicle)
            return false;

        while (_container.TryGetContainingContainer((gun, null), out var container))
        {
            if (container.Owner == vehicle)
                return true;

            gun = container.Owner;
        }

        return false;
    }
}
