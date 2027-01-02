using Content.Server.CMU14.Ship.Serica;
using Content.Shared.Camera;

namespace Content.Server._RMC14.Camera;

public sealed partial class RMCCameraSystem
{
    // The client already has the ship's grid roots and NavMaps. Sending the local
    // marker coordinates does not require subscribing the viewer to another deck.
    private IReadOnlyList<EntityUid>? SericaCameraDecks(EntityUid receiver)
    {
        if (TryComp(receiver, out CameraNetworkReceiverComponent? networks) &&
            networks.Networks.Contains("CMUSericaCameras") &&
            EntityManager.System<CMUSericaSystem>().TryGetShip(receiver, out var ship))
            return ship.Comp.Decks;

        return null;
    }
}
