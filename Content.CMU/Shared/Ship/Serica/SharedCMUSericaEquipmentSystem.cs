using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.DragDrop;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.Components;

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
        // The lookup includes overlapping fixtures. Only collect loose items whose
        // centers are on the one tile in front of the door, even on a moving deck.
        var mount = Transform(cabinet);
        var offset = Comp<EntityStorageComponent>(cabinet).EnteringOffset;
        var front = (mount.LocalPosition + mount.LocalRotation.RotateVec(offset)).Floored();
        args.Contents.RemoveWhere(item =>
        {
            var pose = Transform(item);
            return pose.Anchored || pose.ParentUid != mount.ParentUid || pose.LocalPosition.Floored() != front;
        });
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
