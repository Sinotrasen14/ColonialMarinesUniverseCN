#pragma warning disable RA0002 // The tests set up cycles through restricted fields.

using Content.IntegrationTests.Fixtures;
using Content.Shared.CMU14.Weather;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.Weather;

/// <summary>
///     A one-tile map that is open to weather, and helpers to run storms on it.
/// </summary>
public abstract class CMUWeatherTestBase : GameTest
{
    protected TestMapData _map = default!;

    [SetUp]
    public async Task SetUpMap()
    {
        // Basalt is open to weather.
        _map = await Pair.CreateTestMap(initialized: true, "FloorBasalt");
    }

    protected CMUWeatherCycleComponent AddCycle(CMUWeatherEvent weatherEvent)
    {
        var cycle = SEntMan.EnsureComponent<CMUWeatherCycleComponent>(_map.MapUid);
        cycle.WeatherEvents = [weatherEvent];
        cycle.CheckCooldown = TimeSpan.Zero;
        return cycle;
    }

    protected CMUWeatherCycleComponent Start(CMUWeatherEvent weatherEvent)
    {
        var cycle = AddCycle(weatherEvent);
        Assert.That(Server.System<CMUWeatherSystem>().TryStartWeatherEvent((_map.MapUid, cycle), 0, true, out var message), Is.True, message);
        return cycle;
    }

    /// <summary>Adds basalt from the test tile out to this one, so the grid stays in one piece.</summary>
    protected EntityCoordinates AddTile(int x)
    {
        var maps = Server.System<SharedMapSystem>();
        for (var i = 1; i <= x; i++)
            maps.SetTile(_map.Grid, _map.Tile.GridIndices + new Vector2i(i, 0), _map.Tile.Tile);
        return maps.GridTileToLocal(_map.Grid, _map.Grid.Comp, _map.Tile.GridIndices + new Vector2i(x, 0));
    }

    protected float Damage(EntityUid uid) => Server.System<DamageableSystem>().GetTotalDamage(uid).Float();

    protected void Tick(int seconds = 1)
    {
        for (var i = 0; i < seconds; i++)
        {
            Server.System<CMUWeatherSystem>().Update(1f);
        }
    }
}

#pragma warning restore RA0002
