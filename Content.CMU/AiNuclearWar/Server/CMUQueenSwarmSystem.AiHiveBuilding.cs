using System.Linq;
using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.ResinWhisper;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.CMU14.Xenomorphs.Swarm;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Xenomorphs.Swarm;

/// <summary>
///     Builds resin around the AI hive's core and weed nodes. Humans may be walled out, xenos never:
///     where a wall would cut off a way of theirs, a resin door goes up instead.
/// </summary>
public sealed partial class CMUQueenSwarmSystem
{
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly EntProtoId ResinWall = "WallXenoResin";
    private static readonly EntProtoId ResinDoor = "DoorXenoResin";
    private static readonly EntProtoId ResinSticky = "XenoStickyResin";
    private static readonly EntProtoId ResinSpikes = "XenoResinSpikes";
    private static readonly Vector2i[] TileSides = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    /// <summary>Tiles from the core to the wall around it. Its weeds reach 7.</summary>
    public const int CoreWallRadius = 5;

    /// <summary>Tiles from a weed node to the wall before it, and how far that wall goes to each side.</summary>
    private const int NodeWallDistance = 2;
    private const int NodeWallReach = 3;

    /// <summary>How far from a node narrow ways are closed, which is as far as its weeds reach.</summary>
    private const int NodeReach = 4;

    /// <summary>Every so many tiles of a wall are a door, so xenos need not queue at one.</summary>
    private const int DoorSpacing = 4;

    /// <summary>Tiles kept free around objectives and stairs.</summary>
    private const int BuildClearance = 2;

    /// <summary>Tiles between weed nodes that builders plant. Weeds reach 4 to each side.</summary>
    private const int ExpandSpacing = 7;

    /// <summary>Tiles a worse place may be chosen by, so that hives do not all grow alike.</summary>
    private const float PlotJitter = 8;

    /// <summary>Share of its plasma a builder regains per second for each time it is faster than usual.</summary>
    private const float BuilderPlasmaRegen = 0.01f;

