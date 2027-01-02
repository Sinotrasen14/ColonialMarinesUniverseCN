using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.CMU14.ZLevels.Core;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._RMC14.Emplacements;

public abstract partial class SharedWeaponMountSystem
{
    [Dependency] private ITileDefinitionManager _mountTiles = default!;

    private bool OperatorOnDeck(EntityUid mount, EntityUid user, Angle rotation)
    {
        var xform = Transform(mount);
        if (xform.GridUid is not { } grid || (!HasComp<DropshipComponent>(grid) && !HasComp<DropshipDeckComponent>(grid)))
            return true;

        if (xform.ParentUid != grid || !TryComp<MapGridComponent>(grid, out var deck))
            return false;

        var occupant = Transform(user);
        var offset = occupant.ParentUid == mount ? occupant.LocalPosition : _buckle.GetOperatorOffset(mount, user);
        var seat = new EntityCoordinates(grid, xform.LocalPosition + rotation.RotateVec(offset));
        var tile = _mapSystem.LocalToTile(grid, deck, seat);
        return _mapSystem.TryGetTileRef(grid, deck, tile, out var floor) &&
               !CMUZLevelOpeningCache.IsFallThroughTile(floor.Tile, _mountTiles);
    }

    public void SetRotationLocked(Entity<WeaponMountComponent> ent, bool locked)
    {
        if (ent.Comp.RotationLocked == locked)
            return;

        ent.Comp.RotationLocked = locked;
        DirtyField(ent, ent.Comp, nameof(WeaponMountComponent.RotationLocked));
    }
}
