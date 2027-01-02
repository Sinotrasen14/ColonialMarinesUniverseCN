using System.Linq;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Sends raiders to their targets, close to which they gather and attack as xeno packs.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    /// <summary>Raiders this close go on as a pack, unless they are as good as there.</summary>
    private const float PackDistance = CMUXenoPackSystem.MarchReach - 2;
    private const float ChargeDistance = 10;

    private static readonly TimeSpan PackTime = TimeSpan.FromSeconds(20);

    /// <param name="objectives">The goals are objects to use, not humans.</param>
    /// <param name="hurry">Packs do not wait until all of them are there.</param>
    private void OrderRaiders(CMUAiHiveRuleComponent rule, List<EntityUid> raiders, List<EntityUid> goals, bool objectives, bool hurry)
    {
        // Those that can be reached come first. If there are none, raiders help each other to break through to the nearest one.
        var reachable = goals.FindAll(goal => !rule.Hunts.TryGetValue(goal, out var hunt) || !_swarm.IsUnreachable(hunt));
        var breach = reachable.Count == 0;
        if (!breach)
            goals = reachable;
        foreach (var (hunted, hunt) in rule.Hunts)
            _swarm.SetBreach(hunt, breach && goals.Contains(hunted));

        var targets = new Dictionary<EntityUid, EntityUid>();
        foreach (var raider in raiders)
        {
            if (Nearest(raider, goals) is not { } target)
            {
                _swarm.EndHunt(raider);
                continue;
            }

            targets[raider] = target;
            Send(rule, raider, target, objectives);
        }

        // Packs only know ways that are open.
        if (!breach)
            SendPack(rule, targets, hurry);
    }

    /// <summary>Has raiders that got close to the same target gather there and attack in wings.</summary>
    private void SendPack(CMUAiHiveRuleComponent rule, Dictionary<EntityUid, EntityUid> targets, bool hurry)
    {
        foreach (var target in rule.NextPacks.Keys.Where(target => rule.NextPacks[target] <= Timing.CurTime).ToArray())
            rule.NextPacks.Remove(target);

        foreach (var group in targets.Keys.Where(raider => _swarm.CanMarch(raider)).GroupBy(raider => targets[raider]))
        {
            if (!rule.Hunts.TryGetValue(group.Key, out var hunt))
                continue;

            var at = _xforms.GetMapCoordinates(group.Key);
            var near = group.Where(raider => IsAt(raider, at, PackDistance) && !IsAt(raider, at, ChargeDistance)).ToList();
            // For an object, that is the side of it to stand at.
            var quarry = hunt.Flags[0];
            // Those who come later join the ones that still gather.
            if (near.Count == 0 || _swarm.JoinMarch(near, quarry) ||
                rule.NextPacks.ContainsKey(group.Key) || near.Count < CMUQueenSwarmSystem.SmallestPack)
                continue;

            _swarm.StartMarch(near, quarry, hurry);
            rule.NextPacks[group.Key] = Timing.CurTime + PackTime;
            // Looking over the ground takes a while, so others have to wait for their turn.
            return;
        }
    }

    private bool IsAt(EntityUid uid, MapCoordinates place, float range)
    {
        if (TerminatingOrDeleted(uid))
            return false;

        var at = _xforms.GetMapCoordinates(uid);
        return at.MapId == place.MapId && (at.Position - place.Position).Length() <= range;
    }
}
