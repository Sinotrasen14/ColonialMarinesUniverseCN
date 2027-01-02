using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Campfire;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared.CCVar;
using Content.Shared.Damage.Systems;
using Content.Shared.Decals;
using Content.Shared.Damage.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     Gameplay effects of running weather. Work is queued once a second and
///     processed in small batches so a big map doesn't spike a single tick. Covers the whole z-network.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDecalSystem _decals = default!;
    [Dependency] private SharedRMCFlammableSystem _flammable = default!;
    [Dependency] private SharedXenoAcidSystem _acid = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private const int GameplayBatchSize = 32;
    private const int DecalBatchSize = 64;
    private const float CleanDecalChance = 0.05f;

    private readonly Dictionary<EntityUid, WeatherWork> _weatherWork = new();

    private void OnCycleShutdown(Entity<CMUWeatherCycleComponent> ent, ref ComponentShutdown args)
    {
        _weatherWork.Remove(ent);
    }

    /// <summary>
    ///     The once-per-storm mark belongs to the acid, not the item, so new acid on the same target is diluted too.
    /// </summary>
    private void OnAcidRemoved<T>(Entity<T> ent, ref ComponentShutdown args) where T : IComponent
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<CMUWeatherDilutedAcidComponent>(ent);
    }

    private void UpdateWeatherWork(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weather, TimeSpan delta)
    {
        if (!_weatherWork.TryGetValue(ent, out var work))
        {
            work = new WeatherWork();
            _weatherWork.Add(ent, work);
        }

        ent.Comp.EffectCooldown -= delta;
        if (ent.Comp.EffectCooldown <= TimeSpan.Zero && work.Gameplay.Count == 0)
        {
            work.MapIds = GetCycleMapIds(ent);
            var full = ent.Comp.Phase == CMUWeatherPhase.Full;
            // While it builds up or fades, a storm smothers no more than light rain does.
            work.Smothering = full ? weather.FireSmotheringStrength : Math.Min(1, weather.FireSmotheringStrength);
            QueueGameplayEffects(work, weather, full);
            ent.Comp.EffectCooldown = WeatherEffectInterval;
        }

        for (var count = 0; count < GameplayBatchSize && work.Gameplay.TryDequeue(out var job); count++)
        {
            var (uid, effect) = job;
            if (TerminatingOrDeleted(uid) ||
                Paused(uid) ||
                !work.MapIds.Contains(Transform(uid).MapID) ||
                !IsWeatherExposed(uid))
            {
                continue;
            }

            switch (effect)
            {
                case WeatherEffect.SmotherMob:
                    _flammable.AdjustStacks(uid, -work.Smothering);
                    break;
                case WeatherEffect.SmotherTile:
                    _flammable.WeatherSmotherTileFire(uid, TimeSpan.FromSeconds(work.Smothering));
                    break;
                case WeatherEffect.SmotherCampfire:
                    // Campfires only exist on the server; the client has no campfire system.
                    if (EntityManager.TrySystem(out SharedCampfireSystem? campfire))
                        campfire.WeatherSmother(uid, TimeSpan.FromSeconds(work.Smothering));
                    break;
                case WeatherEffect.DiluteAcid:
                    if (TryMarkAcidDiluted(uid, ent.Comp.EventSequence))
                        _acid.DiluteAcid(uid, work.AcidMultiplier);
                    break;
                case WeatherEffect.ExposeMob:
                    ProcessMobEffect(uid, weather);
                    break;
            }
        }

        if (!weather.CleansDecals || !ent.Comp.FirstDropComplete)
            return;

        ent.Comp.CleanCooldown -= delta;
        if (ent.Comp.CleanCooldown <= TimeSpan.Zero && work.Chunks.Count == 0 && work.Decals.Count == 0)
        {
            // Decals live on chunk entities under each grid rather than in one grid dictionary.
            var mapIds = GetCycleMapIds(ent);
            var chunks = EntityQueryEnumerator<ChunkEntityComponent, DecalChunkComponent>();
            while (chunks.MoveNext(out var chunkUid, out var chunk, out var decals))
            {
                if (decals.Decals.Count == 0 ||
                    !TryComp(chunk.Root, out TransformComponent? rootXform) ||
                    !mapIds.Contains(rootXform.MapID))
                {
                    continue;
                }

                work.Chunks.Enqueue(chunkUid);
            }

            ent.Comp.CleanCooldown = WeatherCleanInterval;
        }

        CleanDecalBatch(work);
    }

    private void QueueGameplayEffects(WeatherWork work, CMUWeatherEvent weather, bool full)
    {
        if (weather.FireSmotheringStrength > 0)
        {
            QueueGameplayEffects<OnFireComponent>(work.Gameplay, WeatherEffect.SmotherMob);
            QueueGameplayEffects<TileFireComponent>(work.Gameplay, WeatherEffect.SmotherTile);
            QueueGameplayEffects<CampfireComponent>(work.Gameplay, WeatherEffect.SmotherCampfire);
            work.AcidMultiplier = Math.Clamp(1 - weather.FireSmotheringStrength * weather.AcidDilutionPerFireSmotheringStrength, 0, 1);
            // Acid is diluted once per storm, so it waits for the storm's full strength.
            if (full && work.AcidMultiplier < 1)
            {
                QueueGameplayEffects<TimedCorrodingComponent>(work.Gameplay, WeatherEffect.DiluteAcid);
                QueueGameplayEffects<DamageableCorrodingComponent>(work.Gameplay, WeatherEffect.DiluteAcid);
            }
        }

        if (full && (!weather.ExposureDamage.Empty || weather.EffectMessage != null))
            QueueGameplayEffects<MobStateComponent>(work.Gameplay, WeatherEffect.ExposeMob);
    }

    private void QueueGameplayEffects<T>(Queue<(EntityUid, WeatherEffect)> jobs, WeatherEffect effect)
        where T : IComponent
    {
        var entities = EntityQueryEnumerator<T>();
        while (entities.MoveNext(out var uid, out _))
        {
            jobs.Enqueue((uid, effect));
        }
    }

    private void ProcessMobEffect(EntityUid uid, CMUWeatherEvent weatherEvent)
    {
        if (!TryComp(uid, out MobStateComponent? mobState) ||
            !TryComp(uid, out DamageableComponent? damageable) ||
            !_mobState.IsAlive(uid, mobState) ||
            HasComp<GhostComponent>(uid))
        {
            return;
        }

        // The same switch as weather hazards turns off weather damage, but not the visuals or popups.
        if (!weatherEvent.ExposureDamage.Empty && _cfg.GetCVar(CCVars.CMUWeatherHazards))
        {
            var damage = HasComp<XenoComponent>(uid)
                ? weatherEvent.ExposureDamage * Math.Max(weatherEvent.XenoExposureDamageMultiplier, 0f)
                : weatherEvent.ExposureDamage;

            _damageable.TryChangeDamage(uid, damage, true, false, damageable);
        }

        // Admin-built events can carry plain text instead of a locale id.
        if (weatherEvent.EffectMessage is { } effectMessage && CanShowWeatherEffectMessage(uid, weatherEvent))
        {
            var text = Loc.TryGetString(effectMessage, out var localized) ? localized : effectMessage.Id;
            _popup.PopupEntity(text, uid, uid, PopupType.SmallCaution);
        }
    }

    private bool TryMarkAcidDiluted(EntityUid uid, int eventSequence)
    {
        if (TryComp(uid, out CMUWeatherDilutedAcidComponent? weatherAcid) &&
            weatherAcid.LastWeatherSequence == eventSequence)
        {
            return false;
        }

        weatherAcid ??= EnsureComp<CMUWeatherDilutedAcidComponent>(uid);
        weatherAcid.LastWeatherSequence = eventSequence;
        return true;
    }

    private bool CanShowWeatherEffectMessage(EntityUid uid, CMUWeatherEvent weatherEvent)
    {
        // The chance stays low, and the per-mob cooldown stops back-to-back rolls stacking.
        if (TryComp(uid, out CMUWeatherEffectPopupCooldownComponent? cooldown) &&
            cooldown.NextPopupAt > _timing.CurTime)
        {
            return false;
        }

        if (!_random.Prob(Math.Clamp(weatherEvent.EffectMessageChance, 0, 1)))
            return false;

        cooldown ??= EnsureComp<CMUWeatherEffectPopupCooldownComponent>(uid);
        cooldown.NextPopupAt = _timing.CurTime + _random.Next(WeatherEffectMessageMinDelay, WeatherEffectMessageMaxDelay);
        return true;
    }

    private void CleanDecalBatch(WeatherWork work)
    {
        if (work.Decals.Count == 0)
        {
            if (!work.Chunks.TryDequeue(out var next))
                return;

            work.CurrentChunk = next;
            if (TryComp(next, out DecalChunkComponent? nextDecals))
            {
                foreach (var id in nextDecals.Decals.Keys)
                {
                    work.Decals.Enqueue(id);
                }
            }
        }

        if (work.Decals.Count == 0)
            return;

        if (!TryComp(work.CurrentChunk, out ChunkEntityComponent? chunk) ||
            !TryComp(work.CurrentChunk, out DecalChunkComponent? decals) ||
            !TryComp(chunk.Root, out MapGridComponent? mapGrid))
        {
            work.Decals.Clear();
            return;
        }

        var grid = chunk.Root;
        var mapId = Transform(grid).MapID;
        for (var count = 0; count < DecalBatchSize && work.Decals.TryDequeue(out var decalId); count++)
        {
            if (!decals.Decals.TryGetValue(decalId, out var decal) || !decal.Cleanable)
                continue;

            var coords = new EntityCoordinates(grid, decal.Coordinates);
            if (_random.Prob(CleanDecalChance) &&
                _mapSystem.TryGetTileRef(grid, mapGrid, coords, out var tile) &&
                _weather.CanWeatherAffect(new Entity<MapGridComponent?, RoofComponent?>(grid, mapGrid, null), tile) &&
                !IsUnderWeatherBlocker(mapId, _transform.ToMapCoordinates(coords).Position))
            {
                _decals.RemoveDecal(grid, new DecalIndex(chunk.Chunk, decalId));
            }
        }
    }

    private sealed class WeatherWork
    {
        public readonly Queue<(EntityUid, WeatherEffect)> Gameplay = new();
        public readonly Queue<EntityUid> Chunks = new();
        public readonly Queue<ushort> Decals = new();
        public EntityUid CurrentChunk;
        public float AcidMultiplier;
        public int Smothering;
        public HashSet<MapId> MapIds = new();
    }

    private enum WeatherEffect
    {
        SmotherMob,
        SmotherTile,
        SmotherCampfire,
        DiluteAcid,
        ExposeMob,
    }
}
