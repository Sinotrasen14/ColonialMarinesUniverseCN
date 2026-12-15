using System.Numerics;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>
    ///     Adds one lesser to the hive's swarm at <paramref name="home"/>, for structures that grow minions.
    ///     They join the queen's swarm, share its living cap and take her orders.
    /// </summary>
    public bool TrySpawnLesser(EntityUid hive, EntityUid home)
    {
        if (TerminatingOrDeleted(home))
            return false;

        var controller = EnsureComp<CMUSwarmControllerComponent>(hive);
        controller.Members.RemoveAll(member => TerminatingOrDeleted(member) || !_mobState.IsAlive(member));
        if (controller.Members.Count >= CMUQueenSwarmComponent.MaxLivingMembers)
            return false;

        var lesser = Spawn(controller.Lesser, Transform(home).Coordinates);
        _hive.SetHive(lesser, hive);
        controller.Members.Add(lesser);
        var agent = GetAgent(lesser, controller);
        agent.Home = new EntityCoordinates(home, Vector2.Zero);
        agent.Order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Idle };
        agent.NextSense = _timing.CurTime;
        controller.Anchor ??= home;
        return true;
    }
}
