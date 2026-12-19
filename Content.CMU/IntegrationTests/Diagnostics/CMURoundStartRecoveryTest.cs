using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Round;
using Content.Server.CrewManifest;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared._RMC14.Rules;
using Content.Shared.CMU14.util;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Content.Shared.StationRecords.Events;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Diagnostics;

public sealed class CMURoundStartRecoveryTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task RemovedStationCannotBlockNextManifest()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            EntityUid QueueStation()
            {
                var station = SEntMan.SpawnAtPosition(null, map.GridCoords);
                SEntMan.EnsureComponent<StationDataComponent>(station);
                SEntMan.EnsureComponent<StationRecordsComponent>(station);
                var removed = new RecordRemovedEvent(new StationRecordKey(1, station));
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref removed);
                return station;
            }

            var deleted = QueueStation();
            SEntMan.DeleteEntity(deleted);
            var incomplete = QueueStation();
            SEntMan.RemoveComponent<StationRecordsComponent>(incomplete);
            var active = QueueStation();
            var manifests = Server.System<CrewManifestSystem>();
            manifests.Update(0);
            manifests.Update(0);
            Assert.That(manifests.GetCrewManifest(deleted).entries, Is.Null);
            Assert.That(manifests.GetCrewManifest(incomplete).entries, Is.Null);
            Assert.That(manifests.GetCrewManifest(active).entries, Is.Not.Null);
        });
    }

    [Test]
    public async Task SecurityBeltSpawnsWithItsPistol()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var belt = SEntMan.SpawnAtPosition("CMUVP70MA6BeltPMCFilled", map.GridCoords);
            var items = SEntMan.GetComponent<StorageComponent>(belt).StoredItems.Keys;
            Assert.That(items.Select(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID),
                Does.Contain("CMUWeaponPistolVP70MA6"));
        });
    }

    [Test]
    public async Task ProdigyCanWinAnEligiblePlatoonVote()
    {
        await Server.WaitAssertion(() =>
        {
            var planet = SProtoMan.Index<EntityPrototype>("CMUPlanetLV624");
            var config = (RMCPlanetMapPrototypeComponent) planet.Components["RMCPlanetMapPrototype"].Component;
            var options = new VoteOptions { Duration = TimeSpan.Zero, CarryoverEnabled = false };
            foreach (var id in config.PlatoonsGovfor)
            {
                var platoon = SProtoMan.Index<PlatoonPrototype>(id);
                if (platoon.ShowInVote)
                    options.Options.Add((platoon.ID, platoon));
            }

            AuRoundSelectionRules.ExcludePrevious(options.Options, "USCM", option => ((PlatoonPrototype) option.data).ID);
            var index = options.Options.FindIndex(option => option.text == "ProdigySF");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            var manager = Server.ResolveDependency<IVoteManager>();
            var vote = manager.CreateVote(options);
            object? winner = null;
            vote.OnFinished += (_, args) => winner = args.Winner;
            vote.CastVote(ServerSession!, index);
            manager.Update();
            Assert.That(winner, Is.SameAs(SProtoMan.Index<PlatoonPrototype>("ProdigySF")));
        });
    }
}
