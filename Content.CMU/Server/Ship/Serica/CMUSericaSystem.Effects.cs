using System.Numerics;
using Content.Shared._RMC14.Explosion;
using Content.Shared.Buckle;
using Content.Shared.CMU14.ZLevelBuilding;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors;
using Content.Shared.Light;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stunnable;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PointLightSystem _lights = default!;

    private static readonly Color EmergencyRed = Color.FromHex("#FF3820");
    private static readonly Color WarningAmber = Color.FromHex("#FFCC33");

    private void CacheCabinLights(CMUSericaFlightComponent data)
    {
        var fixtures = EntityQueryEnumerator<CMUSericaLightComponent, PointLightComponent, TransformComponent>();
        while (fixtures.MoveNext(out var uid, out _, out var light, out var xform))
        {
            if (!light.Enabled || xform.GridUid is not { } grid || !data.Decks.Contains(grid) ||
                data.CabinLights.ContainsKey(uid))
                continue;

            var pos = xform.LocalPosition.Floored();
            var circuit = (pos.X * 7 + pos.Y * 13 + data.Decks.IndexOf(grid)) & 3;
            data.CabinLights[uid] = (light.Color, light.Energy, circuit, Math.Clamp((pos.Y + 34) / 5, 0, 13));
        }
    }

    // Drive real fixtures, grouped by wiring run. Step the warning lights at a slower
    // rate than the voltage transients so whole decks never strobe together.
    internal static (Color Color, float Power) CabinCue(float t, int circuit, int row, float power, Color original)
    {
        var color = Color.InterpolateBetween(original, EmergencyRed, Math.Clamp((1f - power) / 0.6f, 0f, 1f));
        var beacon = circuit == 0;
        var tick = (int)(t * 10);
        var bank = (row + circuit) & 3;

        // Paired yellow warning banks and a directional chase as the ramps approach ground.
        if (beacon && (t < 12 || t is >= 51 and < 72 or >= 97 and < 111 or >= 132))
        {
            var phase = t < 150 ? (tick + row % 2 * 12) % 24 : (tick - 1500 + row * 2) % 18;
            var pulse = phase switch { < 2 => 0.55f, < 6 => 1.12f, < 8 => 0.7f, _ => 0.17f };
            return (WarningAmber, pulse);
        }

        // Successive circuits drop under thrust, flicker once and recover. During the
        // main pressure fronts the emergency lamps stay on as the normal bus cuts out.
        var since = t switch
        {
            >= 173 => t - 173,
            >= 137 => t - 137,
            >= 103 => t - 103,
            >= 64 => t - 64,
            _ => t - 8,
        };
        since -= bank * 0.28f;
        if (since is >= 0 and < 2.8f)
        {
            if (since < 0.28f || since is >= 0.56f and < 1.45f)
                return (color, 0f);
            if (since < 0.56f)
                return (original, 0.44f);
            return (color, power * (since - 1.45f) / 1.35f);
        }

        // A brownout rolls from bow to stern during atmospheric braking.
        if (t is >= 78 and < 90 or >= 116 and < 128)
        {
            var sweep = t - (t < 90 ? 78 : 116) - (13 - row) * 0.59f;
            if (sweep is >= 0 and < 2.4f)
                return beacon ? (WarningAmber, 0.77f) : (color, power * Math.Min(1, Math.Abs(sweep - 1.2f)));
        }

        if (t >= 177 && t < 179.65f - 0.12f * row)
            return (EmergencyRed, 0.09f);
        return (color, power);
    }

    private void SetCabinLights(CMUSericaFlightComponent data, float power, float elapsed)
    {
        if (data.CabinPower == 1f)
            CacheCabinLights(data);
        data.CabinPower = power;
        foreach (var (uid, saved) in data.CabinLights)
        {
            if (!TryComp<PointLightComponent>(uid, out var light))
                continue;
            var (color, strength) = data.DescentLighting
                ? CabinCue(elapsed, saved.Circuit, saved.Row, power, saved.Color)
                : (Color.InterpolateBetween(saved.Color, EmergencyRed, Math.Clamp((1f - power) / 0.6f, 0f, 1f)), power);
            // Follow the actual voltage dip with the CM13 dark housing frame.
            // Disabled or shot-out tubes keep the state supplied by the light system.
            var energy = saved.Energy * strength;
            if (light.Enabled && (light.Energy == 0f) != (energy == 0f))
                _appearance.SetData(uid, PoweredLightVisuals.BulbState,
                    energy == 0f ? PoweredLightState.Off : PoweredLightState.On);
            _lights.SetColor(uid, color, light);
            _lights.SetEnergy(uid, energy, light);
        }
        if (power == 1f && !data.DescentLighting)
            data.CabinLights.Clear();
    }

    private static readonly SoundPathSpecifier ApproachSound = new("/Audio/CMU14/Serica/serica_descent_surface.ogg");
    private static readonly SoundPathSpecifier BrakeSound = new("/Audio/CMU14/Serica/serica_brake.ogg");
    private static readonly SoundPathSpecifier CabinBrake = new("/Audio/CMU14/Serica/serica_brake_cabin.ogg");
    private static readonly SoundPathSpecifier LaunchSound = new("/Audio/CMU14/Serica/serica_liftoff.ogg");
    private static readonly SoundPathSpecifier SurfaceContact = new("/Audio/CMU14/Serica/serica_contact_surface.ogg");
    private static readonly SoundPathSpecifier TouchdownSound = new("/Audio/CMU14/Serica/serica_gear_contact.ogg");

    private static readonly Vector2i[] Nozzles =
    [
        new(-4, 14), new(4, 14),
        new(-16, 6), new(16, 6),
        new(-16, -9), new(16, -9),
        new(-16, -20), new(16, -20),
        new(-7, -27), new(7, -27),
    ];

    private void StartEffects(CMUSericaFlightComponent data, Vector2i site)
    {
        data.DescentLighting = true;
        data.TargetPower = 0.4f;
        var center = new EntityCoordinates(data.Surface, site + new Vector2(0.5f));
        StartEngines(data, center);
        UpdateLighting(data, data.Deadline - Approach);

        foreach (var offset in Nozzles)
            data.Warnings.Add(SpawnAttachedTo("CMUSericaApproachBeacon", center.Offset(offset)));
    }

    private void CastHullShadow(CMUSericaFlightComponent data, Vector2i site)
    {
        var center = new EntityCoordinates(data.Surface, site + new Vector2(0.5f));
        // Overlapping shadows are kept small enough to enter PVS at the bow and stern.
        for (var x = -20; x <= 20; x += 5)
        {
            for (var y = -30; y <= 30; y += 5)
                data.Warnings.Add(SpawnAttachedTo("CMUSericaShadow", center.Offset(new Vector2(x, y))));
        }
    }

    private void ApproachEffects(Entity<CMUSericaFlightComponent> ship, TimeSpan remaining)
    {
        var data = ship.Comp;
        if (data.Site is not { } site)
            return;
        var seconds = (int) Math.Ceiling(remaining.TotalSeconds);
        if (seconds >= data.LastWarning)
            return;

        var elapsed = CMUSericaState.ApproachSeconds - seconds;
        if (data.Armed && data.ImpactAt == null && elapsed < CMUSericaState.AtmosphericEntry &&
            data.Salvos < OpeningVolleyCount && elapsed >= CMUSericaState.FirstVolley + CMUSericaState.VolleyInterval * data.Salvos)
        {
            if (!FireClearanceVolley(ship, site, data.Deadline - remaining, false))
            {
                WaveOff(data, data.Deadline - remaining);
                return;
            }
        }
        const int entry = CMUSericaState.ApproachSeconds - CMUSericaState.AtmosphericEntry;
        if (seconds <= entry && data.LastWarning > entry)
        {
            if (ValidateSite(ship, site) != null)
            {
                WaveOff(data, data.Deadline - remaining);
                return;
            }
            Announce("cmu-serica-entry");
            data.TargetPower = 0.32f;
            ShakeApproach(data, site, 7, 2);
        }
        if (seconds <= 30 && data.LastWarning > 30)
        {
            // Reacquire the site after entry. Late construction and removed
            // obstacles must both be reflected in the warning and the actual fire.
            if (Survey(ship, site, null, out data.Obstacles) != null)
            {
                WaveOff(data, data.Deadline - remaining);
                return;
            }
            data.Armed = data.Obstacles > 0;
            CastHullShadow(data, site);
            data.TargetPower = 0.25f;
            Announce(data.Armed ? "cmu-serica-final-salvo" : "cmu-serica-final");
        }
        if (data.Armed && data.ImpactAt == null && data.FinalSalvos < FinalVolleyCountdown.Length &&
            seconds <= FinalVolleyCountdown[data.FinalSalvos] && seconds > 12 &&
            !FireClearanceVolley(ship, site, data.Deadline - remaining, true))
        {
            WaveOff(data, data.Deadline - remaining);
            return;
        }
        if (seconds is 76 or 42 or 20 or 8)
            ShakeApproach(data, site, 6, 2);
        if (seconds <= 6 && data.LastWarning > 6)
        {
            if (ValidateSite(ship, site) != null)
            {
                WaveOff(data, data.Deadline - remaining);
                return;
            }
            StartExhaust(data, site);
        }
        if (seconds <= 3 && data.LastWarning > 3)
        {
            Announce("cmu-serica-brace");
            data.TargetPower = 0.45f;
        }
        if (seconds is 160 or 124 or 111 or 92 or 76 or 53 or 42 or 30 or 16 or 12 or 8 or 5 or 3 or 1)
            VentPressure(data, site);
        if (seconds is 6 or 3 or 1)
            ShakeApproach(data, site, seconds == 1 ? 8 : 4, seconds == 1 ? 2 : 1);
        data.LastWarning = seconds;
    }

    private void StartExhaust(CMUSericaFlightComponent data, Vector2i site)
    {
        if (Comp<CMUSericaDeckComponent>(data.Decks[0]).Phase == CMUSericaPhase.Liftoff)
        {
            _audio.PlayPvs(BrakeSound, new EntityCoordinates(data.Surface, site), DeckAudio(0));
            foreach (var deck in data.Decks)
                _audio.PlayPvs(CabinBrake, deck, DeckAudio(-2));
        }
        foreach (var offset in Nozzles)
        {
            var pos = new EntityCoordinates(data.Surface, site + offset + new Vector2(0.5f));
            var plume = SpawnAttachedTo("CMUSericaExhaust", pos);
            data.Warnings.Add(plume);
            data.Plumes.Add(plume);
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(pos, 3))
            {
                if (Transform(mob).GridUid != data.Surface)
                    continue;
                var delta = _transform.GetWorldPosition(mob).Floored() - site - offset;
                var heat = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) switch { 0 => 90, 1 => 70, 2 => 40, _ => 0 };
                if (heat > 0)
                    _damage.TryChangeDamage(mob, new DamageSpecifier { DamageDict = { ["Heat"] = heat } },
                        origin: data.Decks[0]);
            }
        }
    }

    private void ClearEffects(CMUSericaFlightComponent data)
    {
        data.DescentLighting = false;
        data.TargetPower = 1f;
        foreach (var sound in data.EngineSounds)
        {
            if (!TerminatingOrDeleted(sound))
                _audio.Stop(sound);
        }
        data.ImpactAt = null;
        RemoveFallingRounds(data);
        data.ImpactPoints.Clear();
        data.PendingHits.Clear();
        data.EngineSounds.Clear();
        data.Plumes.Clear();
        foreach (var uid in data.Warnings)
            QueueDel(uid);
        data.Warnings.Clear();
    }

    private void OnSensor(Entity<CMUSericaSensorComponent> sensor, ref Robust.Shared.Physics.Events.StartCollideEvent args)
    {
        if (!HasComp<MobStateComponent>(args.OtherEntity) ||
            _access.IsAllowed(args.OtherEntity, sensor) ||
            !TryGetShip(sensor, out var ship))
            return;

        var key = sensor.Comp.Alert;
        var timers = ship.Comp.SensorCooldowns;
        if (timers.TryGetValue(key, out var until) && until > _timing.CurTime)
            return;

        timers[key] = _timing.CurTime + TimeSpan.FromMinutes(1);
        Announce(key);
    }

    private void OnRampOpening(Entity<CMUSericaRampComponent> ramp, ref BeforeDoorOpenedEvent args)
    {
        if (!TryComp<CMUSericaFlightComponent>(Transform(ramp).GridUid, out var ship) ||
            ship.Sealed || !HasComp<CMUSericaGroundAssaultComponent>(ship.Surface))
            args.Cancel();
    }

    private bool CanCrush(EntityUid uid)
    {
        return Transform(uid).Anchored && !HasComp<FTLSmashImmuneComponent>(uid) &&
               !HasComp<MobStateComponent>(uid) &&
               (HasComp<DamageableComponent>(uid) || HasComp<DeleteOnExplosionComponent>(uid) ||
                HasComp<ZLevelWallSupportComponent>(uid));
    }

    private void ImpactEffects(Entity<CMUSericaFlightComponent> ship, Vector2i site)
    {
        var data = ship.Comp;
        var center = new EntityCoordinates(data.Surface, site);
        PlayContact(SurfaceContact, center, SurfaceAudio(0));
        VentPressure(data, site);
        ShakeApproach(data, site, 10, 3);
        foreach (var nozzle in Nozzles)
            SpawnAttachedTo("CMUSericaVapor", center.Offset(nozzle + new Vector2(0.5f)));
        foreach (var deck in data.Decks)
        {
            // The well deck can already hear the surface impact after transfer.
            if (deck != ship.Owner)
                PlayContact(TouchdownSound, new EntityCoordinates(deck, Vector2.Zero), DeckAudio(0));
            foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(new EntityCoordinates(deck, Vector2.Zero), 42))
            {
                if (Transform(mob).GridUid == deck && !_buckle.IsBuckled(mob))
                    _stun.TryKnockdown(mob.Owner, TimeSpan.FromSeconds(1));
            }
        }
    }

    private void PlayContact(SoundPathSpecifier cue, EntityCoordinates point, AudioParams settings)
    {
        if (_audio.PlayPvs(cue, point, settings) is { } sound)
            _pvs.AddSessionOverrides(sound.Entity, Robust.Shared.Player.Filter.BroadcastMap(Transform(point.EntityId).MapID));
    }

    private void LaunchEffects(Entity<CMUSericaFlightComponent> ship, Vector2i site)
    {
        var data = ship.Comp;
        var center = new EntityCoordinates(data.Surface, site);
        _audio.PlayPvs(LaunchSound, center, DeckAudio(0));
        ShakeApproach(data, site, 6, 2);
        VentPressure(data, site);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(center, 34))
        {
            if (Transform(mob).GridUid == data.Surface)
                _stun.TryKnockdown(mob.Owner, TimeSpan.FromSeconds(2));
        }
    }

    private void SetRamps(EntityUid ship, bool open)
    {
        var ramps = EntityQueryEnumerator<CMUSericaRampComponent, TransformComponent>();
        while (ramps.MoveNext(out var ramp, out _, out var xform))
        {
            if (xform.GridUid != ship)
                continue;
            if (open)
                _doors.StartOpening(ramp);
            else
                _doors.StartClosing(ramp);
        }
    }

    private void DeploySentries(CMUSericaFlightComponent data, Vector2i site)
    {
        foreach (var side in new[] { -1, 1 })
        {
            Deploy(new Vector2i(15 * side, -5), new Vector2i(15 * side, 1), new Vector2i(side, 0));
            Deploy(new Vector2i(11 * side, 11), new Vector2i(6 * side, 11), Vector2i.Up);
        }

        void Deploy(Vector2i primary, Vector2i alternate, Vector2i outward)
        {
            foreach (var shoulder in new[] { primary, alternate })
            foreach (var offset in new[] { shoulder, shoulder + outward, shoulder - outward })
            {
                var position = new EntityCoordinates(data.Surface, site + offset + new Vector2(0.5f));
                if (!_turf.TryGetTileRef(position, out var tile) || _turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable))
                    continue;
                var sentry = SpawnAttachedTo("RMCSentryDropship", position);
                _transform.SetWorldRotation(sentry, ((Vector2) outward).ToWorldAngle());
                data.Sentries.Add(sentry);
                return;
            }
        }
    }

    private void RemoveSentries(CMUSericaFlightComponent data)
    {
        foreach (var sentry in data.Sentries)
            QueueDel(sentry);
        data.Sentries.Clear();
    }
}
