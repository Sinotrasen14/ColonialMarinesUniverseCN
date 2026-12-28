using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.Xenonids.Watch;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.HiveLeader;
using Content.Shared._RMC14.Xenonids.ManageHive;
using Content.Shared._RMC14.Xenonids.Watch;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUShrikeTest : GameTest
{
    [Test]
    public async Task ForceThrowsOnlyEnemiesInFront()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            Server.System<SharedTransformSystem>().SetWorldRotation(shrike, Direction.North.ToAngle());
            var front = SpawnMarine(new Vector2(0, 2));
            var behind = SpawnMarine(new Vector2(0, -2));

            var force = new CMUXenoUnrelentingForceActionEvent
            {
                Performer = shrike,
                Action = SpawnAction("CMUActionXenoUnrelentingForce"),
            };
            SEntMan.EventBus.RaiseLocalEvent(shrike, force);

            Assert.That(force.Handled, Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(front), Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(front), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(behind), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(behind), Is.False);
        });

        EntityUid SpawnMarine(Vector2 offset)
        {
            var marine = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(offset));
            SEntMan.EnsureComponent<MarineComponent>(marine);
            return marine;
        }
    }

    [Test]
    public async Task CureHealsOnlyTheHive()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var damageable = Server.System<DamageableSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            var sister = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords.Offset(new Vector2(1, 0)));
            var stranger = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords.Offset(new Vector2(-1, 0)));
            hives.SetHive(shrike, hive);
            hives.SetHive(sister, hive);

            foreach (var target in new[] { sister, stranger })
            {
                damageable.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Blunt"] = 200 } }, true);
                var before = damageable.GetTotalDamage(target);
                var cure = new CMUXenoPsychicCureActionEvent
                {
                    Performer = shrike,
                    Action = SpawnAction("CMUActionXenoPsychicCure"),
                    Target = target,
                };
                SEntMan.EventBus.RaiseLocalEvent(shrike, cure);

                Assert.That(cure.Handled, Is.EqualTo(target == sister));
                Assert.That(damageable.GetTotalDamage(target) < before, Is.EqualTo(target == sister));
            }
        });
    }

    [Test]
    public async Task DronesNeedNuclearWarToBecomeAShrike()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var drone = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            var evolution = SEntMan.GetComponent<XenoEvolutionComponent>(drone);
            Assert.That(evolution.EvolvesToWithoutPoints.Any(id => id == "CMXenoShrike"), Is.False);

            Server.System<XenoEvolutionSystem>().CMUAddEvolution(drone, "CMXenoShrike");
            Assert.That(evolution.EvolvesToWithoutPoints.Count(id => id == "CMXenoShrike"), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CountsAsTierFour()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var xeno = SEntMan.GetComponent<XenoComponent>(SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords));
            Assert.That(xeno.DisplayTier, Is.EqualTo(4));
            Assert.That(xeno.Tier, Is.Zero, "takes no tier 3 slot");
            Assert.That(xeno.BypassTierCount, Is.True);
        });
    }

    [Test]
    public async Task LeadsTheHiveLikeAQueen()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            Assert.That(SEntMan.GetComponent<DropshipHijackerComponent>(shrike).IsHumanHijacker, Is.False);
            Assert.That(SEntMan.HasComponent<ManageHiveComponent>(shrike), Is.True);
            Assert.That(SEntMan.HasComponent<HiveLeaderGranterComponent>(shrike), Is.True);
            Assert.That(SEntMan.HasComponent<XenoEvolutionGranterComponent>(shrike), Is.False, "she is no Queen");
        });
    }

    [Test]
    public async Task BuildsLikeADrone()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var shrike = SEntMan.GetComponent<XenoConstructionComponent>(SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords));
            var drone = SEntMan.GetComponent<XenoConstructionComponent>(SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords));

            Assert.That(shrike.CanBuild, Is.EqualTo(drone.CanBuild));
            Assert.That(shrike.CanOrderConstruction, Is.EqualTo(drone.CanOrderConstruction));
            Assert.That(shrike.BuildDelay, Is.EqualTo(drone.BuildDelay));
        });
    }

    [Test]
    public async Task WatchesTheHiveWithoutAQueen()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            var sister = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            hives.SetHive(shrike, hive);
            hives.SetHive(sister, hive);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, shrike);

            Server.System<XenoWatchSystem>().Watch(shrike, sister);
            Assert.That(SEntMan.TryGetComponent(shrike, out XenoWatchingComponent? watching), Is.True);
            Assert.That(watching!.Watching, Is.EqualTo(sister));
        });
    }

    [Test]
    public async Task HiveWaitsFiveMinutesAfterItsShrikeDies()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var shrikes = Server.System<CMUXenoShrikeSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var otherHive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            hives.SetHive(shrike, hive);
            Assert.That(shrikes.GetRespawnCooldown(hive), Is.EqualTo(TimeSpan.Zero));

            Server.System<MobStateSystem>().ChangeMobState(shrike, MobState.Dead);
            Assert.That(shrikes.GetRespawnCooldown(hive), Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(shrikes.GetRespawnCooldown(otherHive), Is.EqualTo(TimeSpan.Zero));
        });
    }

    private Entity<Content.Shared.Actions.Components.ActionComponent> SpawnAction(string id)
    {
        var action = SEntMan.SpawnEntity(id, Robust.Shared.Map.MapCoordinates.Nullspace);
        return (action, SEntMan.GetComponent<Content.Shared.Actions.Components.ActionComponent>(action));
    }
}
