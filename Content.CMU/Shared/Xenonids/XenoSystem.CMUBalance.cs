using Content.Shared.CMU14.CCVar;
using Content.Shared.CMU14.NuclearWar;

// ReSharper disable once CheckNamespace
namespace Content.Shared._RMC14.Xenonids;

/// <summary>
///     The automatic balance shift of Nuclear War and Crash, added to the multipliers admins set so theirs are kept.
/// </summary>
public sealed partial class XenoSystem
{
    /// <summary>See <see cref="CMUBalanceScore.Shift"/>: 1 weakens xenos the most, -1 strengthens them the most.</summary>
    private float _cmuShift;

    private float CMUDamageDealt => Math.Max(0, _xenoDamageDealtMultiplier - _cmuShift * CMUBalanceScore.DamageShift);
    private float CMUDamageReceived => Math.Max(0, _xenoDamageReceivedMultiplier + _cmuShift * CMUBalanceScore.DamageShift);
    private float CMUSpeed => Math.Max(0, _xenoSpeedMultiplier - _cmuShift * CMUBalanceScore.SpeedShift);

    private void CMUInitializeBalance()
    {
        Subs.CVar(_config, AU14CCVars.XenoBalanceShift, shift =>
        {
            _cmuShift = Math.Clamp(shift, -1, 1);
            UpdateXenoSpeedMultiplier(_xenoSpeedMultiplier);
        }, true);
    }
}
