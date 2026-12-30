using System.Linq;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.Radio.EntitySystems;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared.Chat;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.Coordinates.Helpers;
using Robust.Shared.Map;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>What is in the way of someone who cannot get through, and who comes to melt it.</summary>
public sealed class CMUAcidCall
{
    public TimeSpan Since;
    public TimeSpan Seen;
    public EntityUid? Helper;
    public readonly HashSet<EntityUid> Tried = new();
}

/// <summary>Has members of the AI hive with acid open the way for those without, such as at powered shutters.</summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private AreaSystem _callAreas = default!;
    [Dependency] private RadioSystem _callRadio = default!;

    private const float AcidCallRange = 40;

    /// <summary>Others keep this far from what someone comes to melt. Being pushed would interrupt the acid.</summary>
    private const float RoomDistance = 4;

    /// <summary>With nobody to come for this long, the way counts as closed.</summary>
    private static readonly TimeSpan AcidCallPatience = TimeSpan.FromSeconds(30);

    /// <summary>A call nobody repeated for this long is over.</summary>
    private static readonly TimeSpan AcidCallMemory = TimeSpan.FromSeconds(40);

    /// <summary>How long the hive does not hear about the same obstacle again.</summary>
    private static readonly TimeSpan AcidShoutInterval = TimeSpan.FromMinutes(1);

    private readonly Dictionary<EntityUid, CMUAcidCall> _acidCalls = new();
    private readonly Dictionary<EntityUid, TimeSpan> _acidShouts = new();

    /// <summary>Calls for someone with acid. It has to be repeated while the caller is stuck.</summary>
    private void CallForAcid(EntityUid caller, CMUSwarmAgentComponent agent, EntityUid obstacle)
    {
        var now = _timing.CurTime;
        foreach (var (old, stale) in _acidCalls.ToArray())
        {
            if (TerminatingOrDeleted(old) || now - stale.Seen > AcidCallMemory)
                _acidCalls.Remove(old);
        }

        if (!_acidCalls.TryGetValue(obstacle, out var call))
            _acidCalls[obstacle] = call = new CMUAcidCall { Since = now };
        call.Seen = now;

        // Someone stuck there too is about to melt it.
        if (call.Helper == null && _meltClaims.TryGetValue(obstacle, out var claim) && claim.Until > now &&
            claim.Member is { } melter && !TerminatingOrDeleted(melter) && _mobState.IsAlive(melter))
        {
            call.Since = now;
            return;
        }

        ShoutForAcid(caller, obstacle);
        if (call.Helper is { } current)
        {
            if (TryComp(current, out CMUSwarmAgentComponent? helping) && helping.AcidCall?.Flags.Contains(obstacle) == true &&
                _mobState.IsAlive(current) && helping.AcidCallUntil > now)
                return;

            // Whoever was called did not make it, so others come first.
            call.Helper = null;
            call.Since = now;
        }

        if (FindHelper(caller, obstacle, call) is { } helper)
        {
            var distance = (_transform.GetWorldPosition(helper.Owner) - _transform.GetWorldPosition(obstacle)).Length();
            call.Helper = helper;
            call.Tried.Add(helper);
            helper.Comp.AcidCall = HuntMob(obstacle);
            helper.Comp.AcidCallStand = StandBefore(caller, obstacle);
            helper.Comp.AcidCallUntil = now + MeltPatience * 2 + TimeSpan.FromSeconds(distance / 2);
            RemComp<CMUSwarmRouteComponent>(helper);
            return;
        }

        if (now - call.Since < AcidCallPatience)
            return;

        // Others are attacked until then, if there are any.
        _acidCalls.Remove(obstacle);
        if (agent.Order is { } order)
            order.BlockedUntil = now + UnreachableTime;
    }

    /// <summary>
    ///     A place next to an obstacle on the caller's side. There is no way to the obstacle itself, as nobody can stand
    ///     where it is.
    /// </summary>
    private EntityCoordinates StandBefore(EntityUid caller, EntityUid obstacle)
    {
        var at = Transform(caller).Coordinates;
        var from = _transform.GetWorldPosition(caller);
        var center = Transform(obstacle).Coordinates.SnapToGrid(EntityManager);
        EntityCoordinates? best = null;
        var closest = float.MaxValue;
        foreach (var side in WorkSides)
        {
            var stand = center.Offset(side);
            var distance = (_transform.ToMapCoordinates(stand).Position - from).Length();
            if (distance >= closest || !HasFloor(stand) ||
                !_interaction.InRangeUnobstructed(caller, stand, BlockedReach + 1))
                continue;

            best = stand;
            closest = distance;
        }

        return best ?? at;
    }

    /// <summary>Asks for acid on the hive's channel.</summary>
    private void ShoutForAcid(EntityUid caller, EntityUid obstacle)
    {
        foreach (var (old, until) in _acidShouts.ToArray())
        {
            if (until <= _timing.CurTime)
                _acidShouts.Remove(old);
        }

        if (!_acidShouts.TryAdd(obstacle, _timing.CurTime + AcidShoutInterval))
            return;

        var message = _callAreas.TryGetArea(Transform(caller).Coordinates, out _, out var area)
            ? Loc.GetString("cmu-ai-xeno-call-acid-area", ("target", Name(obstacle)), ("area", area.Name))
            : Loc.GetString("cmu-ai-xeno-call-acid", ("target", Name(obstacle)));
        _callRadio.SendRadioMessage(caller, message, SharedChatSystem.HivemindChannel, caller, null);
    }

    private Entity<CMUSwarmAgentComponent>? FindHelper(EntityUid caller, EntityUid obstacle, CMUAcidCall call)
    {
        if (_hive.GetHive(caller)?.Owner is not { } hive)
            return null;

        var place = _transform.GetMapCoordinates(obstacle);
        Entity<CMUSwarmAgentComponent>? best = null;
        var closest = AcidCallRange;
        var agents = EntityQueryEnumerator<CMUSwarmAgentComponent>();
        while (agents.MoveNext(out var uid, out var agent))
        {
            var at = _transform.GetMapCoordinates(uid);
            var distance = (at.Position - place.Position).Length();
            if (at.MapId != place.MapId || distance >= closest || call.Tried.Contains(uid) ||
                !agent.Melts.HasFlag(CMUMeltTargets.Blocking) || agent.AcidCall != null || agent.MeltTarget != null ||
                agent.Refuge != null || !_mobState.IsAlive(uid) || HasComp<NPCMeleeCombatComponent>(uid) ||
                agent.RangedUntil > _timing.CurTime || IsFleeing(uid) || IsSecreting(uid) || IsUsingObject(uid, agent) ||
                _hive.GetHive(uid)?.Owner != hive || !HasAcidPlasma(uid) || !CanMelt(uid, obstacle))
                continue;

            best = (uid, agent);
            closest = distance;
        }

        return best;
    }

    /// <returns>False when it was not called, or cannot help.</returns>
    private bool TryAnswerCall(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (agent.AcidCall is not { } call)
            return false;

        var obstacle = call.Flags[0];
        if (agent.AcidCallUntil > _timing.CurTime && !TerminatingOrDeleted(obstacle) &&
            !TerminatingOrDeleted(agent.AcidCallStand.EntityId) && !_acid.IsMelted(obstacle))
        {
            if (IsMelting(member) || _interaction.InRangeUnobstructed(member, obstacle) ||
                Reached(member, agent.AcidCallStand, 0.5f))
            {
                if (Melt(member, agent, obstacle, true))
                    return true;
            }
            else if (HasAcidPlasma(member) && CanMelt(member, obstacle))
            {
                Wake(member, agent);
                SetSlow(member, agent, false);
                RemComp<NPCMeleeCombatComponent>(member);
                MoveTo(member, agent.AcidCallStand, 0.4f);
                return true;
            }
        }

        agent.AcidCall = null;
        RemComp<CMUSwarmRouteComponent>(member);
        return false;
    }

    /// <summary>Has those who are stuck step back while someone comes to melt what is in their way.</summary>
    private bool TryMakeRoom(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (_acidCalls.Count == 0 || agent.Order is not { Hunt: true } || IsMelting(member))
            return false;

        foreach (var (obstacle, call) in _acidCalls)
        {
            if (call.Helper is not { } helper || helper == member || TerminatingOrDeleted(obstacle) || TerminatingOrDeleted(helper) ||
                !_mobState.IsAlive(helper) || !TryComp(helper, out CMUSwarmAgentComponent? helping) ||
                helping.AcidCall?.Flags.Contains(obstacle) != true || helping.AcidCallUntil <= _timing.CurTime ||
                !Within(member, obstacle, RoomDistance + 0.5f) || !Within(helper, obstacle, RoomDistance * 2))
                continue;

            RemComp<NPCMeleeCombatComponent>(member);
            var center = _transform.GetMapCoordinates(obstacle);
            var away = _transform.GetMapCoordinates(member).Position - center.Position;
            if (away.Length() is > 0.1f and < RoomDistance - 0.7f && Transform(member).GridUid is { } grid)
            {
                var place = _transform.ToCoordinates(grid, center.Offset(Vector2.Normalize(away) * RoomDistance)).SnapToGrid(EntityManager);
                if (HasFloor(place) && _interaction.InRangeUnobstructed(member, place, RoomDistance + 1))
                {
                    SteerTo(member, place, 0.5f);
                    return true;
                }
            }

            _steering.Unregister(member);
            return true;
        }

        return false;
    }

    private bool IsMeltable(EntityUid obstacle) =>
        TryComp(obstacle, out CorrodibleComponent? corrodible) && corrodible.IsCorrodible && !_acid.IsMelted(obstacle);
}
