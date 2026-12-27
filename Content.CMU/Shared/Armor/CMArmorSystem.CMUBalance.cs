using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.NuclearWar;
using Robust.Shared.Configuration;

namespace Content.Shared._RMC14.Armor;

public sealed partial class CMArmorSystem
{
    [Dependency] private IConfigurationManager _cmuConfig = default!;

    /// <summary>What the balance shift of Nuclear War and Crash now adds to xeno armor.</summary>
    private int _cmuBalanceArmor;

    private void CMUInitializeBalance()
    {
        Subs.CVar(_cmuConfig, AU14CCVars.XenoBalanceShift, _ => CMUUpdateBalanceArmor(), true);
        Subs.CVar(_cmuConfig, AU14CCVars.XenoBalanceArmor, _ => CMUUpdateBalanceArmor(), true);
    }

    private void CMUUpdateBalanceArmor() =>
        _cmuBalanceArmor = CMUBalanceScore.ArmorShift(_cmuConfig.GetCVar(AU14CCVars.XenoBalanceShift),
            _cmuConfig.GetCVar(AU14CCVars.XenoBalanceArmor));

    /// <summary>
    ///     Only for working out damage, so neither the armor alert nor examining gives the shift away. Xenos without
    ///     armor don't gain any.
    /// </summary>
    private int CMUBalancedArmor(int armor) => armor <= 0 ? armor : Math.Max(0, armor + _cmuBalanceArmor);
}
