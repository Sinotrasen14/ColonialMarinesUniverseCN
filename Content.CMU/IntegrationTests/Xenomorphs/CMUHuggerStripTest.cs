using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.CMU14.Xenomorphs.Parasite;
using Content.Shared.GameTicking.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

[TestFixture]
public sealed class CMUHuggerStripTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true };

    [TestCase(false)]
    [TestCase(true)]
    public async Task ParasiteComesOffInTimeOrInfects(bool rescued)
    {
        var map = await Pair.CreateTestMap();
        EntityUid host = default;
        EntityUid parasite = default;
        EntityUid rescuer = default;

        await Server.WaitPost(() =>
        {
            var rule = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<CMUHuggerStripRuleComponent>(rule);
            SEntMan.AddComponent<ActiveGameRuleComponent>(rule);
            host = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            rescuer = SEntMan.SpawnEntity("CMMobHuman", map.GridCoords);
            parasite = SEntMan.SpawnEntity("CMXenoParasite", map.GridCoords);
        });
        await Pair.RunSeconds(1.1f);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<XenoParasiteComponent>(parasite);
            Assert.That(Server.System<SharedXenoParasiteSystem>().Infect((parasite, comp), host, force: true), Is.True);
            var hold = comp.FallOffAt!.Value - Server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(hold, Is.EqualTo(TimeSpan.FromSeconds(25)));

            // Nobody can take it off their own face.
            Assert.That(Strip(host), Is.False);
            if (rescued)
                Assert.That(Strip(rescuer), Is.True);
        });

        await Pair.RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(Worn(), Is.True, "It takes five seconds."));

        await Pair.RunSeconds(rescued ? 2 : 23);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Worn(), Is.False);
            Assert.That(SEntMan.HasComponent<ParasiteSpentComponent>(parasite), Is.True);
            Assert.That(SEntMan.GetComponent<InfectableComponent>(host).BeingInfected, Is.False);
            Assert.That(SEntMan.HasComponent<VictimInfectedComponent>(host), Is.EqualTo(!rescued));
        });

        // Nothing infects the host later on.
        await Pair.RunSeconds(rescued ? 25 : 1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<VictimInfectedComponent>(host), Is.EqualTo(!rescued)));

        bool Strip(EntityUid user)
        {
            var attempt = new CMUStripSlotAttemptEvent(user, parasite);
            SEntMan.EventBus.RaiseLocalEvent(host, ref attempt);
            return attempt.Handled;
        }

        bool Worn() => Server.System<InventorySystem>().TryGetSlotEntity(host, "mask", out var mask) && mask == parasite;
    }
}
