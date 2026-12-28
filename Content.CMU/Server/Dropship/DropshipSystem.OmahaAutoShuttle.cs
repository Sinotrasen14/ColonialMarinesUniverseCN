using Content.Server.CMU14.Dropship;
using Content.Server.CMU14.Dropship.MultiDeck;
using Content.Server.Shuttles.Components;
using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Dropship;
using Content.Shared.CMU14.Dropship.TacticalLand;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Round;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;

namespace Content.Server._RMC14.Dropship;

public sealed partial class DropshipSystem
{
    [Dependency] private MohawkSystem _omahaMohawk = default!;
    [Dependency] private CMUDropshipBeaconRadioSystem _omahaRadio = default!;

    private static readonly TimeSpan OmahaWarningTime = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OmahaRetryTime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OmahaRampDelay = TimeSpan.FromSeconds(5);

    private bool IsOmahaAutoShuttleRound => NuclearRules.IsNuclearWar(_gameTicker.CurrentPreset?.ID);

    private bool TryGetOmahaAutoShuttle(EntityUid console, out Entity<DropshipComponent> ship,
        out OmahaAutoShuttleComponent cycle)
    {
        cycle = default!;
        if (!TryGetGridDropship(console, out ship) || !IsOmahaAutoShuttleRound ||
            !TryComp<OmahaAutoShuttleComponent>(ship, out var component))
            return false;

        if (TryComp<WhitelistedShuttleComponent>(console, out var whitelist) &&
            !string.Equals(whitelist.Faction, "govfor", StringComparison.OrdinalIgnoreCase))
            return false;

        cycle = component;
        return true;
    }

    private void OnOmahaAutoShuttleToggle(Entity<DropshipNavigationComputerComponent> console,
        ref OmahaAutoShuttleToggleMsg args)
    {
        if (!TryGetOmahaAutoShuttle(console, out var ship, out var cycle) ||
            !CanUseNavigation(console, args.Actor))
            return;

        if (!args.Enabled)
        {
            DisableOmahaAutoShuttle(ship, cycle);
            RefreshUI(console);
            return;
        }

        if (cycle.Enabled || ship.Comp.Crashed || console.Comp.LockedOutUntil > _timing.CurTime ||
            FindOmahaPrimary(console) == null)
            return;

        cycle.Enabled = true;
        cycle.Console = console;
        RefreshUI(console);
    }

    private void OnOmahaAutoShuttleDelay(Entity<DropshipNavigationComputerComponent> console,
        ref OmahaAutoShuttleDelayMsg args)
    {
        if (args.Seconds is not (10 or 30 or 60) ||
            !TryGetOmahaAutoShuttle(console, out var ship, out var cycle) ||
            !CanUseNavigation(console, args.Actor) || cycle.DelaySeconds == args.Seconds)
            return;

        cycle.DelaySeconds = args.Seconds;
        // Preserve a one-minute blocked-pad retry and any flight already committed.
        if (cycle.Enabled && cycle.DepartureAt != null && !cycle.Retrying && !cycle.Committed)
        {
            StopOmahaWarning(ship, cycle);
            ScheduleOmahaDeparture(cycle, _timing.CurTime, TimeSpan.FromSeconds(cycle.DelaySeconds), false);
        }
        RefreshUI(console);
    }

    private EntityUid? FindOmahaPrimary(EntityUid console)
    {
        EntityUid? global = null;
        var query = EntityQueryEnumerator<PrimaryLandingZoneComponent, DropshipDestinationComponent>();
        while (query.MoveNext(out var uid, out _, out var destination))
        {
            if (!destination.CanBePrimary || !CanUseOmahaPad(console, uid, destination))
                continue;

            if (IsPrimaryForFaction(uid, "govfor"))
                return uid;
            if (IsPrimaryForFaction(uid, null))
                global = uid;
        }
        return global;
    }

    private bool CanUseOmahaPad(EntityUid console, EntityUid uid, DropshipDestinationComponent destination)
    {
        return !TerminatingOrDeleted(uid) &&
               destination.Destinationtype == DropshipDestinationComponent.DestinationType.Dropship &&
               !HasComp<EphemeralDropshipDestinationComponent>(uid) &&
               !IsRecallOnlyDestination(uid) &&
               !IsForeignDestination(console, destination) &&
               CanLandAt(console, uid);
    }

