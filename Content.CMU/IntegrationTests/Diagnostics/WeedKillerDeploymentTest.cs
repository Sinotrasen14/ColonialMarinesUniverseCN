#pragma warning disable RA0002 // Seed the deployment deadline and geometry without waiting for a shuttle flight.

using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Areas;
using Content.Shared.CMU14.WeedKiller;
using Content.Shared.Coordinates;
using Robust.Shared.Map;
using Content.Shared._RMC14.WeedKiller;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.CMU14.Diagnostics;

public sealed class WeedKillerDeploymentTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task RadiusUsesDestinationEvenWithoutAnAreaAndExpiresOnTheSameBoundary()
    {
        var map = await Pair.CreateTestMap();
        EntityUid edge = default;
        EntityUid outside = default;
        EntityUid killer = default;
        var center = new Vector2i(10, -30);
        var boundary = center + new Vector2i(10, 24);
        var corner = center + new Vector2i(11, 24);
        var areas = Server.System<AreaSystem>();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
            EntityUid Place(Vector2i tile)
            {
                maps.SetTile(map.Grid, tile, floor);
                var ent = SEntMan.SpawnEntity(null, new EntityCoordinates(map.Grid.Owner, tile.X + .5f, tile.Y + .5f));
                SEntMan.AddComponent<DeletedByWeedKillerComponent>(ent);
                Assert.That(Server.System<SharedTransformSystem>().AnchorEntity(ent), Is.True);
                return ent;
            }

            var dest = Place(center);
            SEntMan.AddComponent<CMUWeedKillerRadiusComponent>(dest).Radius = 26;
            edge = Place(boundary);
            outside = Place(corner);
            var system = Server.System<WeedKillerSystem>();
            system.CreateWeedKiller(dest, dest.ToCoordinates());
            var component = SEntMan.EntityQuery<WeedKillerComponent>().Single();
            killer = component.Owner;
            component.Dropship = null;
            component.DisableAt = TimeSpan.MaxValue;
            Assert.That(component.LinkedAreas, Is.Empty);
            Assert.That(areas.CanResinPopup((map.Grid.Owner, map.Grid.Comp, null), boundary, null), Is.True);
            component.DeployAt = TimeSpan.Zero;
            system.Update(0);
            Assert.That(areas.CanResinPopup((map.Grid.Owner, map.Grid.Comp, null), boundary, null), Is.False);
            Assert.That(areas.CanResinPopup((map.Grid.Owner, map.Grid.Comp, null), corner, null), Is.True);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(edge), Is.True);
            Assert.That(SEntMan.Deleted(outside), Is.False);
            SEntMan.GetComponent<WeedKillerComponent>(killer).DisableAt = TimeSpan.Zero;
            Server.System<WeedKillerSystem>().Update(0);
            Assert.That(areas.CanResinPopup((map.Grid.Owner, map.Grid.Comp, null), boundary, null), Is.True);
        });
    }

    [Test]
    public async Task DeploymentDestroysWeedsAndExpiresAreaSuppressionWithoutSmokeEntities()
    {
        var map = await Pair.CreateTestMap();
        EntityUid weed = default;
        EntityUid untouched = default;
        EntityUid killer = default;
        EntityUid area = default;
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            weed = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<DeletedByWeedKillerComponent>(weed);
            Assert.That(transform.AnchorEntity(weed), Is.True);
            untouched = SEntMan.SpawnEntity(null, map.GridCoords);
            Assert.That(transform.AnchorEntity(untouched), Is.True);
            area = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<AreaComponent>(area);
            killer = SEntMan.SpawnEntity(null, map.GridCoords);
            var component = SEntMan.AddComponent<WeedKillerComponent>(killer);
            component.LinkedAreas.Add(area);
            var grid = transform.GetGrid(map.GridCoords)!.Value;
            component.Positions.Add(((grid, SEntMan.GetComponent<MapGridComponent>(grid)), Vector2i.Zero));
            component.DisableAt = TimeSpan.MaxValue;

            SEntMan.System<WeedKillerSystem>().Update(0);
            Assert.That(SEntMan.GetComponent<AreaComponent>(area).WeedKilling, Is.True);
            Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == "RMCGasWeedKiller"), Is.False);
            Assert.That(component.Positions, Is.Empty, "completed work must release grid references");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(weed), Is.True);
            Assert.That(SEntMan.Deleted(untouched), Is.False, "ordinary anchored objects must survive weedkiller");
            var component = SEntMan.GetComponent<WeedKillerComponent>(killer);
            component.DisableAt = Server.ResolveDependency<IGameTiming>().CurTime;
            SEntMan.System<WeedKillerSystem>().Update(0);
            Assert.That(SEntMan.GetComponent<AreaComponent>(area).WeedKilling, Is.False);
        });
    }

}
