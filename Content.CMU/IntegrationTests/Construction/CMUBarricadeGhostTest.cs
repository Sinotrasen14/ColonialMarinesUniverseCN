using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._RMC14.Construction;
using Content.Shared._RMC14.Construction.Prototypes;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.CMU14.Construction;

public sealed class CMUBarricadeGhostTest : InteractionTest
{
    [TestCase("AU14BarricadeMetal", "RMCMetalBarricadeBuild", "CMSheetMetal", 1)]
    [TestCase("AU14BarricadeMetal", "RMCMetalBarricadeBuild", "CMSheetMetal", 4)]
    [TestCase("AU14BarricadeMetalDoor", "RMCMetalBarricadeFoldableBuild", "CMSheetMetal", 0)]
    [TestCase("AU14BarricadePlasteel", "RMCPlasteelBarricadeBuild", "CMSheetPlasteel", 4)]
    [TestCase("AU14BarricadePlasteel", "RMCPlasteelBarricadeBuild", "CMSheetPlasteel", 0)]
    [TestCase("AU14BarricadePlasteelDoor", "RMCPlasteelBarricadeFoldableBuild", "CMSheetPlasteel", 2)]
    // At high skill the build would fall below the recipe minimum without the cap.
    [TestCase("AU14BarricadePlasteelDoor", "RMCPlasteelBarricadeFoldableBuild", "CMSheetPlasteel", 6)]
    [TestCase("AU14BarricadeWood", "RMCWoodenBarricadeBuild", "RMCPlankWood", 4)]
    public async Task GhostMatchesInHandBuildTime(string barricade, string recipe, string material, int skill)
    {
        await Server.WaitPost(() => Server.System<SkillsSystem>().SetSkill(SPlayer, "RMCSkillConstruction", skill));
        var stack = await PlaceInHands(material, 10);
        await UseInHand();
        await RunTicks(5);
        await SendBui(RMCConstructionUiKey.Key, new RMCConstructionBuiMsg(recipe, 1), stack);
        var inHand = ActiveDoAfters.Single().Args;
        Assert.That(inHand.Event, Is.TypeOf<RMCConstructionBuildDoAfterEvent>());
        await CancelDoAfters();
        await CloseBui(RMCConstructionUiKey.Key, stack);

        await StartConstruction(barricade + "Recipe");
        await Interact(awaitDoAfters: false);
        var ghost = ActiveDoAfters.Single().Args;
        Assert.That(ghost.Event, Is.TypeOf<InitialConstructionDoAfterEvent>());
        Assert.That(ghost.Delay, Is.EqualTo(inHand.Delay));
        var minimum = SProtoMan.Index<RMCConstructionPrototype>(recipe).DoAfterTimeMin;
        Assert.That(ghost.Delay, Is.GreaterThanOrEqualTo(minimum));

        await AwaitDoAfters();
        await CheckTargetChange();
        ClientAssertPrototype(barricade);
    }

    [Test]
    public async Task BuildBothPlannedEdges()
    {
        await StartConstruction("AU14BarricadeMetalRecipe");
        EntityUid east = default;
        await Client.WaitAssertion(() =>
        {
            var folding = CProtoMan.Index<ConstructionPrototype>("AU14BarricadeMetalDoorRecipe");
            var tile = CEntMan.GetCoordinates(TargetCoords);
            Assert.That(CConSys.TrySpawnGhost(folding, tile, Direction.South, out _), Is.False);
            Assert.That(CConSys.TrySpawnGhost(folding, tile, Direction.East, out var ghost), Is.True);
            east = ghost!.Value;
        });

        await InteractUsing("CMSheetMetal", 4);
        ClientAssertPrototype("AU14BarricadeMetal");

        Target = CEntMan.GetNetEntity(east);
        ConstructionGhostId = east.GetHashCode();
        await InteractUsing("CMSheetMetal", 5);
        ClientAssertPrototype("AU14BarricadeMetalDoor");
    }
}
