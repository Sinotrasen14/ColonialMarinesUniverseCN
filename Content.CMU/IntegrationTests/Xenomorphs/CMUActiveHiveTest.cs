using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;

namespace Content.IntegrationTests.CMU14.Xenomorphs;

[TestFixture]
public sealed class CMUActiveHiveTest : GameTest
{
    [Test]
    public async Task LarvaSurgeRequiresAnEnabledBank()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = Server.System<SharedXenoHiveSystem>();
            var boons = Server.System<HiveBoonSystem>();
            var uid = SSpawnAtPosition("CMXenoHive", map.GridCoords);
            var hive = (uid, SComp<HiveComponent>(uid));
            var manager = SSpawnAtPosition("CMXenoQueen", map.GridCoords);
            hives.SetHive(manager, uid);
            hives.SetHive(SSpawnAtPosition("HivePylonXeno", map.GridCoords), uid);
            var manage = SEntMan.EnsureComponent<ManageHiveComponent>(manager);
            var bank = boons.EnsureBoons(hive).Comp;
#pragma warning disable RA0002 // Give this test hive enough resin to buy the boon.
            bank.RoyalResin = bank.RoyalResinMax;
#pragma warning restore RA0002
            var balance = bank.RoyalResin;
            var usedAt = bank.UsedAt;
            const string surge = "RMCHiveBoonLarvaSurge";
            var requirement = Server.CfgMan.GetCVar(RMCCVars.RMCBoonsLiveMarineRequirement);
            try
            {
                Server.CfgMan.SetCVar(RMCCVars.RMCBoonsLiveMarineRequirement, 0);
                hives.SetBurrowedLarvaEnabled(hive, false);
                boons.TryActivateBoon((manager, manage), surge);
                Assert.That(bank.RoyalResin, Is.EqualTo(balance));
                Assert.That(usedAt.ContainsKey(surge), Is.False);
                Assert.That(hive.Item2.BurrowedLarva, Is.Zero);

                hives.SetBurrowedLarvaEnabled(hive, true);
                boons.TryActivateBoon((manager, manage), surge);
                Assert.That(bank.RoyalResin, Is.LessThan(balance));
                Assert.That(usedAt.ContainsKey(surge), Is.True);
                Assert.That(hive.Item2.BurrowedLarva, Is.Positive);
            }
            finally
            {
                Server.CfgMan.SetCVar(RMCCVars.RMCBoonsLiveMarineRequirement, requirement);
            }
        });
    }

    [Test]
    public async Task BankedLarvaeNeedUsableSpawnPoint()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var hives = SEntMan.System<SharedXenoHiveSystem>();
            var hive = SEntMan.SpawnEntity("CMXenoHive", map.GridCoords);
            var hiveEntity = (hive, SEntMan.GetComponent<HiveComponent>(hive));
            // Round presets can disable the bank; this test covers spawn-point availability.
            hives.SetBurrowedLarvaEnabled(hiveEntity, true);
            hives.ChangeBurrowedLarva(hiveEntity, 1);
            Assert.That(hives.CMUIsHiveActive(hiveEntity), Is.False, "An unreachable larva bank is not a playable hive.");

            var core = SEntMan.SpawnEntity("HiveCoreXeno", map.GridCoords);
            hives.SetHive(core, hive);
            Assert.That(hives.CMUIsHiveActive(hiveEntity), Is.True, "A usable core can revive a hive without living members.");

            SEntMan.EnsureComponent<BurrowedLarvaSpawnBlockedComponent>(core);
            Assert.That(hives.CMUIsHiveActive(hiveEntity), Is.False, "A blocked core must not advertise unavailable larvae.");
        });
    }
}
