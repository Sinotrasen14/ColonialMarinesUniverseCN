using System.Linq;
using Content.Server.CMU14.XenoMutations;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Eye;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared._RMC14.Xenonids.Strain;
using Content.Shared.Actions;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     TGMC's hive upgrades for Nuclear War: the queen, drones and hivelords buy structures with royal resin and
///     place them where they stand, or under the queen's eye.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private SharedXenoConstructionSystem _construction = default!;
    [Dependency] private SharedXenoPheromonesSystem _pheromones = default!;
    [Dependency] private CMUQueenSwarmSystem _swarm = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _protos = default!;

    private const string BuildAction = "CMUActionHiveBuild";
    /// <summary>Castes besides the hive's ruler that may build, strains included.</summary>
    private static readonly HashSet<string> BuilderCastes = ["CMXenoDrone", "CMXenoHivelord"];
    private List<(EntityPrototype Prototype, CMUHiveBuildingComponent Building)>? _buildings;

    private void InitializeBuildings()
    {
        SubscribeLocalEvent<CMUHiveBuilderComponent, CMUHiveBuildActionEvent>(OnBuildAction);
        SubscribeLocalEvent<CMUHiveBuilderComponent, CMUHiveBuildChosenEvent>(OnBuildChosen);
        SubscribeLocalEvent<CMUHivePheromoneTowerComponent, InteractHandEvent>(OnPheromoneTowerInteract);
        SubscribeLocalEvent<XenoComponent, CMUHivePheromoneChosenEvent>(OnPheromoneChosen);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _buildings = null);
    }

    private List<(EntityPrototype Prototype, CMUHiveBuildingComponent Building)> Buildings()
    {
        return _buildings ??= _protos.EnumeratePrototypes<EntityPrototype>()
            .Where(proto => !proto.Abstract)
            .Select(proto => (proto, building: proto.TryGetComponent(out CMUHiveBuildingComponent? b, EntityManager.ComponentFactory) ? b : null))
            .Where(pair => pair.building != null)
            .Select(pair => (pair.proto, pair.building!))
            .OrderByDescending(pair => pair.Item2.Cost)
            .ToList();
    }

    /// <summary>Gives the hive's queen, drones and hivelords the build action. Runs once a second.</summary>
    private void UpdateBuildings()
    {
        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out _, out var member))
        {
            if (member.Hive != _distress.TheHive || HasComp<CMUHiveBuilderComponent>(uid) ||
                !HasComp<ManageHiveComponent>(uid) && !IsBuilderCaste(uid))
                continue;

            var builder = EnsureComp<CMUHiveBuilderComponent>(uid);
            builder.Action = _actions.AddAction(uid, BuildAction);
        }

        var spawners = EntityQueryEnumerator<CMUHiveSpawnerComponent, HiveMemberComponent>();
        while (spawners.MoveNext(out var uid, out var spawner, out var member))
        {
            if (Timing.CurTime < spawner.NextSpawn || member.Hive is not { } hive)
                continue;

            var first = spawner.NextSpawn == TimeSpan.Zero;
            spawner.NextSpawn = Timing.CurTime + spawner.Interval;
            if (!first)
                SpawnerWave((uid, spawner), hive);
        }
    }

    /// <summary>
    ///     Tops the spawner back up towards its tier caps, at most <see cref="CMUHiveSpawnerComponent.PerWave"/>
    ///     xenos, taking turns between the tiers and starting with the one furthest below its cap.
    /// </summary>
    private void SpawnerWave(Entity<CMUHiveSpawnerComponent> spawner, EntityUid hive)
    {
        var comp = spawner.Comp;
        comp.TierOneAlive.RemoveAll(IsGone);
        comp.TierTwoAlive.RemoveAll(IsGone);

        for (var added = 0; added < comp.PerWave; added++)
        {
            var oneShort = comp.TierOne.Count == 0 ? 0 : comp.TierOneMax - comp.TierOneAlive.Count;
            var twoShort = comp.TierTwo.Count == 0 ? 0 : comp.TierTwoMax - comp.TierTwoAlive.Count;
            if (oneShort <= 0 && twoShort <= 0)
                return;

            var tierOne = oneShort > twoShort || oneShort == twoShort && comp.TierOneAlive.Count <= comp.TierTwoAlive.Count;
            var castes = tierOne ? comp.TierOne : comp.TierTwo;
            if (_swarm.SpawnMember(hive, spawner, RobustRandom.Pick(castes)) is not { } xeno)
                return;

            (tierOne ? comp.TierOneAlive : comp.TierTwoAlive).Add(xeno);
        }
    }

    /// <summary>Dead or deleted; a critical xeno still holds its place.</summary>
    private bool IsGone(EntityUid xeno) =>
        TerminatingOrDeleted(xeno) || TryComp(xeno, out MobStateComponent? state) && state.CurrentState == MobState.Dead;

    private bool IsBuilderCaste(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype?.ID is { } caste && BuilderCastes.Contains(caste))
            return true;

        return TryComp(uid, out XenoStrainComponent? strain) && strain.BaseCaste is { } baseCaste &&
               BuilderCastes.Contains(baseCaste.Id);
    }

    private int HiveSilos(EntityUid hive)
    {
        var silos = 0;
        var query = EntityQueryEnumerator<CMUHiveSiloComponent, HiveMemberComponent>();
        while (query.MoveNext(out _, out _, out var member))
        {
            if (member.Hive == hive)
                silos++;
        }

        return silos;
    }

    private void OnBuildAction(Entity<CMUHiveBuilderComponent> ent, ref CMUHiveBuildActionEvent args)
    {
        if (args.Handled || Active() == null || _hive.GetHive(ent.Owner) is not { } hive)
            return;

        args.Handled = true;
        // The mutation tower only feeds biomass, so it would be a waste of resin without it or without income.
        var biomass = GameTicker.IsGameRuleActive<CMUXenoMutationsRuleComponent>();
        var options = Buildings()
            .Where(b => !b.Prototype.TryGetComponent(out CMUMutationTowerComponent? tower, EntityManager.ComponentFactory) ||
                        biomass && tower.Income > 0)
            .Select(b => new DialogOption(
                Loc.GetString("cmu-nw-build-option", ("name", b.Prototype.Name), ("cost", b.Building.Cost)),
                new CMUHiveBuildChosenEvent(b.Prototype.ID),
                tooltip: b.Prototype.Description))
            .ToList();
        var resin = _boons.EnsureBoons(hive).Comp.RoyalResin;
        _dialog.OpenOptions(ent, Loc.GetString("cmu-nw-build-title"), options,
            Loc.GetString("cmu-nw-build-message", ("current", resin)));
    }

    private void OnBuildChosen(Entity<CMUHiveBuilderComponent> ent, ref CMUHiveBuildChosenEvent args)
    {
        if (Active() == null || _hive.GetHive(ent.Owner) is not { } hive ||
            !_protos.TryIndex(args.Building, out var proto) ||
            !proto.TryGetComponent(out CMUHiveBuildingComponent? building, EntityManager.ComponentFactory))
            return;

        if (AtBuildLimit(hive, proto.ID, building.MaxPerHive))
        {
            _popup.PopupCursor(Loc.GetString("cmu-nw-build-limit", ("name", proto.Name), ("max", building.MaxPerHive)),
                ent, PopupType.MediumCaution);
            return;
        }

        var resin = _boons.EnsureBoons(hive).Comp.RoyalResin;
        if (resin < building.Cost)
        {
            _popup.PopupCursor(Loc.GetString("cmu-nw-build-too-poor", ("cost", building.Cost), ("current", resin)),
                ent, PopupType.MediumCaution);
            return;
        }

        var site = BuildSite(ent.Owner).SnapToGrid(EntityManager);
        if (!_construction.CanPlaceXenoStructure(ent.Owner, site, out var reason))
        {
            _popup.PopupCursor(Loc.GetString(reason), ent, PopupType.MediumCaution);
            return;
        }

        if (TooClose(site, building))
        {
            _popup.PopupCursor(Loc.GetString("cmu-nw-build-too-close", ("tiles", building.Spacing)), ent,
                PopupType.MediumCaution);
            return;
        }

        _boons.CMUAddRoyalResin(hive, -building.Cost);
        var uid = Spawn(args.Building, site);
        _hive.SetHive(uid, hive);
        // Pheromones only reach the hive once the emitter belongs to it.
        if (TryComp(uid, out XenoPheromonesObjectComponent? pheromones))
            SetTowerPheromones((uid, pheromones), pheromones.Pheromones);

        _popup.PopupCursor(Loc.GetString("cmu-nw-build-done", ("name", proto.Name)), ent, PopupType.Medium);
    }

    private EntityCoordinates BuildSite(EntityUid queen)
    {
        return TryComp(queen, out QueenEyeActionComponent? eye) && eye.Eye is { } watcher && !TerminatingOrDeleted(watcher)
            ? Transform(watcher).Coordinates
            : Transform(queen).Coordinates;
    }

    /// <summary>Whether the hive already has as many of this building as it may keep. Destroyed ones free their place.</summary>
    public bool AtBuildLimit(EntityUid hive, string building, int max)
    {
        if (max <= 0)
            return false;

        var count = 0;
        var query = EntityQueryEnumerator<CMUHiveBuildingComponent, HiveMemberComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var member, out var meta))
        {
            if (member.Hive == hive && meta.EntityPrototype?.ID == building && !TerminatingOrDeleted(uid))
                count++;
        }

        return count >= max;
    }

    private bool TooClose(EntityCoordinates site, CMUHiveBuildingComponent building)
    {
        if (building.SpacingGroup == null || building.Spacing <= 0)
            return false;

        var nearby = new HashSet<Entity<CMUHiveBuildingComponent>>();
        _lookup.GetEntitiesInRange(_xforms.ToMapCoordinates(site), building.Spacing, nearby);
        return nearby.Any(other => other.Comp.SpacingGroup == building.SpacingGroup);
    }

    private void OnPheromoneTowerInteract(Entity<CMUHivePheromoneTowerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !HasComp<XenoComponent>(args.User) || !_hive.FromSameHive(ent.Owner, args.User))
            return;

        args.Handled = true;
        var tower = GetNetEntity(ent);
        var options = Enum.GetValues<XenoPheromones>()
            .Select(type => new DialogOption(Loc.GetString("cmu-nw-pheromone-" + type),
                new CMUHivePheromoneChosenEvent(tower, type)))
            .ToList();
        _dialog.OpenOptions(args.User, Loc.GetString("cmu-nw-pheromone-title"), options);
    }

    private void OnPheromoneChosen(Entity<XenoComponent> ent, ref CMUHivePheromoneChosenEvent args)
    {
        if (!TryGetEntity(args.Tower, out var tower) ||
            !TryComp(tower, out XenoPheromonesObjectComponent? pheromones) ||
            !_hive.FromSameHive(tower.Value, ent.Owner) ||
            !_xforms.InRange(Transform(tower.Value).Coordinates, Transform(ent).Coordinates, 2f))
            return;

        SetTowerPheromones((tower.Value, pheromones), args.Pheromones);
        _popup.PopupEntity(Loc.GetString("cmu-nw-pheromone-" + args.Pheromones), tower.Value, ent);
    }

    private void SetTowerPheromones(Entity<XenoPheromonesObjectComponent> tower, XenoPheromones type)
    {
        _pheromones.CMUSetObjectPheromones(tower, type);
        _appearance.SetData(tower, CMUHivePheromoneTowerVisuals.Pheromones, type);
    }
}