    private bool IsOmahaPadFree(EntityUid ship, EntityUid console, EntityUid uid)
    {
        if (!TryComp<DropshipDestinationComponent>(uid, out var destination) ||
            !CanUseOmahaPad(console, uid, destination) ||
            destination.Ship is { } occupant && !TerminatingOrDeleted(occupant))
            return false;

        var coordinates = _transform.GetMoverCoordinates(uid, Transform(uid));
        coordinates = _multiDeck.GetLandingOrigin(ship, coordinates, uid);
        return _multiDeck.IsLandingClear(ship, coordinates, _transform.GetWorldRotation(uid));
    }

    private EntityUid? FindOmahaNextPad(Entity<DropshipComponent> ship, EntityUid console, EntityUid primary)
    {
        if (ship.Comp.Destination != primary)
            return IsOmahaPadFree(ship, console, primary) ? primary : null;

        // The platoon spawner creates CMDropshipDestinationHome from the two normal
        // ship hangar markers. Hospital and third-party pads have different prototypes.
        var query = EntityQueryEnumerator<DropshipDestinationComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var destination, out var metadata))
        {
            if (metadata.EntityPrototype?.ID != "CMDropshipDestinationHome" ||
                !string.Equals(destination.FactionController, "govfor", StringComparison.OrdinalIgnoreCase) ||
                !IsOmahaPadFree(ship, console, uid))
                continue;
            return uid;
        }
        return null;
    }

    private void ScheduleOmahaDeparture(OmahaAutoShuttleComponent cycle, TimeSpan now, TimeSpan delay, bool retry)
    {
        cycle.CountdownStart = now;
        cycle.DepartureAt = now + delay;
        cycle.Retrying = retry;
    }

    private void ClearOmahaCountdown(OmahaAutoShuttleComponent cycle)
    {
        cycle.CountdownStart = null;
        cycle.DepartureAt = null;
        cycle.Retrying = false;
    }

    private void StopOmahaWarning(Entity<DropshipComponent> ship, OmahaAutoShuttleComponent cycle)
    {
        if (!cycle.WarningIssued)
            return;

        cycle.WarningIssued = false;
        if (cycle.Console is { } console && TryComp<DropshipNavigationComputerComponent>(console, out var computer))
            TryStopLaunchAlarm((console, computer));
        else
            TryStopLaunchAlarm(ship);
    }

    private void DisableOmahaAutoShuttle(Entity<DropshipComponent> ship, OmahaAutoShuttleComponent cycle)
    {
        StopOmahaWarning(ship, cycle);
        ClearOmahaCountdown(cycle);
        cycle.Enabled = false;
        cycle.Committed = false;
        cycle.OpenRampAt = null;
        cycle.Console = null;
    }

    private void RetryOmahaDeparture(Entity<DropshipComponent> ship, OmahaAutoShuttleComponent cycle,
        Entity<DropshipNavigationComputerComponent> console, TimeSpan now)
    {
        StopOmahaWarning(ship, cycle);
        cycle.Committed = false;
        // The next availability check is one minute from this failure; the ten-second
        // pre-departure warning still runs in full if the pad has become available.
        ScheduleOmahaDeparture(cycle, now, OmahaRetryTime + OmahaWarningTime, true);
        RefreshUI(console);
    }

    private void UpdateOmahaAutoShuttles(TimeSpan now)
    {
        var query = EntityQueryEnumerator<OmahaAutoShuttleComponent, DropshipComponent>();
        while (query.MoveNext(out var uid, out var cycle, out var dropship))
        {
            if (!cycle.Enabled)
                continue;

            var ship = (uid, dropship);
            if (cycle.Console is not { } consoleUid ||
                !TryComp<DropshipNavigationComputerComponent>(consoleUid, out var nav) ||
                !TryGetOmahaAutoShuttle(consoleUid, out var resolved, out _) ||
                resolved.Owner != uid || dropship.Crashed || nav.LockedOutUntil > now)
            {
                DisableOmahaAutoShuttle(ship, cycle);
                continue;
            }

            Entity<DropshipNavigationComputerComponent> console = (consoleUid, nav);
            if (FindOmahaPrimary(consoleUid) is not { } primary)
            {
                DisableOmahaAutoShuttle(ship, cycle);
                RefreshUI(console);
                continue;
            }

            if (cycle.OpenRampAt is { } openAt && now >= openAt)
            {
                cycle.OpenRampAt = null;
                _omahaMohawk.SetRampDeployed(uid, true);
                RefreshUI(console);
            }

            if (HasComp<FTLComponent>(uid) || HasComp<DropshipTacticalHoverComponent>(uid) ||
                HasComp<DropshipTacticalLandSessionComponent>(consoleUid))
            {
                if (!cycle.Committed && cycle.DepartureAt != null)
                {
                    StopOmahaWarning(ship, cycle);
                    ClearOmahaCountdown(cycle);
                    RefreshUI(console);
                }
                continue;
            }

            // A refused/aborted FTL startup must release the alarm and try again later.
            if (cycle.Committed)
            {
                RetryOmahaDeparture(ship, cycle, console, now);
                continue;
            }

            if (!IsExemptFromInitialDelay(consoleUid) && _gameTicker.RoundDuration() < GetInitialDelay(consoleUid))
                continue;

            if (cycle.DepartureAt == null)
            {
                ScheduleOmahaDeparture(cycle, now, TimeSpan.FromSeconds(cycle.DelaySeconds), false);
                RefreshUI(console);
            }

            var remaining = cycle.DepartureAt!.Value - now;
            if (remaining > OmahaWarningTime)
                continue;

            if (!cycle.WarningIssued)
            {
                // Don't announce a takeoff when neither destination is available.
                if (FindOmahaNextPad(ship, consoleUid, primary) == null)
                {
                    RetryOmahaDeparture(ship, cycle, console, now);
                    continue;
                }
                cycle.WarningIssued = true;
                // A delayed simulation tick must not shorten the occupants' warning.
                cycle.DepartureAt = now + OmahaWarningTime;
                remaining = OmahaWarningTime;
                if (cycle.Retrying)
                {
                    cycle.Retrying = false;
                    cycle.CountdownStart = now;
                }
                StartLaunchAlarm(ship, console);
                _omahaRadio.SendClear(uid, Loc.GetString("cmu-omaha-auto-departure-radio"), "radioGovforCommand", "govfor");
                RefreshUI(console);
            }

            // Start the normal FTL warmup during the ten-second announcement window,
            // so its actual departure occurs at the displayed deadline.
            var startup = Math.Clamp(_shuttle.DefaultStartupTime, 0f, (float) OmahaWarningTime.TotalSeconds);
            if (remaining.TotalSeconds > startup)
                continue;

            var target = FindOmahaNextPad(ship, consoleUid, primary);
            cycle.Committed = true;
            if (target == null || !FlyTo(console, target.Value, null, startupTime: Math.Max(0f, (float) remaining.TotalSeconds)))
                RetryOmahaDeparture(ship, cycle, console, now);
        }
    }

    private void OnOmahaAutoShuttleDeparted(Entity<DropshipComponent> ship)
    {
        if (!TryComp<OmahaAutoShuttleComponent>(ship, out var cycle) || !cycle.Enabled)
            return;
        StopOmahaWarning(ship, cycle);
        ClearOmahaCountdown(cycle);
        cycle.Committed = false;
        cycle.OpenRampAt = null;
    }

    private void OnOmahaAutoShuttleLanded(Entity<DropshipComponent> ship)
    {
        if (IsOmahaAutoShuttleRound && TryComp<OmahaAutoShuttleComponent>(ship, out var cycle) && cycle.Enabled)
            cycle.OpenRampAt = _timing.CurTime + OmahaRampDelay;
    }

    private OmahaAutoShuttleUiState? GetOmahaAutoShuttleState(EntityUid console)
    {
        if (!TryGetOmahaAutoShuttle(console, out var ship, out var cycle))
            return null;

        var start = cycle.CountdownStart;
        var departure = cycle.DepartureAt;
        if (cycle.Enabled && departure == null &&
            TryComp<FTLComponent>(ship, out var flight) && flight.State == FTLState.Cooldown)
        {
            start = flight.StateTime.End;
            departure = start + TimeSpan.FromSeconds(cycle.DelaySeconds);
        }
        return new OmahaAutoShuttleUiState(cycle.Enabled, FindOmahaPrimary(console) != null, cycle.DelaySeconds,
            start, departure, cycle.Retrying);
    }
}
