using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.Requisitions;
using Content.Shared._RMC14.Requisitions.Components;
using Content.Shared._RMC14.Vehicle.Supply;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Interaction;
using static Content.Shared._RMC14.Requisitions.Components.RequisitionsRailingMode;

namespace Content.Server.CMU14.Ship.Serica;

[RegisterComponent]
public sealed partial class CMUSericaRailingControlComponent : Component;

public sealed partial class CMUSericaSystem
{
    [Dependency] private SharedRequisitionsSystem _requisitions = default!;

    private void OnLiftButton(Entity<CMUSericaRailingControlComponent> button, ref ActivateInWorldEvent args)
    {
        // CMDoorSystem stamps LastUse only after checking power, access and cooldown.
        if (!TryComp<RMCDoorButtonComponent>(button, out var control) || control.LastUse != _timing.CurTime ||
            Transform(button).GridUid is not { } deck || !HasComp<CMUSericaDeckComponent>(deck))
            return;

        var lifts = EntityQueryEnumerator<VehicleSupplyLiftComponent, TransformComponent>();
        while (lifts.MoveNext(out _, out var lift, out var liftPos))
        {
            if (liftPos.GridUid != deck || lift.Busy)
                continue;

            var rails = EntityQueryEnumerator<RequisitionsRailingComponent, TransformComponent>();
            RequisitionsRailingMode? change = null;
            while (rails.MoveNext(out var uid, out var rail, out var pos))
            {
                if (pos.GridUid != deck || (pos.LocalPosition - liftPos.LocalPosition).LengthSquared() >
                    lift.RailingRange * lift.RailingRange)
                    continue;

                change ??= rail.Mode is Raised or Raising ? Lowering : Raising;
                _requisitions.SetRailingMode((uid, rail), change.Value);
            }
            return;
        }
    }
}
