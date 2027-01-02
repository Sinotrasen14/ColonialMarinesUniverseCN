using System.Numerics;
using Content.Server.CMU14.Round;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared._RMC14.Input;
using Content.Shared._RMC14.Xenonids.Eye;
using Content.Shared._RMC14.Xenonids.Egg;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Actions;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

public sealed partial class CMUQueenSwarmSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private QueenEyeSystem _eye = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AuRoundSystem _round = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        InitializeRules();
        InitializeOrders();
        InitializeBehavior();
        InitializeCombat();
        InitializeBuilders(); // CNCMU
        SubscribeLocalEvent<CMUQueenSwarmComponent, MapInitEvent>(OnQueenInit);
        SubscribeLocalEvent<CMUQueenSwarmComponent, CMUSummonSwarmActionEvent>(OnSummon);
        SubscribeLocalEvent<CMUQueenSwarmComponent, CMUGuardSwarmActionEvent>(OnGuard);
        SubscribeLocalEvent<CMUQueenSwarmComponent, CMUFollowSwarmActionEvent>(OnFollow);
        SubscribeLocalEvent<CMUSwarmLesserComponent, MobStateChangedEvent>(OnLesserState);
        SubscribeLocalEvent<CMUSwarmLesserComponent, MapInitEvent>(OnLesserInit);
        SubscribeLocalEvent<CMUSwarmLesserComponent, ComponentInit>(OnLesserInitComponents);
        SubscribeLocalEvent<CMUSwarmControllerComponent, ComponentShutdown>(OnControllerShutdown);
    }

    private void OnQueenInit(Entity<CMUQueenSwarmComponent> ent, ref MapInitEvent args)
    {
        var commander = EnsureComp<CMUSwarmCommanderComponent>(ent);
        foreach (var prototype in new[] { ent.Comp.MenuAction, ent.Comp.RulesAction, ent.Comp.SummonAction,
                     ent.Comp.GuardAction, ent.Comp.FollowAction, ent.Comp.PlaceAction })
        {
            if (_actions.AddAction(ent, prototype) is { } action)
                commander.Actions.Add(action);
        }
        _ui.SetUi(ent.Owner, CMUSwarmUiKey.Key, new InterfaceData("CMUSwarmBoundUserInterface"));
        SetCommandAccess(ent, HasComp<XenoAttachedOvipositorComponent>(ent));
    }

    private bool TryController(EntityUid queen, out EntityUid hive, out CMUSwarmControllerComponent controller)
    {
        hive = default;
        controller = default!;
        if (!_mobState.IsAlive(queen) || !HasComp<XenoAttachedOvipositorComponent>(queen) ||
            _hive.GetHive(queen) is not { } current || current.Comp.CurrentQueen != queen)
            return false;

        if (!TryComp<CMUQueenSwarmComponent>(queen, out var swarm) ||
            !(swarm.Enabled ?? _round.SelectedPreset?.ID == "DistressSignal"))
        {
            _popup.PopupCursor(Loc.GetString("cmu-swarm-disabled"), queen);
            return false;
        }

        hive = current.Owner;
        controller = EnsureComp<CMUSwarmControllerComponent>(hive);
        return true;
    }

    private void OnSummon(Entity<CMUQueenSwarmComponent> ent, ref CMUSummonSwarmActionEvent args)
    {
        // CNCMU start: the queen chooses first. The cooldown starts once she has.
        if (!args.Handled && CanSummon(ent, out _, out _, out var controller))
            AskWhatToSummon(ent, controller);
    }

    private bool CanSummon(EntityUid ent, out EntityUid hive, out EntityUid core, out CMUSwarmControllerComponent controller)
    {
        core = default;
        if (!TryController(ent, out hive, out controller))
            return false;
        // CNCMU end

        if (controller.NextSummon > _timing.CurTime)
        {
            _popup.PopupCursor(Loc.GetString("cmu-swarm-cooldown"), ent);
            return false;
        }

        if (_hive.GetHive(ent) is not { } hiveEntity || _hive.GetHiveCore(hiveEntity) is not { } found || TerminatingOrDeleted(found))
        {
            _popup.PopupCursor(Loc.GetString("cmu-swarm-no-core"), ent);
            return false;
        }

        core = found;
        return true;
    }

    /// <summary>CNCMU: summons lessers or builders, each up to their own cap. Both share one cooldown.</summary>
    public bool TrySummon(EntityUid ent, bool builders)
    {
        if (!CanSummon(ent, out var hive, out var core, out var controller))
            return false;

        // Count survivors here as well as during AI maintenance: summons can arrive before
        // the next think, and dead or deleted members must immediately free their slots.
        // CNCMU: builders have a cap of their own.
        var living = builders ? LivingBuilders(controller) : LivingLessers(controller);
        var limit = builders ? CMUQueenSwarmComponent.MaxLivingBuilders : CMUQueenSwarmComponent.MaxLivingMembers;
        var count = Math.Min(controller.SpawnCount, limit - living);
        if (count <= 0)
        {
            _popup.PopupCursor(Loc.GetString(builders ? "cmu-swarm-builders-full" : "cmu-swarm-full", ("limit", limit)), ent);
            return false;
        }

        if (builders)
            SpawnBuilders(hive, core, controller, count);

        for (var i = 0; !builders && i < count; i++)
        {
            var lesser = Spawn(controller.Lesser, Transform(core).Coordinates);
            _hive.SetHive(lesser, hive);
            controller.Members.Add(lesser);
            var agent = GetAgent(lesser, controller);
            agent.Home = new EntityCoordinates(core, Vector2.Zero);
            agent.Order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Idle };
            agent.NextSense = _timing.CurTime + TimeSpan.FromSeconds(i * 0.07);
        }

        if (controller.Anchor == null || TerminatingOrDeleted(controller.Anchor))
            controller.Anchor = core;

        controller.NextSummon = _timing.CurTime + controller.Cooldown;
        // The queen's body may be off-screen while commanding through her eye.
        _popup.PopupCursor(Loc.GetString(builders ? "cmu-swarm-builders-summoned" : "cmu-swarm-summoned", ("count", count)), ent);
        // CNCMU: using the action only opened the choice.
        foreach (var action in _actions.GetActions(ent))
        {
            if (_actions.GetEvent(action) is CMUSummonSwarmActionEvent)
                _actions.SetCooldown(action.AsNullable(), controller.Cooldown);
        }

        return true;
    }

    private bool CanCommandAt(EntityUid queen, EntityCoordinates coordinates)
    {
        if (!coordinates.IsValid(EntityManager) || !float.IsFinite(coordinates.X) || !float.IsFinite(coordinates.Y) ||
            !_zLevels.IsSameZNetwork(_transform.GetMapId(coordinates), Transform(queen).MapID))
            return false;

        if (_eye.IsInQueenEye(queen))
            return _eye.CanSeeTarget(queen, coordinates);

        return _interaction.InRangeUnobstructed(queen, coordinates, 14);
    }

    private void OnGuard(Entity<CMUQueenSwarmComponent> ent, ref CMUGuardSwarmActionEvent args)
    {
        if (args.Handled || !TryController(ent, out var hive, out var controller) || !CanCommandAt(ent, args.Target))
            return;

        PruneFlags(controller);
        if (controller.Flags.Count >= MaxFlags)
            return;
        controller.Marker = CreateFlag(hive, controller, CMUSwarmOrderKind.Guard, args.Target);
        controller.Anchor = controller.Marker;
        var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Guard };
        order.Flags.Add(controller.Marker.Value);
        foreach (var member in controller.Members)
        {
            if (!TerminatingOrDeleted(member) && _mobState.IsAlive(member) && !controller.Builders.Contains(member)) // CNCMU
                SetOrder(member, GetAgent(member, controller), order);
        }
        ResetOrder(controller);
        PruneFlags(controller);
        args.Handled = true;
    }

    private void OnFollow(Entity<CMUQueenSwarmComponent> ent, ref CMUFollowSwarmActionEvent args)
    {
        if (args.Handled || !TryController(ent, out _, out var controller) ||
            !HasComp<XenoComponent>(args.Target) || !HasComp<ActorComponent>(args.Target) ||
            !_mobState.IsAlive(args.Target) || !_hive.FromSameHive(ent.Owner, args.Target) ||
            !CanCommandAt(ent, Transform(args.Target).Coordinates))
            return;

        var commander = EnsureComp<CMUSwarmCommanderComponent>(ent);
        var selected = commander.Pending == CMUSwarmOrderKind.Follow ? commander.Selection : controller.Members;
        var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Follow, Follow = args.Target };
        foreach (var member in selected)
        {
            if (!TerminatingOrDeleted(member) && _mobState.IsAlive(member) &&
                _hive.FromSameHive(ent.Owner, member) && !HasComp<ActorComponent>(member) &&
                !controller.Builders.Contains(member)) // CNCMU
                SetOrder(member, GetAgent(member, controller), order);
        }
        commander.Pending = null;
        controller.NextThink = TimeSpan.Zero;
        args.Handled = true;
    }

    private void ResetOrder(CMUSwarmControllerComponent controller)
    {
        controller.Sightings.Clear();
        foreach (var member in controller.Members)
        {
            if (TerminatingOrDeleted(member))
                continue;
            var agent = GetAgent(member, controller);
            StopAgent(member, agent);
            agent.NextSense = TimeSpan.Zero;
        }
        controller.NextThink = TimeSpan.Zero;
        controller.Cursor = 0;
    }

    private void OnLesserInitComponents(Entity<CMUSwarmLesserComponent> ent, ref ComponentInit args)
    {
        RemComp<GhostRoleComponent>(ent);
        RemComp<GhostTakeoverAvailableComponent>(ent);
        RemComp<LarvaQueueableComponent>(ent);
        RemComp<RMCActiveInputMoverComponent>(ent);
    }

    private void OnLesserInit(Entity<CMUSwarmLesserComponent> ent, ref MapInitEvent args)
    {
        // Long-distance orders must not apply the playable lesser's off-weeds attrition.
        RemComp<DamageOffWeedsComponent>(ent);
        // Expendable AI losses must not flood hive chat with player death announcements.
        RemComp<XenoAnnounceDeathComponent>(ent);
        EnsureComp<ActiveNPCComponent>(ent);
    }

    private void OnLesserState(Entity<CMUSwarmLesserComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;
        if (TryComp<CMUSwarmAgentComponent>(ent, out var agent))
            CancelWork(ent, agent);
        RemComp<NPCMeleeCombatComponent>(ent);
        _steering.Unregister(ent);
        RemComp<ActiveNPCComponent>(ent);
    }

    private void OnControllerShutdown(Entity<CMUSwarmControllerComponent> ent, ref ComponentShutdown args)
    {
        foreach (var flag in ent.Comp.Flags)
            QueueDel(flag);
        ResetOrder(ent.Comp);
    }

    // A large hive continues its batch next frame; native movement/combat runs between decisions.
    private readonly List<EntityUid> _expiredSightings = new();

    public override void Update(float frameTime)
    {
        UpdateCommanders();
        UpdateBuilders(); // CNCMU
        var budget = 32;
        var sightBudget = 64;
        var query = EntityQueryEnumerator<CMUSwarmControllerComponent>();
        while (query.MoveNext(out var hive, out var controller))
        {
            if (budget == 0 || controller.NextThink > _timing.CurTime)
                continue;
            if (controller.Cursor == 0)
            {
                controller.Members.RemoveAll(uid => TerminatingOrDeleted(uid) || !_mobState.IsAlive(uid));
                controller.AssignedTargets.Clear();
                if (controller.NextMaintenance <= _timing.CurTime)
                {
                    PruneFlags(controller);
                    controller.NextMaintenance = _timing.CurTime + TimeSpan.FromSeconds(5);
                }
            }
            var count = controller.Members.Count;
            if (count == 0)
                continue;
            var end = Math.Min(count, controller.Cursor + budget);
            var sightings = controller.Sightings;
            _expiredSightings.Clear();
            foreach (var (target, seenUntil) in sightings)
            {
                if (controller.Passive || seenUntil <= _timing.CurTime || TerminatingOrDeleted(target) || !CanAttack(target, hive))
                    _expiredSightings.Add(target);
            }
            foreach (var target in _expiredSightings)
                sightings.Remove(target);

            // Shared sightings are bounded and require real LOS. Each observer senses at most once a second.
            for (var i = controller.Cursor; i < end && sightBudget > 0; i++)
            {
                var member = controller.Members[i];
                if (TerminatingOrDeleted(member) || !_mobState.IsAlive(member) || controller.Passive)
                    continue;
                var agent = GetAgent(member, controller);
                if (agent.NextSense > _timing.CurTime || agent.Aggression == CMUSwarmAggression.Passive)
                    continue;
                agent.NextSense = _timing.CurTime + TimeSpan.FromSeconds(1);
                var candidates = 0;
                var sight = SightRange(member, agent, controller.SightRange); // CNCMU
                // CNCMU: foreach (var hostile in _factions.GetNearbyHostiles(member, controller.SightRange))
                foreach (var hostile in NearbyEnemies(member, agent, sight))
                {
                    if (candidates++ == 8 || sightBudget-- <= 0)
                        break;
                    if (!CanAttack(hostile, hive) || !_interaction.InRangeUnobstructed(member, hostile, sight))
                        continue;
                    if (sightings.Count < 32 || sightings.ContainsKey(hostile))
                        sightings[hostile] = _timing.CurTime + controller.TargetMemory;
                }
            }

            for (var i = controller.Cursor; i < end; i++)
            {
                budget--;
                var member = controller.Members[i];
                if (TerminatingOrDeleted(member) || !_mobState.IsAlive(member) || HasComp<ActorComponent>(member))
                    continue;
                var agent = GetAgent(member, controller);
                var anchor = OrderAnchor(agent, controller.Anchor);
                if (anchor is not { } targetAnchor || TerminatingOrDeleted(targetAnchor) ||
                    agent.Order?.Kind == CMUSwarmOrderKind.Follow &&
                    (!_mobState.IsAlive(targetAnchor) || _hive.GetHive(targetAnchor)?.Owner != hive))
                {
                    SetOrder(member, agent, new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Idle });
                    agent.Home = Transform(member).Coordinates;
                    targetAnchor = agent.Home.Value.EntityId;
                }
                if (TryComp<CMUSwarmTraversalComponent>(member, out var traversal) && traversal.Crossing &&
                    TraverseToAnchor(member, targetAnchor))
                    continue;
                // CNCMU: builders of the AI hive run instead of fighting.
                if (agent.AvoidsCombat && TryFlee(member, agent, sightings))
                    continue;
                // CNCMU: moving would interrupt some attacks of the AI hive.
                if (IsHoldingStill(member))
                {
                    _steering.Unregister(member);
                    continue;
                }
                // CNCMU: badly hurt members of the AI hive heal first.
                if (TryRetreat(member, agent, sightings) || TryRecharge(member, agent, sightings))
                    continue;
                var enemy = controller.Passive || agent.AvoidsCombat || agent.Aggression == CMUSwarmAggression.Passive ? null :
                    SelectEnemy(member, sightings, controller.AssignedTargets, agent, targetAnchor, controller.LeashRange);
                if (enemy is { } hostile)
                {
                    Wake(member, agent);
                    SetSlow(member, agent, false);
                    CancelWork(member, agent);
                    if (traversal?.Route != null)
                        ClearTraversal(member, traversal);
                    var slot = controller.AssignedTargets.GetValueOrDefault(hostile);
                    controller.AssignedTargets[hostile] = slot + 1;
                    var target = BlockingBarricade(member, hostile) ?? hostile;
                    // CNCMU: ranged castes of the AI hive stay back.
                    if (target == hostile && TryKeepDistance(member, agent, hostile, sightings))
                        continue;
                    if (target != hostile && TryMeltBarricade(member, agent, target))
                        continue;
                    // CNCMU: the AI hive breaks what it cannot claw through to an enemy right behind it.
                    if (target == hostile && TryClearWayTo(member, agent, hostile, sightings))
                        continue;
                    var melee = EnsureComp<NPCMeleeCombatComponent>(member);
                    // CNCMU: the AI hive claws at who is in reach while it makes its way to another.
                    agent.ClawsInPassing = false;
                    melee.Target = ClawTarget(member, agent, target, sightings);
                    melee.ExternalSteering = true;
                    melee.WideSwings = agent.AttacksAllHumans; // CNCMU
                    if (target != hostile)
                        MoveTo(member, new EntityCoordinates(target, Vector2.Zero), 0.6f);
                    else
                        ApproachPrey(member, target, slot);
                    continue;
                }
                // CNCMU: moving would interrupt defusing the bomb or stopping a printer.
                if (IsUsingObject(member, agent))
                {
                    _steering.Unregister(member);
                    continue;
                }
                // CNCMU: the AI hive melts what it passes, and breaks sentries and mounted guns.
                if (TryAnswerCall(member, agent) || TryBreach(member, agent) || TrySmash(member, agent) || TryMeltNearby(member, agent, targetAnchor) || TryAttackWeapon(member, agent, controller))
                    continue;
                ThinkOrder(member, agent, targetAnchor, controller, i);
            }
            controller.Cursor = end;
            if (end >= count)
            {
                controller.Cursor = 0;
                var interval = controller.ThinkInterval;
                // Refresh occupied melee slots as prey moves. Keep idle work and sight scans sparse.
                if (controller.AssignedTargets.Count > 0 && interval > TimeSpan.FromMilliseconds(150))
                    interval = TimeSpan.FromMilliseconds(150);
                controller.NextThink = _timing.CurTime + interval;
            }
        }
    }

    public static void ConfigureSteering(NPCSteeringComponent steering, bool group = false)
    {
        // These lessers inherit climbing and prying, but have no HTN blackboard
        // from which the general steering system could infer those capabilities.
        steering.Flags = PathFlags.Climbing | PathFlags.Prying | PathFlags.Interact;
        if (group)
            steering.Flags |= PathFlags.PreferSharedDoors;
        // Keep planning around nearby obstacles until within the arrival radius.
        // The normal 1.5-tile shortcut can strand a lesser on the other side of a corner.
        steering.RepathRange = 0.2f;
    }

    private bool CanAttack(EntityUid target, EntityUid hive)
    {
        return _mobState.IsAlive(target) && !_hive.IsAllyOfHive(target, hive)
               && !HasComp<DevouredComponent>(target) && !IsProtectedCapture(target);
    }

    private bool IsProtectedCapture(EntityUid target)
    {
        return HasComp<XenoNestedComponent>(target) || HasComp<VictimInfectedComponent>(target)
               || TryComp<InfectableComponent>(target, out var infectable) && infectable.BeingInfected;
    }

    private bool Within(EntityUid origin, EntityUid target, float range)
    {
        return Transform(origin).Coordinates.TryDistance(EntityManager, _transform, Transform(target).Coordinates, out var distance) && distance <= range;
    }
}
