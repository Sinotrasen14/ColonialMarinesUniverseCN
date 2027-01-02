using System.Linq;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Lets the queen summon builders instead of lessers. They wall in the hive core and plant weeds around it on
///     their own, like those of the AI hive, run from enemies and take no orders.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private DialogSystem _dialog = default!;

    private static readonly EntProtoId QueenBuilder = "CMUSwarmBuilder";

    private const int QueenBuilderBlocks = 1000;
    private const int QueenBuilderTraps = 500;
    private const int QueenBuilderNodes = 500;

    /// <summary>Most nodes one builder looks at besides the core. Looking at all would take too long in a large hive.</summary>
    private const int QueenBuilderNearby = 40;

    /// <summary>Weed nodes of players this far from the core count as ground to grow on from.</summary>
    private const float QueenBuilderRange = 25;

    /// <summary>How often each of them gets its turn. They take turns, so that not all look for work in the same tick.</summary>
    private static readonly TimeSpan QueenBuilderInterval = TimeSpan.FromSeconds(3);

    private void InitializeBuilders()
    {
        SubscribeLocalEvent<CMUQueenSwarmComponent, CMUSwarmSummonChosenEvent>(OnSummonChosen);
    }

    private void AskWhatToSummon(EntityUid queen, CMUSwarmControllerComponent controller)
    {
        _dialog.OpenOptions(queen, Loc.GetString("cmu-swarm-choose-title"),
        [
            new DialogOption(Loc.GetString("cmu-swarm-choose-lessers", ("count", LivingLessers(controller)),
                ("limit", CMUQueenSwarmComponent.MaxLivingMembers)), new CMUSwarmSummonChosenEvent(false)),
            new DialogOption(Loc.GetString("cmu-swarm-choose-builders", ("count", LivingBuilders(controller)),
                ("limit", CMUQueenSwarmComponent.MaxLivingBuilders)), new CMUSwarmSummonChosenEvent(true)),
        ], Loc.GetString("cmu-swarm-choose-message", ("count", controller.SpawnCount)));
    }

    private void OnSummonChosen(Entity<CMUQueenSwarmComponent> ent, ref CMUSwarmSummonChosenEvent args)
    {
        TrySummon(ent, args.Builders);
    }

    private int LivingBuilders(CMUSwarmControllerComponent controller)
    {
        controller.Builders.RemoveAll(member => TerminatingOrDeleted(member) || !_mobState.IsAlive(member));
        return controller.Builders.Count;
    }

    private int LivingLessers(CMUSwarmControllerComponent controller)
    {
        controller.Members.RemoveAll(member => TerminatingOrDeleted(member) || !_mobState.IsAlive(member));
        return controller.Members.Count(member => !controller.Builders.Contains(member));
    }

    private void SpawnBuilders(EntityUid hive, EntityUid core, CMUSwarmControllerComponent controller, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (SpawnMember(hive, core, QueenBuilder) is not { } builder)
                return;

            AttackAllHumans(builder);
            AvoidCombat(builder, true);
            SetMelting(builder, CMUMeltTargets.Climbed | CMUMeltTargets.Blocking);
            controller.Builders.Add(builder);
        }
    }

    private void UpdateBuilders()
    {
        var query = EntityQueryEnumerator<CMUSwarmControllerComponent, HiveComponent>();
        while (query.MoveNext(out var hive, out var controller, out var hiveComp))
        {
            if (controller.Builders.Count == 0 || controller.NextBuild > _timing.CurTime)
                continue;

            var count = LivingBuilders(controller);
            controller.NextBuild = _timing.CurTime + QueenBuilderInterval / Math.Max(1, count);
            // Without a core they wait for the next one.
            if (count == 0 || _hive.GetHiveCore((hive, hiveComp)) is not { } core || TerminatingOrDeleted(core))
                continue;

            controller.BuilderTurn = (controller.BuilderTurn + 1) % count;
            OrderBuilder(hive, core, controller, controller.Builders[controller.BuilderTurn]);
        }
    }

    private void OrderBuilder(EntityUid hive, EntityUid core, CMUSwarmControllerComponent controller, EntityUid member)
    {
        if (controller.BuilderCore != core)
        {
            controller.BuilderCore = core;
            controller.BuilderHome = null;
        }

        controller.BuilderNodes.RemoveAll(node => TerminatingOrDeleted(node));
        var anchors = new List<EntityUid> { core };
        anchors.AddRange(Nearest(member, controller.BuilderNodes));

        // Players leave through these.
        var keepClear = new List<EntityUid>();
        var tunnels = EntityQueryEnumerator<XenoTunnelComponent>();
        while (tunnels.MoveNext(out var tunnel, out _))
            keepClear.Add(tunnel);

        var result = Build(hive, member, anchors, keepClear, controller.Buildings, QueenBuilderBlocks, QueenBuilderTraps);
        if (result == CMUBuildResult.Busy)
            return;

        if (result == CMUBuildResult.Idle && controller.BuilderNodes.Count < QueenBuilderNodes &&
            Expand(hive, member, Ground(hive, core, controller), new List<EntityUid>(), controller.Buildings, out var planted))
        {
            if (planted is { } node)
                controller.BuilderNodes.Add(node);
            return;
        }

        // Nothing to build or to pay with. Plasma comes back on weeds.
        if (OnOwnWeeds(member))
        {
            HoldStill(member, QueenBuilderInterval * 2);
            return;
        }

        var home = controller.BuilderHome;
        if (home == null || !IsValidHunt(home))
            controller.BuilderHome = home = HuntObject(hive, core);
        if (home != null)
            GiveHunt(member, home);
    }

    private IEnumerable<EntityUid> Nearest(EntityUid member, List<EntityUid> nodes)
    {
        if (nodes.Count <= QueenBuilderNearby)
            return nodes;

        var from = _transform.GetMapCoordinates(member);
        return nodes.OrderBy(node => _transform.GetMapCoordinates(node) is var at && at.MapId == from.MapId
            ? (at.Position - from.Position).LengthSquared()
            : float.MaxValue).Take(QueenBuilderNearby);
    }

    /// <summary>
    ///     The core first, then nodes of the builders and those that players planted near the core. Only some of them,
    ///     others each time, when there are many.
    /// </summary>
    private List<EntityUid> Ground(EntityUid hive, EntityUid core, CMUSwarmControllerComponent controller)
    {
        if (controller.BuilderGround.Count > 0 && controller.BuilderGround[0] == core && controller.NextGround > _timing.CurTime)
            return controller.BuilderGround;

        controller.NextGround = _timing.CurTime + QueenBuilderInterval;
        var nodes = new HashSet<EntityUid>(controller.BuilderNodes);
        _nearbyWeeds.Clear();
        _lookup.GetEntitiesInRange(Transform(core).Coordinates, QueenBuilderRange, _nearbyWeeds);
        foreach (var weeds in _nearbyWeeds)
        {
            if (weeds.Comp.IsSource && !TerminatingOrDeleted(weeds) && _hive.GetHive(weeds.Owner)?.Owner == hive)
                nodes.Add(weeds);
        }

        nodes.Remove(core);
        var some = nodes.ToList();
        _random.Shuffle(some);
        controller.BuilderGround.Clear();
        controller.BuilderGround.Add(core);
        controller.BuilderGround.AddRange(some.Take(QueenBuilderNearby));
        return controller.BuilderGround;
    }
}
