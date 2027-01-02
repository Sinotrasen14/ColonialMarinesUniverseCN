using Content.Server.CMU14.Medical.Treatment.Surgery;
using Content.Server.Kitchen.EntitySystems;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.Medical.Treatment.Surgery;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Popups;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaUpgradeSystem : EntitySystem
{
    [Dependency] private CMUMedicalPatientBaySystem _bays = default!;
    [Dependency] private ReagentGrinderSystem _grinders = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUSericaUpgradeSlotComponent, InteractUsingEvent>(Install, before: [typeof(ReagentGrinderSystem)]);
    }

    private void Install(Entity<CMUSericaUpgradeSlotComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || HasComp<XenoComponent>(args.User) || !TryComp<CMUSericaUpgradeDiskComponent>(args.Used, out var disk))
            return;
        args.Handled = true;
        var machine = ent;
        if (TryComp<CMUAutodocConsoleComponent>(ent, out var console))
        {
            if (!_bays.TryFindNearestPod<CMUAutodocPodComponent>(ent, console.LinkRange, out var pod, out _) ||
                !TryComp<CMUSericaUpgradeSlotComponent>(pod, out var slot))
                return;
            machine = (pod, slot);
        }

        if (machine.Comp.Upgraded || TerminatingOrDeleted(args.Used))
            return;

        if (disk.Grinder)
        {
            if (!TryComp<ReagentGrinderComponent>(machine, out var grinder) ||
                !_grinders.TryInstallSericaUpgrade((machine.Owner, grinder)))
                return;
        }
        else
        {
            if (!TryComp<CMUAutodocPodComponent>(machine, out var pod))
                return;
            pod.AvailableChemicals = ["CMInaprovaline", "CMUTramadol", "CMDylovene", "CMDexalinPlus",
                "CMTricordrazine", "CMAlkysine", "CMImidazoline"];
            pod.EmergencyChemicals = [..pod.AvailableChemicals, "CMUOxycodone", "CMBicaridine", "CMKelotane",
                "CMMeralyne", "CMDermaline"];
            pod.DialysisRatePerSecond = 8;
        }

        machine.Comp.Upgraded = true;
        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("cmu-serica-upgraded"), ent, args.User);
    }
}
