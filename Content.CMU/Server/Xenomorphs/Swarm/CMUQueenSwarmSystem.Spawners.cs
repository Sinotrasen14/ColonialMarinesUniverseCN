using System.Numerics;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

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

        Enlist(hive, home, controller, Spawn(controller.Lesser, Transform(home).Coordinates));
        return true;
    }

    /// <summary>
    ///     Spawns a xeno of any caste at <paramref name="home"/> as a swarm NPC under the queen's orders. The caller
    ///     keeps its own cap: these do not count against the swarm's living cap for lessers.
    /// </summary>
    public EntityUid? SpawnMember(EntityUid hive, EntityUid home, EntProtoId caste)
    {
        if (TerminatingOrDeleted(home))
            return null;

        var controller = EnsureComp<CMUSwarmControllerComponent>(hive);
        // CNCMU: marked before it initializes, like a caste made for the swarm. Otherwise a playable caste
        // has already lost its mover for having no player, and never takes a step.
        // var member = Spawn(caste, Transform(home).Coordinates);
        var member = EntityManager.CreateEntityUninitialized(caste, _transform.GetMoverCoordinates(home));
        // The swarm marker turns a playable caste into a swarm NPC: no ghost role, no player input, no death
        // announcement, and no attacking nested or facehugged hosts.
        EnsureComp<CMUSwarmLesserComponent>(member);
        EntityManager.InitializeAndStartEntity(member);
        Enlist(hive, home, controller, member);
        return member;
    }

    private void Enlist(EntityUid hive, EntityUid home, CMUSwarmControllerComponent controller, EntityUid member)
    {
        _hive.SetHive(member, hive);
        controller.Members.Add(member);
        var agent = GetAgent(member, controller);
        agent.Home = new EntityCoordinates(home, Vector2.Zero);
        agent.Order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Idle };
        agent.NextSense = _timing.CurTime;
        controller.Anchor ??= home;
    }
}
