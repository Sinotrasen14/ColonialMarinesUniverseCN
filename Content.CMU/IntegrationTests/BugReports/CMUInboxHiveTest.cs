using System.Linq;
using System.Numerics;
using Content.Shared.GameTicking;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.AcidPillar;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Xenonids.AciderGeneration;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.Server._RMC14.Language.Systems;
using Content.Server._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.BugReports;

[TestFixture]
public sealed class CMUInboxHiveTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task AcidPillarsAreLimitedPerBuilderAndStillRequireSpacing()
    {
        const string pillar = "HiveAcidPillarXeno";
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var construction = Server.System<SharedXenoConstructionSystem>();
            var hives = Server.System<XenoHiveSystem>();
            var hive = SSpawnAtPosition("CMXenoHive", map.GridCoords);
#pragma warning disable RA0002 // Keep construction immediate on a reused test server.
            SComp<HiveComponent>(hive).InstantBuildDuration =
                Server.System<SharedGameTicker>().RoundDuration() + TimeSpan.FromMinutes(1);
#pragma warning restore RA0002
            var origin = map.GridCoords.Offset(new Vector2(0.5f));
            var prototype = SProtoMan.Index<EntityPrototype>(pillar);
            var factory = Server.ResolveDependency<IComponentFactory>();
            Assert.That(prototype.TryGetComponent<XenoSecretionLimitedComponent>(out var limit, factory), Is.True);
            var cap = limit!.Amount;
            Assert.That(cap, Is.Positive);

            // Give each builder a row with room for one more pillar than their allowance.
            for (var x = 0; x <= 2 * cap + 1; x++)
            for (var y = 0; y <= 2; y++)
            {
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
                hives.SetHive(SSpawnAtPosition("XenoWeeds", origin.Offset(new Vector2(x, y))), hive);
            }

            var lord = SSpawnAtPosition("CMXenoHivelord", origin);
            var queen = SSpawnAtPosition("CMXenoQueen", origin.Offset(Vector2.UnitY));
            hives.SetHive(lord, hive);
            hives.SetHive(queen, hive);
            bool Build(EntityUid builder, int x, int y) =>
                construction.TryStartSecrete((builder, SComp<XenoConstructionComponent>(builder)),
                    pillar, origin.Offset(new Vector2(x, y)));

            var transforms = Server.System<SharedTransformSystem>();
            bool BuildInRow(EntityUid builder, int index, int row)
            {
                var x = 2 * index;
                transforms.SetCoordinates(builder, origin.Offset(new Vector2(x, row)));
                return Build(builder, x + 1, row);
            }

            var charges = construction.GetHiveInstantBuildsRemaining(hive);
            Assert.That(BuildInRow(lord, 0, 0), Is.True);
            var first = SEntMan.QueryEntities<AcidPillarComponent>().Single().Owner;
            Assert.That(Build(queen, 1, 1), Is.False, "A second builder cannot bypass spacing.");

            for (var i = 1; i < cap; i++)
                Assert.That(BuildInRow(lord, i, 0), Is.True);
            Assert.That(BuildInRow(lord, cap, 0), Is.False, "A clear tile cannot bypass the builder cap.");

            for (var i = 0; i < cap; i++)
                Assert.That(BuildInRow(queen, i, 2), Is.True, "Each builder has a separate allowance.");
            Assert.That(BuildInRow(queen, cap, 2), Is.False);
            Assert.That(construction.GetHiveInstantBuildsRemaining(hive), Is.EqualTo(charges - 2 * cap));

            SEntMan.DeleteEntity(first);
            Assert.That(construction.CanPlaceLimitedXenoStructure(queen, pillar), Is.False);
            Assert.That(BuildInRow(lord, cap, 0), Is.True, "Destruction frees only the original builder's slot.");
            Assert.That(construction.CanPlaceLimitedXenoStructure(lord, pillar), Is.False);
            Assert.That(SEntMan.QueryEntities<AcidPillarComponent>().Count(), Is.EqualTo(2 * cap));
        });
    }

    [Test]
    public async Task HostileNpcJoeDoesNotChargeTheAcidRunner()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var runner = SSpawnAtPosition("RMCXenoRunnerAcider", map.GridCoords);
            var joe = SSpawnAtPosition("CMUMobWorkingJoeHostile", map.GridCoords);
            var marine = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var acid = SComp<XenoAciderGenerationComponent>(runner);
            SEntMan.EventBus.RaiseLocalEvent(runner, new MeleeHitEvent([joe], runner, runner, new DamageSpecifier(), null));
            Assert.That(acid.ExpireAt, Is.Null);
            SEntMan.EventBus.RaiseLocalEvent(runner, new MeleeHitEvent([joe, marine], runner, runner, new DamageSpecifier(), null));
            Assert.That(acid.ExpireAt, Is.Not.Null);
        });
    }

    [Test]
    public async Task ReleasingAHostDoesNotLaunchItFromTheNest()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            // The one-tile fixture ends at the nest's half-tile release offset.
            var maps = Server.System<SharedMapSystem>();
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var origin = map.GridCoords.Offset(new Vector2(0.5f));
            var nest = SEntMan.SpawnAttachedTo(null, origin);
            var host = SSpawnAtPosition("CMMobHuman", origin);
            var transforms = Server.System<SharedTransformSystem>();
            transforms.SetCoordinates(host, new EntityCoordinates(nest, Vector2.Zero));
