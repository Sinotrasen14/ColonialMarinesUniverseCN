using System.Linq;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Emplacements;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Intel;
using Content.Shared._RMC14.Medical.Wounds;
using Content.Shared._RMC14.Sentry;
using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Weapons.Ranged.Ammo.BulletBox;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Chemistry.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.DoAfter;
using Content.Shared.Item;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

[Flags]
public enum CMUMeltTargets : byte
{
    None = 0,
    /// <summary>Barricades in the way.</summary>
    Barricades = 1,
    /// <summary>Sentries and mounted guns.</summary>
    Weapons = 2,
    /// <summary>Guns, ammunition and medical supplies on the ground.</summary>
    Items = 4,
    /// <summary>What it is about to climb over: window frames, tables and the like.</summary>
    Climbed = 8,
    /// <summary>What it has long been stuck at.</summary>
    Blocking = 16,
    All = Barricades | Weapons | Items | Climbed | Blocking,
}

/// <summary>
///     Has members of the AI hive melt things with acid, one member to each. Only the kinds above are ever melted, so
///     disks, intel, printers and the bomb are safe.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private SharedXenoAcidSystem _acid = default!;

    private static readonly ProtoId<TagPrototype> FirstAidKitTag = "CMFirstAidKit";

    private const float MeltSearchRange = 8;

    /// <summary>How many of the closest things a member looks at before it gives up for now.</summary>
    private const int MeltCandidates = 6;

    /// <summary>Time between two uses of acid, which leaves plasma to fight with.</summary>
    private static readonly TimeSpan MeltCooldown = TimeSpan.FromSeconds(20);

    /// <summary>How long one tries to get to something, and how long others leave it alone.</summary>
    private static readonly TimeSpan MeltPatience = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MeltClaimTime = TimeSpan.FromSeconds(60);

    private readonly Dictionary<EntityUid, (EntityUid? Member, TimeSpan Until)> _meltClaims = new();
    private readonly HashSet<Entity<SentryComponent>> _nearbySentries = new();
    private readonly HashSet<Entity<WeaponMountComponent>> _nearbyMounts = new();
    private readonly HashSet<Entity<ItemComponent>> _nearbyItems = new();

    public void SetMelting(EntityUid member, CMUMeltTargets targets)
    {
        if (!TryComp(member, out CMUSwarmAgentComponent? agent) || agent.Melts == targets)
            return;

        agent.Melts = targets;
        agent.MeltTarget = null;
    }

    private bool IsMelting(EntityUid member) =>
        TryComp(member, out DoAfterComponent? afters) && afters.DoAfters.Values.Any(after =>
            after.Args.Event is XenoCorrosiveAcidDoAfterEvent && _doAfter.IsRunning(after.Id));

    /// <summary>For a barricade between the member and the enemy it is after.</summary>
    /// <returns>False to claw at it instead.</returns>
    private bool TryMeltBarricade(EntityUid member, CMUSwarmAgentComponent agent, EntityUid barricade) =>
        agent.Melts.HasFlag(CMUMeltTargets.Barricades) && Melt(member, agent, barricade);

    /// <summary>For a member with no enemy to fight.</summary>
    /// <returns>False when it should carry on with its orders.</returns>
    private bool TryMeltNearby(EntityUid member, CMUSwarmAgentComponent agent, EntityUid anchor)
    {
        if (agent.Melts == CMUMeltTargets.None)
            return false;

        if (agent.MeltTarget is { } current)
        {
            if (Melt(member, agent, current))
                return true;
            StopMelting(agent);
        }

        if (agent.Melts.HasFlag(CMUMeltTargets.Blocking) && TryMeltBlocking(member, agent, anchor))
            return true;

        if (agent.NextMelt > _timing.CurTime)
            return false;

        if (agent.Melts.HasFlag(CMUMeltTargets.Climbed) && TryMeltClimbed(member, agent))
            return true;

        if (agent.NextMeltSearch > _timing.CurTime)
            return false;

        agent.NextMeltSearch = _timing.CurTime + TimeSpan.FromSeconds(_random.Next(2, 5));
        return HasAcidPlasma(member) && FindMeltTarget(member, agent, anchor) is { } target && Melt(member, agent, target, true);
    }

    /// <summary>Has a member that starts to climb over something melt it first. It climbs on afterwards.</summary>
    private bool TryMeltClimbed(EntityUid member, CMUSwarmAgentComponent agent)
    {
        if (!TryComp(member, out ClimbingComponent? climbing) || climbing.DoAfter is not { } climb ||
            !_doAfter.IsRunning(climb) || !TryComp(member, out DoAfterComponent? afters) ||
            !afters.DoAfters.TryGetValue(climb.Index, out var running) || running.Args.Target is not { } obstacle ||
            _hive.GetHive(obstacle) != null || !HasAcidPlasma(member) || !CanMelt(member, obstacle))
            return false;

        // Climbing moves it, which would interrupt the acid.
        _doAfter.Cancel(climb);
        return Melt(member, agent, obstacle, true);
    }

    private EntityUid? FindMeltTarget(EntityUid member, CMUSwarmAgentComponent agent, EntityUid anchor)
    {
        if (agent.Melts.HasFlag(CMUMeltTargets.Barricades) && BlockingBarricade(member, anchor) is { } barricade &&
            CanMelt(member, barricade))
            return barricade;

        var coordinates = Transform(member).Coordinates;
        if (agent.Melts.HasFlag(CMUMeltTargets.Weapons))
        {
            if (Closest(member, NearbyWeapons(member, MeltSearchRange)) is { } weapon)
                return weapon;
        }

        if (!agent.Melts.HasFlag(CMUMeltTargets.Items))
            return null;

        _nearbyItems.Clear();
        _lookup.GetEntitiesInRange(coordinates, MeltSearchRange, _nearbyItems, LookupFlags.Uncontained);
        return Closest(member, _nearbyItems.Select(ent => ent.Owner).Where(IsSupply));
    }

    private EntityUid? Closest(EntityUid member, IEnumerable<EntityUid> targets)
    {
        var from = _transform.GetWorldPosition(member);
        foreach (var target in targets.Where(target => CanMelt(member, target))
                     .OrderBy(target => (_transform.GetWorldPosition(target) - from).LengthSquared())
                     .Take(MeltCandidates))
        {
            if (_interaction.InRangeUnobstructed(member, target, MeltSearchRange))
                return target;
        }

        return null;
    }

    private bool IsSupply(EntityUid item)
    {
        if (HasComp<IntelRetrieveItemObjectiveComponent>(item) || HasComp<IntelReadObjectiveComponent>(item) ||
            HasComp<HardpointItemComponent>(item) || HasComp<SentryComponent>(item))
            return false;

        return HasComp<GunComponent>(item) || HasComp<BallisticAmmoProviderComponent>(item) || HasComp<BulletBoxComponent>(item) ||
               HasComp<WoundTreaterComponent>(item) || HasComp<HyposprayComponent>(item) || _tags.HasTag(item, FirstAidKitTag);
    }

    private (Entity<ActionComponent> Action, XenoCorrosiveAcidEvent Event)? FindAcid(EntityUid member)
    {
        foreach (var action in _rmcActions.GetActionsWithEvent<XenoCorrosiveAcidEvent>(member))
        {
            if (_actions.GetEvent(action) is XenoCorrosiveAcidEvent ev)
                return (action, ev);
        }

        return null;
    }

    private bool HasAcidPlasma(EntityUid member) =>
        FindAcid(member) is { } acid && TryComp(member, out XenoPlasmaComponent? plasma) &&
        _plasma.HasPlasma((member, plasma), acid.Event.PlasmaCost);

    private bool CanMelt(EntityUid member, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || FindAcid(member) is not { } acid ||
            !TryComp(member, out XenoAcidComponent? melter) ||
            !TryComp(target, out CorrodibleComponent? corrodible) || !corrodible.IsCorrodible ||
            corrodible.Structure && !melter.CanMeltStructures ||
            acid.Event.Strength < corrodible.MinimumAcidStrength || _acid.IsMelted(target))
            return false;

        return !_meltClaims.TryGetValue(target, out var claim) || claim.Until <= _timing.CurTime || claim.Member == member ||
               claim.Member is { } other && (TerminatingOrDeleted(other) || !_mobState.IsAlive(other));
    }

    /// <param name="found">It was just picked, so the time between two looks does not count.</param>
    /// <returns>Whether the member is busy with it.</returns>
    private bool Melt(EntityUid member, CMUSwarmAgentComponent agent, EntityUid target, bool found = false)
    {
        if (IsMelting(member))
        {
            RemComp<NPCMeleeCombatComponent>(member);
            _steering.Unregister(member);
            return true;
        }

        if (agent.MeltTarget != target)
        {
            if (!found && agent.NextMelt > _timing.CurTime || !HasAcidPlasma(member) || !CanMelt(member, target))
                return false;

            foreach (var (old, claim) in _meltClaims.ToArray())
            {
                if (claim.Until <= _timing.CurTime)
                    _meltClaims.Remove(old);
            }

            agent.MeltTarget = target;
            agent.MeltUntil = _timing.CurTime + MeltPatience;
            _meltClaims[target] = (member, _timing.CurTime + MeltClaimTime);
        }
        else if (!HasAcidPlasma(member) || !CanMelt(member, target))
        {
            StopMelting(agent);
            return false;
        }
        else if (agent.MeltUntil <= _timing.CurTime)
        {
            // Out of reach, for others too.
            _meltClaims[target] = (null, _timing.CurTime + MeltClaimTime);
            StopMelting(agent);
            return false;
        }

        Wake(member, agent);
        SetSlow(member, agent, false);
        RemComp<NPCMeleeCombatComponent>(member);
        if (TryComp(member, out CMUSwarmTraversalComponent? traversal) && traversal.Route != null)
            ClearTraversal(member, traversal);

        if (!_interaction.InRangeUnobstructed(member, target))
        {
            SteerTo(member, new EntityCoordinates(target, Vector2.Zero), 1.2f);
            return true;
        }

        _steering.Unregister(member);
        if (UseAcid(member, target))
        {
            agent.NextMelt = _timing.CurTime + MeltCooldown;
            return true;
        }

        _meltClaims[target] = (null, _timing.CurTime + MeltClaimTime);
        StopMelting(agent);
        return false;
    }

    private void StopMelting(CMUSwarmAgentComponent agent)
    {
        agent.MeltTarget = null;
        if (agent.NextMelt < _timing.CurTime + MeltCooldown)
            agent.NextMelt = _timing.CurTime + MeltCooldown;
    }

    private bool UseAcid(EntityUid member, EntityUid target)
    {
        if (FindAcid(member) is not { } acid || !_actions.ValidAction(acid.Action))
            return false;

        var attempt = new ActionAttemptEvent(member);
        RaiseLocalEvent(acid.Action, ref attempt);
        if (attempt.Cancelled || !_rmcActions.CanUseActionPopup(member, acid.Action, target))
            return false;

        _actions.SetEventTarget(acid.Action, target);
        _actions.PerformAction(member, acid.Action, acid.Event, predicted: false);
        return IsMelting(member) || _acid.IsMelted(target);
    }
}
