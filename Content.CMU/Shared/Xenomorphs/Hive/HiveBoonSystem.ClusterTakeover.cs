using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Xenonids.Weeds;
using Robust.Shared.Map;

// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

public sealed partial class HiveBoonSystem
{
    private bool SericaGroundAssault
    {
        get
        {
            var query = EntityQueryEnumerator<Content.Shared.CMU14.Ship.Serica.CMUSericaGroundAssaultComponent>();
            return query.MoveNext(out _, out _);
        }
    }

    // the takeover only ran when the weeds reached the tower or the tower broke. a cluster planted early
    // never got another look once the round passed the takeover time, so it had to be rebuilt by hand
    public void RetryClusterTowerTakeovers()
    {
        if (_gameTicker.RoundDuration() < CommunicationTowerXenoTakeoverTime)
            return;

        var towers = EntityQueryEnumerator<CommunicationsTowerComponent>();
        while (towers.MoveNext(out var uid, out var tower))
        {
            TryTakeOverTower((uid, tower));
        }
    }

    private void TryTakeOverTower(Entity<CommunicationsTowerComponent> tower)
    {
        if (tower.Comp.XenoControlled || tower.Comp.State != CommunicationsTowerState.Broken)
            return;

        // The TC-3T fixture covers the anchor and three more tiles in tower-local space.
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 2; x++)
            {
                var anchored = _rmcMap.GetAnchoredEntitiesEnumerator(new EntityCoordinates(tower.Owner, x, y));
                while (anchored.MoveNext(out var uid))
                {
                    if (!TryComp(uid, out XenoWeedsComponent? weeds) ||
                        !TryComp(weeds.Source, out HiveClusterComponent? cluster) ||
                        TerminatingOrDeleted(weeds.Source.Value) || EntityManager.IsQueuedForDeletion(weeds.Source.Value))
                        continue;

                    ReplaceCluster((weeds.Source.Value, cluster), tower);
                    return;
                }
            }
        }
    }
}
