using System.Linq;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.DoAfter;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Storage;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>Has members of the AI hive that got nowhere pry, break or melt what stands in their way.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    /// <summary>Without moving this far for this long, a member counts as blocked.</summary>
    private const float ProgressDistance = 1.5f;

    /// <summary>When it starts to pry, claw or melt its way through, and when it calls for others.</summary>
    private static readonly TimeSpan BlockedTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CallTime = TimeSpan.FromSeconds(6);

    /// <summary>After that, how often it looks for something in its way.</summary>
    private static readonly TimeSpan BlockedRetry = TimeSpan.FromSeconds(2);

    /// <summary>A longer time without a look means that it was fighting, not blocked.</summary>
    private static readonly TimeSpan ProgressGap = TimeSpan.FromSeconds(2);

    /// <summary>This close to where it is going, it only waits.</summary>
    private const float ArrivedDistance = 3;

    private const float BlockedReach = 6;

    /// <summary>One that just stopped may only wait for its way, so it leaves alone what is not right before it.</summary>
    private const float BlockedReachEarly = 3;

    /// <summary>Straight ahead first, then a little to the sides.</summary>
    private static readonly float[] BlockedAngles = [0, MathF.PI / 6, -MathF.PI / 6];

    private bool TryMeltBlocking(EntityUid member, CMUSwarmAgentComponent agent, EntityUid anchor)
    {
        var now = _timing.CurTime;
        var blocked = BlockedFor(member, agent, anchor);
        if (blocked < BlockedTime || agent.NextBlockedLook > now)
            return false;

        var call = blocked >= CallTime;
        var retry = now + BlockedRetry;
        var callAt = agent.ProgressSince + CallTime;
        agent.NextBlockedLook = !call && callAt < retry ? callAt : retry;
        var reach = call ? BlockedReach : BlockedReachEarly;
        // Prying leaves most of the door, and claws are faster than acid and cost no plasma.
        if ((FindBlocking(member, anchor, reach, other => MayPry(member, other)) ??
             (agent.AvoidsCombat ? null : FindBlocking(member, anchor, reach, other => MaySmash(member, other)))) is { } breakable)
        {
            agent.SmashTarget = breakable;
            agent.SmashUntil = now + SmashPatience;
            return TrySmash(member, agent);
        }

        if (HasAcidPlasma(member) && FindBlocking(member, anchor, reach, other => CanMelt(member, other)) is { } obstacle &&
            Melt(member, agent, obstacle, true))
            return true;

        // Someone else may be able to.
        if (call && FindBlocking(member, anchor, reach, IsMeltable) is { } closed)
            CallForAcid(member, agent, closed);
        return false;
    }

    /// <summary>For how long it got nowhere.</summary>
    private TimeSpan BlockedFor(EntityUid member, CMUSwarmAgentComponent agent, EntityUid anchor)
    {
        var now = _timing.CurTime;
        var at = _transform.GetMapCoordinates(member);
        var goal = _transform.GetMapCoordinates(anchor);
        var looked = agent.LastProgressLook;
        agent.LastProgressLook = now;

        // Opening doors, prying and climbing take their time.
        var working = TryComp(member, out DoAfterComponent? afters) && afters.DoAfters.Values.Any(after => _doAfter.IsRunning(after.Id));
        if (working || now - looked > ProgressGap || agent.Order is not { Hunt: true } || agent.PauseUntil > now ||
            goal.MapId == at.MapId && (goal.Position - at.Position).Length() < ArrivedDistance &&
            !IsCutOff(member, at, goal) ||
            agent.ProgressAt.MapId != at.MapId || (agent.ProgressAt.Position - at.Position).Length() > ProgressDistance)
        {
            agent.ProgressAt = at;
            agent.ProgressSince = now;
            return TimeSpan.Zero;
        }

        return now - agent.ProgressSince;
    }

    /// <summary>Whether something it may clear away stands between it and where it is going, or right there.</summary>
    private bool IsCutOff(EntityUid member, MapCoordinates at, MapCoordinates goal)
    {
        var way = goal.Position - at.Position;
        if (way.Length() < 0.5f)
            return false;

        var ray = new CollisionRay(at.Position, Vector2.Normalize(way), (int) CollisionGroup.MobMask);
        foreach (var hit in _physics.IntersectRayWithPredicate(at.MapId, ray, way.Length(),
                     other => other == member || HasComp<MobStateComponent>(other), returnOnFirstHit: true))
        {
            return MayMeltBlocking(hit.HitEntity);
        }

        return false;
    }

    /// <summary>The first thing in the way it is headed, if that can be opened like this.</summary>
    private EntityUid? FindBlocking(EntityUid member, EntityUid anchor, float reach, Func<EntityUid, bool> openable)
    {
        var from = _transform.GetMapCoordinates(member);
        if (Heading(member, from, anchor) is not { } heading)
            return null;

        foreach (var angle in BlockedAngles)
        {
            var ray = new CollisionRay(from.Position, new Angle(angle).RotateVec(heading), (int) CollisionGroup.MobMask);
            foreach (var hit in _physics.IntersectRayWithPredicate(from.MapId, ray, reach,
                         other => other == member || HasComp<MobStateComponent>(other), returnOnFirstHit: true))
            {
                if (MayMeltBlocking(hit.HitEntity) && openable(hit.HitEntity))
                    return hit.HitEntity;
            }
        }

        return null;
    }

    /// <summary>Towards the next step of its way, or straight to where it is going when there is no way.</summary>
    private Vector2? Heading(EntityUid member, MapCoordinates from, EntityUid anchor)
    {
        if (TryComp(member, out NPCSteeringComponent? steering) && steering.CurrentPath.TryPeek(out var step) &&
            Towards(_transform.ToMapCoordinates(step.Coordinates)) is { } next)
            return next;

        if (TryComp(member, out CMUSwarmRouteComponent? route) && route.Points.TryPeek(out var point) &&
            !TerminatingOrDeleted(point.EntityId) && Towards(_transform.ToMapCoordinates(point)) is { } along)
            return along;

        return Towards(_transform.GetMapCoordinates(anchor));

        Vector2? Towards(MapCoordinates to)
        {
            var way = to.Position - from.Position;
            return to.MapId == from.MapId && way.Length() > 0.3f ? Vector2.Normalize(way) : null;
        }
    }

    /// <summary>
    ///     Not what the war is about, nor what the hive built. Acid only makes a crawlspace in a wall, which these do not
    ///     use. What melts with things stored in it could take a disk along.
    /// </summary>
    private bool MayMeltBlocking(EntityUid obstacle) =>
        !HasComp<CMUNuclearMarkerComponent>(obstacle) && !HasComp<StorageComponent>(obstacle) &&
        !_tags.HasTag(obstacle, WallTag) && _hive.GetHive(obstacle) == null &&
        (!HasComp<ItemComponent>(obstacle) || IsSupply(obstacle));
}
