using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.CameraShake;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Particles;
using Content.Shared.CMU14.Weather;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     Lightning that strikes the ground during a storm.
/// </summary>
public sealed partial class CMULightningSystem : EntitySystem
{
    [Dependency] private CMUWeatherSystem _weather = default!;
    [Dependency] private CMUParticleEffectSystem _particles = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RMCCameraShakeSystem _shake = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRMCFlammableSystem _flammable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId Strike = "CMUWeatherLightningStrike";

    /// <summary>
    ///     Chance that lightning is aimed right at an exposed player. It does not follow them, so they can step away.
    /// </summary>
    private const float TargetChance = 0.05f;

    /// <summary>
    ///     Chance that it lands within <see cref="NearRange"/> tiles of an exposed player.
    ///     The rest lands anywhere on the map.
    /// </summary>
    private const float NearChance = 0.15f;
    private const int NearRange = 12;

    /// <summary>
    ///     How many random tiles to try. Most of a map can be roofed.
    /// </summary>
    private const int AimTries = 100;

    /// <summary>
    ///     Distant thunder goes out in rings this many tiles wide. Everyone in a ring hears it at once.
    /// </summary>
    private const float ThunderRing = 10;

    private readonly List<EntityUid> _exposed = new();
    private readonly List<(Entity<MapGridComponent> Grid, Vector2i Tile)> _tiles = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMULightningStrikeComponent, MapInitEvent>(OnStrikeMapInit);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var strikes = EntityQueryEnumerator<CMULightningStrikeComponent>();
        while (strikes.MoveNext(out var uid, out var strike))
        {
            if (strike.HitsAt <= now && !TerminatingOrDeleted(uid))
                Hit((uid, strike));
        }

        if (now < _nextUpdate)
            return;

        _nextUpdate = now + TimeSpan.FromSeconds(1);
        if (!_cfg.GetCVar(CCVars.CMUWeatherHazards))
            return;

