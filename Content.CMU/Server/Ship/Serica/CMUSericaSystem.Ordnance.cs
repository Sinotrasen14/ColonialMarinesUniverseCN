using System.Linq;
using System.Numerics;
using Content.Server.CMU14.Explosion;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Explosion.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Spawners;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaSystem
{
    [Dependency] private ExplosionSystem _explosions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    // Keep the falling rounds and flashes on the same targets. Spread at most
    // three high-detail impacts over a salvo, even on a densely built colony.
    private static void SelectImpactPoints(CMUSericaFlightComponent data)
    {
        data.ImpactPoints.Clear();
        foreach (var tile in data.PendingHits.Values)
        {
            if (data.ImpactPoints.Any(other => (other - tile).LengthSquared < 49))
                continue;
            data.ImpactPoints.Add(tile);
            if (data.ImpactPoints.Count == 3)
                break;
        }
    }

    private void RemoveFallingRounds(CMUSericaFlightComponent data)
    {
        foreach (var round in data.FallingRounds)
        {
            if (!TerminatingOrDeleted(round))
                QueueDel(round);
        }
        data.FallingRounds.Clear();
    }

    private void ShowClearanceImpact(CMUSericaFlightComponent data, Vector2i site, Vector2i tile)
    {
        // Use the HE orbital bombardment renderer (flash, debris, shock wave,
        // ground or water particles, and lingering smoke). Never enqueue a second
        // damage flood or scorch adjacent buildings. Only confirmed targets are hit.
        var effect = Spawn(null, MapCoordinates.Nullspace);
        var visuals = AddComp<ExplosionVisualsComponent>(effect);
        visuals.Epicenter = _transform.ToMapCoordinates(new EntityCoordinates(data.Surface, tile + new Vector2(0.5f)));
        visuals.ExplosionType = "RMCOBXenoTunnel";
        visuals.CMUStartTime = _timing.CurTime;
        visuals.Intensity = [42f, 24f, 12f, 5f];
        visuals.SpaceMatrix = Matrix3x2.Identity;
        visuals.SpaceTileSize = 1;

        var rings = new Dictionary<int, List<Vector2i>>();
        for (var y = -3; y <= 3; y++)
        for (var x = -3; x <= 3; x++)
        {
            var ring = (int) MathF.Round(MathF.Sqrt(x * x + y * y));
            var cell = tile + new Vector2i(x, y);
            if (ring >= visuals.Intensity.Count || !data.ClearanceTiles.Contains(cell - site))
                continue;
            if (!rings.TryGetValue(ring, out var cells))
                rings[ring] = cells = new List<Vector2i>();
            cells.Add(cell);
        }
        visuals.Tiles[data.Surface] = rings;
        _explosions.PublishVisualState((effect, visuals));
        _pvs.AddSessionOverrides(effect, Filter.BroadcastMap(visuals.Epicenter.MapId));
        var appearance = AddComp<AppearanceComponent>(effect);
        _appearance.SetData(effect, ExplosionAppearanceData.Progress, int.MaxValue, appearance);
        var finished = new CMUExplosionVisualsFinishedEvent(2f);
        RaiseLocalEvent(effect, ref finished);
        EnsureComp<TimedDespawnComponent>(effect).Lifetime = finished.Lifetime;
    }
}
