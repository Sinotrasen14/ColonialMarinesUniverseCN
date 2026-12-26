using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.NuclearWar;
using Content.Shared.Access.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Round;

[TestFixture]
public sealed class CMUPersonalFundsTest : GameTest
{
    // The bare test mob belongs to no side.
    private static readonly ProtoId<NpcFactionPrototype> Govfor = "GOVFOR";

    [Test]
    public async Task LivingMarinesArePaidForEachStage()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var war = Server.System<NuclearWarSystem>();
            var rule = new CMUNuclearWarRuleComponent();

            Entity<IdCardComponent> Marine(int balance)
            {
                var mob = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
                SEntMan.System<NpcFactionSystem>().AddFaction(mob, Govfor);
                var card = SEntMan.EnsureComponent<IdCardComponent>(mob);
                card.AccountBalance = balance;
                war.StartPersonalAccount(mob);
                return (mob, card);
            }

            var alive = Marine(50);
            var dead = Marine(0);
            Assert.That(alive.Comp.AccountBalance, Is.EqualTo(500));
            Assert.That(dead.Comp.AccountBalance, Is.EqualTo(500));

            SEntMan.System<MobStateSystem>().ChangeMobState(dead.Owner, MobState.Dead);
            war.PayPersonalAccounts(rule);
            war.PayPersonalAccounts(rule);

            Assert.That(alive.Comp.AccountBalance, Is.EqualTo(700));
            Assert.That(dead.Comp.AccountBalance, Is.EqualTo(500));
            Assert.That(rule.PersonalFunds, Is.EqualTo(200), "The report tells each marine what they got.");
        });
    }
}
