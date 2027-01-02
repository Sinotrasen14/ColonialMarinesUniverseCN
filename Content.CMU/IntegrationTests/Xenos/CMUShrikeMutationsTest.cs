using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUShrikeMutationsTest : GameTest
{
    [Test]
    public async Task SmashingFlingHurtsWithoutStunning()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            SEntMan.EnsureComponent<CMUMutationSmashingFlingComponent>(shrike);
            var marine = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords.Offset(new Vector2(0, 1)));
            SEntMan.EnsureComponent<MarineComponent>(marine);

            Fling(shrike, marine);

            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(marine), Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(marine), Is.False);
            Assert.That(Server.System<DamageableSystem>().GetTotalDamage(marine).Float(), Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task OnlyBodyFlingThrowsHivemates()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            var sister = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords.Offset(new Vector2(0, 1)));
            hives.SetHive(shrike, hive);
            hives.SetHive(sister, hive);

            Assert.That(Fling(shrike, sister), Is.False);

            SEntMan.EnsureComponent<CMUMutationBodyFlingComponent>(shrike);
            Assert.That(Fling(shrike, sister), Is.True);
            Assert.That(SEntMan.HasComponent<ThrownItemComponent>(sister), Is.True);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(sister), Is.False);
        });
    }

    [Test]
    public async Task SharedCureHealsTheShrikeToo()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var damageable = Server.System<DamageableSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var shrike = SEntMan.SpawnEntity("CMXenoShrike", map.GridCoords);
            var sister = SEntMan.SpawnEntity("CMXenoDrone", map.GridCoords.Offset(new Vector2(0, 1)));
            hives.SetHive(shrike, hive);
            hives.SetHive(sister, hive);
            SEntMan.EnsureComponent<CMUMutationSharedCureComponent>(shrike);
            foreach (var xeno in new[] { shrike, sister })
            {
                damageable.TryChangeDamage(xeno, new DamageSpecifier { DamageDict = { ["Blunt"] = 200 } }, true);
            }

            var before = damageable.GetTotalDamage(shrike);
            var cure = new CMUXenoPsychicCureActionEvent
            {
                Performer = shrike,
                Action = SpawnAction("CMUActionXenoPsychicCure"),
                Target = sister,
            };
            SEntMan.EventBus.RaiseLocalEvent(shrike, cure);

            Assert.That(cure.Handled, Is.True);
            Assert.That(damageable.GetTotalDamage(shrike) < before, Is.True);
        });
    }

    private bool Fling(EntityUid shrike, EntityUid target)
    {
        var fling = new CMUXenoPsychicFlingActionEvent
        {
            Performer = shrike,
            Action = SpawnAction("CMUActionXenoPsychicFling"),
            Target = target,
        };
        SEntMan.EventBus.RaiseLocalEvent(shrike, fling);
        return fling.Handled;
    }

    private Entity<Content.Shared.Actions.Components.ActionComponent> SpawnAction(string id)
    {
        var action = SEntMan.SpawnEntity(id, Robust.Shared.Map.MapCoordinates.Nullspace);
        return (action, SEntMan.GetComponent<Content.Shared.Actions.Components.ActionComponent>(action));
    }
}
