using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server._RMC14.Atmos;
using Content.Server._RMC14.Requisitions;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CMU14.Atmos;
using Content.Server.CMU14.Medical.Treatment.Surgery;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.Scanner;
using Content.Shared._RMC14.Medical.Surgery.Steps.Parts;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared._RMC14.TrainingDummy;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CMU14.Medical.Anatomy.BodyParts;
using Content.Shared.CMU14.Medical.Anatomy.Organs.Liver;
using Content.Shared.CMU14.Medical.Core;
using Content.Shared.CMU14.Medical.Injuries.Pain;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.CMU14.Medical;

public sealed class CMUTrainingDummyTest : GameTest
{
    [Test]
    public async Task RequisitionDeliversOneNonPlayablePatient()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SSpawnAtPosition("CMASRSConsoleColony", map.GridCoords);
            var computer = SComp<RequisitionsComputerComponent>(console);
            var (entry, category, order) = computer.Categories
                .SelectMany((section, i) => section.Entries.Select((item, j) => (item, i, j)))
                .Single(row => row.item.Crate == "CMUCrateMedicalTrainingDummy");
            var items = computer.ItemCatalog.Select(item => item.Prototype.Id);
            Assert.That(items, Does.Contain(entry.Crate.Id));
            Assert.That(items, Does.Not.Contain("CMUMedicalTrainingDummy"));
            var requisitions = Server.System<RequisitionsSystem>();
            Assert.That(requisitions.TryReserveStock((console, computer), category, order), Is.True);
            Assert.That(requisitions.TryReserveStock((console, computer), category, order), Is.False);

