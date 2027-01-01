using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.DragDrop;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.Components;
using Robust.Shared.Map;

namespace Content.Shared.CMU14.Ship.Serica;

/// <summary>Advertise a valid drop target. The server rechecks access, occupancy and range on completion.</summary>
public sealed class SharedCMUSericaEquipmentSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUSericaDeviceComponent, CanDropTargetEvent>(CanDrop);
        SubscribeLocalEvent<CMUSericaWallCabinetComponent, StorageBeforeCloseEvent>(BeforeClose);
    }

    private void BeforeClose(Entity<CMUSericaWallCabinetComponent> cabinet, ref StorageBeforeCloseEvent args)
    {
        // The storage lookup uses approximate bounds. A large fixture on the
        // table below the cabinet can overlap the opening even from another tile.
        var storage = Comp<EntityStorageComponent>(cabinet);
        var opening = new EntityCoordinates(cabinet, storage.EnteringOffset);
        args.Contents.RemoveWhere(item =>
            !opening.InRange(EntityManager, Transform(item).Coordinates, storage.EnteringRange));
    }

    private void CanDrop(Entity<CMUSericaDeviceComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled || HasComp<XenoComponent>(args.User) || !HasComp<MobStateComponent>(args.Dragged))
            return;
        args.CanDrop = ent.Comp.Kind switch
        {
            SericaDeviceKind.Cryo => !HasComp<XenoComponent>(args.Dragged),
            SericaDeviceKind.Gibber => !HasComp<SynthComponent>(args.Dragged),
            _ => false,
        };
        args.Handled = args.CanDrop;
    }
}
