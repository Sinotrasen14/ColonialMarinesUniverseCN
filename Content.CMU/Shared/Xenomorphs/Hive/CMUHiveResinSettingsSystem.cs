using Content.Shared._RMC14.CCVar;
using Robust.Shared.Configuration;

// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

/// <summary>
///     Moves RMC's pylon royal resin interval to CMU's default without editing the RMC cvar.
///     A server config that sets rmc.royal_resin_every_minutes still wins.
/// </summary>
public sealed class CMUHiveResinSettingsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;

    public override void Initialize()
    {
        base.Initialize();
        _config.OverrideDefault(RMCCVars.RMCRoyalResinEveryMinutes, HiveBoonSystem.CMUPylonResinIntervalMinutes);
    }
}
