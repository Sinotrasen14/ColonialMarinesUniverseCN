using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared.CMU14.Weather;
using Content.Shared.Administration;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weather;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     Admin panel for weather: the cycle on each map, its events, custom events, cycle settings,
///     sirens, and plain weather. Every change is admin-logged.
/// </summary>
public sealed partial class CMUWeatherPanelEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly CMUWeatherSystem _weather;
    private readonly CMUSharedZLevelsSystem _zLevels;
    private readonly StatusEffectsSystem _statusEffects;

    private EntityUid? _selected;
    private string _feedback = string.Empty;

    public CMUWeatherPanelEui()
    {
        IoCManager.InjectDependencies(this);
        _weather = _entities.System<CMUWeatherSystem>();
        _zLevels = _entities.System<CMUSharedZLevelsSystem>();
        _statusEffects = _entities.System<StatusEffectsSystem>();
    }

    private bool IsAllowed => _admins.HasAdminFlag(Player, AdminFlags.Fun);

    public override void Opened()
    {
        base.Opened();
        if (!IsAllowed)
        {
            Close();
            return;
        }

        _admins.OnPermsChanged += OnPermsChanged;
        StateDirty();
    }

    public override void Closed()
    {
        _admins.OnPermsChanged -= OnPermsChanged;
        base.Closed();
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !IsAllowed)
            Close();
    }

    public override EuiStateBase GetNewState()
    {
        if (!IsAllowed)
            return new CMUWeatherPanelState([], null, null, [], string.Empty);

        var maps = GetMaps();
        var selected = _selected is { } current && _entities.EntityExists(current)
            ? current
            : maps.FirstOrDefault(map => map.HasCycle)?.Map is { } net ? _entities.GetEntity(net) : EntityUid.Invalid;
        _selected = selected;

        CMUWeatherPanelCycle? cycleInfo = null;
        var active = new List<CMUWeatherPanelActiveWeather>();
        if (selected.IsValid() && _entities.TryGetComponent(selected, out MapComponent? mapComp))
        {
            if (_weather.TryGetCycle(mapComp.MapId, out var cycle))
                cycleInfo = DescribeCycle(cycle);

            active = GetActiveWeather(selected);
        }

        return new CMUWeatherPanelState(maps,
            selected.IsValid() ? _entities.GetNetEntity(selected) : null,
            cycleInfo,
            active,
            _feedback);
    }

    private List<CMUWeatherPanelMap> GetMaps()
    {
        var maps = new List<CMUWeatherPanelMap>();
        var seen = new HashSet<EntityUid>();
        var query = _entities.EntityQueryEnumerator<MapComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var map, out var meta))
        {
            if (seen.Contains(uid))
                continue;

            // A z-network is listed once, by the floor holding its cycle, else its first floor.
            var network = _zLevels.GetAllNetworkMaps(uid);
            seen.UnionWith(network);
            var owner = network.FirstOrDefault(floor => _entities.HasComponent<CMUWeatherCycleComponent>(floor));
            if (!owner.IsValid())
                owner = uid;

            var ownerMap = _entities.GetComponent<MapComponent>(owner);
            var name = _entities.GetComponent<MetaDataComponent>(owner).EntityName;
            if (string.IsNullOrWhiteSpace(name))
                name = meta.EntityName;

            maps.Add(new CMUWeatherPanelMap(_entities.GetNetEntity(owner),
                (int) ownerMap.MapId,
                name,
                network.Count,
                _entities.HasComponent<CMUWeatherCycleComponent>(owner)));
        }

        maps.Sort((a, b) => a.MapId.CompareTo(b.MapId));
        return maps;
    }

    private CMUWeatherPanelCycle DescribeCycle(Entity<CMUWeatherCycleComponent> cycle)
    {
        var comp = cycle.Comp;
        string? current = null;
        if (_weather.TryGetCurrentEvent(comp, out var weatherEvent))
            current = _weather.GetEventDisplayName(weatherEvent);

        var secondsLeft = comp.State switch
        {
            CMUWeatherCycleState.Warning => comp.WarningRemaining,
            CMUWeatherCycleState.Running => comp.EventRemaining,
            _ => comp.CheckCooldown,
        };

        var events = comp.WeatherEvents.Select(e => new CMUWeatherPanelEvent(
                _weather.GetEventDisplayName(e),
                e.WeatherType.Id,
                (int) e.Duration.TotalSeconds,
                e.WarningMode,
                !e.ExposureDamage.Empty || IsHazardous(e.WeatherType)))
            .ToList();

        var mapIds = _weather.GetCycleMapIds(cycle);
        var sirenCount = 0;
        var sirens = _entities.EntityQueryEnumerator<CMUWeatherSirenComponent, TransformComponent>();
        while (sirens.MoveNext(out _, out _, out var xform))
        {
            if (mapIds.Contains(xform.MapID))
                sirenCount++;
        }

        return new CMUWeatherPanelCycle(comp.State,
            current,
            (int) Math.Max(0, secondsLeft.TotalSeconds),
            comp.FirstDropComplete,
            comp.CyclePaused,
            (int) comp.WarnTime.TotalSeconds,
            (int) comp.MinTimeBetweenEvents.TotalSeconds,
            (int) comp.MinTimeBetweenChecks.TotalSeconds,
            (int) comp.MinCheckVariance.TotalSeconds,
            comp.StartChance,
            events,
            sirenCount);
    }

    private bool IsHazardous(EntProtoId weather)
    {
        return _prototypes.TryIndex(weather, out var proto) &&
               proto.HasComp<WeatherHazardComponent>(_entities.ComponentFactory);
    }

    private List<CMUWeatherPanelActiveWeather> GetActiveWeather(EntityUid map)
    {
        var list = new List<CMUWeatherPanelActiveWeather>();
        if (!_statusEffects.TryEffectsWithComp<WeatherStatusEffectComponent>(map, out var effects))
            return list;

        foreach (var effect in effects)
        {
            var id = _entities.GetComponent<MetaDataComponent>(effect).EntityPrototype?.ID ?? "?";
            int? seconds = effect.Comp2.EndEffectTime is { } end
                ? (int) Math.Max(0, (end - _timing.CurTime).TotalSeconds)
                : null;
            list.Add(new CMUWeatherPanelActiveWeather(id, seconds));
        }

        return list;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (IsShutDown)
            return;

        base.HandleMessage(msg);
        if (!IsAllowed)
        {
            Close();
            return;
        }

        if (msg is not CMUWeatherPanelMessage)
            return;

        HandlePanelMessage(msg);
        StateDirty();
    }

    private void HandlePanelMessage(EuiMessageBase msg)
    {
        if (msg is CMUWeatherPanelSelectMap select)
        {
            if (_entities.TryGetEntity(select.Map, out var map) && _entities.HasComponent<MapComponent>(map))
                _selected = map;

            _feedback = string.Empty;
            return;
        }

        if (msg is CMUWeatherPanelRefresh)
            return;

        if (_selected is not { } selected ||
            !_entities.EntityExists(selected) ||
            !_entities.TryGetComponent(selected, out MapComponent? mapComp))
        {
            _feedback = Loc.GetString("cmu-weather-panel-no-map");
            return;
        }

        var mapId = mapComp.MapId;
        if (msg is CMUWeatherPanelSetDirect direct)
        {
            SetDirectWeather(selected, mapId, direct);
            return;
        }

        if (msg is CMUWeatherPanelAddCycle)
        {
            var added = _weather.EnsureCycle(selected);
            _feedback = Loc.GetString("cmu-weather-panel-cycle-added", ("map", mapId));
            Log($"added a weather cycle to map {mapId} ({_entities.ToPrettyString(added.Owner)})");
            return;
        }

        if (!_weather.TryGetCycle(mapId, out var cycle))
        {
            _feedback = Loc.GetString("cmu-weather-command-no-cycle", ("map", mapId));
            return;
        }

        switch (msg)
        {
            case CMUWeatherPanelStartEvent start:
                if (_weather.TryStartWeatherEvent(cycle, start.Index, start.SkipWarning, out _feedback))
                {
                    Log($"started weather event {start.Index} ({cycle.Comp.WeatherEvents[start.Index].Name}) on map {mapId}{(start.SkipWarning ? " without a warning" : "")}");
                }

                break;

            case CMUWeatherPanelStartCustom custom:
                if (!TryBuildEvent(custom.Event, out var weatherEvent, out _feedback))
                    break;

                if (_weather.TryStartWeatherEvent(cycle, weatherEvent, custom.SkipWarning, out _feedback))
                {
                    var e = custom.Event;
                    Log($"started custom weather {e.Name} ({e.Weather}, {e.DurationSeconds}s, warning {e.WarningMode}, lightning {e.LightningChance}, smothering {e.FireSmothering}, damage {e.DamagePerSecond} {e.DamageType ?? "none"}) on map {mapId}{(custom.SkipWarning ? " without a warning" : "")}");
                }

                break;

            case CMUWeatherPanelEnd:
                if (_weather.TryEndWeather(cycle, out _feedback))
                    Log($"ended the weather on map {mapId}");
                break;

            case CMUWeatherPanelRollNow:
                if (_weather.TryRollNow(cycle, out _feedback))
                    Log($"made the weather cycle on map {mapId} roll now");
                break;

            case CMUWeatherPanelSetFirstDrop firstDrop:
                _weather.SetFirstDropComplete(cycle, firstDrop.Complete);
                _feedback = Loc.GetString("cmu-weather-panel-saved");
                Log($"set first drop complete to {firstDrop.Complete} for the weather on map {mapId}");
                break;

            case CMUWeatherPanelTestSirens:
                var count = _weather.TestSirens(cycle);
                _feedback = Loc.GetString("cmu-weather-panel-sirens-tested", ("count", count));
                Log($"tested {count} weather sirens on map {mapId}");
                break;

            case CMUWeatherPanelSaveSettings settings:
                _weather.SetCycleSettings(cycle,
                    settings.Paused,
                    TimeSpan.FromSeconds(settings.WarnSeconds),
                    TimeSpan.FromSeconds(settings.MinSecondsBetweenEvents),
                    TimeSpan.FromSeconds(settings.MinSecondsBetweenChecks),
                    TimeSpan.FromSeconds(settings.CheckVarianceSeconds),
                    settings.StartChance);
                _feedback = Loc.GetString("cmu-weather-panel-saved");
                Log($"set the weather cycle on map {mapId} to paused {settings.Paused}, warning {settings.WarnSeconds}s, between events {settings.MinSecondsBetweenEvents}s, between checks {settings.MinSecondsBetweenChecks}s, variance {settings.CheckVarianceSeconds}s, start chance {settings.StartChance}");
                break;
        }
    }

    private void SetDirectWeather(EntityUid map, MapId mapId, CMUWeatherPanelSetDirect direct)
    {
        TimeSpan? duration = direct.DurationSeconds is > 0 and var seconds ? TimeSpan.FromSeconds(seconds) : null;
        if (_weather.TrySetPlainWeather(map, direct.Weather, duration, out _feedback))
            Log($"set plain weather on map {mapId} and its floors to {direct.Weather ?? "clear"} for {(duration is { } time ? $"{time.TotalSeconds}s" : "ever")}");
    }

    private bool TryBuildEvent(CMUWeatherPanelCustomEvent custom, out CMUWeatherEvent weatherEvent, out string feedback)
    {
        weatherEvent = default!;
        if (!_weather.IsWeather(custom.Weather))
        {
            feedback = Loc.GetString("cmu-weather-admin-unknown-weather", ("weather", custom.Weather));
            return false;
        }

        if (custom.BuildUpWeather is { } buildUp && !_weather.IsWeather(buildUp))
        {
            feedback = Loc.GetString("cmu-weather-admin-unknown-weather", ("weather", buildUp));
            return false;
        }

        var damagePerSecond = Limit(custom.DamagePerSecond, 1000);
        var damage = new DamageSpecifier();
        if (!string.IsNullOrWhiteSpace(custom.DamageType) && damagePerSecond > 0)
        {
            if (!_prototypes.TryIndex<DamageTypePrototype>(custom.DamageType, out var damageType))
            {
                feedback = Loc.GetString("cmu-weather-panel-unknown-damage", ("type", custom.DamageType));
                return false;
            }

            damage = new DamageSpecifier(damageType, damagePerSecond);
        }

        var name = string.IsNullOrWhiteSpace(custom.Name) ? custom.Weather : custom.Name.Trim();
        weatherEvent = new CMUWeatherEvent
        {
            Name = name,
            DisplayName = name,
            Duration = TimeSpan.FromSeconds(Math.Max(0, custom.DurationSeconds)),
            WeatherType = custom.Weather,
            LightningChance = Limit(custom.LightningChance, 1),
            FireSmotheringStrength = Math.Clamp(custom.FireSmothering, 0, 10),
            CleansDecals = custom.CleansDecals,
            ExposureDamage = damage,
            XenoExposureDamageMultiplier = Limit(custom.XenoDamageMultiplier, 100),
            EffectMessage = string.IsNullOrWhiteSpace(custom.EffectMessage) ? null : custom.EffectMessage.Trim(),
            WarningMode = custom.WarningMode,
            BuildUpWeather = custom.BuildUpWeather,
            BuildUpTime = TimeSpan.FromSeconds(Math.Max(0, custom.BuildUpSeconds)),
            StrikeChance = Limit(custom.StrikeChance, 1),
        };

        feedback = string.Empty;
        return true;
    }

    /// <summary>Keeps a typed number between zero and a sane limit. NaN counts as zero.</summary>
    private static float Limit(float value, float max)
    {
        return float.IsNaN(value) ? 0 : Math.Clamp(value, 0, max);
    }

    private void Log(string action)
    {
        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium, $"{Player:actor} {action} through the weather panel");
    }
}
