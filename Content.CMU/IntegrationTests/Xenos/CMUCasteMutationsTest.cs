using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Evasion;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.CMU14.Xenonids;

[TestFixture]
public sealed class CMUCasteMutationsTest : GameTest
{
    [Test]
    public async Task LosingAMutationRestoresTheNumbers()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var bull = SEntMan.SpawnEntity("CMXenoBull", map.GridCoords);
            var charge = SEntMan.GetComponent<XenoToggleChargingComponent>(bull);
            var (stages, cost) = (charge.MaxStage, charge.PlasmaPerStep);
            SEntMan.EnsureComponent<CMUMutationRailgunComponent>(bull);
            SEntMan.EnsureComponent<CMUMutationSpeedDemonComponent>(bull);
            Assert.That(charge.MaxStage, Is.GreaterThan(stages));
            Assert.That(charge.PlasmaPerStep, Is.GreaterThan(cost));
            SEntMan.RemoveComponent<CMUMutationRailgunComponent>(bull);
            SEntMan.RemoveComponent<CMUMutationSpeedDemonComponent>(bull);
            Assert.That(charge.MaxStage, Is.EqualTo(stages));
            Assert.That(charge.PlasmaPerStep, Is.EqualTo(cost));

            var lurker = SEntMan.SpawnEntity("CMXenoLurker", map.GridCoords);
            var invisible = SEntMan.GetComponent<XenoTurnInvisibleComponent>(lurker);
            var plasma = invisible.PlasmaCost;
            SEntMan.EnsureComponent<CMUMutationAmbushComponent>(lurker);
            Assert.That(invisible.PlasmaCost, Is.GreaterThan(plasma));
            SEntMan.RemoveComponent<CMUMutationAmbushComponent>(lurker);
            Assert.That(invisible.PlasmaCost, Is.EqualTo(plasma));

            var runner = SEntMan.SpawnEntity("CMXenoRunner", map.GridCoords);
            var evasion = SEntMan.GetComponent<EvasionComponent>(runner);
            var before = evasion.ModifiedEvasion;
            SEntMan.EnsureComponent<CMUMutationIngrainedEvasionComponent>(runner);
            Assert.That(evasion.ModifiedEvasion, Is.EqualTo(before + 30));
            SEntMan.RemoveComponent<CMUMutationIngrainedEvasionComponent>(runner);
            Assert.That(evasion.ModifiedEvasion, Is.EqualTo(before));
        });
    }

    [Test]
    public async Task FullyAcidKeepsTheAmountOfDamage()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var melee = Server.System<SharedMeleeWeaponSystem>();
            var acider = SEntMan.SpawnEntity("RMCXenoRunnerAcider", map.GridCoords);
            var before = melee.GetDamage(acider, acider).GetTotal();
            SEntMan.EnsureComponent<CMUMutationFullyAcidComponent>(acider);
            var after = melee.GetDamage(acider, acider);
            Assert.That(after.GetTotal(), Is.EqualTo(before));
            Assert.That(after.DamageDict["Heat"], Is.EqualTo(before));
            Assert.That(before, Is.GreaterThan(FixedPoint2.Zero));
        });
    }
}
