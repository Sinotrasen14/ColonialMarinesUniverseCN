using System.Linq;
using Content.Server._RMC14.Marines;
using Content.Server.CMU14.Dropship.MultiDeck;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.RoundStatistics;
using Content.Server.CMU14.WithdrawConsole;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.GameTicking;
using Content.Server.Nuke;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Doors;
using Content.Shared.Interaction;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Rules;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Doors.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Content.Shared.CMU14.Ship.Serica.CMUSericaPhase;

namespace Content.Server.CMU14.Ship.Serica;

/// <summary>
/// A Serica selected in the ship vote owns one deployment decision. Timers use round time,
/// so lobby time, a late join or closing the console cannot advance or reset them.
/// </summary>
public sealed partial class CMUSericaSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private AuRoundSystem _round = default!;
    [Dependency] private CMURoundStatisticsSystem _stats = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MarineAnnounceSystem _announce = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMUZLevelsSystem _levels = default!;
    [Dependency] private MultiDeckDropshipSystem _multiDeck = default!;
    [Dependency] private SharedDropshipSystem _dropships = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedRMCPowerSystem _power = default!;
    [Dependency] private NukeSystem _nukes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Clearance = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Automatic = TimeSpan.FromMinutes(25);
    private static readonly TimeSpan Approach = TimeSpan.FromSeconds(CMUSericaState.ApproachSeconds);
    private static readonly TimeSpan GroundTime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Charge = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan LaunchTime = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        SubscribeLocalEvent<Content.Server.Station.Systems.PlayerSpawningEvent>(OnCrewSpawning,
            before: [typeof(Content.Server.Spawners.EntitySystems.SpawnPointSystem)]);
        SubscribeLocalEvent<DropshipTerminalComponent, CMUSericaPursuitOffer>(OnPursuitOffer);
        SubscribeLocalEvent<Content.Shared._RMC14.Xenonids.XenoComponent, CMUSericaPursuitChoice>(OnPursuitChoice);
        SubscribeLocalEvent<Content.Shared._RMC14.Xenonids.XenoComponent, CMUSericaEndConfirmed>(OnEndConfirmed);
        SubscribeLocalEvent<CMUSericaDeckComponent, MapInitEvent>(OnDeckInit);
        SubscribeLocalEvent<Content.Server.Shuttles.Events.FTLCompletedEvent>(OnHangarArrival);
        SubscribeLocalEvent<Robust.Shared.Physics.Systems.PhysicsUpdateAfterSolveEvent>(AfterPhysics);
        SubscribeLocalEvent<CMUSericaConsoleComponent, BoundUIOpenedEvent>(OnOpen);
        SubscribeLocalEvent<CMUSericaConsoleComponent, CMUSericaOrderMessage>(OnOrder);
        SubscribeLocalEvent<CMUSericaRampComponent, Content.Shared.Doors.BeforeDoorOpenedEvent>(OnRampOpening);
        SubscribeLocalEvent<CMUSericaFlightComponent, EntityTerminatingEvent>(OnRemoved);
        SubscribeLocalEvent<CMUSericaSensorComponent, Robust.Shared.Physics.Events.StartCollideEvent>(OnSensor);
        SubscribeLocalEvent<CMUProtectedWithdrawalAttemptEvent>(OnWithdrawalAttempt);
        SubscribeLocalEvent<CMUSericaRailingControlComponent, ActivateInWorldEvent>(OnLiftButton, after: [typeof(CMDoorSystem)]);
    }

    private void OnWithdrawalAttempt(ref CMUProtectedWithdrawalAttemptEvent args)
    {
        var flights = EntityQueryEnumerator<CMUSericaFlightComponent, CMUSericaDeckComponent>();
        while (flights.MoveNext(out _, out _, out var deck))
        {
            if (deck.Phase != Orbit)
                args.Cancelled = true;
        }
    }

    private void OnDeckInit(Entity<CMUSericaDeckComponent> deck, ref MapInitEvent args)
    {
        Moor(deck.Owner, Transform(deck).Coordinates);
        if (deck.Comp.Level == 1)
            EnsureComp<CMUSericaFlightComponent>(deck);
    }

    private void OnRemoved(Entity<CMUSericaFlightComponent> ship, ref EntityTerminatingEvent args)
    {
        ClearEffects(ship.Comp);
        RemoveSentries(ship.Comp);
        if (Exists(ship.Comp.Surface) && !TerminatingOrDeleted(ship.Comp.Surface))
        {
            UncoverLandingFixtures(ship);
            RemComp<CMUSericaGroundAssaultComponent>(ship.Comp.Surface);
        }
    }

    private void OnOpen(Entity<CMUSericaConsoleComponent> console, ref BoundUIOpenedEvent args)
    {
        if (TryGetShip(console, out var ship))
            Refresh(ship, console, _ticker.RoundDuration());
    }

    internal bool TryGetShip(EntityUid console, out Entity<CMUSericaFlightComponent> ship)
    {
        var grid = Transform(console).GridUid;
        var ships = EntityQueryEnumerator<CMUSericaFlightComponent>();
        while (ships.MoveNext(out var uid, out var data))
        {
            if (grid is { } id && data.Decks.Contains(id))
            {
                ship = (uid, data);
                return true;
            }
        }

        ship = default;
        return false;
    }

    private void OnOrder(Entity<CMUSericaConsoleComponent> console, ref CMUSericaOrderMessage args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound ||
            !_ui.IsUiOpen(console.Owner, CMUSericaUiKey.Key, args.Actor) ||
            !_access.IsAllowed(args.Actor, console) ||
            !TryGetShip(console, out var ship))
            return;

        var now = _ticker.RoundDuration();
        if (IssueOrder(ship, args.Order, args.Site, now) is { } error)
        {
            var message = error.Tile is { } point
                ? Loc.GetString(error.Reason, ("x", point.X), ("y", point.Y))
                : Loc.GetString(error.Reason);
            _popup.PopupCursor(message, args.Actor, PopupType.MediumCaution);
            if (error.Tile is { } tile && args.Site is { } site)
                _ui.ServerSendUiMessage(console.Owner, CMUSericaUiKey.Key,
                    new CMUSericaSiteRejected(site, tile, message), args.Actor);
        }
        else
        {
            if (args.Order == CMUSericaOrder.Designate)
            {
                var message = ship.Comp.Obstacles == 0 ? Loc.GetString("cmu-serica-scan-clear")
                    : Loc.GetString("cmu-serica-scan-clutter", ("count", ship.Comp.Obstacles));
                _popup.PopupCursor(message, args.Actor);
            }
            Log.Info($"{ToPrettyString(args.Actor)} ordered Serica {args.Order} at {ship.Comp.Site}");
        }
        Refresh(ship, console, now);
    }

    private void Refresh(Entity<CMUSericaFlightComponent> ship, EntityUid console, TimeSpan now)
    {
        var data = ship.Comp;
        var phase = Comp<CMUSericaDeckComponent>(ship).Phase;
        var seconds = phase == Selecting ? Automatic - now : data.Deadline - now;
        _ui.SetUiState(console, CMUSericaUiKey.Key, new CMUSericaState(
            phase, GetNetEntity(data.Surface), data.Zones, data.Site,
            Math.Max(0, (int) Math.Ceiling(seconds.TotalSeconds)),
            Math.Max(0, (int) Math.Ceiling((Clearance - now).TotalSeconds)), data.Disabled, data.Emergency, data.ClearanceRows, data.Obstacles));
    }

    internal string? Order(Entity<CMUSericaFlightComponent> ship, CMUSericaOrder order, Vector2i? target, TimeSpan now)
        => IssueOrder(ship, order, target, now)?.Reason;

    internal LandingIssue? IssueOrder(Entity<CMUSericaFlightComponent> ship, CMUSericaOrder order,
        Vector2i? target, TimeSpan now)
    {
        var data = ship.Comp;
        var phase = Comp<CMUSericaDeckComponent>(ship).Phase;
        switch (order)
        {
            case CMUSericaOrder.Orbit when phase == Selecting:
                SetPhase(data, Orbit, TimeSpan.Zero, "cmu-serica-orbit");
                data.Site = null;
                return null;
            case CMUSericaOrder.Designate when phase == Selecting && target is { } site:
                if (Survey(ship, site, null, out var count) is { } error)
                    return error;
                data.Obstacles = count;
                data.Site = site;
                return null;
            case CMUSericaOrder.Descend when phase == Selecting && now >= Clearance && data.Site is { } selected:
                // The operator must still be looking at the same target another officer may have changed.
                if (target != selected)
                    return new LandingIssue("cmu-serica-stale");
                return BeginDescent(ship, selected, now);
            case CMUSericaOrder.Evacuate when phase == Landed && now >= data.Deadline:
                data.LastTick = now;
                data.LastWarning = 20;
                SetPhase(data, Charging, now + Charge, "cmu-serica-charging");
                return null;
            case CMUSericaOrder.Abort when phase == Charging &&
                                              data.Deadline - now > TimeSpan.FromSeconds(CMUSericaState.LastAbortSeconds):
                SetPhase(data, Landed, now, "cmu-serica-aborted");
                return null;
            default:
                return new LandingIssue("cmu-serica-unavailable");
        }
    }

    public override void Update(float frameTime)
    {
        MaintainMoorings();
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<CMUSericaFlightComponent>();
        while (query.MoveNext(out var uid, out var data))
        {
            var elapsed = _ticker.RoundDuration();
            UpdateLighting(data, elapsed);
            if (data.ImpactAt != null)
                ResolveVolley((uid, data), elapsed);
            if (!data.ForceLanding && !data.ForceRelaunch && _timing.CurTime < data.NextUpdate)
                continue;
            data.NextUpdate = _timing.CurTime + TimeSpan.FromSeconds(1);
            Entity<CMUSericaFlightComponent> ship = (uid, data);
            if (data.Decks.Count == 0 && !Prepare(ship))
                continue;

            var now = elapsed;
            var previousCountdown = data.LastWarning;
            Advance(ship, now);
            if (Comp<CMUSericaDeckComponent>(uid).Phase == Descending)
            {
                // Keep launch cues and touchdown aligned with the descent tracks.
                // Console messages are still sent only when the countdown changes.
                data.NextUpdate = _timing.CurTime + TimeSpan.FromMilliseconds(50);
                if (previousCountdown == data.LastWarning)
                    continue;
            }
            var consoles = EntityQueryEnumerator<CMUSericaConsoleComponent>();
            while (consoles.MoveNext(out var console, out _))
            {
                if (_ui.IsUiOpen(console, CMUSericaUiKey.Key) &&
                    Transform(console).GridUid is { } grid && data.Decks.Contains(grid))
                    Refresh(ship, console, now);
            }
        }
    }

    internal bool Prepare(Entity<CMUSericaFlightComponent> ship)
    {
        var data = ship.Comp;
        if (Transform(ship).MapUid is not { } home)
            return false;
        var maps = _levels.GetAllNetworkMaps(home);
        var decks = new SortedDictionary<int, EntityUid>();
        var query = EntityQueryEnumerator<CMUSericaDeckComponent, TransformComponent>();
        while (query.MoveNext(out var grid, out var deck, out var xform))
        {
            if (xform.MapUid is { } map && maps.Contains(map))
                decks[deck.Level] = grid;
        }
        if (decks.Count != 4 || !FindSurface(data, ShipSide(ship.Owner)))
            return false;

        foreach (var grid in decks.Values)
        {
            data.Decks.Add(grid);
            data.Orbit[grid] = Transform(grid).Coordinates;
        }
        // The same DMM area can span decks, while CM14 owns each area's power per grid.
        // Only the deck containing the physical APC should use that local circuit. This
        // leaves the controller-less ramp strips and auxiliary hangar tiles on ship supply.
        var apcs = EntityQueryEnumerator<RMCApcComponent, TransformComponent>();
        while (apcs.MoveNext(out var apc, out _, out var xform))
        {
            if (xform.GridUid is { } grid && data.Decks.Contains(grid) &&
                _areas.TryGetArea(apc, out var room, out _))
                _areas.SetAlwaysPowered(room.Value, false);
        }
        _power.RecalculatePower();

        foreach (var tile in _map.GetAllTiles(ship, Comp<MapGridComponent>(ship)))
            data.Footprint.Add(tile.GridIndices);

        var ramps = EntityQueryEnumerator<CMUSericaRampComponent, TransformComponent>();
        while (ramps.MoveNext(out _, out _, out var ramp))
        {
            if (ramp.GridUid != ship.Owner)
                continue;
            var pos = ramp.LocalPosition.Floored();
            var dir = Math.Abs(pos.X) == 12 ? new Vector2i(Math.Sign(pos.X), 0) : Vector2i.Up;
            // The hull is already part of the mask. Clear just the first step off each ramp.
            while (data.Footprint.Contains(pos))
                pos += dir;
            data.Exits.Add(pos);
        }
        data.ClearanceTiles.UnionWith(data.Footprint);
        data.ClearanceTiles.UnionWith(data.Exits);
        data.ClearanceRows = BuildClearanceRows(data.ClearanceTiles);
        data.LandingMasks.Add(data.ClearanceTiles);
        foreach (var upper in data.Decks.Skip(1))
        {
            // Only traffic on this Z level can collide with an overhang or open berth.
            var mask = _map.GetAllTiles(upper, Comp<MapGridComponent>(upper))
                .Select(tile => tile.GridIndices).ToHashSet();
            if (TryComp<AreaGridComponent>(upper, out var areas))
                mask.UnionWith(areas.Areas.Keys);
            data.LandingMasks.Add(mask);
        }
        CacheVents(data);

        if (!SupportsLanding(data))
            SetPhase(data, Orbit, TimeSpan.Zero, "cmu-serica-orbit");
        return true;
    }

    private bool SupportsLanding(CMUSericaFlightComponent data)
        => data.Zones.Length > 0 && _round.GetSelectedPlanet()?.MapId is not ("aucorsat" or "CorsatStation");

    private void AdminLanding(Entity<CMUSericaFlightComponent> ship, CMUSericaPhase phase, TimeSpan now)
    {
        var data = ship.Comp;
        data.ForceLanding = false;
        if (phase is not (Selecting or Orbit) || !SupportsLanding(data))
        {
            Log.Info($"Ignored Serica force landing on {ToPrettyString(ship)} in phase {phase}.");
            return;
        }

        // VV bypasses the wait and a voluntary orbit order. A designated site must
        // still pass a fresh survey. Never substitute an unrelated site on failure.
        data.Candidates = null;
        data.SearchingForForcedLanding = false;
        if (data.Site is { } target)
        {
            var error = BeginDescent(ship, target, now);
            Log.Info($"Serica force landing at {target} on {ToPrettyString(ship)}: {error?.Reason ?? "accepted"}");
            return;
        }

        Log.Info($"Serica force landing requested a site survey for {ToPrettyString(ship)}.");
        data.NextAttempt = now;
        data.SearchingForForcedLanding = true;
        AutoLand(ship, now);
    }

    internal void Advance(Entity<CMUSericaFlightComponent> ship, TimeSpan now)
    {
        var data = ship.Comp;
        var deck = Comp<CMUSericaDeckComponent>(ship);
        if (data.ForceRelaunch)
        {
            data.ForceRelaunch = false;
            if (deck.Phase is Landed or Charging && data.Site != null)
            {
                Log.Info($"Serica force relaunch requested on {ToPrettyString(ship)}.");
                SetPhase(data, Liftoff, now + LaunchTime, "cmu-serica-liftoff");
            }
        }
        if (data.ForceLanding)
        {
            AdminLanding(ship, deck.Phase, now);
            if (deck.Phase is Selecting or Orbit)
                return;
        }
        else if (data.SearchingForForcedLanding && deck.Phase is Selecting or Orbit)
        {
            AutoLand(ship, now);
            return;
        }
        if (deck.Grounded)
        {
            if (now >= data.SentryDeadline && data.Sentries.Count > 0)
                RemoveSentries(data);
            CheckEmergency(data, now);
        }

        switch (deck.Phase)
        {
            case Selecting:
                if (!data.ClearanceWarning && now >= Clearance - TimeSpan.FromMinutes(1) && now < Clearance)
                {
                    data.ClearanceWarning = true;
                    Announce("cmu-serica-clear-soon");
                }
                if (!data.Cleared && now >= Clearance && now < Automatic - TimeSpan.FromMinutes(1))
                {
                    data.Cleared = true;
                    Announce("cmu-serica-clear");
                }
                if (!data.AutomaticWarning && now >= Automatic - TimeSpan.FromMinutes(1) && now < Automatic)
                {
                    data.AutomaticWarning = true;
                    Announce("cmu-serica-auto");
                }
                if (now >= Automatic && now >= data.NextAttempt)
                    AutoLand(ship, now);
                break;
            case Descending:
                if (now >= data.Deadline)
                    Touchdown(ship, now);
                else
                    ApproachEffects(ship, data.Deadline - now);
                break;
            case Landed when !data.EvacuationReady && now >= data.EvacuationUnlock:
                data.EvacuationReady = true;
                Announce("cmu-serica-evac-ready");
                break;
            case Charging:
                TickCharge(data, now);
                break;
            case Liftoff:
                if (!data.Sealed && now >= data.Deadline - TimeSpan.FromSeconds(10))
                {
                    data.Sealed = true;
                    SetRamps(ship, false);
                    data.TargetPower = 0.25f;
                    Announce("cmu-serica-sealed");
                }
                if (data.Sealed && data.Warnings.Count == 0 && data.Site is { } site &&
                    now >= data.Deadline - TimeSpan.FromSeconds(7) && now < data.Deadline)
                    StartExhaust(data, site);
                if (now >= data.Deadline)
                    Depart(ship);
                break;
            case Withdrawn when !data.PursuitPending && !data.Resolved && now >= data.Deadline && _ticker.RunLevel == GameRunLevel.InRound:
                // CNCMU: Nuclear War decides its own end.
                if (_nuclear.TryHandleWithdrawal(out var resolved))
                {
                    data.Resolved = resolved;
                    break;
                }

                // Let a surface detonation resolve before the final survivor count.
                data.Resolved = true;
                _stats.RecordWithdrawal(ShipSide(ship.Owner), false);
                _ticker.EndRound(Loc.GetString("cmu-serica-withdrawn"));
                break;
        }
        data.LastTick = now;
    }

    private void TickCharge(CMUSericaFlightComponent data, TimeSpan now)
    {
        var working = 0;
        var reactors = EntityQueryEnumerator<CMUSericaReactorComponent, RMCFusionReactorComponent, TransformComponent>();
        while (reactors.MoveNext(out var uid, out _, out var reactor, out var xform))
        {
            if (xform.GridUid is { } grid && data.Decks.Contains(grid) && _power.IsDriveReactorWorking((uid, reactor)))
                working++;
        }

        var stalled = data.Disabled >= CMUSericaState.ReactorLimit;
        // A destroyed or dismounted reactor still counts towards the six-engine halt.
        data.Disabled = Math.Max(0, 12 - working);
        if (data.Disabled >= CMUSericaState.ReactorLimit)
        {
            data.TargetPower = 1f;
            if (!stalled)
                Announce("cmu-serica-paused");
            data.Deadline += now - data.LastTick;
            return;
        }
        if (stalled)
            Announce("cmu-serica-resumed");

        var left = data.Deadline - now;
        if (left <= TimeSpan.FromMinutes(1))
            data.TargetPower = 0.4f;
        if (left <= TimeSpan.Zero)
        {
            SetPhase(data, Liftoff, now + LaunchTime, "cmu-serica-liftoff");
            return;
        }
        var minutes = data.LastWarning switch { 20 => 10, 10 => 5, 5 => 1, _ => 0 };
        if (minutes > 0 && left <= TimeSpan.FromMinutes(minutes))
        {
            data.LastWarning = minutes;
            _announce.AnnounceARESStaging(null, Loc.GetString("cmu-serica-charge-warning", ("minutes", minutes)));
        }
    }

    private void CheckEmergency(CMUSericaFlightComponent data, TimeSpan now)
    {
        if (data.Sealed)
            return;

        float? earliest = null;
        var bombs = EntityQueryEnumerator<NukeComponent, TransformComponent>();
        while (bombs.MoveNext(out _, out var bomb, out var xform))
        {
            if (xform.MapUid != Transform(data.Surface).MapUid ||
                xform.GridUid is { } grid && data.Decks.Contains(grid) ||
                _nukes.GetArmedSeconds(bomb) is not { } seconds || seconds > 45)
                continue;
            earliest = Math.Min(earliest ?? seconds, seconds);
        }

        // CNCMU: Nuclear War has its own bomb.
        if (NuclearSeconds(data) is { } left && left <= 45)
            earliest = Math.Min(earliest ?? left, left);

        if (earliest is { } delay)
        {
            var deadline = now + TimeSpan.FromSeconds(Math.Max(0, delay - 15));
            if (Comp<CMUSericaDeckComponent>(data.Decks[0]).Phase != Liftoff)
            {
                data.Emergency = true;
                SetPhase(data, Liftoff, deadline, "cmu-serica-emergency");
            }
            else if (deadline < data.Deadline)
                data.Deadline = deadline;
        }
        else if (data.Emergency)
        {
            data.Emergency = false;
            SetPhase(data, Landed, data.EvacuationUnlock, "cmu-serica-aborted");
        }
    }

    private void SetPhase(CMUSericaFlightComponent data, CMUSericaPhase phase, TimeSpan deadline, string message)
    {
        data.Deadline = deadline;
        data.SearchingForForcedLanding = false;
        if (phase == Liftoff)
            data.TargetPower = 0.4f;
        else if (phase == Landed)
            data.TargetPower = 1f;
        foreach (var grid in data.Decks)
        {
            var deck = Comp<CMUSericaDeckComponent>(grid);
            deck.Phase = phase;
            if (phase == Descending)
                deck.ApproachStarted = _timing.CurTime;
            Dirty(grid, deck);
        }
        Announce(message);
    }

    private void Announce(string key) => _announce.AnnounceARESStaging(null, Loc.GetString(key));
}
