using System.Numerics;
using Content.Shared._RMC14.Vehicle;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.ArmoredWarfare;

/// <summary>
///     Where a tank's main-gun shell met an enemy tank, sent to the firing crew for the hit camera. Everything is in
///     the struck tank's own frame, whose front faces local -Y.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUArmoredHitReportEvent(Box2 hull, Vector2 impact, Vector2 direction, Vector2 normal,
    bool ricochet, bool stopped, VehicleHitZone zone, Angle turret, float turretHalf, float turretFrontAngle,
    bool missed = false, bool marginal = false)
    : EntityEventArgs
{
    /// <summary>The struck tank's hull box.</summary>
    public readonly Box2 Hull = hull;

    /// <summary>Where the shell's path met the hull.</summary>
    public readonly Vector2 Impact = impact;

    /// <summary>The shell's unit direction of travel.</summary>
    public readonly Vector2 Direction = direction;

    /// <summary>Outward normal of the struck face; zero when unknown.</summary>
    public readonly Vector2 Normal = normal;

    public readonly bool Ricochet = ricochet;

    /// <summary>The shell struck but the armor stopped it.</summary>
    public readonly bool Stopped = stopped;

    /// <summary>The shell penetrated but fell short of a clean penetration.</summary>
    public readonly bool Marginal = marginal;

    /// <summary>The height band struck: turret, hull or running gear.</summary>
    public readonly VehicleHitZone Zone = zone;

    /// <summary>The turret's rotation from the hull, and half its box's side; zero when the tank has none.</summary>
    public readonly Angle Turret = turret;

    public readonly float TurretHalf = turretHalf;

    /// <summary>The angle the turret's two front plates meet at; see <see cref="ArmoredShapes.TurretOutline"/>.</summary>
    public readonly float TurretFrontAngle = turretFrontAngle;

    /// <summary>
    ///     The shell was laid on the turret but its path missed it, so it flew on over the tank;
    ///     <see cref="Impact"/> is then where it passed closest to the hull's centre.
    /// </summary>
    public readonly bool Missed = missed;
}
