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
    ///     How far from an exposed player lightning is aimed, so it strikes where someone can see it.
    /// </summary>
    private const int AimRange = 12;
    private const int AimTries = 6;

    /// <summary>
    ///     Chance that lightning is aimed right at that player instead. It does not follow them, so they can step away.
    /// </summary>
    private const float TargetChance = 0.1f;

    /// <summary>
    ///     Distant thunder goes out in rings this many tiles wide. Everyone in a ring hears it at once.
    /// </summary>
    private const float ThunderRing = 10;

    private readonly List<EntityUid> _exposed = new();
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

            GetExposedPlayers(_weather.GetCycleMapIds(uid));
            if (_exposed.Count > 0)
                TryAim(_random.Pick(_exposed));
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

    private void TryAim(EntityUid near)
    {
        var xform = Transform(near);
        if (!TryComp(xform.GridUid, out MapGridComponent? grid))
            return;

        var gridEnt = new Entity<MapGridComponent>(xform.GridUid.Value, grid);
        var center = _map.LocalToTile(gridEnt, grid, xform.Coordinates);
        if (_random.Prob(TargetChance))
        {
            Spawn(Strike, _map.GridTileToLocal(gridEnt, grid, center));
            return;
        }

        for (var i = 0; i < AimTries; i++)
        {
            var tile = center + new Vector2i(_random.Next(-AimRange, AimRange + 1), _random.Next(-AimRange, AimRange + 1));
            if (!_weather.IsWeatherExposed(gridEnt, tile))
                continue;

            Spawn(Strike, _map.GridTileToLocal(gridEnt, grid, tile));
            return;
        }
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
