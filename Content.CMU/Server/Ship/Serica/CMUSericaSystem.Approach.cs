using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.CameraShake;
using Content.Shared.CMU14.Atmos;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private RMCCameraShakeSystem _shake = default!;

    private static readonly SoundPathSpecifier SiteLock = new("/Audio/CMU14/Serica/serica_site_lock.ogg");
    private static readonly SoundPathSpecifier CabinEngines = new("/Audio/CMU14/Serica/serica_descent_cabin.ogg");
    private static readonly SoundPathSpecifier ClearanceImpact = new("/Audio/CMU14/Serica/serica_clearance_impact.ogg");
    private static readonly SoundPathSpecifier Incoming = new("/Audio/CMU14/Serica/serica_incoming.ogg");
    private static readonly SoundPathSpecifier TubeLaunch = new("/Audio/CMU14/Serica/serica_clearance_launch.ogg");
    private static readonly SoundPathSpecifier FinalLaunch = new("/Audio/CMU14/Serica/serica_final_launch.ogg");
    private static readonly SoundPathSpecifier FinalIncoming = new("/Audio/CMU14/Serica/serica_final_incoming.ogg");
    private static readonly SoundPathSpecifier FinalImpact = new("/Audio/CMU14/Serica/serica_final_impact.ogg");
    private static readonly SoundPathSpecifier FinalHullImpact = new("/Audio/CMU14/Serica/serica_final_impact_cabin.ogg");
    private static readonly SoundPathSpecifier PressureHiss = new("/Audio/Magic/Cults/ClockCult/steam_whoosh.ogg");

    private static AudioParams DeckAudio(float volume) =>
        AudioParams.Default.WithMaxDistance(65).WithReferenceDistance(3).WithRolloffFactor(0.055f).WithVolume(volume);

    private static AudioParams SurfaceAudio(float volume) =>
        AudioParams.Default.WithMaxDistance(110).WithReferenceDistance(12).WithRolloffFactor(0.24f).WithVolume(volume);

    private void StartEngines(CMUSericaFlightComponent data, EntityCoordinates ground)
    {
        TrackCue(data, ApproachSound, ground, 0, 1);
        foreach (var deck in data.Decks)
            TrackCue(data, CabinEngines, new EntityCoordinates(deck, Vector2.Zero), 0, 1);

        // The confirmation is a physical sound from the landing computer. Only the
        // hull vibration and machinery reach people elsewhere aboard the ship.
        var consoles = EntityQueryEnumerator<CMUSericaConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var console, out _, out var pos))
        {
            if (pos.GridUid is { } deck && data.Decks.Contains(deck) &&
                _audio.PlayPvs(SiteLock, console, AudioParams.Default.WithVolume(-3).WithMaxDistance(7)) is { } cue)
                data.EngineSounds.Add(cue.Entity);
        }
    }

    internal void UpdateLighting(CMUSericaFlightComponent data, TimeSpan now)
    {
        if (now < data.NextLighting ||
            !data.DescentLighting && data.CabinPower == data.TargetPower && data.Plumes.Count == 0)
            return;

        data.NextLighting = now + TimeSpan.FromMilliseconds(100);
        var remaining = (float) (data.Deadline - now).TotalSeconds;
        if (data.DescentLighting || data.CabinPower != data.TargetPower)
        {
            var delta = Math.Clamp(data.TargetPower - data.CabinPower, -0.025f, 0.025f);
            SetCabinLights(data, data.CabinPower + delta, CMUSericaState.ApproachSeconds - remaining);
        }

        var thrust = Math.Clamp(1 - remaining / 7f, 0f, 1f);
        foreach (var plume in data.Plumes)
        {
            if (!TerminatingOrDeleted(plume))
                _lights.SetEnergy(plume, 1f + 4 * thrust + _random.NextFloat(0, 0.35f));
        }
    }

    private void CacheVents(CMUSericaFlightComponent data)
    {
        foreach (var deck in data.Decks)
            data.Vents[deck] = new List<Vector2i>();
        var vents = EntityQueryEnumerator<CMULifeSupportVentComponent, TransformComponent>();
        while (vents.MoveNext(out _, out _, out var pos))
        {
            if (pos.GridUid is { } grid && data.Vents.TryGetValue(grid, out var locations))
                locations.Add(pos.LocalPosition.Floored());
        }
    }

    private void VentPressure(CMUSericaFlightComponent data, Vector2i site)
    {
        // Condensation is visual only. It must not change the breathable atmosphere.
        foreach (var (deck, vents) in data.Vents)
        {
            if (vents.Count != 0 && !TerminatingOrDeleted(deck))
                Puff(deck, vents[_random.Next(vents.Count)]);
        }
        var start = _random.Next(Nozzles.Length);
        for (var i = 0; i < 3; i++)
            Puff(data.Surface, site + Nozzles[(start + i * 3) % Nozzles.Length]);

        void Puff(EntityUid grid, Vector2i tile)
        {
            var pos = new EntityCoordinates(grid, tile + new Vector2(0.5f));
            SpawnAttachedTo("CMUSericaVapor", pos);
            _audio.PlayPvs(PressureHiss, pos, AudioParams.Default.WithVolume(-10)
                .WithPitchScale(_random.NextFloat(0.82f, 1.18f)));
        }
    }

    private void ShakeApproach(CMUSericaFlightComponent data, Vector2i site, int pulses, int strength)
    {
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var actor, out _, out var pos))
        {
            if (pos.GridUid is { } grid && data.Decks.Contains(grid))
            {
                _shake.ShakeCamera(actor, pulses, Math.Max(1, strength - (_buckle.IsBuckled(actor) ? 1 : 0)));
                continue;
            }
            if (pos.MapUid != Transform(data.Surface).MapUid)
                continue;
            var delta = _transform.GetWorldPosition(pos) - (Vector2) site;
            var distance = Vector2.Max(Vector2.Abs(delta) -
                new Vector2(CMUSericaState.HalfWidth, CMUSericaState.HalfHeight), Vector2.Zero).Length();
            if (distance <= 22)
                _shake.ShakeCamera(actor, distance < 8 ? pulses : Math.Max(1, pulses / 2),
                    distance < 8 ? strength : 1);
        }
    }

    private void TrackCue(CMUSericaFlightComponent data, SoundPathSpecifier sound, EntityCoordinates point,
        float volume, float pitch)
    {
        var settings = point.EntityId == data.Surface ? SurfaceAudio(volume) : DeckAudio(volume);
        if (_audio.PlayPvs(sound, point, settings.WithPitchScale(pitch)) is not { } cue)
            return;

        // The normal visibility radius is smaller than a deck. Keep the source
        // positional, but deliver it to listeners beyond the center of the grid.
        _pvs.AddSessionOverrides(cue.Entity, Filter.BroadcastMap(Transform(point.EntityId).MapID));
        data.EngineSounds.Add(cue.Entity);
    }

    private const int OpeningVolleyCount = 3;
    private const double FinalFlightSeconds = 1.25;
    private static readonly int[] FinalVolleyCountdown = [22, 20, 17];

    private static float VolleyPitch(CMUSericaFlightComponent data) => data.FinalSalvos switch
    {
        0 => data.Salvos switch { 1 => 1.015f, 2 => 0.955f, _ => 1.075f },
        1 => 1.04f,
        2 => 0.985f,
        _ => 0.87f,
    };

    private bool FireClearanceVolley(Entity<CMUSericaFlightComponent> ship, Vector2i site, TimeSpan now, bool final)
    {
        var data = ship.Comp;
        var targets = new List<EntityUid>();
        if (Survey(ship, site, targets, out data.Obstacles) != null)
            return false;
        if (targets.Count == 0)
        {
            data.Armed = false;
            return true;
        }

        // Split the existing bow-to-stern sweep between orbital and close fire.
        // Small sites can be fully cleared before entry. Never fire at empty ground.
        var waves = final
            ? FinalVolleyCountdown.Length - data.FinalSalvos
            : OpeningVolleyCount + FinalVolleyCountdown.Length - data.Salvos;
        var batch = (targets.Count + waves - 1) / waves;
        foreach (var uid in targets.OrderByDescending(id => Transform(id).LocalPosition.Y)
                     .ThenBy(id => Transform(id).LocalPosition.X).Take(batch))
            data.PendingHits[uid] = Transform(uid).LocalPosition.Floored();

        SelectImpactPoints(data);
        data.Salvos++;
        if (final)
            data.FinalSalvos++;
        data.ImpactAt = now + TimeSpan.FromSeconds(final ? FinalFlightSeconds : CMUSericaState.FlightSeconds);
        var side = data.Salvos % 2 == 1 ? -21 : 18;
        var tube = new EntityCoordinates(data.Decks[1], new Vector2(side + 0.5f, side < 0 ? -1.5f : -0.5f));
        SpawnAttachedTo("CMUSericaLaunchFlash", tube);
        SpawnAttachedTo("CMUSericaVapor", tube);
        // One report per listener map. Ground observers hear the incoming round
        // and its impact, while the crew hears the launch tube and a distant hit.
        var pitch = VolleyPitch(data);
        foreach (var deck in data.Decks)
            TrackCue(data, final ? FinalLaunch : TubeLaunch, new EntityCoordinates(deck, Vector2.Zero), -2, pitch);
        // The ground gets the incoming projectile, never a copy of the tube mechanism.
        TrackCue(data, final ? FinalIncoming : Incoming, new EntityCoordinates(data.Surface, site), -2, pitch);
        ShakeApproach(data, site, 3, 1);
        return true;
    }

    internal void ResolveVolley(Entity<CMUSericaFlightComponent> ship, TimeSpan now)
    {
        var data = ship.Comp;
        if (data.ImpactAt is not { } impact)
            return;

        if (now < impact)
        {
            if (impact - now <= TimeSpan.FromSeconds(1) && data.FallingRounds.Count == 0)
            {
                foreach (var tile in data.ImpactPoints)
                {
                    var center = new EntityCoordinates(data.Surface, tile + new Vector2(0.5f));
                    data.FallingRounds.Add(SpawnAttachedTo("CMUOrbitalCannonWarheadFallingExplosive", center));
                }
            }
            return;
        }

        RemoveFallingRounds(data);
        data.ImpactAt = null;
        if (data.Site is not { } site || Comp<CMUSericaDeckComponent>(ship).Phase != CMUSericaPhase.Descending)
        {
            data.PendingHits.Clear();
            return;
        }

        var targets = new List<EntityUid>();
        if (Survey(ship, site, targets, out data.Obstacles) != null)
        {
            WaveOff(data, now);
            return;
        }

        var bursts = new HashSet<Vector2i>();
        foreach (var uid in targets)
        {
            if (!data.PendingHits.TryGetValue(uid, out var tile) || Transform(uid).LocalPosition.Floored() != tile)
                continue;
            QueueDel(uid);
            data.Obstacles--;
            bursts.Add(tile);
        }
        data.PendingHits.Clear();
        if (bursts.Count == 0)
            return;
        foreach (var point in data.ImpactPoints)
        {
            if (bursts.Contains(point))
                ShowClearanceImpact(data, site, point);
        }
        if (!data.ImpactPoints.Any(bursts.Contains))
            ShowClearanceImpact(data, site, bursts.First());
        data.ImpactPoints.Clear();
        var pitch = VolleyPitch(data);
        var impactPoint = new EntityCoordinates(data.Surface, bursts.First() + new Vector2(0.5f));
        var final = data.FinalSalvos > 0;
        TrackCue(data, final ? FinalImpact : ClearanceImpact, impactPoint, -1, pitch);
        foreach (var deck in data.Decks)
            TrackCue(data, final ? FinalHullImpact : ClearanceImpact, new EntityCoordinates(deck, Vector2.Zero),
                final ? -7 : -11, pitch);
        ShakeApproach(data, site, 4, 2);
    }
}
