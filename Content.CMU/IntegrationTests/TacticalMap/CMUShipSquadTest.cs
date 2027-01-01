using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.TacticalMap;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Overwatch;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.CMU14;
using Content.Shared.CMU14.Weapons.Ranged.IFF;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.CMU14.TacticalMap;

[TestFixture]
public sealed class CMUShipSquadTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task ShipDeckShowsOnlyTrackedMembersOfTheSelectedSquad()
    {
        var ship = await Pair.CreateTestMap();
        var planet = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var system = Server.System<TacticalMapSystem>();
            SEntMan.EnsureComponent<ShipFactionComponent>(ship.MapUid).Faction = "govfor";
            Assert.That(system.TryGetTrackingMap(ship.Grid.Owner, out _), Is.False);
            var squad = SEntMan.SpawnEntity("SquadGovforBravo", MapCoordinates.Nullspace);
            var console = SEntMan.SpawnEntity(null, ship.GridCoords);
            var overwatch = SEntMan.EnsureComponent<OverwatchConsoleComponent>(console);
            var viewer = SSpawnAtPosition("CMMobHuman", ship.GridCoords);
            SEntMan.EnsureComponent<TacticalMapUserComponent>(viewer);
            var squads = Server.System<SquadSystem>();
            squads.AssignSquad(viewer, squad, null);

#pragma warning disable RA0002 // Supply the role icon and selected squad without a full round.
            overwatch.Squad = SEntMan.GetNetEntity(squad);
            EntityUid Track(EntityCoordinates coords, bool inSquad = true)
            {
                var member = SSpawnAtPosition("CMMobHuman", coords);
                if (inSquad)
                    squads.AssignSquad(member, squad, null);
                SEntMan.EnsureComponent<TacticalMapIconComponent>(member).Icon =
                    new SpriteSpecifier.Rsi(new ResPath("/Textures/_RMC14/Interface/map_blips.rsi"), "marine");
                SEntMan.EnsureComponent<ActiveTacticalMapTrackedComponent>(member);
                system.RefreshTracked(member);
                return member;
            }
#pragma warning restore RA0002

            var aboard = Track(ship.GridCoords);
            var detached = Track(ship.GridCoords);
            SEntMan.EnsureComponent<CMUIFFRemovedComponent>(detached);
            var unrelated = Track(ship.GridCoords, false);
            var deployed = Track(planet.GridCoords);
            foreach (var source in new[] { viewer, console })
            {
                var blips = system.GetShipSquadBlips(source, [ship.MapUid])!;
                Assert.That(blips.ContainsKey(aboard.Id), Is.True);
                Assert.That(blips.ContainsKey(detached.Id), Is.False);
                Assert.That(blips.ContainsKey(unrelated.Id), Is.False);
                Assert.That(blips.ContainsKey(deployed.Id), Is.False);
            }

            Server.System<SharedTransformSystem>().SetCoordinates(aboard, planet.GridCoords);
            Assert.That(system.GetShipSquadBlips(viewer, [ship.MapUid])!.ContainsKey(aboard.Id), Is.False);
        });
    }
}
