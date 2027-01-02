using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Damage.Components;
using Content.Shared.Doors.Components;
using Content.Shared.NPC;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Server.Destructible;
using Robust.Shared.Prototypes;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    [Dependency] private TagSystem _breachTags = default!;

    private static readonly ProtoId<TagPrototype> BreachWallTag = "Wall";

    /// <summary>
    ///     Whether xenos of the AI hive may break something to get through: windows, crates, barricades and the like.
    ///     Not walls, not what a hive built, not the objectives of the war, nor what may hold a disk.
    /// </summary>
    public bool IsBreachable(EntityUid uid) =>
        (HasComp<DestructibleComponent>(uid) && HasComp<DamageableComponent>(uid) ||
         TryComp(uid, out CorrodibleComponent? corrodible) && corrodible.IsCorrodible) &&
        !HasComp<GodmodeComponent>(uid) && !HasComp<DoorComponent>(uid) && !HasComp<StorageComponent>(uid) &&
        !HasComp<CMUNuclearMarkerComponent>(uid) && !HasComp<XenoConstructComponent>(uid) &&
        !HasComp<XenoConstructionPlasmaCostComponent>(uid) && !_breachTags.HasTag(uid, BreachWallTag);

    /// <summary>Whether something has to be broken before anything with that collision gets through.</summary>
    public static bool NeedsBreach(PathPoly poly, int layer, int mask) =>
        (poly.Data.Flags & PathfindingBreadcrumbFlag.Breach) != 0x0 &&
        (poly.Data.Flags & (PathfindingBreadcrumbFlag.Door | PathfindingBreadcrumbFlag.Climb)) == 0x0 &&
        ((layer & poly.Data.CollisionMask) != 0x0 || (mask & poly.Data.CollisionLayer) != 0x0);
}
