using Content.Server.CMU14.Eord;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Shared._RMC14.Marines;
using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.Round.Roles;
using Content.Shared.GameTicking;
using Content.Shared.Gibbing;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.ForceOnForce;

/// <summary>Tracks death on the account, so ghosting or reconnecting cannot reset the wait.</summary>
public sealed partial class ForceOnForceRespawnSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly Dictionary<NetUserId, TimeSpan> _deaths = new();
    private readonly HashSet<NetUserId> _spawned = new();
    private readonly Dictionary<NetUserId, RoundJobSide> _sides = new();
    public TimeSpan RespawnDelay => TimeSpan.FromMinutes(_config.GetCVar(AU14CCVars.RespawnMinutes));

    public override void Initialize()
    {
        SubscribeLocalEvent<MindContainerComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MindContainerComponent, BeingGibbedEvent>(OnBeingGibbed);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnGetDisallowedJobs);
    }

    private void OnBeingGibbed(Entity<MindContainerComponent> ent, ref BeingGibbedEvent args)
    {
        // Gibbing can delete a living body without a MobStateChangedEvent. Keep an
        // existing death time when a corpse is gibbed so its wait does not restart.
        if (!HasComp<CMUEordFighterComponent>(ent) && TryComp<MindComponent>(ent.Comp.Mind, out var mind) && mind.UserId is { } player)
            _deaths.TryAdd(player, _timing.CurTime);
    }

    private void OnMobStateChanged(Entity<MindContainerComponent> ent, ref MobStateChangedEvent args)
    {
        // Dying in the deathmatch says nothing about the round.
        if (HasComp<CMUEordFighterComponent>(ent) ||
            !TryComp<MindComponent>(ent.Comp.Mind, out var mind) || mind.UserId is not { } player)
            return;

        if (args.NewMobState == MobState.Dead)
            _deaths[player] = _timing.CurTime;
        else if (args.OldMobState == MobState.Dead)
            _deaths.Remove(player);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _deaths.Clear();
        _spawned.Clear();
        _sides.Clear();
    }

    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        if (args.Player is { } player)
        {
            _deaths.Remove(player.UserId);
            _spawned.Add(player.UserId);
            if (IsForceOnForce && TryComp<MarineComponent>(args.Mob, out var marine))
            {
                var side = marine.Faction?.ToLowerInvariant() switch
                {
                    "govfor" => RoundJobSide.Govfor,
                    "opfor" => RoundJobSide.Opfor,
                    _ => RoundJobSide.None,
                };
                if (side != RoundJobSide.None)
                    _sides.TryAdd(player.UserId, side);
            }
        }
    }

    private bool IsForceOnForce => string.Equals(_ticker.CurrentPreset?.ID ?? _ticker.Preset?.ID,
        "ForceOnForce", StringComparison.OrdinalIgnoreCase);

    public bool CanJoinSide(NetUserId player, RoundJobSide side) =>
        !IsForceOnForce || !_sides.TryGetValue(player, out var original) || original == side;

    public bool HasLockedSide(NetUserId player) => IsForceOnForce && _sides.ContainsKey(player);

    private void OnGetDisallowedJobs(ref GetDisallowedJobsEvent args)
    {
        if (!HasLockedSide(args.Player.UserId))
            return;

        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            if (!CanJoinSide(args.Player.UserId, job.RoundSide))
                args.Jobs.Add(job.ID);
        }
    }

    public TimeSpan Remaining(NetUserId player)
    {
        return _deaths.TryGetValue(player, out var death)
            ? TimeSpan.FromSeconds(Math.Max(0, (death + RespawnDelay - _timing.CurTime).TotalSeconds))
            : TimeSpan.Zero;
    }

    /// <summary>Why a player who died may not join again yet, or null when nothing holds them back.</summary>
    public string? BlockedReason(NetUserId player)
    {
        if (!HasDied(player))
            return null;

        if (!_config.GetCVar(AU14CCVars.RespawnEnabled))
            return Loc.GetString("cmu-respawn-disabled");

        var remaining = Remaining(player);
        return remaining > TimeSpan.Zero
            ? Loc.GetString("cmu-respawn-wait",
                ("seconds", (int) Math.Ceiling(remaining.TotalSeconds)),
                ("minutes", _config.GetCVar(AU14CCVars.RespawnMinutes)))
            : null;
    }

    /// <summary>Lets a player an admin respawned join at once. Their Force on Force side stays locked.</summary>
    public void ClearDeath(NetUserId player)
    {
        _deaths.Remove(player);
        _spawned.Remove(player);
    }

    public bool HasDied(NetUserId player) => _deaths.ContainsKey(player);
    public bool HasSpawned(NetUserId player) => _spawned.Contains(player);
}
