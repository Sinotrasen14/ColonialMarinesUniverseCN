using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Fireman;
using Content.Shared.Body.Part;
using Content.Shared.CMU14.Combat.Grip;
using Content.Shared.CMU14.DroneOperator;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts.Events;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.DroneOperator;

[TestFixture]
public sealed class CMUDroneModuleDurabilityTest : GameTest
{
    [Test]
    public async Task MeleeModuleAppliesAndRemovesDurabilityBonuses()
    {
        var map = await Pair.CreateTestMap();
        EntityUid drone = default;
        EntityUid user = default;
        EntityUid module = default;
        EntityUid screwdriver = default;
        EntityUid victim = default;

        await Server.WaitAssertion(() =>
        {
            drone = SSpawnAtPosition("CMUDroneAndroid", map.GridCoords);
            user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            module = SSpawnAtPosition("CMUDroneModuleMelee", map.GridCoords);
            screwdriver = SSpawnAtPosition("CMScrewdriver", map.GridCoords);

            var hands = Server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, module), Is.True);
            Assert.That(hands.TryPickupAnyHand(user, screwdriver), Is.True);

            var install = new InteractUsingEvent(
                user,
                module,
                drone,
                SEntMan.GetComponent<TransformComponent>(drone).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(drone, install);
        });

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CMUDroneAndroidComponent>(drone).LimbSeveranceChanceMultiplier,
                Is.EqualTo(0.5f));
            Assert.That(SEntMan.HasComponent<CMUMachineGripComponent>(drone), Is.True);

            victim = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            Assert.That(Server.System<PullingSystem>().TryStartPull(drone, victim), Is.True);
        });

        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<FiremanCarrySystem>().IsAggressivelyGrabbed(victim), Is.True);

            var hit = new DamageSpecifier();
            hit.DamageDict["Blunt"] = 20;
            var applied = Server.System<DamageableSystem>().TryChangeDamage(drone, hit);
            Assert.That(applied, Is.Not.Null);
            Assert.That(applied!.GetTotal(), Is.EqualTo(FixedPoint2.New(16)));

            var uninstall = new InteractUsingEvent(
                user,
                screwdriver,
                drone,
                SEntMan.GetComponent<TransformComponent>(drone).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(drone, uninstall);
        });

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<CMUDroneAndroidComponent>(drone).LimbSeveranceChanceMultiplier,
                Is.EqualTo(1f));
            Assert.That(SEntMan.HasComponent<CMUMachineGripComponent>(drone), Is.False);

            var hit = new DamageSpecifier();
            hit.DamageDict["Blunt"] = 20;
            var applied = Server.System<DamageableSystem>().TryChangeDamage(drone, hit);
            Assert.That(applied, Is.Not.Null);
            Assert.That(applied!.GetTotal(), Is.EqualTo(FixedPoint2.New(20)));
        });
    }

    [TestCase(1f, true)]
    [TestCase(0f, false)]
    public async Task DroneSeveranceResistanceScalesDirectSeverAttempts(float multiplier, bool expectSever)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var drone = SSpawnAtPosition("CMUDroneAndroid", map.GridCoords);
            SEntMan.GetComponent<CMUDroneAndroidComponent>(drone).LimbSeveranceChanceMultiplier = multiplier;

            var index = Server.System<CMUMedicalBodyIndexSystem>();
            Assert.That(index.TryGetBodyPart(
                drone,
                new(BodyPartType.Arm, BodyPartSymmetry.Left),
                out var arm), Is.True);

            var sever = new BodyPartSeverAttemptEvent(drone, arm, BodyPartType.Arm);
            SEntMan.EventBus.RaiseLocalEvent(arm, ref sever, broadcast: true);

            Assert.That(sever.Succeeded, Is.EqualTo(expectSever));
        });
    }
}