    private static readonly Vector2i[] Directions =
        [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1)];

    /// <summary>Most tiles looked at for one builder at a time.</summary>
    private const int MaxTileChecks = 40;

    private static readonly TimeSpan BuildRest = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PlantRetry = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan WeedGrowTime = TimeSpan.FromSeconds(30);

    /// <summary>On top of half a second for each tile of the way.</summary>
    private static readonly TimeSpan BuildWalkTime = TimeSpan.FromSeconds(25);

    private readonly HashSet<(EntityUid Grid, Vector2i Tile)> _reservedTiles = new();

    /// <summary>Goes on with what a member builds, or gives it the next thing to build.</summary>
    /// <param name="anchors">The core first, then the weed nodes.</param>
    /// <param name="coreRadius">Tiles from the core to the wall around it. Traps go one further, so weeds must reach that.</param>
    /// <param name="around">What to wall in when that is not the first anchor. Then all anchors are nodes.</param>
    public CMUBuildResult Build(EntityUid hive, EntityUid member, List<EntityUid> anchors, List<EntityUid> keepClear,
        CMUHiveBuildings buildings, int maxBlocks, int maxTraps, int coreRadius = CoreWallRadius,
        MapCoordinates? around = null)
    {
        if (!TryComp(member, out XenoConstructionComponent? construction))
            return CMUBuildResult.Waiting;

        var builder = EnsureComp<CMUSwarmBuilderComponent>(member);
        // Enemies come first. Fighting them has cancelled its work.
        if (anchors.Count > 0)
            builder.Base = anchors[0];
        if (HasComp<NPCMeleeCombatComponent>(member) || IsFleeing(member))
            return CMUBuildResult.Busy;

        ReserveTiles(member);
        if (builder.Busy && GoOnBuilding((member, construction), builder, hive, buildings))
            return CMUBuildResult.Busy;

        if (_timing.CurTime < builder.RestUntil)
            return CMUBuildResult.Waiting;

        buildings.Blocks.RemoveAll(uid => TerminatingOrDeleted(uid));
        buildings.Traps.RemoveAll(uid => TerminatingOrDeleted(uid));
        return FindWork((member, construction), builder, hive, anchors, keepClear, buildings,
            buildings.Blocks.Count < maxBlocks, buildings.Traps.Count < maxTraps, coreRadius, around);
    }

    /// <summary>Makes a member build so many times as fast as usual.</summary>
    public void SetBuildSpeed(EntityUid member, float speed)
    {
        var builder = EnsureComp<CMUSwarmBuilderComponent>(member);
        if (builder.Speed.Equals(speed))
            return;

        builder.Speed = speed;
        _construction.SetSwarmBuildSpeed(member, speed);
    }

    private void RegenBuilderPlasma(EntityUid member)
    {
        // This runs with the abilities, twice a second.
        if (TryComp(member, out CMUSwarmBuilderComponent? builder) && builder.Speed > 1 && OnOwnWeeds(member) &&
            TryComp(member, out XenoPlasmaComponent? plasma))
            _plasma.RegenPlasma((member, plasma), plasma.MaxPlasma * BuilderPlasmaRegen * (builder.Speed - 1) / 2);
    }

    /// <summary>Whether a member has a piece of building work to finish.</summary>
    public bool IsBuilding(EntityUid member) =>
        TryComp(member, out CMUSwarmBuilderComponent? builder) && (builder.Busy || builder.Planting);

    /// <summary>Whether it is secreting right now, which moving would interrupt.</summary>
    private bool IsSecreting(EntityUid member) =>
        TryComp(member, out CMUSwarmBuilderComponent? builder) && builder.Busy && builder.Working && WorkRunning(member);

    /// <summary>Whether xenos could still get everywhere if this tile became a wall.</summary>
    public bool CanWall(EntityUid hive, Entity<MapGridComponent> grid, Vector2i tile) =>
        CMUWallSafety.KeepsWaysOpen(tile, other => BuildTile(hive, grid, other));

    private bool GoOnBuilding(Entity<XenoConstructionComponent> member, CMUSwarmBuilderComponent builder, EntityUid hive,
        CMUHiveBuildings buildings)
    {
        if (!TryComp(builder.Grid, out MapGridComponent? gridComp))
        {
            builder.Busy = false;
            return false;
        }

        var grid = new Entity<MapGridComponent>(builder.Grid, gridComp);
        if (builder.Working)
        {
            if (WorkRunning(member))
                return true;

            builder.Busy = false;
            if (FindConstruct(grid, builder.Tile) is not { } built)
            {
                buildings.Postpone((grid, builder.Tile), _timing.CurTime);
                builder.RestUntil = _timing.CurTime + BuildRest / Math.Max(1, builder.Speed);
                return false;
            }

            if (builder.Block == CMUHiveBlock.Wall && !CanWall(hive, grid, builder.Tile))
            {
                // Something else closed the way around it in the meantime.
                QueueDel(built);
                buildings.Postpone((grid, builder.Tile), _timing.CurTime);
                return false;
            }

            (IsBarrier(builder.Block) ? buildings.Blocks : buildings.Traps).Add(built);
            buildings.Built((grid, builder.Tile));
            return false;
        }

        var tile = _map.GridTileToLocal(grid, gridComp, builder.Tile);
        if (Reached(member, _map.GridTileToLocal(grid, gridComp, builder.Stand), 0.7f))
        {
            _steering.Unregister(member);
            // Things have moved since it set out.
            if (builder.Block == CMUHiveBlock.Wall && !CanWall(hive, grid, builder.Tile))
                builder.Block = CMUHiveBlock.Door;

            if (_construction.GetBuildableVariant(member, Structure(builder.Block)) is { } choice &&
                _construction.TryChooseSwarmStructure(member, choice) && _construction.TryStartSecrete(member, choice, tile))
            {
                builder.Working = true;
                return true;
            }
        }
        else if (_timing.CurTime < builder.Deadline)
        {
            return true;
        }

        builder.Busy = false;
        buildings.Postpone((grid, builder.Tile), _timing.CurTime);
        return false;
    }

    private CMUBuildResult FindWork(Entity<XenoConstructionComponent> member, CMUSwarmBuilderComponent builder, EntityUid hive,
        List<EntityUid> anchors, List<EntityUid> keepClear, CMUHiveBuildings buildings, bool blocks, bool traps, int coreRadius,
        MapCoordinates? around)
    {
        if (!blocks && !traps)
            builder.Planting = false;
        if (!blocks && !traps || anchors.Count == 0 || !TryComp(hive, out CMUSwarmControllerComponent? controller))
            return CMUBuildResult.Waiting;

        RefreshStairRoutes();
        var checks = 0;
        var from = _transform.GetMapCoordinates(member).Position;
        // Narrow ways come before anything else, then the wall around what they protect.
        var sites = anchors.ConvertAll(anchor => (Anchor: anchor, Narrow: true, Ring: false));
        if (around != null)
            sites.Add((anchors[0], false, true));
        sites.AddRange(anchors.ConvertAll(anchor => (anchor, false, false)));
        foreach (var (anchor, narrow, ring) in sites)
        {
            if (TerminatingOrDeleted(anchor) || Transform(anchor) is not { GridUid: { } gridUid } xform ||
                !TryComp(gridUid, out MapGridComponent? gridComp))
                continue;

            var grid = new Entity<MapGridComponent>(gridUid, gridComp);
            var center = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
            var isCore = around == null && anchor == anchors[0];
            var plan = PlanNarrow(hive, grid, anchor, center, isCore ? coreRadius : NodeReach, buildings).ToList();
            if (ring && around is { } middle)
            {
                if (middle.MapId != xform.MapID)
                    continue;

                plan = PlanCore(_map.CoordinatesToTile(gridUid, gridComp, _transform.ToCoordinates(gridUid, middle)), coreRadius);
            }
            else if (!narrow)
            {
                // Where a node has narrow ways, a wall in the open is of no use.
                if (plan.Count > 0 && !isCore)
                    continue;

                plan = isCore
                    ? PlanCore(center, coreRadius)
                    : PlanNode(center, _transform.GetMapCoordinates(anchor).Position -
                                       (around ?? _transform.GetMapCoordinates(anchors[0])).Position);
            }

            plan.RemoveAll(Skipped);
            plan.Sort((a, b) => Distance(a.Tile).CompareTo(Distance(b.Tile)));
            float Distance(Vector2i tile) =>
                (_transform.ToMapCoordinates(_map.GridTileToLocal(grid, grid.Comp, tile)).Position - from).LengthSquared();
            // Built already, tried lately, or not on weeds, which may still be growing.
            bool Skipped((Vector2i Tile, CMUHiveBlock Block) plot) =>
                !(IsBarrier(plot.Block) ? blocks : traps) || _reservedTiles.Contains((gridUid, plot.Tile)) ||
                buildings.Retry.TryGetValue((gridUid, plot.Tile), out var retry) && retry > _timing.CurTime ||
                !_weeds.IsOnWeeds(grid, _map.GridTileToLocal(gridUid, gridComp, plot.Tile)) ||
                FindConstruct(grid, plot.Tile) != null ||
                IsDangerous(builder, _transform.ToMapCoordinates(_map.GridTileToLocal(gridUid, gridComp, plot.Tile)));

            foreach (var (tile, planned) in plan)
            {
                // One that is on its way to new ground goes on meanwhile.
                if (++checks > MaxTileChecks)
                    return builder.Planting ? CMUBuildResult.Idle : CMUBuildResult.Waiting;

                if (!IsBuildSite(hive, grid, tile, keepClear) || FindStand(hive, grid, tile, from) is not { } stand)
                {
                    buildings.Postpone((gridUid, tile), _timing.CurTime);
                    continue;
                }

                var block = planned;
                if (block == CMUHiveBlock.Wall && !CanWall(hive, grid, tile))
                    block = CMUHiveBlock.Door;
                else if (block == CMUHiveBlock.Spikes && !_construction.CanPlaceLimitedXenoStructure(member.Owner, ResinSpikes))
                    block = CMUHiveBlock.Sticky;

                // Its turn comes once a wall stands beside it.
                if (block == CMUHiveBlock.Door && !IsSupported(grid, tile) ||
                    _construction.GetBuildableVariant(member, Structure(block)) is not { } choice)
                {
                    // Left in the plan, these would use up the checks above and the builders would never move on.
                    buildings.Postpone((gridUid, tile), _timing.CurTime);
                    continue;
                }

                if (TryComp(member, out XenoPlasmaComponent? plasma) &&
                    !_plasma.HasPlasma((member.Owner, plasma), _construction.GetStructurePlasmaCost(choice) ?? FixedPoint2.Zero))
                {
                    builder.RestUntil = _timing.CurTime + BuildRest / Math.Max(1, builder.Speed);
                    builder.Planting = false;
                    return CMUBuildResult.Waiting;
                }

                builder.Planting = false;
                builder.Busy = true;
                builder.Working = false;
                builder.Grid = gridUid;
                builder.Tile = tile;
                builder.Stand = stand;
                builder.Block = block;
                SendBuilder((hive, controller), member, builder, _map.GridTileToLocal(gridUid, gridComp, stand));
                return CMUBuildResult.Busy;
            }
        }

        // At a limit there is no use for more ground.
        if (blocks)
            return CMUBuildResult.Idle;

        builder.Planting = false;
        return CMUBuildResult.Waiting;
    }

    private void SendBuilder(Entity<CMUSwarmControllerComponent> hive, EntityUid member, CMUSwarmBuilderComponent builder,
        EntityCoordinates stand)
    {
        var distance = (_transform.ToMapCoordinates(stand).Position - _transform.GetMapCoordinates(member).Position).Length();
        builder.Deadline = _timing.CurTime + BuildWalkTime + TimeSpan.FromSeconds(distance / 2);
        var order = new CMUSwarmOrder { Kind = CMUSwarmOrderKind.Attack, Hunt = true };
        // Players of the hive need not see where each builder goes.
        order.Flags.Add(CreateFlag(hive, hive.Comp, CMUSwarmOrderKind.Idle, stand));
        GiveHunt(member, order);
    }

    /// <summary>Has a member that is done building plant a weed node beyond the others, to go on building there.</summary>
    /// <param name="nodes">Not empty. New ground is found next to these, near the first one if there are no goals.</param>
    /// <param name="goals">Objectives to grow towards.</param>
    /// <param name="planted">The new node, once it is there.</param>
    /// <param name="area">Where it has to stay, if not anywhere.</param>
    /// <returns>False when it has nowhere to go or nothing to pay with, or the last node is still growing.</returns>
    public bool Expand(EntityUid hive, EntityUid member, List<EntityUid> nodes, List<EntityUid> goals,
        CMUHiveBuildings buildings, out EntityUid? planted, (MapCoordinates Center, float Range)? area = null)
    {
        planted = null;
        var builder = EnsureComp<CMUSwarmBuilderComponent>(member);
        if (HasComp<NPCMeleeCombatComponent>(member) || IsFleeing(member))
            return true;

        if (builder.Planting)
        {
            if (TryComp(builder.Grid, out MapGridComponent? plotGrid))
            {
                if (Reached(member, _map.GridTileToLocal(builder.Grid, plotGrid, builder.Tile), 0.7f))
                    planted = PlantNode(hive, member, ExpandSpacing - 2);
                else if (_timing.CurTime < builder.Deadline)
                    return true;
            }

            builder.Planting = false;
            if (planted != null)
                buildings.GrowUntil[nodes[0]] = _timing.CurTime + WeedGrowTime;
            else
                buildings.NoPlant[(builder.Grid, builder.Tile)] = _timing.CurTime + PlantRetry;
            return planted != null;
        }

        if (buildings.GrowUntil.TryGetValue(nodes[0], out var grown) && _timing.CurTime < grown || !HasNodePlasma(member) ||
            !TryComp(hive, out CMUSwarmControllerComponent? controller) ||
            FindPlot(hive, builder, nodes, goals, buildings, area) is not { } plot)
            return false;

        builder.Planting = true;
        builder.Grid = plot.Grid;
        builder.Tile = plot.Tile;
        SendBuilder((hive, controller), member, builder, _map.GridTileToLocal(plot.Grid, plot.Grid.Comp, plot.Tile));
        return true;
    }

    private (Entity<MapGridComponent> Grid, Vector2i Tile)? FindPlot(EntityUid hive, CMUSwarmBuilderComponent builder, List<EntityUid> nodes,
        List<EntityUid> goals, CMUHiveBuildings buildings, (MapCoordinates Center, float Range)? area)
    {
        var taken = new List<MapCoordinates>();
        foreach (var node in nodes)
        {
            if (!TerminatingOrDeleted(node))
                taken.Add(_transform.GetMapCoordinates(node));
        }

        if (taken.Count == 0)
            return null;

        // Where others are about to plant counts as taken, so that builders spread out.
        var builders = EntityQueryEnumerator<CMUSwarmBuilderComponent>();
        while (builders.MoveNext(out var uid, out var other))
        {
            if (other.Planting && _mobState.IsAlive(uid) && _timing.CurTime < other.Deadline &&
                TryComp(other.Grid, out MapGridComponent? otherGrid))
                taken.Add(_transform.ToMapCoordinates(_map.GridTileToLocal(other.Grid, otherGrid, other.Tile)));
        }

        var targets = new List<MapCoordinates>();
        foreach (var goal in goals)
        {
            if (!TerminatingOrDeleted(goal))
                targets.Add(_transform.GetMapCoordinates(goal));
        }

        var plots = new List<(Entity<MapGridComponent> Grid, Vector2i Tile, float Score)>();
        foreach (var node in nodes)
        {
            if (TerminatingOrDeleted(node) || Transform(node) is not { GridUid: { } gridUid } xform ||
                !TryComp(gridUid, out MapGridComponent? gridComp))
                continue;

            var center = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
            foreach (var direction in Directions)
            {
                // One tile closer in case the first is blocked.
                for (var distance = ExpandSpacing + 1; distance >= ExpandSpacing; distance--)
                {
                    var tile = center + direction * distance;
                    if (buildings.NoPlant.TryGetValue((gridUid, tile), out var retry) && retry > _timing.CurTime)
                        continue;

                    var position = _transform.ToMapCoordinates(_map.GridTileToLocal(gridUid, gridComp, tile));
                    if (area is { } within)
                    {
                        // Not where the wall around the center goes either.
                        var offset = Vector2.Abs(position.Position - within.Center.Position);
                        if (position.MapId != within.Center.MapId || offset.Length() > within.Range ||
                            MathF.Abs(MathF.Max(offset.X, offset.Y) - CoreWallRadius) < 0.6f)
                            continue;
                    }

                    if (!IsDangerous(builder, position) && !taken.Exists(near => near.MapId == position.MapId &&
                            (near.Position - position.Position).Length() < ExpandSpacing - 0.5f))
                        plots.Add(((gridUid, gridComp), tile, Score(position) + _random.NextFloat(0, PlotJitter)));
                }
            }
        }

        plots.Sort((a, b) => a.Score.CompareTo(b.Score));
        var checks = 0;
        foreach (var (grid, tile, _) in plots)
        {
            if (++checks > MaxTileChecks)
                break;

            if (BuildTile(hive, grid, tile) == CMUBuildTile.Open &&
                NearbyNode(hive, _map.GridTileToLocal(grid, grid.Comp, tile), ExpandSpacing - 1) == null)
                return (grid, tile);

            buildings.NoPlant[(grid, tile)] = _timing.CurTime + PlantRetry;
        }

        return null;

        // Any way towards a goal beats just growing.
        float Score(MapCoordinates position)
        {
            var best = 100000 + (position.Position - taken[0].Position).Length();
            foreach (var target in targets)
            {
                if (target.MapId == position.MapId)
                    best = Math.Min(best, (target.Position - position.Position).Length());
            }

            return best;
        }
    }

    /// <summary>Closes the narrow ways around an anchor. That is planned once, as walls change what is narrow.</summary>
    private List<(Vector2i Tile, CMUHiveBlock Block)> PlanNarrow(EntityUid hive, Entity<MapGridComponent> grid, EntityUid anchor,
        Vector2i center, int reach, CMUHiveBuildings buildings)
    {
        if (buildings.Narrow.TryGetValue(anchor, out var known))
            return known.Plan;

        foreach (var gone in buildings.Narrow.Keys.Where(other => TerminatingOrDeleted(other)).ToArray())
            buildings.Narrow.Remove(gone);

        var taken = buildings.Narrow.Values.Where(other => other.Grid == grid.Owner).SelectMany(other => other.Middles).ToList();
        // What the hive built is no part of the terrain.
        var rows = CMUChokePoints.Find(center, reach, taken, tile =>
            _reservedTiles.Contains((grid, tile)) || FindConstruct(grid, tile) != null ? CMUBuildTile.Open : BuildTile(hive, grid, tile));
        var plan = new List<(Vector2i Tile, CMUHiveBlock Block)>();
        foreach (var row in rows)
        {
            foreach (var tile in row)
                plan.Add((tile, tile == CMUChokePoints.Middle(row) ? CMUHiveBlock.Door : CMUHiveBlock.Wall));
        }

        buildings.Narrow[anchor] = (grid, rows.ConvertAll(CMUChokePoints.Middle), plan);
        return plan;
    }

    /// <summary>A wall all around the core, with traps before it.</summary>
    private static List<(Vector2i Tile, CMUHiveBlock Block)> PlanCore(Vector2i center, int wall)
    {
        var plan = new List<(Vector2i, CMUHiveBlock)>();
        for (var x = -wall - 1; x <= wall + 1; x++)
        {
            for (var y = -wall - 1; y <= wall + 1; y++)
            {
                var radius = Math.Max(Math.Abs(x), Math.Abs(y));
                if (radius == wall)
                    plan.Add((center + new Vector2i(x, y), Barrier(x + y)));
                else if (radius > wall && (x + y) % 2 == 0)
                    plan.Add((center + new Vector2i(x, y), Trap(x + y)));
            }
        }

        return plan;
    }

    /// <summary>A wall across the side of a node that faces away from the core, with traps before it.</summary>
    private static List<(Vector2i Tile, CMUHiveBlock Block)> PlanNode(Vector2i center, Vector2 fromCore)
    {
        var ahead = Math.Abs(fromCore.X) >= Math.Abs(fromCore.Y)
            ? new Vector2i(fromCore.X < 0 ? -1 : 1, 0)
            : new Vector2i(0, fromCore.Y < 0 ? -1 : 1);
        var side = new Vector2i(ahead.Y, ahead.X);
        var plan = new List<(Vector2i, CMUHiveBlock)>();
        for (var i = -NodeWallReach; i <= NodeWallReach; i++)
        {
            plan.Add((center + ahead * NodeWallDistance + side * i, Barrier(i)));
            if (i % 2 == 0)
                plan.Add((center + ahead * (NodeWallDistance + 1) + side * i, Trap(i)));
        }

        return plan;
    }

    private static CMUHiveBlock Barrier(int index) => index % DoorSpacing == 0 ? CMUHiveBlock.Door : CMUHiveBlock.Wall;

    private static CMUHiveBlock Trap(int index) => index % 4 == 0 ? CMUHiveBlock.Spikes : CMUHiveBlock.Sticky;

    private static bool IsBarrier(CMUHiveBlock block) => block is CMUHiveBlock.Wall or CMUHiveBlock.Door;

    private static EntProtoId Structure(CMUHiveBlock block) => block switch
    {
        CMUHiveBlock.Wall => ResinWall,
        CMUHiveBlock.Door => ResinDoor,
        CMUHiveBlock.Spikes => ResinSpikes,
        _ => ResinSticky,
    };

    private bool IsBuildSite(EntityUid hive, Entity<MapGridComponent> grid, Vector2i tile, List<EntityUid> keepClear)
    {
        var coordinates = _map.GridTileToLocal(grid, grid.Comp, tile);
        if (FindConstruct(grid, tile) != null ||
            BuildTile(hive, grid, tile) != CMUBuildTile.Open)
            return false;

        var position = _transform.ToMapCoordinates(coordinates);
        foreach (var objective in keepClear)
        {
            if (!TerminatingOrDeleted(objective) && _transform.GetMapCoordinates(objective) is var other &&
                other.MapId == position.MapId && Near(other.Position))
                return false;
        }

        // Ways between floors are not on the tiles around, so the check for walls does not know them.
        var map = Transform(grid).MapUid;
        foreach (var route in _stairRoutes)
        {
            if (route.FromMap == map && Near(route.Approach) || route.ToMap == map && Near(route.Exit))
                return false;
        }

        return true;

        bool Near(Vector2 other) => (other - position.Position).Length() < BuildClearance + 0.9f;
    }

    private Vector2i? FindStand(EntityUid hive, Entity<MapGridComponent> grid, Vector2i tile, Vector2 from)
    {
        Vector2i? stand = null;
        var best = float.MaxValue;
        foreach (var side in TileSides)
        {
            if (BuildTile(hive, grid, tile + side) != CMUBuildTile.Open)
                continue;

            var distance = (_transform.ToMapCoordinates(_map.GridTileToLocal(grid, grid.Comp, tile + side)).Position - from).LengthSquared();
            if (distance >= best)
                continue;

            stand = tile + side;
            best = distance;
        }

        return stand;
    }

    private CMUBuildTile BuildTile(EntityUid hive, Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var floor) || floor.Tile.IsEmpty)
            return CMUBuildTile.Closed;

        // Someone may be walling this up, or give up on it.
        if (_reservedTiles.Contains((grid, tile)))
            return CMUBuildTile.Unsure;

        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        var wall = false;
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<ResinDoorComponent>(uid))
                return _hive.GetHive(uid.Value)?.Owner == hive ? CMUBuildTile.Open : CMUBuildTile.Unsure;

            wall |= _tags.HasTag(uid.Value, WallTag);
        }

        if (wall)
            return CMUBuildTile.Closed;

        return _turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, grid.Comp) ? CMUBuildTile.Unsure : CMUBuildTile.Open;
    }

    private EntityUid? FindConstruct(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            // Walls only carry their cost.
            if ((HasComp<XenoConstructionPlasmaCostComponent>(uid) || HasComp<XenoConstructComponent>(uid)) &&
                !TerminatingOrDeleted(uid.Value))
                return uid;
        }

        return null;
    }

    /// <summary>Doors need a wall beside them.</summary>
    private bool IsSupported(Entity<MapGridComponent> grid, Vector2i tile)
    {
        foreach (var side in TileSides)
        {
            var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile + side);
            while (anchored.MoveNext(out var uid))
            {
                if (HasComp<XenoConstructionSupportComponent>(uid) && !TerminatingOrDeleted(uid.Value))
                    return true;
            }
        }

        return false;
    }

    private void ReserveTiles(EntityUid except)
    {
        _reservedTiles.Clear();
        var builders = EntityQueryEnumerator<CMUSwarmBuilderComponent>();
        while (builders.MoveNext(out var uid, out var builder))
        {
            if (builder.Busy && uid != except && _mobState.IsAlive(uid) && _timing.CurTime < builder.Deadline + BuildWalkTime)
                _reservedTiles.Add((builder.Grid, builder.Tile));
        }
    }
}
