using Content.Shared.CMU14.WeedKiller;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._RMC14.WeedKiller;

public sealed partial class WeedKillerComponent
{
    public (EntityUid Grid, Vector2i Center, int Radius)? Circle;
}

public sealed partial class WeedKillerSystem
{
    private bool UsesRadius(EntityCoordinates destination)
        => HasComp<CMUWeedKillerRadiusComponent>(destination.EntityId);

    private bool TryPlanCircle(WeedKillerComponent killer, EntityCoordinates destination)
    {
        if (!TryComp(destination.EntityId, out CMUWeedKillerRadiusComponent? config))
            return false;

        if (_transform.GetGrid(destination) is not { } uid || !TryComp(uid, out MapGridComponent? grid))
            return true;

        var center = _map.CoordinatesToTile(uid, grid, destination);
        var radius = config.Radius;
        killer.Circle = (uid, center, radius);
        for (var y = -radius; y <= radius; y++)
        {
            for (var x = -radius; x <= radius; x++)
            {
                var indices = center + new Vector2i(x, y);
                if (CMUWeedKillerZoneComponent.Contains(center, radius, indices) &&
                    _map.TryGetTileRef(uid, grid, indices, out var tile) && !tile.Tile.IsEmpty)
                    killer.Positions.Add(((uid, grid), indices));
            }
        }

        return true;
    }

    private void SetCircleActive(WeedKillerComponent killer, bool active)
    {
        if (killer.Circle is not { } circle || TerminatingOrDeleted(circle.Grid))
            return;

        if (!active)
        {
            RemComp<CMUWeedKillerZoneComponent>(circle.Grid);
            return;
        }

        var zone = EnsureComp<CMUWeedKillerZoneComponent>(circle.Grid);
        zone.Center = circle.Center;
        zone.Radius = circle.Radius;
        Dirty(circle.Grid, zone);
    }
}
