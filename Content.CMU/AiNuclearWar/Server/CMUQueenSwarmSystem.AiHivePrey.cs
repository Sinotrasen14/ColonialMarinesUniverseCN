using System.Linq;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared.Humanoid;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Makes members of the AI hive attack humans of any species and faction, not just hostile factions.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    private readonly HashSet<Entity<HumanoidProfileComponent>> _nearbyHumans = new();

    /// <summary>Makes a member attack every human it sees.</summary>
    public void AttackAllHumans(EntityUid member)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.AttacksAllHumans = true;
    }

    /// <summary>Whether this is a living human of any species, that no xeno has captured.</summary>
    public bool IsPrey(EntityUid uid)
    {
        return HasComp<HumanoidProfileComponent>(uid) && !HasComp<XenoComponent>(uid) && _mobState.IsAlive(uid) &&
               !HasComp<DevouredComponent>(uid) && !IsProtectedCapture(uid);
    }

    private IEnumerable<EntityUid> NearbyEnemies(EntityUid member, CMUSwarmAgentComponent agent, float range)
    {
        var hostiles = _factions.GetNearbyHostiles(member, range);
        if (!agent.AttacksAllHumans)
            return hostiles;

        _nearbyHumans.Clear();
        _lookup.GetEntitiesInRange(Transform(member).Coordinates, range, _nearbyHumans);
        return _nearbyHumans.Select(human => human.Owner).Where(IsPrey).ToArray().Union(hostiles);
    }
}
