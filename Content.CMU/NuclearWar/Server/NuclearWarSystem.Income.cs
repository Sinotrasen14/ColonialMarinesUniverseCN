using System.Linq;
using Content.Shared._RMC14.Bioscan;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Requisitions;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Tells each side, in character, what it earned over the last quarter of an hour and from where: govfor its
///     requisitions funds, the hive its royal resin.
/// </summary>
public sealed partial class NuclearWarSystem
{
    private void InitializeIncome()
    {
        SubscribeLocalEvent<CMUFundsEarnedEvent>(OnFundsEarned);
        SubscribeLocalEvent<CMUPylonResinEvent>(OnPylonResin);
    }

    private void OnFundsEarned(ref CMUFundsEarnedEvent ev)
    {
        if (ev.Faction is null or "govfor")
            Active()?.Funds.Add(ev.Source ?? "other", ev.Amount);
    }

    private void OnPylonResin(ref CMUPylonResinEvent ev)
    {
        if (MainHive() is { } hive && hive.Owner == ev.Hive)
            Active()?.Resin.Add("pylon", ev.Amount);
    }

    /// <summary>Adds resin and records what fitted under the hive's cap.</summary>
    private void EarnResin(CMUNuclearWarRuleComponent rule, Entity<HiveComponent> hive, string source, int amount)
        => rule.Resin.Add(source, _boons.CMUAddRoyalResin(hive, amount));

    /// <summary>Pays the whole part of a source's pending resin and returns the rest.</summary>
    private double PayResin(CMUNuclearWarRuleComponent rule, Entity<HiveComponent> hive, string source, double pending)
    {
        var whole = (int) pending;
        if (whole > 0)
            EarnResin(rule, hive, source, whole);

        return pending - whole;
    }

    /// <summary>Starts the first quarter; what a side was given at the start does not count as earned.</summary>
    private void StartIncomeReports(CMUNuclearWarRuleComponent rule)
    {
        rule.Funds.Take();
        rule.Resin.Take();
        rule.PersonalFunds = 0;
        rule.NextIncomeReport = Timing.CurTime + TimeSpan.FromMinutes(NuclearRules.IncomeReportMinutes);
    }

    private void UpdateIncomeReports(CMUNuclearWarRuleComponent rule)
    {
        if (Timing.CurTime < rule.NextIncomeReport)
            return;

        rule.NextIncomeReport += TimeSpan.FromMinutes(NuclearRules.IncomeReportMinutes);
        _marineAnnounce.AnnounceToMarines(IncomeReport("funds", rule.Funds, rule.PersonalFunds), faction: "govfor");
        rule.PersonalFunds = 0;
        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, _distress.TheHive, IncomeReport("resin", rule.Resin),
            new BioscanComponent().XenoSound);
    }

    private string IncomeReport(string kind, NuclearIncome income, int personal = 0)
    {
        var sources = income.Take();
        if (sources.Count == 0)
            return Loc.GetString($"cmu-nw-income-{kind}-none",
                ("minutes", NuclearRules.IncomeReportMinutes),
                ("personal", personal));

        var lines = sources.Select(entry => Loc.GetString($"cmu-nw-income-{kind}-line",
            ("source", Loc.GetString($"cmu-nw-income-{kind}-{entry.Source}")), ("amount", entry.Amount)));
        return Loc.GetString($"cmu-nw-income-{kind}",
            ("minutes", NuclearRules.IncomeReportMinutes),
            ("total", sources.Sum(entry => entry.Amount)),
            ("lines", string.Join("\n", lines)),
            ("personal", personal));
    }
}
