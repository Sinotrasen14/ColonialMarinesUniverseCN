using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem
{
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    private void InitializePower()
    {
        SubscribeLocalEvent<CMUNuclearPrinterComponent, PowerChangedEvent>(OnPrinterPower);
    }

    /// <summary>
    ///     Like TGMC's disk generator, losing power shuts the running segment down. Completed segments are kept.
    /// </summary>
    private void OnPrinterPower(Entity<CMUNuclearPrinterComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered || Objective() is not { } rule || !rule.Printers.Contains(ent.Owner))
            return;

        if (ent.Comp.AbortStage())
            _popup.PopupEntity(Loc.GetString("cmu-nw-power-lost"), ent, PopupType.MediumCaution);
        UpdatePrinterUi(ent, rule);
    }
}
