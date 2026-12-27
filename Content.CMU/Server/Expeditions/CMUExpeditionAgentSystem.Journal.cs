using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server.GameTicking;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.Stunnable;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.Expeditions;

public sealed partial class CMUExpeditionAgentSystem
{
    [Dependency] private GameTicker _ticker = default!;
    private static readonly ResPath JournalDirectory = new("/cmu-expedition-diagnostics");
    private static readonly JsonSerializerOptions JournalOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
    private readonly StringBuilder _journal = new();
    private int _journalRound = -1;
    private int _prunedRound = -1;
    private TimeSpan _nextJournalFlush;
    private TimeSpan _nextJournalWarning;
    private TimeSpan _retryJournalAfter;

    private void InitializeJournal()
    {
        SubscribeLocalEvent<GameRunLevelChangedEvent>(ev =>
        {
            if (ev.New != GameRunLevel.PostRound)
                return;
            var agents = EntityQueryEnumerator<CMUExpeditionAgentComponent>();
            while (agents.MoveNext(out var uid, out var agent))
                if (agent.JournalPosition != null && !HasComp<ActorComponent>(uid))
                    RecordAgent(uid, agent, "round-end", agent.DecisionReason);
            FlushJournal();
        });
    }

    // Sample outside the think budget. A deferred brain or a knocked-down body
    // may not reach Think at all, which is itself useful evidence of a stall.
    private void SampleAgent(EntityUid uid, CMUExpeditionAgentComponent agent, TimeSpan now, bool down)
    {
        agent.NextJournalCheck = now + TimeSpan.FromSeconds(0.5);
        var position = _transform.GetMapCoordinates(uid);
        var first = agent.JournalPosition == null;
        if (agent.JournalPosition is not { } previous || previous.MapId != position.MapId ||
            Vector2.DistanceSquared(previous.Position, position.Position) >= 0.25f * 0.25f)
        {
            agent.JournalPosition = position;
            agent.JournalStillSince = now;
        }
        var moving = agent.AssaultDestination != null && !agent.AssaultObjectiveSecured ||
            agent.OrderedDestination != null || agent.CoverDestination != null ||
            agent.DodgePoint != null || HasComp<NPCSteeringComponent>(uid);
        if (!moving && !down || down != agent.JournalDown)
            agent.JournalStillSince = now;
        var stalled = moving && !down && now - agent.JournalStillSince >= TimeSpan.FromSeconds(3);
        var change = down != agent.JournalDown ? down ? "down" : "stood" :
            first ? "start" : stalled != agent.JournalStalled ? stalled ? "stationary" : "stationary-end" : null;
        agent.JournalDown = down;
        agent.JournalStalled = stalled;
        if (change == null && now < agent.NextJournalSample)
            return;

        var reason = down ? HasComp<VehicleRunoverComponent>(uid) ? "runover" :
            HasComp<StunnedComponent>(uid) ? "stunned" : "knocked-down" :
            agent.OrderBlocked ? "route-blocked" : agent.DecisionReason;
        RecordAgent(uid, agent, change ?? "sample", reason);
        agent.NextJournalSample = now + TimeSpan.FromSeconds(stalled || down ? 5 : moving || agent.Target != null ? 10 : 30);
    }

    private void RecordVehicleChange(EntityUid uid, CMUExpeditionAgentComponent agent)
    {
        var current = agent.DecisionOwner is "vehicle-evasion" or "disembark" ? agent.DecisionReason : null;
        if (current == agent.JournalVehicleDecision)
            return;
        agent.JournalVehicleDecision = current;
        RecordAgent(uid, agent, "vehicle", current ?? "resumed");
    }

