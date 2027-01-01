using Content.Server.Gravity;
using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Gravity;

namespace Content.Server.CMU14.Dropship.MultiDeck;

[RegisterComponent]
public sealed partial class CMUSericaBerthComponent : Component
{
    public EntityUid? RoofMap;
    public readonly HashSet<EntityUid> BorrowingGravity = new();
}

public sealed partial class MultiDeckDropshipSystem
{
    [Dependency] private GravitySystem _gravity = default!;

    // Serica has two levels per pad (service deck + cabin), but a Mohawk has
    // three. Its tile-only roof would occupy the next pad on the operations deck.
    private EntityUid? SyncSericaBerth(Entity<MultiDeckDropshipComponent> ship, EntityUid cabinMap)
    {
        if (!HasComp<MohawkMechanismsComponent>(ship))
            return null;

        if (!TryComp<DropshipComponent>(ship, out var dropship) ||
            !TryComp<TransformComponent>(dropship.Destination, out var pad) ||
            !TryComp<CMUSericaDeckComponent>(pad.GridUid, out var deck) ||
            pad.MapUid != GetGroundMap(ship, cabinMap))
        {
            if (TryComp<CMUSericaBerthComponent>(ship, out var previous))
            {
                foreach (var grid in previous.BorrowingGravity)
                    _gravity.RefreshGravity(grid);
                previous.BorrowingGravity.Clear();
            }
            return null;
        }

        var berth = EnsureComp<CMUSericaBerthComponent>(ship);
        // A character can be parented to the shuttle's invisible servicing tiles
        // instead of the carrier floor. Both surfaces must supply the same gravity.
        BorrowGravity(ship);
        foreach (var (offset, grid) in ship.Comp.Decks)
        {
            if (offset <= 0)
                BorrowGravity(grid);
        }

        if (deck.Level != 1 || !ship.Comp.Decks.ContainsKey(1))
            return null;

        // Reuse one isolated, paused map for this roof. On departure normal deck
        // synchronization brings the very same grid back onto its flight level.
        if (berth.RoofMap == null || TerminatingOrDeleted(berth.RoofMap.Value))
            berth.RoofMap = _map.CreateMap(runMapInit: false);
        return berth.RoofMap;

        void BorrowGravity(EntityUid grid)
        {
            if (!TryComp<GravityComponent>(grid, out var gravity) || gravity.Enabled || gravity.Inherent)
                return;

            _gravity.EnableGravity(grid, gravity);
            berth.BorrowingGravity.Add(grid);
        }
    }
}
