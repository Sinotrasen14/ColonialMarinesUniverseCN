using System.Linq;
using Content.Server.CMU14.Xenomorphs.Runner;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared.CMU14.Expeditions;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map.Components;

namespace Content.Server.CMU14.Xenomorphs.Packs;

public sealed partial class AdminXenoPack
{
    /// <summary>CNCMU: the AI hive sent it, so admins do not order it around.</summary>
    public bool AiHive;

    /// <summary>CNCMU: whom or what it goes for, and when it gives up on getting there.</summary>
    public EntityUid Quarry;
    public TimeSpan Until;
}

/// <summary>Lets the AI hive use packs for the last stretch to a target: they gather close to it and attack in wings.</summary>
public sealed partial class CMUXenoPackSystem
{
    [Dependency] private CMUQueenSwarmSystem _aiHive = default!;

    /// <summary>Tiles around the target that are surveyed. One of the sizes of the panel.</summary>
    public const int MarchReach = 40;

    /// <summary>A target that moved this far gets new routes.</summary>
    private const int QuarryMoved = 3;

    /// <summary>What deaths and shots have to add to a tile for wings to avoid it.</summary>
    private const float AvoidedCost = 5;

    private static readonly TimeSpan MarchTime = TimeSpan.FromSeconds(60);

    /// <summary>A pack without members yet, or null if nobody can walk to the target.</summary>
    public AdminXenoPack? PlanMarch(EntityUid hive, EntityUid quarry)
    {
        if (Transform(quarry).GridUid is not { } grid || !TryComp(grid, out MapGridComponent? map))
            return null;

        var goal = PositionOf(quarry);
        if (!PackFloor(grid, map, goal))
        {
            var beside = Steps.Where(step => PackFloor(grid, map, goal + step)).ToArray();
            if (beside.Length == 0)
                return null;
            goal += beside[0];
        }

        var pack = new AdminXenoPack(0, grid, hive) { AiHive = true, Quarry = quarry, Until = _clock.CurTime + MarchTime };
        return OrderPack(pack, new List<EntityUid>(), CMUXenoOrder.Assault, goal, "Auto", MarchReach) ? pack : null;
    }

    /// <summary>The pack that still gathers for an attack on this target, and how many are in it.</summary>
    public AdminXenoPack? Gathering(EntityUid quarry, out int members)
    {
        members = 0;
        AdminXenoPack? gathering = null;
        var query = EntityQueryEnumerator<CMUAdminXenoComponent>();
        while (query.MoveNext(out _, out var member))
        {
            var pack = member.Pack;
            if (!pack.AiHive || pack.Launched || pack.Quarry != quarry || pack.Until <= _clock.CurTime ||
                gathering != null && gathering != pack)
                continue;

            gathering = pack;
            members++;
        }

        return gathering;
    }

    /// <summary>Whether it stands where it can walk to the target from.</summary>
    public bool CanJoin(AdminXenoPack pack, EntityUid uid) =>
        Transform(uid).GridUid == pack.Grid && MarchGround(pack)?.Contains(PositionOf(uid)) == true;

    /// <summary>Adds a member, which has to have its combat brain already.</summary>
    public void Join(AdminXenoPack pack, EntityUid uid, int wing)
    {
        EnsureComp<CMUCasteCoordinationComponent>(uid);
        var march = EnsureComp<CMUXenoMarchComponent>(uid);
        march.Caste = MetaData(uid).EntityPrototype?.ID ?? string.Empty;
        march.Wing = wing % 2 == 1;
        march.Job = pack.Order.ToString();
        var member = EnsureComp<CMUAdminXenoComponent>(uid);
        member.Pack = pack;
        member.Wing = wing;
        RequestPackUpdate(pack);
    }

    /// <summary>Whether it still is on its way with a pack of the AI hive.</summary>
    public bool IsMarching(EntityUid uid) =>
        TryComp(uid, out CMUAdminXenoComponent? member) && member.Pack.AiHive && !member.Arrived && _clock.CurTime < member.Pack.Until;

    public void Leave(EntityUid uid)
    {
        if (!TryComp(uid, out CMUAdminXenoComponent? member) || !member.Pack.AiHive)
            return;

        RemComp<CMUXenoMarchComponent>(uid);
        RemComp<CMUAdminXenoComponent>(uid);
    }

    /// <returns>False once the pack has nowhere to go.</returns>
    private bool FollowQuarry(AdminXenoPack pack, IEnumerable<EntityUid> members)
    {
        if (pack.Until <= _clock.CurTime)
            return false;

        var quarry = pack.Quarry;
        if (TerminatingOrDeleted(quarry) || Transform(quarry).GridUid != pack.Grid ||
            HasComp<MobStateComponent>(quarry) && !_aiHive.IsPrey(quarry))
        {
            pack.Until = TimeSpan.Zero;
            return false;
        }

        var goal = PositionOf(quarry);
        if ((goal - pack.Goal).LengthSquared <= QuarryMoved * QuarryMoved)
            return true;

        // It got away from where the pack knows its way around.
        if (MarchGround(pack)?.Contains(goal) != true)
        {
            pack.Until = TimeSpan.Zero;
            return false;
        }

        pack.Goal = goal;
        foreach (var uid in members)
        {
            Comp<CMUAdminXenoComponent>(uid).Arrived = false;
            var march = Comp<CMUXenoMarchComponent>(uid);
            march.NextRoute = march.Check = default;
            march.RallyPost = null;
        }

        return true;
    }

    private HashSet<Vector2i>? MarchGround(AdminXenoPack pack) =>
        (pack.AssaultTerrain ?? CompOrNull<CMUPackTerrainComponent>(pack.Grid))?.Ground;

    /// <summary>Wings go around places where the AI hive has lately lost xenos or was shot at.</summary>
    private void AvoidDeaths(EntityUid grid, HashSet<Vector2i> danger)
    {
        if (_aiHive.DeathCosts() is not { } costs)
            return;

        foreach (var (place, cost) in costs)
        {
            if (place.Grid == grid && cost >= AvoidedCost)
                danger.Add(place.Tile);
        }
    }
}
