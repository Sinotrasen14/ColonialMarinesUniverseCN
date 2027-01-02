using System.Linq;
using System.Numerics;
using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Raiders that gather on one side of their target before they attack.</summary>
public sealed class CMUAiSquad
{
    public int Number;
    public readonly List<EntityUid> Members = new();

    /// <summary>The way to where they gather. Null until that is picked.</summary>
    public CMUSwarmOrder? Staging;
    public MapCoordinates StagingAt;
    public EntityUid Target;

    /// <summary>Where the target was when they picked their side of it.</summary>
    public MapCoordinates TargetAt;
    public float Side;

    /// <summary>With a longer way to where they gather, they do not go there.</summary>
    public float MaxWay;
    public TimeSpan? Arrived;
    public TimeSpan Deadline;

    /// <summary>They no longer wait for each other. Those still on the way go on as soon as they get there.</summary>
    public bool Attacking;
}

/// <summary>Splits raiders into squads that attack from different sides.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    private const int SmallestSquad = 3;
    private const float StagingDistance = 25;

    /// <summary>Humans this close to a place keep squads from gathering there.</summary>
    private const float StagingClearance = 12;

    /// <summary>Closer to their target than this, raiders just attack.</summary>
    private const float DirectDistance = 40;

    /// <summary>With nobody this close to attack, raiders form squads again.</summary>
    private const float RegroupDistance = 50;

    /// <summary>The longest way round, compared to the straight one.</summary>
    private const float MaxDetour = 2.5f;

    /// <summary>A target that moved this far is approached from another place.</summary>
    private const float MovedDistance = 20;

    private const float ArrivedDistance = 5;

    /// <summary>Attackers this close go on as a pack, unless they are as good as there.</summary>
    private const float PackDistance = CMUXenoPackSystem.MarchReach - 2;
    private const float ChargeDistance = 10;
    private const int Sides = 8;

    private static readonly TimeSpan AttackTime = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PackTime = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan StagingTime = TimeSpan.FromSeconds(60);

    /// <param name="objectives">The goals are objects to use, not humans.</param>
    /// <param name="hurry">Squads do not wait for each other.</param>
    private void OrderRaiders(CMUAiHiveRuleComponent rule, List<EntityUid> raiders, List<EntityUid> goals, List<EntityUid> humans,
        bool objectives, bool hurry)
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
            if (Nearest(raider, goals) is { } target)
                targets[raider] = target;
            else
                _swarm.EndHunt(raider);
        }

        foreach (var squad in rule.Squads)
            squad.Members.RemoveAll(member => !targets.ContainsKey(member));
        foreach (var raider in rule.Attacking.Keys.Where(raider => !targets.ContainsKey(raider)).ToArray())
            rule.Attacking.Remove(raider);

        if (rule.MaxSquads <= 1)
        {
            foreach (var squad in rule.Squads)
                Disband(rule, squad);
        }

        rule.Squads.RemoveAll(squad => squad.Members.Count == 0);
        FormSquads(rule, targets);
        foreach (var squad in rule.Squads)
            LeadSquad(rule, squad, goals, humans);
        rule.Squads.RemoveAll(squad => squad.Members.Count == 0);
        StartAttack(rule, hurry);

        foreach (var squad in rule.Squads)
        {
            foreach (var member in squad.Members.ToArray())
            {
                if (squad.Attacking && IsAt(member, squad.StagingAt, ArrivedDistance))
                {
                    squad.Members.Remove(member);
                    Attack(rule, member);
                }
                else if (squad.Staging is { } staging)
                {
                    _swarm.GiveHunt(member, staging);
                }
            }
        }

        rule.Squads.RemoveAll(squad => squad.Members.Count == 0);
        foreach (var raider in rule.Attacking.Keys)
            Send(rule, raider, targets[raider], objectives);
        // Packs only know ways that are open.
        if (!breach)
            SendPack(rule, targets, hurry);
    }

    /// <summary>Has attackers that got close to the same target gather there and attack in wings.</summary>
    private void SendPack(CMUAiHiveRuleComponent rule, Dictionary<EntityUid, EntityUid> targets, bool hurry)
    {
        foreach (var target in rule.NextPacks.Keys.Where(target => rule.NextPacks[target] <= Timing.CurTime).ToArray())
            rule.NextPacks.Remove(target);

        foreach (var group in rule.Attacking.Keys.Where(raider => _swarm.CanMarch(raider)).GroupBy(raider => targets[raider]))
        {
            if (rule.NextPacks.ContainsKey(group.Key) || !rule.Hunts.TryGetValue(group.Key, out var hunt))
                continue;

            var at = _xforms.GetMapCoordinates(group.Key);
            var near = group.Where(raider => IsAt(raider, at, PackDistance) && !IsAt(raider, at, ChargeDistance)).ToList();
            if (near.Count < CMUQueenSwarmSystem.SmallestPack)
                continue;

            // For an object, that is the side of it to stand at.
            _swarm.StartMarch(near, hunt.Flags[0], hurry);
            rule.NextPacks[group.Key] = Timing.CurTime + PackTime;
            // Looking over the ground takes a while, so others have to wait for their turn.
            return;
        }
    }

    private void FormSquads(CMUAiHiveRuleComponent rule, Dictionary<EntityUid, EntityUid> targets)
    {
        var free = new List<EntityUid>();
        foreach (var (raider, target) in targets)
        {
            if (rule.Squads.Exists(squad => squad.Members.Contains(raider)))
                continue;

            var at = _xforms.GetMapCoordinates(target);
            var attacking = rule.Attacking.TryGetValue(raider, out var until);
            if (rule.MaxSquads <= 1 || IsAt(raider, at, attacking ? RegroupDistance : DirectDistance) ||
                // Ways between floors are few, so there are no sides to choose from.
                Transform(raider).MapID != at.MapId)
                Attack(rule, raider);
            else if (!attacking || until <= Timing.CurTime)
                free.Add(raider);
        }

        if (free.Count == 0)
            return;

        var open = rule.Squads.FindAll(squad => !squad.Attacking);
        var wanted = CMUAttackAngles.Squads(free.Count + open.Sum(squad => squad.Members.Count), rule.MaxSquads, SmallestSquad);
        if (wanted == 1 && open.Count == 0)
        {
            // Too few to come from more than one side.
            foreach (var raider in free)
                Attack(rule, raider);
            return;
        }

        while (open.Count < wanted)
        {
            var number = 1;
            while (rule.Squads.Exists(squad => squad.Number == number))
                number++;
            var added = new CMUAiSquad { Number = number };
            rule.Squads.Add(added);
            open.Add(added);
        }

        foreach (var raider in free)
        {
            rule.Attacking.Remove(raider);
            open.MinBy(squad => squad.Members.Count)!.Members.Add(raider);
        }
    }

    private void LeadSquad(CMUAiHiveRuleComponent rule, CMUAiSquad squad, List<EntityUid> goals, List<EntityUid> humans)
    {
        var picked = squad.Staging is { } staging && _swarm.IsValidHunt(staging);
        var moved = !squad.Attacking && (!goals.Contains(squad.Target) || !IsAt(squad.Target, squad.TargetAt, MovedDistance));
        if ((!picked || moved) && !PickSide(rule, squad, goals, humans))
        {
            Disband(rule, squad);
            return;
        }

        if (squad.Staging is { } way && (way.RouteFailures >= CMUQueenSwarmSystem.MaxRouteFailures || way.Route is { } route && route.Length > squad.MaxWay))
        {
            Disband(rule, squad);
            return;
        }

        // Those who fell back to heal are not waited for.
        var ready = squad.Members.Count(member => !_swarm.IsRetreating(member));
        var there = CountArrived(squad);
        if (squad.Arrived == null && there > 0 && there * 2 >= ready)
            squad.Arrived = Timing.CurTime;

        // Something may keep them from getting there.
        if (Timing.CurTime >= squad.Deadline && (squad.Arrived == null || squad.Attacking))
            Disband(rule, squad);
    }

    private int CountArrived(CMUAiSquad squad) => squad.Members.Count(member => IsAt(member, squad.StagingAt, ArrivedDistance));

    private string DescribeSquad(CMUAiHiveRuleComponent rule, CMUAiSquad squad)
    {
        string doing;
        if (squad.Attacking)
            doing = Loc.GetString("cmu-ai-squad-attacking");
        else if (squad.Arrived == null)
            doing = Loc.GetString("cmu-ai-squad-gathering");
        else
        {
            // The first squad in place decides how long all of them wait.
            var first = rule.Squads.Where(other => !other.Attacking).Min(other => other.Arrived) ?? squad.Arrived.Value;
            var left = first + TimeSpan.FromSeconds(rule.SquadWait) - Timing.CurTime;
            doing = Loc.GetString("cmu-ai-squad-waiting", ("seconds", Math.Max(0, (int) Math.Ceiling(left.TotalSeconds))));
        }

        return Loc.GetString("cmu-ai-squad-status", ("number", squad.Number), ("there", CountArrived(squad)),
            ("members", squad.Members.Count), ("doing", doing));
    }

    /// <summary>Squads attack once all of them are in place, or some have waited for long enough.</summary>
    private void StartAttack(CMUAiHiveRuleComponent rule, bool hurry)
    {
        var waiting = rule.Squads.FindAll(squad => !squad.Attacking);
        var first = waiting.Min(squad => squad.Arrived);
        if (waiting.Count == 0 ||
            !hurry && !waiting.TrueForAll(squad => squad.Arrived != null) &&
            (first == null || Timing.CurTime < first.Value + TimeSpan.FromSeconds(rule.SquadWait)))
            return;

        foreach (var squad in waiting)
            squad.Attacking = true;
    }

    private bool PickSide(CMUAiHiveRuleComponent rule, CMUAiSquad squad, List<EntityUid> goals, List<EntityUid> humans)
    {
        var leader = squad.Members[0];
        if (Nearest(leader, goals) is not { } target || Transform(target).GridUid is not { } grid)
            return false;

        var from = _xforms.GetMapCoordinates(leader);
        var to = _xforms.GetMapCoordinates(target);
        var way = from.Position - to.Position;
        var straight = way.Length();
        if (from.MapId != to.MapId || straight < DirectDistance)
            return false;

        var enemies = humans.ConvertAll(human => _xforms.GetMapCoordinates(human))
            .FindAll(enemy => enemy.MapId == to.MapId);
        var front = MathF.Atan2(way.Y, way.X);
        var places = new Dictionary<float, MapCoordinates>();
        for (var i = 0; i < Sides; i++)
        {
            var side = front + i * MathF.Tau / Sides;
            // A little closer in case the first is blocked.
            for (var distance = StagingDistance; distance > StagingDistance - 9; distance -= 3)
            {
                var place = to.Offset(new Vector2(MathF.Cos(side), MathF.Sin(side)) * distance);
                if ((place.Position - from.Position).Length() + distance > straight * MaxDetour ||
                    enemies.Exists(enemy => (enemy.Position - place.Position).Length() < StagingClearance) ||
                    !_swarm.IsOpenGround(_distress.TheHive, grid, place))
                    continue;

                places[side] = place;
                break;
            }
        }

        var used = rule.Squads.FindAll(other => other != squad && other.Staging != null && other.TargetAt.MapId == to.MapId &&
                                                (other.TargetAt.Position - to.Position).Length() < MovedDistance)
            .ConvertAll(other => other.Side);
        if (CMUAttackAngles.Pick(used, places.Keys.ToList(), front) is not { } chosen)
            return false;

        squad.Side = chosen;
        squad.StagingAt = places[chosen];
        squad.Staging = _swarm.HuntPlace(_distress.TheHive, _xforms.ToCoordinates(grid, squad.StagingAt), squad.Number);
        squad.Target = target;
        squad.TargetAt = to;
        squad.MaxWay = straight * MaxDetour;
        squad.Arrived = null;
        // Ways are longer than they look, and they walk about four tiles a second.
        squad.Deadline = Timing.CurTime + StagingTime + TimeSpan.FromSeconds((squad.StagingAt.Position - from.Position).Length() / 2);
        return true;
    }

    private void Disband(CMUAiHiveRuleComponent rule, CMUAiSquad squad)
    {
        foreach (var member in squad.Members)
            Attack(rule, member);
        squad.Members.Clear();
    }

    private void Attack(CMUAiHiveRuleComponent rule, EntityUid raider)
    {
        // Someone who attacks far away stays with it for a while, instead of turning back for a squad.
        if (!rule.Attacking.TryGetValue(raider, out var until) || until <= Timing.CurTime)
            rule.Attacking[raider] = Timing.CurTime + AttackTime;
    }

    private bool IsAt(EntityUid uid, MapCoordinates place, float range)
    {
        if (TerminatingOrDeleted(uid))
            return false;

        var at = _xforms.GetMapCoordinates(uid);
        return at.MapId == place.MapId && (at.Position - place.Position).Length() <= range;
    }
}
