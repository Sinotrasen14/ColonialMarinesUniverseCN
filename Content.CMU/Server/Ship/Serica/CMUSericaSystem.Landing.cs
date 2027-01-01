using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Evacuation;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Sensor;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.CMU14.Radio;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaPhase;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaState;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private AreaSystem _areas = default!;

    public bool BlocksFlight(EntityUid computer, EntityUid destination, bool hijack)
    {
        if (!Exists(destination))
            return false;
        var ships = EntityQueryEnumerator<CMUSericaFlightComponent, CMUSericaDeckComponent>();
        var from = Transform(computer);
        var to = Transform(destination);
        while (ships.MoveNext(out _, out var data, out var deck))
        {
            if (deck.Phase is Orbit or Withdrawn || data.Decks.Count == 0)
                continue;

            var home = to.GridUid is { } grid && data.Decks.Contains(grid);
            if (home && (hijack || deck.Phase is Descending or Liftoff))
                return true;

            if (deck.Phase is Selecting or Descending &&
                data.Decks.Any(id => Transform(id).MapUid == from.MapUid))
                return true;

            if ((deck.Grounded || deck.Phase == Descending) && data.Site is { } site &&
                to.GridUid == data.Surface && UnderHull(to.LocalPosition.Floored() - site, 8))
                return true;
        }
        return false;
    }

    private bool FindSurface(CMUSericaFlightComponent data, string faction)
    {
        var maps = EntityQueryEnumerator<RMCPlanetComponent, MapGridComponent>();
        if (!maps.MoveNext(out var surface, out _, out _))
            return false;

        data.Surface = surface;
        var zones = new HashSet<Vector2i>();
        var pads = EntityQueryEnumerator<DropshipDestinationComponent, TransformComponent>();
        while (pads.MoveNext(out _, out var pad, out var transform))
        {
            if (transform.GridUid == surface && _dropships.IsSericaLandingZone(pad, faction))
                zones.Add(transform.LocalPosition.Floored());
        }
        data.Zones = zones.ToArray();
        return true;
    }

    private static bool Inside(Vector2i delta, int x, int y)
        => Math.Abs((long) delta.X) <= x && Math.Abs((long) delta.Y) <= y;

    private static bool UnderHull(Vector2i delta, int margin = 0)
        => Inside(delta, HalfWidth + margin, HalfHeight + margin);

    // Windows are centered on this colony's authored primary pads. A preview grants
    // no reservation. Revalidate the live colony when the order arrives and at impact.
    internal string? ValidateSite(Entity<CMUSericaFlightComponent> ship, Vector2i target)
        => Survey(ship, target, null, out _);

    private string? Survey(Entity<CMUSericaFlightComponent> ship, Vector2i target,
        List<EntityUid>? obstacles, out int count)
    {
        count = 0;
        var data = ship.Comp;
        if (!data.Zones.Any(zone => Inside(target - zone, ZoneRadius, ZoneRadius)) ||
            !TryComp<MapGridComponent>(data.Surface, out var grid))
            return "cmu-serica-zone";

        var otherShips = EntityQueryEnumerator<CMUSericaFlightComponent, CMUSericaDeckComponent>();
        while (otherShips.MoveNext(out var other, out var flight, out var status))
        {
            if (other != ship.Owner && flight.Surface == data.Surface && flight.Site is { } otherSite &&
                (status.Grounded || status.Phase == Descending) &&
                Inside(target - otherSite, 2 * HalfWidth + 3, 2 * HalfHeight + 3))
                return "cmu-serica-traffic";
        }

        var levels = new HashSet<EntityUid> { data.Surface };
        for (var i = 1; i < data.Decks.Count; i++)
        {
            if (_levels.TryMapOffset((data.Surface, null), i, out var upper))
                levels.Add(upper.Value.Owner);
        }
        if (Protected<HiveCoreComponent>() || Protected<HivePylonComponent>() || Protected<HiveClusterComponent>())
            return "cmu-serica-hive";
        if (Protected<CommunicationsTowerComponent>() || Protected<SensorTowerComponent>() ||
            Protected<CommunicationsTowerSpawnerComponent>() || Protected<AU14CommsStructureVisualsComponent>())
            return "cmu-serica-tower";

        var pads = EntityQueryEnumerator<DropshipDestinationComponent, TransformComponent>();
        while (pads.MoveNext(out var uid, out var pad, out var pos))
        {
            // Some colonies stack a third-party beacon on the same physical LZ.
            // All its beacons have to be clear, including the ones we cannot select.
            if (pos.GridUid == data.Surface && UnderHull(pos.LocalPosition.Floored() - target) &&
                (!data.Zones.Contains(pos.LocalPosition.Floored()) || _dropships.IsSericaPadBusy((uid, pad))))
                return "cmu-serica-traffic";
        }

        var traffic = EntityQueryEnumerator<DropshipComponent, TransformComponent>();
        while (traffic.MoveNext(out _, out _, out var pos))
        {
            if (pos.MapUid is { } map && levels.Contains(map) && UnderHull(_transform.GetWorldPosition(pos).Floored() - target, 12))
                return "cmu-serica-traffic";
        }

        // Check the bounding box of *all* four levels, including the projecting flight deck.
        TryComp<AreaGridComponent>(data.Surface, out var areas);
        for (var y = -HalfHeight; y <= HalfHeight; y++)
        {
            for (var x = -HalfWidth; x <= HalfWidth; x++)
            {
                var index = target + new Vector2i(x, y);
                var tile = _map.GetTileRef(data.Surface, grid, index);
                if (tile.Tile.IsEmpty || _turf.IsSpace(tile.Tile))
                    return "cmu-serica-bounds";
                if (areas != null && _areas.TryGetArea((data.Surface, grid, areas), index, out _, out var region) &&
                    (region.ID == "RMCAreaSpace" || region.ID.EndsWith("Oob", StringComparison.OrdinalIgnoreCase) ||
                     region.ID.EndsWith("FarOcean", StringComparison.OrdinalIgnoreCase)))
                    return "cmu-serica-bounds";
            }
        }
        // Use the same mask and collision rules for the preview, fire control and touchdown.
        foreach (var offset in data.ClearanceTiles)
        {
            foreach (var uid in _map.GetAnchoredEntities(data.Surface, grid, target + offset))
            {
                // Shallow water and stair speed triggers share collision bits with solids.
                // They have no hard fixtures and cannot physically obstruct the hull.
                if (TerminatingOrDeleted(uid) || HasComp<DropshipTerminalComponent>(uid) ||
                    !TryComp<PhysicsComponent>(uid, out var physics) ||
                    !physics.CanCollide || !physics.Hard || (physics.CollisionLayer & (int) (CollisionGroup.Impassable |
                        CollisionGroup.LowImpassable | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable)) == 0 ||
                    HasComp<Content.Shared.Mobs.Components.MobStateComponent>(uid))
                    continue;
                if (!CanCrush(uid))
                    return "cmu-serica-obstruction";
                count++;
                obstacles?.Add(uid);
            }
        }

        foreach (var exit in data.Exits)
        {
            if (_turf.IsTileBlocked(data.Surface, target + exit, CollisionGroup.Impassable, grid, ignore: IgnoreClearable))
                return "cmu-serica-exits";
        }
        return null;

        bool IgnoreClearable(EntityUid uid) => TerminatingOrDeleted(uid) || CanCrush(uid);

        bool Protected<T>() where T : Component
        {
            var query = EntityQueryEnumerator<T, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.MapUid is { } map && levels.Contains(map) &&
                    UnderHull(_transform.GetWorldPosition(xform).Floored() - target, 3))
                    return true;
            }
            return false;
        }
    }

    // Compress the exact irregular footprint into horizontal runs for the flight computer.
    private static Box2i[] BuildClearanceRows(HashSet<Vector2i> tiles)
    {
        var runs = new List<Box2i>();
        foreach (var tile in tiles)
        {
            if (tiles.Contains(tile - Vector2i.Right))
                continue;
            var end = tile + Vector2i.Right;
            while (tiles.Contains(end))
                end += Vector2i.Right;
            runs.Add(new Box2i(tile, end + Vector2i.Up));
        }
        return runs.ToArray();
    }

    // Survey all pads from the center out. A coarse pass reaches the edges
    // quickly, then each pass fills in the gaps down to single-tile precision.
    // Generate sites on demand so widening the zone doesn't stall the round.
    private static IEnumerable<Vector2i> SurveySites(Vector2i[] zones)
    {
        var seen = new HashSet<Vector2i>();
        for (var step = 16; step > 0; step /= 2)
        {
            for (var radius = 0; radius <= ZoneRadius; radius += step)
            for (var y = -radius; y <= radius; y += step)
            for (var x = -radius; x <= radius; x += step)
            {
                if (Math.Abs(x) != radius && Math.Abs(y) != radius)
                    continue;
                if (step < 16 && x % (step * 2) == 0 && y % (step * 2) == 0)
                    continue;

                foreach (var zone in zones)
                {
                    var site = zone + new Vector2i(x, y);
                    if (seen.Add(site))
                        yield return site;
                }
            }
        }
    }

    private void AutoLand(Entity<CMUSericaFlightComponent> ship, TimeSpan now)
    {
        var data = ship.Comp;
        if (data.Site is { } selected)
        {
            if (BeginDescent(ship, selected, now) == null)
                return;
            data.Site = null;
        }

        // Sample every pad before refining. Only a few full surveys run per update.
        // Clear ground wins immediately. Otherwise use the least destructive valid site.
        if (data.Candidates == null)
        {
            data.BestSite = null;
            data.BestCost = int.MaxValue;
            data.Surveyed = 0;
            data.Candidates = SurveySites(data.Zones).GetEnumerator();
        }

        for (var i = 0; i < 6; i++)
        {
            if (!data.Candidates.MoveNext())
            {
                data.Candidates = null;
                break;
            }
            var target = data.Candidates.Current;
            data.Surveyed++;
            if (Survey(ship, target, null, out var count) != null || count >= data.BestCost)
                continue;

            data.BestCost = count;
            data.BestSite = target;
            if (count == 0)
                break;
        }

        if (data.BestSite is { } best && (data.BestCost == 0 || data.Surveyed >= 36 || data.Candidates == null))
        {
            if (BeginDescent(ship, best, now) == null)
                return;
            data.BestSite = null;
            data.BestCost = int.MaxValue;
        }

        if (data.Candidates != null)
        {
            data.NextUpdate = _timing.CurTime + TimeSpan.FromMilliseconds(100);
            return;
        }
        data.SearchingForForcedLanding = false;
        if (!data.ReportedBlocked)
        {
            Announce("cmu-serica-no-site");
            data.ReportedBlocked = true;
        }
        data.NextAttempt = now + TimeSpan.FromSeconds(10);
    }

    private string? BeginDescent(Entity<CMUSericaFlightComponent> ship, Vector2i target, TimeSpan now)
    {
        if (Survey(ship, target, null, out var count) is { } error)
            return error;
        ship.Comp.Site = target;
        ship.Comp.Candidates = null;
        ship.Comp.ReportedBlocked = false;
        ship.Comp.Obstacles = count;
        ship.Comp.Salvos = 0;
        ship.Comp.FinalSalvos = 0;
        ship.Comp.Armed = count > 0;
        ship.Comp.LastWarning = ApproachSeconds + 1;
        ship.Comp.NextUpdate = _timing.CurTime;
        SetPhase(ship.Comp, Descending, now + Approach, "cmu-serica-approach");
        if (ship.Comp.Armed)
            Announce("cmu-serica-salvo");
        StartEffects(ship.Comp, target);
        return null;
    }

    private void Touchdown(Entity<CMUSericaFlightComponent> ship, TimeSpan now)
    {
        var data = ship.Comp;
        var destinations = new Dictionary<EntityUid, EntityCoordinates>();
        var remaining = new List<EntityUid>();
        if (data.Site is not { } site || Survey(ship, site, remaining, out _) != null ||
            !PrepareMovement(data, site, destinations))
        {
            WaveOff(data, now);
            return;
        }

        ClearEffects(data);
        // Last contact only crushes ordinary obstacles still under the keel or ramp lips.
        foreach (var uid in remaining)
            QueueDel(uid);
        data.Obstacles = 0;
        ClearFootprint(ship, site, destinations);
        MoveDecks(destinations);
        CoverLandingFixtures(ship, site);
        EnsureComp<CMUSericaGroundAssaultComponent>(data.Surface);
        data.EvacuationUnlock = now + GroundTime;
        SetPhase(data, Landed, data.EvacuationUnlock, "cmu-serica-touchdown");
        var landed = new CMUPlanetfallEvent(ship.Owner);
        RaiseLocalEvent(ref landed);
        SetRamps(ship, true);
        DeploySentries(data, site);
        data.SentryDeadline = now + TimeSpan.FromMinutes(10);
        ImpactEffects(ship, site);
    }

    private void WaveOff(CMUSericaFlightComponent data, TimeSpan now)
    {
        ClearEffects(data);
        data.Site = null;
        data.Obstacles = 0;
        data.Armed = false;
        data.NextAttempt = now + TimeSpan.FromSeconds(10);
        SetPhase(data, Selecting, TimeSpan.Zero, "cmu-serica-waveoff");
    }

    // Stage all transforms before modifying the colony. The original maps stay in
    // their own Z network and can receive the same occupied grids on evacuation.
    private bool PrepareMovement(CMUSericaFlightComponent data, Vector2i site,
        Dictionary<EntityUid, EntityCoordinates> destinations)
    {
        if (Transform(data.Surface).MapUid is not { } surface)
            return false;

        var offset = _transform.ToMapCoordinates(new EntityCoordinates(data.Surface, site)).Position;
        foreach (var grid in data.Decks)
        {
            if (!TryComp<CMUSericaDeckComponent>(grid, out var deck) ||
                !_multiDeck.TryGetOrCreateLevel(surface, deck.Level - 1, out var map))
                return false;
            destinations[grid] = new EntityCoordinates(map, offset);
        }

        // Craft are independent grids, even while parked on the mainship.
        var craft = EntityQueryEnumerator<DropshipComponent>();
        while (craft.MoveNext(out var uid, out _))
            CarryDockedGrid(uid);
        CarryEscapeCraft<EvacuationComputerComponent>();
        CarryEscapeCraft<LifeboatComputerComponent>();
        return true;

        void CarryEscapeCraft<T>() where T : Component
        {
            var pods = EntityQueryEnumerator<T, TransformComponent>();
            while (pods.MoveNext(out _, out _, out var console))
            {
                if (console.GridUid is { } pod && !destinations.ContainsKey(pod))
                    CarryDockedGrid(pod);
            }
        }

        void CarryDockedGrid(EntityUid uid)
        {
            var xform = Transform(uid);
            foreach (var grid in data.Decks)
            {
                if (xform.MapUid != Transform(grid).MapUid ||
                    !UnderHull(_transform.GetWorldPosition(xform).Floored()))
                    continue;

                data.Orbit[uid] = xform.Coordinates;
                destinations[uid] = destinations[grid].Offset(_transform.GetWorldPosition(xform));
                break;
            }
        }
    }

    private void MoveDecks(Dictionary<EntityUid, EntityCoordinates> moves)
    {
        foreach (var (grid, destination) in moves)
        {
            var transform = Transform(grid);
            var isDeck = HasComp<CMUSericaDeckComponent>(grid);
            if (isDeck)
                Moor(grid, destination);
            _transform.SetCoordinates((grid, transform, MetaData(grid)), destination,
                rotation: isDeck ? Angle.Zero : transform.LocalRotation);
            if (TryComp<MultiDeckDropshipComponent>(grid, out var multiDeck))
                _multiDeck.Synchronize((grid, multiDeck));
            if (!isDeck && HasComp<DropshipComponent>(grid))
                _shuttles.Disable(grid);
        }
    }

    private void Depart(Entity<CMUSericaFlightComponent> ship)
    {
        var data = ship.Comp;
        if (data.Site is not { } site)
            return;

        var moves = new Dictionary<EntityUid, EntityCoordinates>();
        foreach (var (uid, home) in data.Orbit)
        {
            if (!Exists(uid))
                continue;
            if (!data.Decks.Contains(uid) && !data.Decks.Any(deck =>
                    Transform(deck).MapUid == Transform(uid).MapUid &&
                    UnderHull(_transform.GetWorldPosition(uid).Floored() - site)))
                continue;
            moves[uid] = home;
        }

        RemoveSentries(data);
        ClearEffects(data);
        RemComp<CMUSericaGroundAssaultComponent>(data.Surface);
        LaunchEffects(ship, site);
        MoveDecks(moves);
        UncoverLandingFixtures(ship);
        data.PursuitPending = !data.Emergency && OfferPursuitToHive();
        SetPhase(data, Withdrawn, data.Emergency ? data.Deadline + TimeSpan.FromSeconds(16) : TimeSpan.Zero,
            data.PursuitPending ? "cmu-serica-pursuit-orbit" : "cmu-serica-withdrawn");
    }
}
