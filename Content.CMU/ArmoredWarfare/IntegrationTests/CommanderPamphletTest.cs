using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.CMU14.ArmoredWarfare;

[TestFixture]
public sealed class CommanderPamphletTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly EntProtoId<SkillDefinitionComponent> Commander = "CMUSkillTankCommander";
    private static readonly EntProtoId<SkillDefinitionComponent> Medical = "RMCSkillMedical";
    private const string Pamphlet = "CMUPamphletAdminTankCommander1";
    private const string Kit = "CMFirstAidKitFilled";

    [Test]
    public async Task ReadingCommanderPamphletGrantsSkillsAndOneFirstAidKit()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            var skills = Server.System<SkillsSystem>();
            skills.SetSkill(user, Commander, 0);
            skills.SetSkill(user, Medical, 1);
            var book = SEntMan.SpawnEntity(Pamphlet, map.GridCoords);
            var before = CountKits();

            SEntMan.EventBus.RaiseLocalEvent(book, new UseInHandEvent(user));
            Assert.That(skills.GetSkill(user, Commander), Is.EqualTo(1));
            Assert.That(skills.GetSkill(user, Medical), Is.EqualTo(2));
            Assert.That(CountKits(), Is.EqualTo(before + 1));

            // The book's deletion is deferred, so a repeated interaction in the same tick must not grant another kit.
            SEntMan.EventBus.RaiseLocalEvent(book, new UseInHandEvent(user));
            Assert.That(CountKits(), Is.EqualTo(before + 1));

            var knownBook = SEntMan.SpawnEntity(Pamphlet, map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(knownBook, new UseInHandEvent(user));
            Assert.That(CountKits(), Is.EqualTo(before + 1));
        });
    }

    private int CountKits() => SEntMan.EntityQuery<MetaDataComponent>().Count(meta => meta.EntityPrototype?.ID == Kit);
}
