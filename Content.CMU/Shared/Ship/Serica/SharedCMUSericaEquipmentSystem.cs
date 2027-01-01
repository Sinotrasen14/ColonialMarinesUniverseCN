using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.DragDrop;
using Content.Shared.Mobs.Components;

namespace Content.Shared.CMU14.Ship.Serica;

/// <summary>Advertise a valid drop target. The server rechecks access, occupancy and range on completion.</summary>
public sealed class SharedCMUSericaEquipmentSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUSericaDeviceComponent, CanDropTargetEvent>(CanDrop);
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
