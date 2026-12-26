using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.GameTicking;
using Content.Shared.CMU14.ZLevels.Core.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Robust.Shared.EntitySerialization;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.ZLevels;

[TestFixture]
public sealed class CMUBiohazardHotelTest : GameTest
{
    /// <summary>Walks a person up and back down each staircase; a fall would hurt them.</summary>
    [Test]
    public async Task StairsConnectBothFloors()
    {
        (Vector2 Stair, Vector2 Up)[] stairs =
        [
            (new Vector2(-4.5f, -1.5f), Vector2.UnitY),
            (new Vector2(2.5f, 3.5f), Vector2.UnitX),
            (new Vector2(6.5f, 4.5f), -Vector2.UnitX),
            (new Vector2(9.5f, -5.5f), -Vector2.UnitX),
            (new Vector2(18.5f, 8.5f), Vector2.UnitY),
        ];

        var transform = Server.System<SharedTransformSystem>();
        var damageable = Server.System<DamageableSystem>();
        EntityUid lower = default;
        EntityUid upper = default;
        await Server.WaitAssertion(() =>
        {
            Server.System<GameTicker>().LoadGameMap(SProtoMan.Index<GameMapPrototype>("CMUBiohazardHotel"),
                out var mapId, DeserializationOptions.Default with { InitializeMaps = true });
            lower = Server.System<SharedMapSystem>().GetMap(mapId);
            var above = Server.System<CMUZLevelsSystem>()
                .GetAllMapsAbove((lower, SEntMan.GetComponent<CMUZLevelMapComponent>(lower)));
            Assert.That(above, Has.Count.EqualTo(1));
            upper = above[0];
        });

        foreach (var (stair, up) in stairs)
        {
            EntityUid person = default;
            await Server.WaitPost(() => person = SEntMan.SpawnEntity("CMMobHuman", new EntityCoordinates(lower, stair - up)));
            await Pair.RunTicksSync(5);

            await Walk(person, stair - up, stair + up);
            await Check(person, upper, $"up the stairs at {stair}");
            await Walk(person, stair + up, stair - up);
            await Check(person, lower, $"down the stairs at {stair}");
        }

        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(upper);
            SEntMan.DeleteEntity(lower);
        });

        async Task Walk(EntityUid person, Vector2 from, Vector2 to)
        {
            const int steps = 40;
            for (var i = 1; i <= steps; i++)
            {
                var position = Vector2.Lerp(from, to, i / (float) steps);
                await Server.WaitPost(() => transform.SetWorldPosition(person, position));
                await Pair.RunTicksSync(1);
            }

            await Pair.RunTicksSync(30);
        }

        async Task Check(EntityUid person, EntityUid map, string where)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<TransformComponent>(person).MapUid, Is.EqualTo(map), $"Did not get {where}.");
                Assert.That(damageable.GetTotalDamage(person), Is.EqualTo(FixedPoint2.Zero), $"Got hurt {where}.");
            });
        }
    }
}
