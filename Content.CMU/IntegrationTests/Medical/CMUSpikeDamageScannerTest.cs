using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.ZLevelBuilding.Pit;
using Content.Shared._RMC14.Medical.Scanner;
using Content.Shared.CMU14.ZLevelBuilding.Pit;
using Content.Shared.Damage.Systems;

namespace Content.IntegrationTests.CMU14.Medical;

[TestFixture]
public sealed class CMUSpikeDamageScannerTest : GameTest
{
    [Test]
    public async Task ImpalementIsAttributedOnceAndClearsOnHealing()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var spikes = SSpawnAtPosition("RUMCSpikes", map.GridCoords);
            var scanner = SSpawnAtPosition("CMHealthAnalyzer", map.GridCoords);
            var component = SComp<FallSpikesComponent>(spikes);
            var damage = Server.System<DamageableSystem>();
            var scans = Server.System<HealthScannerSystem>();
            Server.System<FallSpikesSystem>().Impale((spikes, component), patient, component.BaseImpact);
            var hit = scans.BuildStateForViewer(scanner, patient, patient);
            var total = hit.CMUParts!.Values.Sum(part => part.Brute.Value);
            var applied = damage.GetAllDamage(patient);
            damage.TryChangeDamage(patient, -applied, ignoreResistances: true);
            var healed = scans.BuildStateForViewer(scanner, patient, patient);
            Assert.Multiple(() =>
            {
                Assert.That(hit.Damage.Brute.Value, Is.Positive);
                Assert.That(total, Is.EqualTo(hit.Damage.Brute.Value));
                Assert.That(healed.Damage.Brute.Value, Is.Zero);
                Assert.That(healed.CMUParts!.Values.Sum(part => part.Brute.Value), Is.Zero);
            });
        });
    }
}
