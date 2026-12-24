using Content.Server.Administration.Managers;
using Content.Server.Shuttles.Components;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Administration;
using Content.Shared.CMU14.Dropship;
using Content.Shared.CMU14.Dropship.TacticalLand;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Database;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Dropship;

[RegisterComponent]
public sealed partial class CrashOmahaComponent : Component
{
    public EntityUid? EvacDestination;
    public EntityUid? LandingDestination;
    public TimeSpan ArrivalAt;
    public bool ArrivalAccelerated;
    public TimeSpan EvacUnlockAt;
    public bool Landed;
    public TimeSpan? RampOpenAt;
    public bool Evacuating;
    public bool Evacuated;
}

public sealed partial class DropshipSystem
{
    [Dependency] private IAdminManager _crashAdmins = default!;
    [Dependency] private AccessReaderSystem _crashAccess = default!;

    public bool StartCrashRoute(EntityUid ship, EntityUid surface)
    {
        if (!HasComp<DropshipComponent>(ship) ||
            CrashNavigationComputer(ship) is not { } console)
            return false;

        var surfaceMap = Transform(surface).MapUid;
        var candidates = new List<EntityUid>();
        var query = EntityQueryEnumerator<DropshipDestinationComponent, TransformComponent>();
        while (query.MoveNext(out var pad, out var destination, out var transform))
        {
            if (transform.MapUid != surfaceMap || destination.Ship != null ||
                destination.Destinationtype != DropshipDestinationComponent.DestinationType.Dropship ||
                (!string.IsNullOrEmpty(destination.FactionController) &&
                 !string.Equals(destination.FactionController, "govfor", StringComparison.OrdinalIgnoreCase)) ||
                !CanLandAt(console, pad) || HasComp<EphemeralDropshipDestinationComponent>(pad))
                continue;
            candidates.Add(pad);
        }

        if (candidates.Count == 0)
            return false;

        // Anyone aboard may fly her out: the pilots may not survive the landing.
        if (TryComp(console, out AccessReaderComponent? access))
            _crashAccess.SetActive((console.Owner, access), false);

        // Return to the original isolated map after the mission, using its ground level.
        var crash = EnsureComp<CrashOmahaComponent>(ship);
        var origin = _multiDeck.GetGroundCoordinates(ship);
        var originMap = _transform.ToMapCoordinates(origin);
        var returnPad = Spawn(null, new MapCoordinates(originMap.Position, originMap.MapId));
        EnsureComp<DropshipDestinationComponent>(returnPad);
        SetFactionController(returnPad, "govfor");
        crash.EvacDestination = returnPad;
        crash.ArrivalAt = _timing.CurTime + TimeSpan.FromSeconds(NuclearRules.CrashArrivalSeconds);
        crash.EvacUnlockAt = _timing.CurTime + TimeSpan.FromSeconds(NuclearRules.CrashEvacUnlockSeconds);

        var destinationId = _crashRandom.Pick(candidates);
        crash.LandingDestination = destinationId;
        if (TryComp<FTLComponent>(ship, out var ftl) && ftl.State is FTLState.Cooldown or FTLState.Available)
            RemComp<FTLComponent>(ship);

        if (!FlyTo(console, destinationId, null, startupTime: 5f,
                hyperspaceTime: NuclearRules.CrashArrivalSeconds - 5f, fleetTransfer: true))
        {
            QueueDel(returnPad);
            RemComp<CrashOmahaComponent>(ship);
            return false;
        }
        return true;
    }

