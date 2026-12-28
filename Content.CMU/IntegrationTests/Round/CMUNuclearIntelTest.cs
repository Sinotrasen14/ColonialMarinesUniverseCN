using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Round.Objectives;

namespace Content.IntegrationTests.CMU14.Round;

[TestFixture]
public sealed class CMUNuclearIntelTest : GameTest
{
    [TestCase("DistressSignal", true)]
    [TestCase("ForceOnForce", true)]
    [TestCase("NuclearWar", true)]
    [TestCase("NuclearWarAI", true)]
    [TestCase("Crash", false)]
    public void OnlySomeModesGetIntel(string preset, bool intel)
    {
        Assert.That(ObjectiveControlSystem.SpawnsIntel(preset), Is.EqualTo(intel));
    }

    [TestCase("NuclearWar", "DistressSignal")]
    [TestCase("NuclearWarAI", "DistressSignal")]
    [TestCase("DistressSignal", "DistressSignal")]
    [TestCase("ForceOnForce", "ForceOnForce")]
    [TestCase("Crash", "Crash")]
    public void NuclearWarSharesDistressObjectives(string preset, string objectives)
    {
        Assert.That(ObjectiveControlSystem.GetObjectivePreset(preset), Is.EqualTo(objectives));
    }
}