#pragma warning disable RA0002 // Seed the relationship without waiting for the nesting action.
            SEntMan.EnsureComponent<XenoNestComponent>(nest).Nested = host;
            SEntMan.EnsureComponent<XenoNestedComponent>(host).Nest = nest;
#pragma warning restore RA0002
            Server.System<SharedPhysicsSystem>().SetLinearVelocity(host, new Vector2(10, 0));
            var start = transforms.GetWorldPosition(nest);
            SEntMan.DeleteEntity(nest);
            Assert.That(SEntMan.EntityExists(host), Is.True);
            Assert.That(Vector2.Distance(start, transforms.GetWorldPosition(host)), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(SComp<TransformComponent>(host).ParentUid, Is.EqualTo(map.GridCoords.EntityId));
            Assert.That(SComp<PhysicsComponent>(host).LinearVelocity, Is.EqualTo(Vector2.Zero));
        });
    }

    [Test]
    public async Task DeletingOccupiedTunnelReturnsOccupantsToTheGrid()
    {
        var map = await Pair.CreateTestMap();
        EntityUid first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            var tunnel = SSpawnAtPosition("XenoTunnel", map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            var inside = containers.EnsureContainer<Container>(tunnel, XenoTunnelComponent.ContainedMobsContainerId);
            first = SSpawnAtPosition("CMXenoDrone", map.GridCoords);
            second = SSpawnAtPosition("CMXenoDrone", map.GridCoords);
            Assert.That(containers.Insert(first, inside), Is.True);
            Assert.That(containers.Insert(second, inside), Is.True);
            SEntMan.DeleteEntity(tunnel);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            foreach (var mob in new[] { first, second })
            {
                Assert.That(SEntMan.EntityExists(mob), Is.True);
                Assert.That(SComp<TransformComponent>(mob).ParentUid, Is.EqualTo(map.GridCoords.EntityId));
                Assert.That(SEntMan.HasComponent<InXenoTunnelComponent>(mob), Is.False);
            }
        });
    }

    [Test]
    public async Task DelayedPathogenAssignmentRespectsTheInfectingHive()
    {
        var map = await Pair.CreateTestMap();
        EntityUid larva = default, corrupted = default;
        await Server.WaitAssertion(() =>
        {
            corrupted = SSpawnAtPosition("CMUCorruptedHive", map.GridCoords);
            larva = SSpawnAtPosition("CMU14XenoBloodburster", map.GridCoords);
            Server.System<XenoHiveSystem>().SetHive(larva, corrupted);
            SSpawnAtPosition("CMUPathogenHive", map.GridCoords);
        });
        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<XenoHiveSystem>().GetHive(larva)?.Owner, Is.EqualTo(corrupted));
        });
    }

    [Test]
    public async Task PathogenKingUsesTheOvermindsLanguage()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hive = SSpawnAtPosition("CMUPathogenHive", map.GridCoords);
            var prototype = SComp<HiveComponent>(hive).KingPrototype;
            Assert.That(prototype, Is.Not.Null);
            var king = SSpawnAtPosition(prototype!.Value.Id, map.GridCoords);
            Assert.That(Server.System<XenoHiveSystem>().GetHive(king)?.Owner, Is.EqualTo(hive));
            Assert.That(Server.System<LanguageSystem>().GetCurrentLanguage(king).Id, Is.EqualTo("Pathogen"));
        });
    }
}
