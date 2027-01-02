using System.Linq;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Has hunters that got close to their target go the rest of the way as a xeno pack, which gathers and then attacks
///     in wings. The swarm takes them back when they arrive, or when they have to heal.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private CMUXenoPackSystem _packs = default!;

    public const int SmallestPack = 3;
    private const int LargestPack = 30;
    private const int WingSize = 3;

    /// <summary>Whether it has nothing better to do than to go with a pack.</summary>
    public bool CanMarch(EntityUid member) =>
        TryComp(member, out CMUSwarmAgentComponent? agent) && agent.AttacksAllHumans && !agent.AvoidsCombat &&
        agent.Refuge == null && agent.AcidCall == null && agent.MeltTarget == null && agent.SmashTarget == null &&
        agent.WeaponTarget == null && agent.FightAgain <= _timing.CurTime && !IsInCombat(member) &&
        !HasComp<CMUSwarmTraversalComponent>(member) && EnsureFightKit(member) != null;

    /// <summary>Sends members that are close to a target there as one pack.</summary>
    /// <param name="hurry">They do not wait for each other.</param>
    /// <returns>False if too few of them can walk there.</returns>
    public bool StartMarch(List<EntityUid> members, EntityUid quarry, bool hurry)
    {
        if (members.Count < SmallestPack || TerminatingOrDeleted(quarry) || _hive.GetHive(members[0]) is not { } hive ||
            _packs.PlanMarch(hive.Owner, quarry) is not { } pack)
            return false;

        var goal = _transform.GetMapCoordinates(quarry).Position;
        var joining = members.Where(member => _packs.CanJoin(pack, member))
            .OrderBy(member => (_transform.GetMapCoordinates(member).Position - goal).LengthSquared())
            .Take(LargestPack)
            // Those who come from the same side make a wing.
            .OrderBy(member =>
            {
                var way = _transform.GetMapCoordinates(member).Position - goal;
                return MathF.Atan2(way.Y, way.X);
            })
            .ToList();
        if (joining.Count < SmallestPack)
            return false;

        pack.Launched = hurry;
        AddMarchers(pack, joining, 0);
        return true;
    }

    /// <summary>Adds members to the pack that still gathers for an attack on a target.</summary>
    /// <returns>False if there is none, or no place left in it.</returns>
    public bool JoinMarch(List<EntityUid> members, EntityUid quarry)
    {
        if (_packs.Gathering(quarry, out var count) is not { } pack || count >= LargestPack)
            return false;

        AddMarchers(pack, members.Where(member => _packs.CanJoin(pack, member)).Take(LargestPack - count).ToList(), count);
        return true;
    }

    private void AddMarchers(AdminXenoPack pack, List<EntityUid> joining, int count)
    {
        foreach (var member in joining)
        {
            if (!TryComp(member, out CMUSwarmAgentComponent? agent) || EnsureFightKit(member) is not { } brain)
                continue;

            WakeIfResting(member, agent);
            SetSlow(member, agent, false);
            RemComp<CMUSwarmRouteComponent>(member);
            HandOver(member, agent, brain);
            _fights.StartMarch(member, brain);
            _packs.Join(pack, member, count++ / WingSize);
        }
    }
}
