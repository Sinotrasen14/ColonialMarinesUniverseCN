using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.CMU14.Ship.Serica;

[RegisterComponent]
public sealed partial class CMUSericaMooringComponent : Component
{
    public EntityCoordinates Berth;
    public bool Configured;
}

public sealed partial class CMUSericaSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;

    [Dependency] private ShuttleSystem _shuttles = default!;

    private void OnHangarArrival(ref FTLCompletedEvent args)
    {
        // FTL normally enables free flight on arrival in orbit. A Serica pad is on
        // a separate grid, so the map itself does not tell FTL this is a landing.
        var craft = args.Entity;
        if (!TryComp<DropshipComponent>(craft, out var dropship) || dropship.Crashed ||
            dropship.HijackLandAt != null || !TryComp<TransformComponent>(dropship.Destination, out var pad) ||
            !HasComp<CMUSericaDeckComponent>(pad.GridUid) ||
            pad.MapUid != _multiDeck.GetGroundMap(craft, args.MapUid))
            return;

        // Disable resets momentum and fixes rotation while keeping the shuttle
        // controller. Its next departure enables flight again. Kinematic followers
        // continue to mirror this primary grid through MultiDeckDropshipSystem.
        _shuttles.Disable(craft);
    }

    private void AfterPhysics(ref PhysicsUpdateAfterSolveEvent args) => MaintainMoorings();

    // Grids cannot use tile anchoring. Keep each deck fixed to its map instead,
    // and only update its berth when the flight system transfers the whole ship.
    private void Moor(EntityUid grid, EntityCoordinates berth)
    {
        EnsureComp<CMUSericaMooringComponent>(grid).Berth = berth;
        RemComp<ShuttleComponent>(grid);
        _transform.SetNoLocalRotation(grid, true);
        _physics.SetBodyType(grid, BodyType.Static);
        _physics.SetFixedRotation(grid, true);
    }

    private void MaintainMoorings()
    {
        var decks = EntityQueryEnumerator<CMUSericaMooringComponent, TransformComponent, PhysicsComponent>();
        while (decks.MoveNext(out var grid, out var mooring, out var transform, out var body))
        {
            if (TerminatingOrDeleted(grid) || TerminatingOrDeleted(mooring.Berth.EntityId))
                continue;

            if (body.BodyType != BodyType.Static || !body.FixedRotation ||
                !transform.NoLocalRotation || HasComp<ShuttleComponent>(grid))
                Moor(grid, mooring.Berth);

            if (transform.Coordinates != mooring.Berth || transform.LocalRotation != Angle.Zero)
                _transform.SetCoordinates((grid, transform, MetaData(grid)), mooring.Berth, rotation: Angle.Zero);
        }
    }
}
