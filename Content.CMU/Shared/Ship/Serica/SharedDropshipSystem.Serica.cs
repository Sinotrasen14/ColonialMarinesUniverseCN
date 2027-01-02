using Content.Shared.Shuttles.Systems;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Dropship;

[ByRefEvent]
public record struct CMUSericaPursuitOffer(EntityUid User, bool Handled = false);

[Serializable, NetSerializable]
public sealed record CMUSericaPursuitChoice(NetEntity Terminal, NetEntity Carrier, bool CallDropship);

[Serializable, NetSerializable]
public sealed record CMUSericaEndConfirmed(NetEntity Terminal, NetEntity Carrier);

public abstract partial class SharedDropshipSystem
{
    public bool CanChooseSericaPursuit(DropshipTerminalComponent terminal, EntityUid user, string faction)
        => IsQueenHijacker(user) && !IsForceOnForceRound() &&
           (string.IsNullOrWhiteSpace(terminal.Faction) ||
            string.Equals(terminal.Faction, faction, StringComparison.OrdinalIgnoreCase));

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
