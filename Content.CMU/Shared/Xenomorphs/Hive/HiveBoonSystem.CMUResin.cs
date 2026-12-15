using Content.Shared._RMC14.Xenonids.Hive;

// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

public sealed partial class HiveBoonSystem
{
    /// <summary>
    ///     Royal resin is stored in hundredths so small passive incomes can be added without rounding away.
    ///     Boon costs and the cap stay authored in whole resin and are scaled here.
    /// </summary>
    public const int CMURoyalResinScale = 100;

    /// <summary>
    ///     Pylons pay out small, frequent ticks: 20 hundredths every minute, the same rate as RMC's
    ///     one whole resin every five minutes. <see cref="CMUHiveResinSettingsSystem"/> applies the interval.
    /// </summary>
    public const int CMUPylonResinGain = 20;

    public const int CMUPylonResinIntervalMinutes = 1;

    /// <summary>What a pylon grants this hive per interval; game rules can lower or raise it per hive.</summary>
    public int CMUPylonResinGainFor(EntityUid hive) =>
        TryComp(hive, out Content.Shared.CMU14.Xenomorphs.Hive.CMUHiveResinRatesComponent? rates)
            ? rates.PylonGain
            : CMUPylonResinGain;

    public static int CMUBoonCost(HiveBoonDefinitionComponent boon) => boon.Cost * CMURoyalResinScale;

    public static int CMURoyalResinMax(HiveBoonsComponent boons) => boons.RoyalResinMax * CMURoyalResinScale;

    /// <summary>
    ///     Adds royal resin to a hive, clamped to its cap. Passive income sources should go through here.
    /// </summary>
    /// <returns>The resin actually added.</returns>
    public int CMUAddRoyalResin(Entity<HiveComponent> hive, int amount)
    {
        var boons = EnsureBoons(hive);
        var before = boons.Comp.RoyalResin;
        boons.Comp.RoyalResin = Math.Clamp(before + amount, 0, CMURoyalResinMax(boons.Comp));
        if (boons.Comp.RoyalResin != before)
            Dirty(boons);

        return boons.Comp.RoyalResin - before;
    }
}
