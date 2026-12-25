using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Vehicle;

/// <summary>CMU14: the height band a shot meets a vehicle at.</summary>
[Serializable, NetSerializable]
public enum VehicleHitZone : byte
{
    /// <summary>The turret and what it carries.</summary>
    Upper,

    /// <summary>The hull.</summary>
    Middle,

    /// <summary>The running gear: tracks and wheels.</summary>
    Lower,
}

/// <summary>
///     CMU14: where a projectile struck a vehicle, set by rules that work out the face before the hit lands. The
///     hit's damage goes to the modules on that face, and a round the armor stopped takes no hull chunk and rolls
///     no cook-off.
/// </summary>
[RegisterComponent]
public sealed partial class CMUVehicleImpactComponent : Component
{
    /// <summary>The vehicle this impact was worked out against.</summary>
    public EntityUid Vehicle;

    /// <summary>Outward normal of the struck face, in the vehicle's own frame (front is local -Y).</summary>
    public Vector2 LocalNormal;

    /// <summary>The armor stopped the round: it did not penetrate.</summary>
    public bool Stopped;

    /// <summary>The height band the round struck: it picks the modules that take the hit.</summary>
    public VehicleHitZone Zone = VehicleHitZone.Middle;
}
