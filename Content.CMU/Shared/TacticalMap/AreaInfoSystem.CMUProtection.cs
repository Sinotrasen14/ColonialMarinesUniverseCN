using Content.Shared.CMU14.ZLevels.Ordnance;
using Robust.Shared.Map;

namespace Content.Shared._RMC14.TacticalMap;

/// <summary>
///     What can be used or hit at a position, and the protection level (0-4) the area info alert shows for it.
/// </summary>
public readonly record struct CMUAreaProtection(
    short Level,
    short Severity,
    bool HiveCore,
    bool Pylon,
    bool OnZNetwork,
    bool CanOrbitalBombard,
    CMUTopDownOrdnanceResult? OrbitalBombardment,
    bool CanCAS,
    bool CanSupplyDrop,
    bool CanMortarFire,
    CMUTopDownOrdnanceResult? MortarFire,
    bool CanMortarPlacement,
    bool CanLase,
    bool CanMedevac,
    bool CanParadrop);

public sealed partial class AreaInfoSystem
{
    /// <summary>
    ///     The area protection level players see at <paramref name="coordinates"/>: 4 blocks orbital
    ///     bombardment, 3 close air support, 2 supply drops or mortar fire, 1 mortar placement, lasing,
    ///     medevac or paradrops, 0 nothing.
    /// </summary>
    public short CMUGetProtectionLevel(EntityCoordinates coordinates) =>
        CMUGetProtection(coordinates, _transform.ToMapCoordinates(coordinates)).Level;

    private CMUAreaProtection CMUGetProtection(EntityCoordinates coordinates, MapCoordinates mapCoordinates)
    {
        short ceilingLevel = 0;
        short severityToUse = 0;
        var canOrbitalBombard = _topDownOrdnance.TryResolveImpactColumn(
            mapCoordinates,
            CMUTopDownOrdnanceKind.OrbitalBombardment,
            out var orbitalBombardment);
        var canMortarFire = _topDownOrdnance.TryResolveImpactColumn(
            mapCoordinates,
            CMUTopDownOrdnanceKind.Mortar,
            out var mortarFire);

        // CMU14 Roofing Begin: share one live roof pass across local permission checks.
        var roofing = GetRoofingInfo(coordinates);
        var hasHiveCoreProtection = roofing.HiveCore;
        var hasPylonProtection = roofing.Pylon;
        // CMU14: the gates carry the derived ceiling tier; the authored flags alone misreport under a derived roof.
        // var permissions = area.Value.Comp;
        // var canCAS = permissions.CAS && !roofing.BlocksCAS;
        // cmu edit start: on z-network maps CAS under a roof it can destroy strikes that roof; indestructible
        // roofs, hive cores and pylons refuse it. Lasing follows the same rule there.
        // var canCAS = _area.CanCAS(coordinates);
        var onZNetwork = _area.CMUIsOnZNetwork(coordinates, out _);
        var canCAS = onZNetwork ? _area.CMUCanCASTarget(coordinates) : _area.CanCAS(coordinates);
        // cmu edit end
        var canSupplyDrop = _area.CanSupplyDrop(mapCoordinates);
        // var canMortarPlacement = permissions.MortarPlacement && !roofing.BlocksMortarPlacement;
        var canMortarPlacement = _area.CanMortarPlacement(coordinates);
        // var canLase = permissions.Lasing && !roofing.BlocksLase;
        // cmu edit start
        // var canLase = _area.CanLase(coordinates);
        var canLase = onZNetwork ? canCAS : _area.CanLase(coordinates);
        // cmu edit end
        // var canMedevac = permissions.Medevac && !roofing.BlocksMedevac;
        var canMedevac = _area.CanMedevac(coordinates);
        // var canParadrop = permissions.Paradropping && !roofing.BlocksParadrop;
        var canParadrop = _area.CanParadrop(coordinates);
        // CMU14 End

        // Determine ceiling level based on effective protection (including roofing entities)
        // Note: severityToUse is offset by +1 because roofnull is at index 0 (for "no area" case)
        if (!canOrbitalBombard)
        {
            ceilingLevel = 4;
            severityToUse = hasHiveCoreProtection ? (short)7 : (short)5;
        }
        else if (!canCAS)
        {
            ceilingLevel = 3;
            severityToUse = hasPylonProtection ? (short)6 : (short)4;
        }
        else if (!canSupplyDrop || !canMortarFire)
        {
            ceilingLevel = 2;
            severityToUse = (short)3;
        }
        // CMU14: reuse the effective permission checks above.
        // else if (!canMortarPlacement || !canLase || !_area.CanMedevac(coordinates) || !_area.CanParadrop(coordinates))
        else if (!canMortarPlacement || !canLase || !canMedevac || !canParadrop)
        {
            ceilingLevel = 1;
            severityToUse = (short)2;
        }
        else
        {
            ceilingLevel = 0;
            severityToUse = (short)1;
        }

        return new CMUAreaProtection(ceilingLevel, severityToUse, hasHiveCoreProtection, hasPylonProtection,
            onZNetwork, canOrbitalBombard, orbitalBombardment, canCAS, canSupplyDrop, canMortarFire, mortarFire,
            canMortarPlacement, canLase, canMedevac, canParadrop);
    }
}
