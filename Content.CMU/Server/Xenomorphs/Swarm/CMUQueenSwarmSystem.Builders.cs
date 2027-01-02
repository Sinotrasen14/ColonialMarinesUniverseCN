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

    /// <summary>Fewer than in the AI hive, as players build here too.</summary>
    private const int QueenBuilderBlocks = 500;
    private const int QueenBuilderTraps = 60;
    private const int QueenBuilderNodes = 20;

    /// <summary>Weed nodes of players this far from the core count as ground to grow on from.</summary>
    private const float QueenBuilderRange = 25;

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

            controller.NextBuild = _timing.CurTime + QueenBuilderInterval;
            // Without a core they wait for the next one.
            if (LivingBuilders(controller) == 0 || _hive.GetHiveCore((hive, hiveComp)) is not { } core ||
                TerminatingOrDeleted(core))
                continue;

            OrderBuilders(hive, core, controller);
        }
    }

    private void OrderBuilders(EntityUid hive, EntityUid core, CMUSwarmControllerComponent controller)
    {
        if (controller.BuilderCore != core)
        {
            controller.BuilderCore = core;
            controller.BuilderHome = null;
        }

        controller.BuilderNodes.RemoveAll(node => TerminatingOrDeleted(node));
        var anchors = new List<EntityUid> { core };
        anchors.AddRange(controller.BuilderNodes);

        // Players leave through these.
        var keepClear = new List<EntityUid>();
        var tunnels = EntityQueryEnumerator<XenoTunnelComponent>();
        while (tunnels.MoveNext(out var tunnel, out _))
            keepClear.Add(tunnel);

        List<EntityUid>? ground = null;
        foreach (var member in controller.Builders)
        {
            var result = Build(hive, member, anchors, keepClear, controller.Buildings, QueenBuilderBlocks, QueenBuilderTraps);
            if (result == CMUBuildResult.Busy)
                continue;

            if (result == CMUBuildResult.Idle && controller.BuilderNodes.Count < QueenBuilderNodes &&
                Expand(hive, member, ground ??= Ground(hive, core, anchors), new List<EntityUid>(), controller.Buildings, out var planted))
            {
                if (planted is { } node)
                    controller.BuilderNodes.Add(node);
                continue;
            }

            // Nothing to build or to pay with. Plasma comes back on weeds.
            if (OnOwnWeeds(member))
            {
                HoldStill(member, QueenBuilderInterval * 2);
                continue;
            }

            if (controller.BuilderHome is not { } home || !IsValidHunt(home))
                controller.BuilderHome = home = HuntObject(hive, core);
            if (home != null)
                GiveHunt(member, home);
        }
    }

    /// <summary>The core, the nodes of the builders, and those that players planted near the core.</summary>
    private List<EntityUid> Ground(EntityUid hive, EntityUid core, List<EntityUid> anchors)
    {
        var ground = new List<EntityUid>(anchors);
        _nearbyWeeds.Clear();
        _lookup.GetEntitiesInRange(Transform(core).Coordinates, QueenBuilderRange, _nearbyWeeds);
        foreach (var weeds in _nearbyWeeds)
        {
            if (weeds.Comp.IsSource && !TerminatingOrDeleted(weeds) && !ground.Contains(weeds) &&
                _hive.GetHive(weeds.Owner)?.Owner == hive)
                ground.Add(weeds);
        }

        return ground;
    }
}
