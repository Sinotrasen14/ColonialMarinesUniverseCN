using System.Numerics;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Client.Graphics;
using Robust.Client.Input;

namespace Content.Client.CMU14.ArmoredWarfare;

public enum ArmoredPost : byte
{
    Driver,
    Gunner,
    Commander,
}

/// <summary>Which tank post the local player holds and where it is looking, shared by the crew overlays.</summary>
public sealed class ArmoredLookSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VehicleTurretSystem _turrets = default!;

    /// <summary>
    ///     The post <paramref name="user"/> holds in the tank they look out of, and the world direction it looks:
    ///     the gunner along the turret, the driver always along the hull, and the commander's vision block at the
    ///     cursor.
    /// </summary>
    public bool TryGetLook(EntityUid user, out ArmoredPost post, out EntityUid vehicle, out Vector2 direction)
    {
        post = ArmoredPost.Commander;
        vehicle = default;
        direction = default;
        if (!TryComp(user, out CMUArmoredCrewViewComponent? view) || view.Vehicle is not { } tank || !Exists(tank))
            return false;

        vehicle = tank;
        var seat = Transform(user).ParentUid;
        var hull = _transform.GetWorldRotation(tank);
        if (HasComp<VehicleWeaponsSeatComponent>(seat))
        {
            post = ArmoredPost.Gunner;
            if (MainTurret(tank) is { } turret)
            {
                direction = (hull + turret.WorldRotation).ToWorldVec();
                return true;
            }
        }
        else if (HasComp<VehicleDriverSeatComponent>(seat))
        {
            post = ArmoredPost.Driver;
            direction = hull.ToWorldVec();
            return true;
        }

        if (MouseFrom(tank) is not { } toMouse)
            return false;

        direction = toMouse;
        return true;
    }

    /// <summary>The world offset from the tank to the cursor.</summary>
    public Vector2? MouseFrom(EntityUid vehicle)
    {
        var mouse = _eye.ScreenToMap(_input.MouseScreenPosition);
        var origin = _transform.GetMapCoordinates(vehicle);
        if (mouse.MapId != origin.MapId)
            return null;

        var offset = mouse.Position - origin.Position;
        return offset.LengthSquared() > 0.01f ? offset : null;
    }

    /// <summary>The crew-aimed main turret on the tank.</summary>
    public VehicleTurretComponent? MainTurret(EntityUid vehicle)
    {
        var turrets = EntityQueryEnumerator<VehicleTurretComponent>();
        while (turrets.MoveNext(out var uid, out var turret))
        {
            if (turret.RotateToCursor && _turrets.TryGetVehicle(uid, out var owner) && owner == vehicle)
                return turret;
        }

        return null;
    }
}
