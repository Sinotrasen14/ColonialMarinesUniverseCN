using System.Linq;
using System.Numerics;

namespace Content.Shared._RMC14.Vehicle;

public sealed partial class HardpointSystem
{
    /// <summary>CMU14: the struck face's local normal, when a rule recorded where this projectile met the vehicle.</summary>
    private bool CMUTryGetImpactApproach(EntityUid vehicle, EntityUid? tool, out Vector2 approach)
    {
        approach = default;
        if (tool is not { } projectile || !TryComp(projectile, out CMUVehicleImpactComponent? impact) ||
            impact.Vehicle != vehicle || impact.LocalNormal.LengthSquared() < 0.0001f)
            return false;

        approach = impact.LocalNormal;
        return true;
    }

    /// <summary>CMU14: whether the vehicle's armor stopped this projectile, so it must take no hull chunk.</summary>
    public bool CMUImpactStopped(EntityUid vehicle, EntityUid? tool)
    {
        return tool is { } projectile && TryComp(projectile, out CMUVehicleImpactComponent? impact) &&
               impact.Vehicle == vehicle && impact.Stopped;
    }

    /// <summary>Hardpoint types carried by the turret, which a hit on the upper band strikes first.</summary>
    private static readonly HashSet<string> CMUUpperHardpoints = ["Turret", "Cannon", "Secondary", "Launcher"];

    /// <summary>Hardpoint types of the running gear, which a hit on the lower band strikes first.</summary>
    private static readonly HashSet<string> CMULowerHardpoints = ["Treads", "Wheel"];

    /// <summary>
    ///     CMU14: the parts a recorded impact's height band reaches: the turret and its weapons for the upper band,
    ///     the running gear for the lower, the rest of the hull for the middle. Every part when the band has none
    ///     left, or when no band was recorded.
    /// </summary>
    private List<EntityUid> CMUPartsForImpactZone(EntityUid vehicle, List<EntityUid> parts, EntityUid? tool)
    {
        if (tool is not { } projectile || !TryComp(projectile, out CMUVehicleImpactComponent? impact) ||
            impact.Vehicle != vehicle)
            return parts;

        var reached = parts.Where(part =>
        {
            var type = CompOrNull<HardpointItemComponent>(part)?.HardpointType ?? string.Empty;
            return impact.Zone switch
            {
                VehicleHitZone.Upper => CMUUpperHardpoints.Contains(type),
                VehicleHitZone.Lower => CMULowerHardpoints.Contains(type),
                _ => !CMUUpperHardpoints.Contains(type) && !CMULowerHardpoints.Contains(type),
            };
        }).ToList();

        return reached.Count > 0 ? reached : parts;
    }
}