    private void RecordAgent(EntityUid uid, CMUExpeditionAgentComponent agent, string kind, string reason,
        string? command = null, EntityCoordinates? clicked = null)
    {
        if (!TryComp(uid, out MetaDataComponent? meta) || !TryComp(uid, out TransformComponent? transform))
            return;
        var now = _timing.CurTime;
        var round = _ticker.RoundId;
        if (_journalRound != round)
        {
            FlushJournal();
            // A failed write must never attach a previous round's records to a new file.
            _journal.Clear();
            _journalRound = round;
        }
        if (_journal.Length >= 1024 * 1024)
            return; // Bound the queue during prolonged storage failures.
        var position = _transform.GetMapCoordinates(uid, transform);
        TryComp<NPCSteeringComponent>(uid, out var steering);
        TryComp<VehicleRunoverComponent>(uid, out var runover);
        var snapshot = agent.LastLivingDiagnostics;
        var history = kind is "stationary" or "stop" or "round-end" || agent.JournalStalled;
        // Only gameplay identifiers and decision codes. Never archive player names,
        // chat, arbitrary item names, account IDs or the panel's localized prose.
        var entry = new
        {
            round, utc = DateTime.UtcNow, seconds = Math.Round(now.TotalSeconds, 2),
            actor = meta.NetEntity.Id, role = meta.EntityPrototype?.ID, squad = agent.Squad,
            kind, reason, command, clicked = Point(clicked),
            map = (int) position.MapId, x = MathF.Round(position.X, 2), y = MathF.Round(position.Y, 2),
            still = agent.JournalPosition == null ? 0 : Math.Round((now - agent.JournalStillSince).TotalSeconds, 1),
            state = agent.State.ToString(), owner = agent.DecisionOwner, decision = agent.DecisionReason,
            phase = agent.SquadPhase, pressure = agent.SquadPhaseReason, duty = agent.Duty.ToString(),
            assault = agent.AssaultDecision, secured = agent.AssaultObjectiveSecured,
            goal = Point(agent.AssaultDestination ?? agent.OrderedDestination), bound = Point(agent.AssaultBoundDestination),
            waypoint = Point(steering?.Coordinates), steering = steering?.Status.ToString(),
            blocked = agent.OrderBlocked, failures = agent.OrderFailures, route = agent.OrderRoute.Count + agent.Route.Count,
            traffic = agent.TrafficDecision, door = agent.DoorDecision, vault = agent.VaultDecision,
            hatch = Id(agent.AssaultHatch), vehicle = Id(runover?.Vehicle ?? agent.DodgeVehicle ?? agent.AssaultTransport),
            target = Id(agent.Target), fire = agent.LastFireCheck, rockets = agent.RocketDecision,
            rocketsFired = agent.RocketsFired, weapon = agent.WeaponDecision, ammo = snapshot?.Ammo,
            burstShots = agent.ShotsFired, damage = agent.LastDamage,
            lastShot = agent.LastShotAt > TimeSpan.Zero ? Math.Round(agent.LastShotAt.TotalSeconds, 2) : (double?) null,
            stunned = HasComp<StunnedComponent>(uid), knockedDown = HasComp<KnockedDownComponent>(uid),
            orderWait = agent.OrderBlockedSince is { } since ? Math.Round((now - since).TotalSeconds, 2) : (double?) null,
            utility = agent.Action?.ToString(), medical = snapshot?.MedicalDecision, corner = agent.CornerDecision,
            thinkAge = snapshot == null ? (double?) null : Math.Round((now - snapshot.Value.At).TotalSeconds, 2),
            history = history ? agent.DecisionHistory.ToArray() : null,
        };
        _journal.AppendLine(JsonSerializer.Serialize(entry, JournalOptions));
        if (_journal.Length >= 128 * 1024 && now >= _retryJournalAfter)
            FlushJournal();

        int? Id(EntityUid? entity) => entity is { } body && TryComp(body, out MetaDataComponent? data)
            ? data.NetEntity.Id : null;

        object? Point(EntityCoordinates? point)
        {
            if (point is not { } p || !p.IsValid(EntityManager))
                return null;
            var coords = _transform.ToMapCoordinates(p);
            return new { map = (int) coords.MapId, x = MathF.Round(coords.X, 2), y = MathF.Round(coords.Y, 2) };
        }
    }

    private void FlushJournalIfDue()
    {
        if (_journal.Length > 0 && _timing.CurTime >= _nextJournalFlush && _timing.CurTime >= _retryJournalAfter)
            FlushJournal();
    }

    private void FlushJournal()
    {
        if (_journal.Length == 0)
            return;
        var now = _timing.CurTime;
        _nextJournalFlush = now + TimeSpan.FromSeconds(3);
        try
        {
            var data = _resources.UserData;
            data.CreateDir(JournalDirectory);
            data.AppendAllText(JournalDirectory / $"round-{_journalRound}.jsonl", _journal.ToString());
            _journal.Clear();
            _retryJournalAfter = TimeSpan.Zero;
            if (_prunedRound == _journalRound)
                return;
            _prunedRound = _journalRound;
            var old = new List<int>();
            foreach (var file in data.DirectoryEntries(JournalDirectory))
            {
                if (file.StartsWith("round-", StringComparison.Ordinal) && file.EndsWith(".jsonl", StringComparison.Ordinal) &&
                    file.Length > 12 && int.TryParse(file.AsSpan(6, file.Length - 12), out var id) &&
                    id >= 0 && id != _journalRound && file == $"round-{id}.jsonl")
                    old.Add(id);
            }
            foreach (var id in old.OrderDescending().Skip(29))
                data.Delete(JournalDirectory / $"round-{id}.jsonl");
        }
        catch (Exception e)
        {
            _retryJournalAfter = now + TimeSpan.FromSeconds(5);
            if (now >= _nextJournalWarning)
            {
                Log.Warning($"Expedition diagnostic archive for round {_journalRound} failed: {e.Message}");
                _nextJournalWarning = now + TimeSpan.FromMinutes(1);
            }
        }
    }
}