            var crate = SSpawnAtPosition(entry.Crate.Id, map.GridCoords);
            var user = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var crowbar = SSpawnAtPosition("CMCrowbar", map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(crate, new InteractUsingEvent(user, crowbar, crate, map.GridCoords));
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<RMCTrainingDummyComponent>();
            Assert.That(query.MoveNext(out var dummy, out _), Is.True);
            Assert.That(query.MoveNext(out _, out _), Is.False);
            Assert.That(Server.System<MobStateSystem>().IsAlive(dummy), Is.True);
            Assert.That(SEntMan.HasComponent<MindContainerComponent>(dummy), Is.False);
            Server.System<SharedEntityEffectsSystem>().ApplyEffect(dummy, new MakeSentient());
            Assert.That(SEntMan.HasComponent<GhostRoleComponent>(dummy), Is.False);
            Server.System<MobStateSystem>().ChangeMobState(dummy, MobState.Dead);
            Assert.That(SEntMan.HasComponent<PerishableComponent>(dummy), Is.False);
        });
    }

    [Test]
    public async Task BurnsShowFractionalDamageUntilTreated()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var dummy = SSpawnAtPosition("CMUMedicalTrainingDummy", map.GridCoords);
            var doctor = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var scanner = SSpawnAtPosition("CMHealthAnalyzer", map.GridCoords);
            var damage = Server.System<DamageableSystem>();
            var examine = Server.System<ExamineSystemShared>();
            Server.System<SkillsSystem>().SetSkill(doctor, "RMCSkillMedical", 2);
            Server.System<SharedHitLocationSystem>().SetForcedHit(dummy, BodyPartType.Torso);
            var burn = new DamageSpecifier
            {
                DamageDict = { ["Heat"] = FixedPoint2.New(17.25f), ["Blunt"] = FixedPoint2.New(5.5f) },
            };
            var applied = damage.TryChangeDamage(dummy, burn, ignoreResistances: true);
            var scan = Server.System<HealthScannerSystem>().BuildStateForViewer(scanner, dummy, doctor);
            Assert.That(scan.CMUOrgans, Is.Not.Null.And.Not.Empty);
            Assert.That(scan.CMUParts!.Values.Any(part => part.Burn > 0), Is.True);
            Assert.That(scan.Damage.Burn, Is.EqualTo(applied!.DamageDict["Heat"]));
            Assert.That(SEntMan.HasComponent<PainShockComponent>(dummy), Is.False);
            var amount = scan.Damage.Burn.ToString();
            var reading = examine.GetExamineText(dummy, doctor).ToString();
            Assert.That(reading, Does.Contain(amount));
            Assert.That(reading, Does.Contain(scan.Damage.Brute.ToString()));
            Assert.That(reading, Does.Contain(applied.GetTotal().ToString()));
            var observer = SSpawnAtPosition("CMMobHuman", map.GridCoords.Offset(Vector2.UnitX * 12));
            Assert.That(examine.GetExamineText(dummy, observer).ToString(), Does.Not.Contain(amount));
            damage.TryChangeDamage(dummy, -applied, ignoreResistances: true);
            Assert.That(examine.GetExamineText(dummy, doctor).ToString(), Does.Not.Contain(amount));
        });
    }

    [Test]
    public async Task FlamerFireCausesMeasurableBurns()
    {
        var map = await Pair.CreateTestMap();
        EntityUid dummy = default;
        await Server.WaitAssertion(() =>
        {
            var air = new float[Atmospherics.AdjustedNumberOfGases];
            air[(int) Gas.Oxygen] = 22;
            air[(int) Gas.Nitrogen] = 82;
            var atmosphere = Server.System<AtmosphereSystem>();
            atmosphere.SetMapAtmosphere(map.MapUid, false, new GasMixture(air, Atmospherics.T20C));
            dummy = SEntMan.Spawn("CMUMedicalTrainingDummy", new MapCoordinates(Vector2.Zero, map.MapId));
            Assert.That(Server.System<RMCFlammableSystem>().Ignite(dummy, 10, 10, 10), Is.True);
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var damage = Server.System<DamageableSystem>().GetAllDamage(dummy);
            Assert.That(damage.DamageDict["Heat"], Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(SEntMan.HasComponent<CMUBurnPanicComponent>(dummy), Is.False);
        });
    }

    [Test]
    public async Task InjectedMedicineAppearsOnTheAnalyzerAndTreatsTrauma()
    {
        var map = await Pair.CreateTestMap();
        EntityUid dummy = default;
        EntityUid doctor = default;
        FixedPoint2 injury = default;
        await Server.WaitAssertion(() =>
        {
            dummy = SSpawnAtPosition("CMUMedicalTrainingDummy", map.GridCoords);
            doctor = SSpawnAtPosition("CMMobHuman", map.GridCoords.Offset(Vector2.UnitX));
            var damage = Server.System<DamageableSystem>();
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 12 } };
            injury = damage.TryChangeDamage(dummy, hit, ignoreResistances: true)!.DamageDict["Blunt"];
            var pen = SSpawnAtPosition("RMCMedicAutoInjectorBicaridine15", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(doctor, pen), Is.True);
            Assert.That(Server.System<HypospraySystem>().TryDoInject(
                (pen, SComp<HyposprayComponent>(pen)), dummy, doctor), Is.True);
        });

        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            var scanner = SSpawnAtPosition("CMHealthAnalyzer", map.GridCoords);
            var scan = Server.System<HealthScannerSystem>().BuildStateForViewer(scanner, dummy, doctor);
            Assert.That(scan.KnownChemicals.Any(c => c.Prototype == "CMBicaridine" && c.Quantity > 0), Is.True);
            Assert.That(scan.Damage.Brute, Is.LessThan(injury));
        });
    }

    [Test]
    public async Task SurgeonCanOpenAnIncisionOnTheTable()
    {
        var map = await Pair.CreateTestMap();
        EntityUid dummy = default;
        await Server.WaitAssertion(() =>
        {
            dummy = SSpawnAtPosition("CMUMedicalTrainingDummy", map.GridCoords);
            var table = SSpawnAtPosition("CMOperatingTable", map.GridCoords);
            var doctor = SSpawnAtPosition("CMMobHuman", map.GridCoords.Offset(Vector2.UnitX));
            var scalpel = SSpawnAtPosition("CMScalpel", map.GridCoords);
            Server.System<SkillsSystem>().SetSkill(doctor, "RMCSkillSurgery", 3);
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(dummy, doctor, table, popup: false), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(doctor, scalpel), Is.True);
            Server.System<SharedBodyZoneTargetingSystem>().SelectZone(doctor, TargetBodyZone.Chest);
            Assert.That(Server.System<CMUSurgeryDispatchSystem>().TryDispatchUiLess(doctor, dummy, scalpel), Is.True);
        });

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var torso = Torso(dummy);
            Assert.That(SEntMan.HasComponent<CMIncisionOpenComponent>(torso), Is.True);
        });
    }

    [Test]
    public async Task BrainSurgeryCannotRestoreAMindContainer()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var dummy = SSpawnAtPosition("CMUMedicalTrainingDummy", map.GridCoords);
            var body = Server.System<SharedBodySystem>();
            var index = Server.System<CMUMedicalBodyIndexSystem>();
            var brain = index.GetOrgans<BrainComponent>(dummy).Single().Owner;
            Assert.That(index.TryGetOrganPart(brain, out var head), Is.True);
            Assert.That(body.RemoveOrgan(brain), Is.True);
            Assert.That(SEntMan.HasComponent<MindContainerComponent>(dummy), Is.False);
            Assert.That(body.InsertOrgan(head, brain, "brain"), Is.True);
            Assert.That(SEntMan.HasComponent<MindContainerComponent>(dummy), Is.False);
        });
    }

    [Test]
    public async Task TrainingOrgansCanBeReinsertedButCannotSupplyPatients()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var dummy = SSpawnAtPosition("CMUMedicalTrainingDummy", map.GridCoords);
            var patient = SSpawnAtPosition("CMMobHuman", map.GridCoords);
            var body = Server.System<SharedBodySystem>();
            var index = Server.System<CMUMedicalBodyIndexSystem>();
            var prop = index.GetOrgans<LiverComponent>(dummy).Single().Owner;
            var liver = index.GetOrgans<LiverComponent>(patient).Single().Owner;
            Assert.That(body.RemoveOrgan(prop), Is.True);
            Assert.That(body.RemoveOrgan(liver), Is.True);
            Assert.That(body.InsertOrgan(Torso(patient), prop, "liver"), Is.False);
            Assert.That(body.InsertOrgan(Torso(dummy), prop, "liver"), Is.True);
            Assert.That(body.InsertOrgan(Torso(patient), liver, "liver"), Is.True);
        });
    }

    private EntityUid Torso(EntityUid body)
        => Server.System<CMUMedicalBodyIndexSystem>().GetBodyParts(body)
            .Single(part => part.Comp.PartType == BodyPartType.Torso).Owner;
}
