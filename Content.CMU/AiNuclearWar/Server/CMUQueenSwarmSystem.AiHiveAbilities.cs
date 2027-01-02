using System.Linq;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Weeds;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Weed planting for swarm members of the AI hive.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedXenoWeedsSystem _weeds = default!;

    private readonly HashSet<Entity<XenoWeedsComponent>> _nearbyWeeds = new();

    /// <summary>The weed node of this hive closest by, if one is within range.</summary>
    public EntityUid? NearbyNode(EntityUid hive, EntityCoordinates coordinates, float range)
    {
        _nearbyWeeds.Clear();
        _lookup.GetEntitiesInRange(coordinates, range, _nearbyWeeds);
        foreach (var weeds in _nearbyWeeds)
        {
            if (weeds.Comp.IsSource && !TerminatingOrDeleted(weeds) && _hive.GetHive(weeds.Owner)?.Owner == hive)
                return weeds;
        }

        return null;
    }

    /// <summary>Plants a weed node under a member that is not fighting, unless one is within spacing already.</summary>
    /// <returns>The new node.</returns>
    public EntityUid? PlantNode(EntityUid hive, EntityUid member, float spacing)
    {
        if (HasComp<NPCMeleeCombatComponent>(member) || !HasNodePlasma(member) ||
            NearbyNode(hive, Transform(member).Coordinates, spacing) != null)
            return null;

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoPlantWeedsActionEvent>(member).ToArray())
        {
            if (!_actions.ValidAction(action))
                continue;

            _actions.PerformAction(member, action, predicted: false);
            return NearbyNode(hive, Transform(member).Coordinates, spacing);
        }

        return null;
    }

    /// <summary>Whether a member can pay for another weed node.</summary>
    public bool HasNodePlasma(EntityUid member)
    {
        return TryComp(member, out XenoPlasmaComponent? plasma) &&
               _plasma.HasPlasma((member, plasma), new XenoPlantWeedsActionEvent().PlasmaCost);
    }

    public bool OnOwnWeeds(EntityUid member) => _weeds.IsOnFriendlyWeeds(member);

    /// <summary>Keeps a member where it is for a while, to regain plasma.</summary>
    public void HoldStill(EntityUid member, TimeSpan duration)
    {
        EndHunt(member);
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.PauseUntil = _timing.CurTime + duration;
    }
}
