using System.Linq;
using System.Numerics;
using Content.Server.CMU14.Round.GunGame;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.Station.Systems;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Thunderdome;
using Content.Shared.CMU14.Eord;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Eord;

/// <summary>Runs the deathmatch.</summary>
public sealed partial class CMUEordRuleSystem : GameRuleSystem<CMUEordRuleComponent>
{
    [Dependency] private CMUZLevelsSystem _zLevels = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly EntProtoId Rule = "CMUEordRule";

    /// <summary>How many places are compared to appear far from the others.</summary>
    private const int SpawnCandidates = 24;

    /// <summary>How many drafted players get a body each tick, so that a full server does not freeze.</summary>
    private const int DraftsPerTick = 2;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUEordJoinRequest>(OnJoinRequest);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt);
    }

    /// <summary>Whoever was drafted out of a body that is not dead goes back to it. Ghosting would leave it for good.</summary>
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || !HasComp<CMUEordFighterComponent>(args.Mind.VisitingEntity) ||
            args.Mind.OwnedEntity is not { } original || TerminatingOrDeleted(original) || _mobState.IsDead(original) ||
            !TryComp(args.Mind.VisitingEntity, out VisitingMindComponent? visiting) || visiting.MindId is not { } mind)
            return;

        _mind.UnVisit(mind, args.Mind);
        args.Handled = true;
        args.Result = true;
    }

    /// <summary>
    /// Sends everyone who is in the game to the arena, except admin ghosts. The living leave their body standing where
    /// it is and return to it when they ghost or the deathmatch is turned off.
    /// </summary>
    /// <returns>How many are sent, or null if the deathmatch is not open.</returns>
    public int? DraftEveryone()
    {
        if (!TryGetOpen(out var rule) || !PrepareArena(rule))
            return null;

        rule.Comp.Drafted.Clear();
        foreach (var session in _players.Sessions)
        {
            if (CanDraft(session))
                rule.Comp.Drafted.Enqueue(session.UserId);
        }

        return rule.Comp.Drafted.Count;
    }

    private bool CanDraft(ICommonSession session)
    {
        return session.Status == SessionStatus.InGame && session.AttachedEntity is { } attached && !TerminatingOrDeleted(attached) &&
               !HasComp<CMUEordFighterComponent>(attached) &&
               MetaData(attached).EntityPrototype?.ID != GameTicker.AdminObserverPrototypeName.Id;
    }

    /// <summary>Catches up players who connected after the deathmatch opened.</summary>
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) && TryGetOpen(out _))
            RaiseNetworkEvent(new CMUEordStatusEvent(true), args.Player);
    }

    public override void Update(float frameTime)
    {
        // Turning it on is enough in any mode.
        if (Enabled() && !GameTicker.IsGameRuleAdded<CMUEordRuleComponent>())
            GameTicker.StartGameRule(Rule);

        base.Update(frameTime);
    }

    private bool Enabled()
    {
        return GameTicker.RunLevel is GameRunLevel.InRound or GameRunLevel.PostRound &&
               _config.GetCVar(CMUEordCCVars.Enabled);
    }

    private bool TryGetOpen(out Entity<CMUEordRuleComponent> open)
    {
        var rules = QueryActiveRules();
        while (rules.MoveNext(out var uid, out _, out var rule, out _))
        {
            if (!rule.Open)
                continue;

            open = (uid, rule);
            return true;
        }

        open = default;
        return false;
    }

    protected override void ActiveTick(EntityUid uid, CMUEordRuleComponent rule, GameRuleComponent gameRule, float frameTime)
    {
        var open = Enabled() && !rule.Failed;
        if (open != rule.Open)
        {
            rule.Open = open;
            RaiseNetworkEvent(new CMUEordStatusEvent(open));
        }

        foreach (var (user, fighter) in rule.Fighters)
        {
            UpdateFighter(rule, user, fighter);
        }

        if (!rule.Open)
            rule.Drafted.Clear();

        for (var i = 0; i < DraftsPerTick && rule.Drafted.TryDequeue(out var user); i++)
        {
            if (_players.TryGetSessionById(user, out var session) && CanDraft(session))
                Join(rule, session, drafted: true);
        }
    }

    protected override void Ended(EntityUid uid, CMUEordRuleComponent rule, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        // On a restart the rule is deleted without ending, and clients reset themselves.
        if (!rule.Open)
            return;

        rule.Open = false;
        RaiseNetworkEvent(new CMUEordStatusEvent(false));
    }

    private void UpdateFighter(CMUEordRuleComponent rule, NetUserId user, CMUEordFighter fighter)
    {
        if (!rule.Open)
        {
            // Turned off: everyone goes back to the round as a ghost.
            Remove(fighter.Body, fighter.Weapon);
            return;
        }

        var exists = !TerminatingOrDeleted(fighter.Body);
        var owned = exists && _mind.TryGetMind(user, out _, out var mind) && mind.CurrentEntity == fighter.Body;
        if (owned && _mobState.IsAlive(fighter.Body))
        {
            fighter.DownAt = null;
            return;
        }

        fighter.DownAt ??= Timing.CurTime;
        if (!exists && TerminatingOrDeleted(fighter.Weapon) || Timing.CurTime < fighter.DownAt + rule.RespawnDelay)
            return;

        // Whoever left the body for a ghost decides with the button when to come back.
        if (owned && _players.TryGetSessionById(user, out var session) &&
            session.AttachedEntity == fighter.Body)
        {
            SpawnFighter(rule, session, fighter);
            return;
        }

        Remove(fighter.Body, fighter.Weapon);
    }

    private void OnJoinRequest(CMUEordJoinRequest ev, EntitySessionEventArgs args)
    {
        if (TryGetOpen(out var rule))
            Join(rule, args.SenderSession);
    }

    /// <param name="drafted">Sent by an admin: nobody has to be a ghost or wait.</param>
    internal void Join(CMUEordRuleComponent rule, ICommonSession session, bool drafted = false)
    {
        if (!drafted && !HasComp<GhostComponent>(session.AttachedEntity))
            return;

        if (!rule.Fighters.TryGetValue(session.UserId, out var fighter))
            fighter = new CMUEordFighter();

        // Going back to a living fighter must not heal or rearm them.
        if (!TerminatingOrDeleted(fighter.Body) && _mobState.IsAlive(fighter.Body) &&
            _mind.TryGetMind(session.UserId, out _, out var mind) && mind.OwnedEntity == fighter.Body)
        {
            _mind.UnVisit(session);
            return;
        }

        if (!drafted && fighter.DownAt is { } down && Timing.CurTime < down + rule.RespawnDelay)
        {
            var left = (int) Math.Ceiling((down + rule.RespawnDelay - Timing.CurTime).TotalSeconds);
            ChatManager.DispatchServerMessage(session, Loc.GetString("cmu-eord-wait", ("seconds", left)));
            return;
        }

        if (!PrepareArena(rule))
        {
            ChatManager.DispatchServerMessage(session, Loc.GetString("cmu-eord-failed"));
            return;
        }

        SpawnFighter(rule, session, fighter);
        rule.Fighters[session.UserId] = fighter;
    }

    /// <summary>Loads the arena for the first player, so that rounds without a deathmatch don't pay for it.</summary>
    internal bool PrepareArena(CMUEordRuleComponent rule)
    {
        if (rule.Spawns.Count > 0)
            return true;

        if (rule.Failed)
            return false;

        try
        {
            var grids = GameTicker.LoadGameMap(_prototypes.Index(rule.Map), out _,
                DeserializationOptions.Default with { InitializeMaps = true });
            foreach (var grid in grids)
            {
                ExcludeFromRound(grid);
            }

            rule.Spawns = grids
                .Select(FindSpawns)
                .OrderByDescending(spawns => spawns.Count)
                .FirstOrDefault() ?? new List<EntityCoordinates>();
        }
        catch (Exception e)
        {
            Log.Error($"Could not load the end of round deathmatch arena {rule.Map}:\n{e}");
        }

        rule.Failed = rule.Spawns.Count == 0;
        return !rule.Failed;
    }

    /// <summary>Bioscans and the like ignore the arena, as they do the thunderdome.</summary>
    private void ExcludeFromRound(EntityUid grid)
    {
        if (Transform(grid).MapUid is not { } map)
            return;

        EnsureComp<ThunderdomeMapComponent>(map);
        if (!TryComp(map, out CMUZLevelMapComponent? level))
            return;

        foreach (var above in _zLevels.GetAllMapsAbove((map, level)))
        {
            EnsureComp<ThunderdomeMapComponent>(above);
        }
    }

    /// <summary>The largest stretch of floor that can be walked across, so nobody appears walled in.</summary>
    private List<EntityCoordinates> FindSpawns(EntityUid uid)
    {
        var best = new List<EntityCoordinates>();
        if (!TryComp(uid, out MapGridComponent? grid))
            return best;

        var floor = _maps.GetAllTiles(uid, grid)
            .Where(tile => !_turf.IsSpace(tile) && !_turf.IsTileBlocked(tile, CollisionGroup.MobMask))
            .Select(tile => tile.GridIndices)
            .ToHashSet();

        var reachable = new Queue<Vector2i>();
        while (floor.Count > 0)
        {
            var start = floor.First();
            floor.Remove(start);
            reachable.Enqueue(start);
            var spawns = new List<EntityCoordinates>();
            while (reachable.TryDequeue(out var index))
            {
                spawns.Add(_maps.GridTileToLocal(uid, grid, index));
                foreach (var direction in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
                {
                    if (floor.Remove(index + direction))
                        reachable.Enqueue(index + direction);
                }
            }

            if (spawns.Count > best.Count)
                best = spawns;
        }

        return best;
    }

    private EntityCoordinates PickSpawn(CMUEordRuleComponent rule, CMUEordFighter moving)
    {
        var others = rule.Fighters.Values
            .Where(other => other != moving && other.DownAt == null && !TerminatingOrDeleted(other.Body))
            .Select(other => _transform.GetWorldPosition(other.Body))
            .ToList();

        var best = RobustRandom.Pick(rule.Spawns);
        if (others.Count == 0)
            return best;

        var bestDistance = -1f;
        for (var i = 0; i < SpawnCandidates; i++)
        {
            var at = RobustRandom.Pick(rule.Spawns);
            var position = _transform.ToMapCoordinates(at).Position;
            var distance = others.Min(other => Vector2.DistanceSquared(other, position));
            if (distance <= bestDistance)
                continue;

            bestDistance = distance;
            best = at;
        }

        return best;
    }

    private void SpawnFighter(CMUEordRuleComponent rule, ICommonSession session, CMUEordFighter fighter)
    {
        var profile = GameTicker.GetPlayerProfile(session);
        // Everyone fights as a human, whatever the character is.
        if (profile.Species != HumanoidCharacterProfile.DefaultSpecies)
            profile = HumanoidCharacterProfile.RandomWithSpecies().WithName(profile.Name);

        var oldBody = fighter.Body;
        var oldWeapon = fighter.Weapon;
        (fighter.Body, fighter.Weapon) = SpawnBody(rule, PickSpawn(rule, fighter));
        fighter.DownAt = null;
        _spawning.ApplyCallInIdentity(fighter.Body, profile, null);

        var mind = _mind.GetMind(session.UserId) ?? _mind.CreateMind(session.UserId, profile.Name).Owner;
        MoveMind(mind, fighter.Body);
        Remove(oldBody, oldWeapon);
    }

    /// <summary>Those with a body in the round only visit the arena, so a medic can still bring them back.</summary>
    internal void MoveMind(EntityUid mind, EntityUid body)
    {
        if (Comp<MindComponent>(mind).OwnedEntity is { } original && !TerminatingOrDeleted(original) &&
            !HasComp<GhostComponent>(original) && !HasComp<CMUEordFighterComponent>(original))
        {
            _mind.UnVisit(mind);
            _mind.Visit(mind, body);
            return;
        }

        if (_roles.MindHasRole<ObserverRoleComponent>(mind))
            _roles.MindRemoveRole<ObserverRoleComponent>(mind);
        _mind.TransferTo(mind, body, ghostCheckOverride: true);
    }

    /// <summary>A human in a random outfit with a random firearm, or a hero.</summary>
    internal (EntityUid Body, EntityUid Weapon) SpawnBody(CMUEordRuleComponent rule, EntityCoordinates at)
    {
        // A hero whose player left the server must not keep everyone else from becoming one.
        var heroes = rule.Fighters.Count(other => other.Value.DownAt == null &&
                                                  HasComp<CMUEordHeroComponent>(other.Value.Body) &&
                                                  _players.TryGetSessionById(other.Key, out var player) &&
                                                  player.Status == SessionStatus.InGame);
        var preset = RobustRandom.Next(rule.Outfits.Count + (heroes < rule.MaxHeroes ? rule.Heroes.Count : 0));
        var hero = preset >= rule.Outfits.Count;
        var body = SpawnAtPosition(hero ? rule.Heroes[preset - rule.Outfits.Count] : rule.Body, at);
        // Marines are counted to scale the round's supplies.
        RemComp<MarineComponent>(body);
        // Heroes come with their own gear.
        if (hero)
            return (body, EntityUid.Invalid);

        _spawning.EquipStartingGear(body, rule.Outfits[preset]);

        if (!_prototypes.Index(rule.Armory).TryComp<CMUGunGameRuleComponent>(out var armory, EntityManager.ComponentFactory))
            return (body, EntityUid.Invalid);

        var stage = RobustRandom.Pick(armory.Weapons.Concat(armory.Pistols).Where(stage => stage.Weapon != null).ToList());
        var weapon = SpawnAtPosition(stage.Weapon!.Value, at);
        _hands.TryPickupAnyHand(body, weapon);

        if (stage.Magazine is { } magazine)
        {
            for (var i = 0; i < rule.Magazines; i++)
            {
                var spare = SpawnAtPosition(magazine, at);
                if (!Store(body, "pocket1", spare) && !Store(body, "back", spare))
                    QueueDel(spare);
            }
        }

        return (body, weapon);
    }

    private bool Store(EntityUid body, string slot, EntityUid item)
    {
        return _inventory.TryGetSlotEntity(body, slot, out var bag) &&
               _storage.Insert(bag.Value, item, out _, playSound: false);
    }

    private void Remove(EntityUid body, EntityUid weapon)
    {
        if (!TerminatingOrDeleted(body))
            QueueDel(body);
        // A weapon someone else took stays with them until they drop it.
        if (!TerminatingOrDeleted(weapon) && HasComp<MapGridComponent>(Transform(weapon).ParentUid))
            QueueDel(weapon);
    }
}