        var cycles = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (cycles.MoveNext(out var uid, out var cycle))
        {
            if (cycle.State != CMUWeatherCycleState.Running ||
                cycle.Phase != CMUWeatherPhase.Full ||
                !_weather.TryGetCurrentEvent(cycle, out var ev) ||
                ev.StrikeChance <= 0 ||
                !_random.Prob(Math.Clamp(ev.StrikeChance, 0, 1)))
            {
                continue;
            }

            Aim(_weather.GetCycleMapIds(uid));
        }
    }

    private void GetExposedPlayers(HashSet<MapId> maps)
    {
        _exposed.Clear();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (maps.Contains(xform.MapID) && _mobState.IsAlive(uid, state) && _weather.IsWeatherExposed(uid))
                _exposed.Add(uid);
        }
    }

    private void Aim(HashSet<MapId> maps)
    {
        var roll = _random.NextFloat();
        if (roll < TargetChance + NearChance)
        {
            GetExposedPlayers(maps);
            if (_exposed.Count > 0)
            {
                AimAtPlayer(_random.Pick(_exposed), roll < TargetChance ? 0 : NearRange);
                return;
            }
        }

        AimAnywhere(maps);
    }

    private void AimAtPlayer(EntityUid player, int range)
    {
        var xform = Transform(player);
        if (!TryComp(xform.GridUid, out MapGridComponent? grid))
            return;

        var gridEnt = new Entity<MapGridComponent>(xform.GridUid.Value, grid);
        var center = _map.LocalToTile(gridEnt, grid, xform.Coordinates);
        for (var i = 0; i < AimTries; i++)
        {
            var offset = new Vector2i(_random.Next(-range, range + 1), _random.Next(-range, range + 1));
            if (TryStrike(gridEnt, center + offset))
                return;
        }
    }

    /// <summary>
    ///     Strikes a random open tile on any floor. Every open tile is as likely as the next.
    /// </summary>
    private void AimAnywhere(HashSet<MapId> maps)
    {
        // Listed, because a planet's own grid has no bounds to pick from.
        _tiles.Clear();
        foreach (var map in maps)
        {
            foreach (var grid in _map.GetAllGrids(map))
            {
                foreach (var tile in _map.GetAllTiles(grid, grid.Comp))
                    _tiles.Add((grid, tile.GridIndices));
            }
        }

        for (var i = 0; i < AimTries && _tiles.Count > 0; i++)
        {
            var (grid, tile) = _random.Pick(_tiles);
            if (TryStrike(grid, tile))
                return;
        }
    }

    private bool TryStrike(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_weather.IsWeatherExposed(grid, tile))
            return false;

        // A landed dropship covers the open ground below it.
        var coords = _map.GridTileToLocal(grid, grid.Comp, tile);
        if (!_map.TryFindGridAt(_transform.ToMapCoordinates(coords), out var top, out _) || top != grid.Owner)
            return false;

        Spawn(Strike, coords);
        return true;
    }

    private void OnStrikeMapInit(Entity<CMULightningStrikeComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.HitsAt = _timing.CurTime + ent.Comp.Delay;
        _audio.PlayPvs(ent.Comp.ChargeSound, Transform(ent).Coordinates);
        PlayParticles(ent, ent.Comp.ChargeParticles);
    }

    private void Hit(Entity<CMULightningStrikeComponent> ent)
    {
        var strike = ent.Comp;
        strike.HitsAt = null;

        var coords = _transform.GetMapCoordinates(ent);
        RaiseNetworkEvent(new CMULightningBoltEvent(coords), Filter.Pvs(coords));
        PlayStrikeSounds(strike, coords);
        _shake.ShakeCamera(Filter.Empty().AddInRange(coords, strike.ShakeRange), 3, 1);
        PlayParticles(ent, strike.Particles);
        if (strike.Flash is { } flash)
            Spawn(flash, coords);

        // One that an admin placed under a roof hits whoever is in there with it, but nobody inside a locker or vehicle.
        var outdoors = _weather.IsWeatherExposed(ent);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, strike.Radius, LookupFlags.Uncontained))
        {
            // Hitting one of them can delete another.
            if (!TerminatingOrDeleted(mob) && (!outdoors || _weather.IsWeatherExposed(mob)))
                StrikeMob(ent, mob);
        }

        QueueDel(ent);
    }

    /// <summary>
    ///     The strike for whoever is near it, and thunder for everyone further off or on another floor.
    /// </summary>
    private void PlayStrikeSounds(CMULightningStrikeComponent strike, MapCoordinates coords)
    {
        foreach (var mapId in _zLevels.GetAllNetworkMapIds(coords.MapId))
        {
            if (!_map.TryGetMap(mapId, out var map))
                continue;

            // On the map itself, so the thunder also reaches people who are too far away to be sent the grid.
            var position = new EntityCoordinates(map.Value, coords.Position);
            var floorCoords = new MapCoordinates(coords.Position, mapId);
            var ownFloor = mapId == coords.MapId;
            if (ownFloor)
                _audio.PlayStatic(strike.Sound, Filter.Empty().AddInRange(floorCoords, strike.NearRange), position, true);

            PlayThunder(strike, floorCoords, position, ownFloor ? strike.NearRange : 0);
        }
    }

    /// <summary>
    ///     Thunder for everyone on one floor who is further than <paramref name="from"/> tiles away.
    /// </summary>
    private void PlayThunder(CMULightningStrikeComponent strike, MapCoordinates coords, EntityCoordinates position, float from)
    {
        if (strike.FarSound is not { } thunder)
            return;

        var audioParams = thunder.Params.WithReferenceDistance(strike.NearRange).WithMaxDistance(strike.FarRange);
        for (; from < strike.FarRange; from += ThunderRing)
        {
            var listeners = Filter.Empty().AddInRange(coords, MathF.Min(from + ThunderRing, strike.FarRange));
            if (from > 0)
                listeners.RemoveInRange(coords, from);
            if (listeners.Count == 0)
                continue;

            Timer.Spawn(TimeSpan.FromSeconds(from / strike.ThunderSpeed), () =>
            {
                // They may have left, or the round may have ended, while the thunder was on its way.
                listeners.RemoveWhere(session => session.Status != SessionStatus.InGame);
                if (listeners.Count > 0 && !TerminatingOrDeleted(position.EntityId))
                    _audio.PlayStatic(thunder, listeners, position, true, audioParams);
            });
        }
    }

    private void PlayParticles(EntityUid uid, List<ProtoId<ParticleEffectPrototype>> particles)
    {
        if (particles.Count > 0)
            _particles.PlayPvs(new CMUParticleEffectEvent(particles, _transform.GetMapCoordinates(uid)));
    }
}
