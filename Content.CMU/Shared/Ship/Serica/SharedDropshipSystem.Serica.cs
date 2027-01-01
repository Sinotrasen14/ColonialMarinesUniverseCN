using Content.Shared.Shuttles.Systems;

namespace Content.Shared._RMC14.Dropship;

public abstract partial class SharedDropshipSystem
{
    public bool IsSericaLandingZone(DropshipDestinationComponent pad, string faction)
        => !pad.Home && pad.CanBePrimary && pad.Destinationtype == DropshipDestinationComponent.DestinationType.Dropship &&
           (string.IsNullOrEmpty(pad.FactionController) ||
            pad.FactionController.Equals(faction, StringComparison.OrdinalIgnoreCase));

    public bool IsSericaPadBusy(Entity<DropshipDestinationComponent> pad)
    {
        if (Exists(pad.Comp.Ship))
            return true;

        var ships = EntityQueryEnumerator<DropshipComponent>();
        while (ships.MoveNext(out _, out var ship))
        {
            if (ship.Destination == pad.Owner && ship.State is FTLState.Starting or FTLState.Travelling or FTLState.Arriving)
                return true;
        }

        return false;
    }
}