    private Entity<DropshipNavigationComputerComponent>? CrashNavigationComputer(EntityUid ship)
    {
        var children = Transform(ship).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (TryComp<DropshipNavigationComputerComponent>(child, out var comp))
                return (child, comp);
        }
        return null;
    }

    private bool CrashEvacAvailable(EntityUid ship, CrashOmahaComponent crash) =>
        crash.Landed && !crash.Evacuating && !crash.Evacuated &&
        crash.EvacDestination is { } destination && !TerminatingOrDeleted(destination) &&
        _timing.CurTime >= crash.EvacUnlockAt &&
        (!TryComp<FTLComponent>(ship, out var ftl) || ftl.State is FTLState.Cooldown or FTLState.Available);

    private bool IsCrashArrivalFlight(Entity<DropshipComponent> ship, CrashOmahaComponent crash, FTLComponent ftl) =>
        !crash.Landed && !crash.Evacuating && crash.LandingDestination != null &&
        ship.Comp.Destination == crash.LandingDestination &&
        ftl.State is FTLState.Starting or FTLState.Travelling or FTLState.Arriving;

    private void OnCrashReduceArrival(Entity<DropshipNavigationComputerComponent> console, ref CrashReduceArrivalMsg args)
    {
        if (!TryComp<ActorComponent>(args.Actor, out var actor) ||
            !_crashAdmins.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin) ||
            !TryGetGridDropship(console, out var ship) ||
            !TryComp<CrashOmahaComponent>(ship, out var crash) ||
            !TryComp<FTLComponent>(ship, out var ftl) || !IsCrashArrivalFlight(ship, crash, ftl) ||
            crash.ArrivalAt <= _timing.CurTime)
            return;

        var deadline = crash.ArrivalAt - TimeSpan.FromSeconds(NuclearRules.AdminMinuteSeconds);
        crash.ArrivalAt = deadline < _timing.CurTime ? _timing.CurTime : deadline;
        crash.ArrivalAccelerated = true;
        ApplyCrashArrivalDeadline(ship, crash, ftl);
        RefreshUI();

        var remaining = (crash.ArrivalAt - _timing.CurTime).TotalSeconds;
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(args.Actor):player} shortened {ToPrettyString(ship):dropship} Crash arrival to {remaining:F1} seconds");
    }

    private void ApplyCrashArrivalDeadline(Entity<DropshipComponent> ship, CrashOmahaComponent crash, FTLComponent ftl)
    {
        if (!IsCrashArrivalFlight(ship, crash, ftl))
            return;

        // Preserve the FTL transitions, including on a deadline that expires during startup or approach.
        var phaseEnd = crash.ArrivalAt;
        if (ftl.State != FTLState.Arriving)
            phaseEnd -= TimeSpan.FromSeconds(_shuttle.DefaultArrivalTime);

        if (phaseEnd < _timing.CurTime)
            phaseEnd = _timing.CurTime;
        if (phaseEnd < ftl.StateTime.End)
            ftl.StateTime.End = phaseEnd;

        if (ftl.State == FTLState.Starting)
        {
            var travelSeconds = (float) (crash.ArrivalAt - ftl.StateTime.End).TotalSeconds;
            ftl.TravelTime = Math.Min(ftl.TravelTime, Math.Max(_shuttle.DefaultArrivalTime, travelSeconds));
        }

        Dirty(ship, ftl);
    }

    private void OnCrashEvacuate(Entity<DropshipNavigationComputerComponent> console, ref CrashEvacuateMsg args)
    {
        if (!TryGetGridDropship(console, out var ship) ||
            !TryComp<CrashOmahaComponent>(ship, out var crash) ||
            !CrashEvacAvailable(ship, crash) || !CanUseNavigation(console, args.Actor) ||
            HasComp<XenoComponent>(args.Actor) || crash.EvacDestination is not { } destination)
            return;

        if (TryComp<FTLComponent>(ship, out var ftl) && ftl.State is FTLState.Cooldown or FTLState.Available)
            RemComp<FTLComponent>(ship);

        StartLaunchAlarm(ship, console);
        if (FlyTo(console, destination, null, startupTime: 5f,
                hyperspaceTime: NuclearRules.CrashEvacSeconds - 5f, fleetTransfer: true))
            crash.Evacuating = true;
        else
            TryStopLaunchAlarm(ship, console.Comp);
        RefreshUI();
    }

    private void OnCrashFlightCompleted(Entity<DropshipComponent> ship)
    {
        if (!TryComp<CrashOmahaComponent>(ship, out var crash))
            return;
        if (crash.Evacuating && ship.Comp.Destination == crash.EvacDestination)
            crash.Evacuated = true;
        else if (!crash.Landed && !crash.Evacuating && ship.Comp.Destination == crash.LandingDestination)
        {
            crash.Landed = true;
            crash.RampOpenAt = _timing.CurTime + TimeSpan.FromSeconds(5);
        }
    }

    public void RefreshCrashUi(EntityUid ship)
    {
        if (TryComp<CrashOmahaComponent>(ship, out var crash) && crash.RampOpenAt is { } openAt &&
            _timing.CurTime >= openAt && !crash.Evacuating)
        {
            _omahaMohawk.SetRampDeployed(ship, true);
            crash.RampOpenAt = null;
        }
        if (CrashNavigationComputer(ship) is { } console)
            RefreshUI(console);
    }

    private bool RefreshCrashFlightUI(Entity<DropshipNavigationComputerComponent> console, EntityUid ship)
    {
        if (!TryComp<CrashOmahaComponent>(ship, out var crash))
            return false;
        var canShortenArrival = crash.ArrivalAt > _timing.CurTime &&
            TryComp<DropshipComponent>(ship, out var dropship) && TryComp<FTLComponent>(ship, out var ftl) &&
            IsCrashArrivalFlight((ship, dropship), crash, ftl);
        _ui.SetUiState(console.Owner, DropshipNavigationUiKey.Key,
            new CrashNavigationBuiState(crash.ArrivalAt, crash.Landed,
                crash.Evacuating, CrashEvacAvailable(ship, crash), canShortenArrival));
        return true;
    }
}
