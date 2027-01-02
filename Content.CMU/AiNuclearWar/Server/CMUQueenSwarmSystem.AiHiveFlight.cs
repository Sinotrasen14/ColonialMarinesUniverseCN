using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Makes the AI hive's builders run from enemies instead of fighting them.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>They run from enemies they can see this close, and keep work this far from where they saw them.</summary>
    private const float FleeDistance = 10;

    /// <summary>How long they keep running once no enemy is in sight, and stay away from there.</summary>
    private static readonly TimeSpan FleeTime = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan DangerTime = TimeSpan.FromSeconds(30);

    private const float FleeStep = 3;

    /// <summary>Directions to back off in, away from the enemy first.</summary>
    private static readonly float[] FleeAngles = [0, MathF.PI / 4, -MathF.PI / 4, MathF.PI / 2, -MathF.PI / 2];

    public void AvoidCombat(EntityUid member, bool avoid)
    {
        if (TryComp(member, out CMUSwarmAgentComponent? agent))
            agent.AvoidsCombat = avoid;
    }

    public bool IsFleeing(EntityUid member) =>
        TryComp(member, out CMUSwarmAgentComponent? agent) && agent.AvoidsCombat && agent.FleeUntil > _timing.CurTime;

    /// <returns>False when nothing is close enough to run from.</returns>
    private bool TryFlee(EntityUid member, CMUSwarmAgentComponent agent, Dictionary<EntityUid, TimeSpan> sightings)
    {
        var from = _transform.GetMapCoordinates(member);
        var builder = EnsureComp<CMUSwarmBuilderComponent>(member);
        MapCoordinates? threat = null;
        var nearest = FleeDistance;
        foreach (var enemy in sightings.Keys)
        {
            if (TerminatingOrDeleted(enemy))
                continue;

            var at = _transform.GetMapCoordinates(enemy);
            var distance = (at.Position - from.Position).Length();
            // One behind a wall is no danger yet.
            if (at.MapId != from.MapId || distance >= nearest ||
                !_interaction.InRangeUnobstructed(member, enemy, FleeDistance))
                continue;

            threat = at;
            nearest = distance;
        }

        if (threat is { } seen)
        {
            if (agent.FleeUntil <= _timing.CurTime)
            {
                // Its work waits. What it was secreting is looked at afterwards.
                EndHunt(member);
                CancelWork(member, agent);
                if (!builder.Working)
                    builder.Busy = false;
                builder.Planting = false;
            }

            agent.FleeUntil = _timing.CurTime + FleeTime;
            builder.Danger = seen;
            builder.DangerUntil = _timing.CurTime + DangerTime;
        }
        else if (agent.FleeUntil <= _timing.CurTime)
        {
            return false;
        }

        Wake(member, agent);
        SetSlow(member, agent, false);
        if (builder.Base is { } core && !TerminatingOrDeleted(core) &&
            _transform.GetMapCoordinates(core) is var home && home.MapId == from.MapId)
        {
            var way = home.Position - from.Position;
            // Guards are at the core. Not when the enemy stands in the way, though.
            if (way.Length() > 3 && (threat == null || Vector2.Dot(Vector2.Normalize(way), threat.Value.Position - from.Position) <= 0))
            {
                MoveTo(member, new EntityCoordinates(core, Vector2.Zero), 2);
                return true;
            }
        }

        if (threat is { } near && FindWayOut(member, from, near) is { } spot)
            SteerTo(member, spot, 0.5f);
        else if (threat != null)
            _steering.Unregister(member);
        return true;
    }

    private EntityCoordinates? FindWayOut(EntityUid member, MapCoordinates from, MapCoordinates enemy)
    {
        var xform = Transform(member);
        if ((xform.GridUid ?? xform.MapUid) is not { } parent)
            return null;

        var away = from.Position - enemy.Position;
        away = away.LengthSquared() < 0.01f ? Vector2.UnitX : Vector2.Normalize(away);
        foreach (var angle in FleeAngles)
        {
            var spot = new MapCoordinates(from.Position + new Angle(angle).RotateVec(away) * FleeStep, from.MapId);
            var coordinates = _transform.ToCoordinates(parent, spot);
            if (HasFloor(coordinates) && _interaction.InRangeUnobstructed(from, spot, FleeStep + 0.5f))
                return coordinates;
        }

        return null;
    }

    /// <summary>Whether a builder has lately run from an enemy near there.</summary>
    private bool IsDangerous(CMUSwarmBuilderComponent builder, MapCoordinates position) =>
        builder.DangerUntil > _timing.CurTime && builder.Danger.MapId == position.MapId &&
        (builder.Danger.Position - position.Position).Length() < FleeDistance;
}
