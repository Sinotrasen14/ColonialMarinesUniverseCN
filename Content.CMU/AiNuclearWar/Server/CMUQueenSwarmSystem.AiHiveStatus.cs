using Content.Server.CMU14.Xenomorphs.Packs;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>What a member of the AI hive is doing right now, in words, for admins.</summary>
    /// <param name="goalName">What its orders lead to, if that has a name.</param>
    /// <param name="goal">Where that is.</param>
    public string DescribeWork(EntityUid member, string? goalName, out MapCoordinates? goal)
    {
        goal = null;
        if (!TryComp(member, out CMUSwarmAgentComponent? agent))
            return Loc.GetString("cmu-ai-xeno-doing-nothing");

        if (IsFleeing(member))
            return Loc.GetString("cmu-ai-xeno-doing-flee");

        var melt = agent.MeltTarget is { } melted && !TerminatingOrDeleted(melted) ? agent.MeltTarget : null;
        if (melt is { } melting && IsMelting(member))
        {
            goal = _transform.GetMapCoordinates(melting);
            return Loc.GetString("cmu-ai-xeno-doing-melt", ("target", Name(melting)));
        }

        var enemy = TryComp(member, out NPCMeleeCombatComponent? melee) ? melee.Target
            : IsFighting(member) ? Comp<CMURunnerCombatComponent>(member).Target : null;
        if (enemy is { } target && !TerminatingOrDeleted(target))
        {
            goal = _transform.GetMapCoordinates(target);
            return Loc.GetString("cmu-ai-xeno-doing-fight", ("target", Name(target)));
        }

        if (_packs.IsMarching(member) && TryComp(member, out CMUAdminXenoComponent? marcher) && !TerminatingOrDeleted(marcher.Pack.Quarry))
        {
            goal = _transform.GetMapCoordinates(marcher.Pack.Quarry);
            return Loc.GetString(marcher.Pack.Launched ? "cmu-ai-xeno-doing-wing" : "cmu-ai-xeno-doing-assemble",
                ("wing", marcher.Wing + 1));
        }

        if (IsFighting(member))
            return Loc.GetString("cmu-ai-xeno-doing-search");

        if (melt is { } next)
        {
            goal = _transform.GetMapCoordinates(next);
            return Loc.GetString("cmu-ai-xeno-doing-go-melt", ("target", Name(next)));
        }

        if (agent.AcidCall is { } call && !TerminatingOrDeleted(call.Flags[0]))
        {
            goal = _transform.GetMapCoordinates(call.Flags[0]);
            return Loc.GetString("cmu-ai-xeno-doing-call", ("target", Name(call.Flags[0])));
        }

        if (TryComp(member, out CMUSwarmBuilderComponent? builder))
        {
            if ((builder.Busy || builder.Planting) && TryComp(builder.Grid, out Robust.Shared.Map.Components.MapGridComponent? grid))
            {
                goal = _transform.ToMapCoordinates(_map.GridTileToLocal(builder.Grid, grid, builder.Tile));
                if (!builder.Busy)
                    return Loc.GetString("cmu-ai-xeno-doing-plant");

                return Loc.GetString(builder.Working ? "cmu-ai-xeno-doing-build" : "cmu-ai-xeno-doing-go-build",
                    ("block", Loc.GetString("cmu-ai-xeno-block-" + builder.Block.ToString().ToLowerInvariant())));
            }

            if (builder.RestUntil > _timing.CurTime)
                return Loc.GetString("cmu-ai-xeno-doing-plasma");
        }

        if (agent.Refuge is { } refuge && !TerminatingOrDeleted(refuge))
        {
            goal = _transform.GetMapCoordinates(refuge);
            return Loc.GetString(HasComp<XenoRestingComponent>(member) ? "cmu-ai-xeno-doing-heal" : "cmu-ai-xeno-doing-retreat");
        }

        if (HasComp<XenoRestingComponent>(member))
            return Loc.GetString("cmu-ai-xeno-doing-rest");

        if (agent.Order is not { Hunt: true } order || OrderAnchor(agent, null) is not { } flag || TerminatingOrDeleted(flag))
            return Loc.GetString("cmu-ai-xeno-doing-wait");

        goal = _transform.GetMapCoordinates(flag);
        if (order.Kind == CMUSwarmOrderKind.Patrol)
            return Loc.GetString("cmu-ai-xeno-doing-patrol", ("stop", agent.Waypoint + 1), ("stops", order.Flags.Count));

        return Loc.GetString("cmu-ai-xeno-doing-go", ("target", goalName ?? Name(flag)));
    }

    public CMUSwarmOrder? CurrentOrder(EntityUid member) => CompOrNull<CMUSwarmAgentComponent>(member)?.Order;
}
