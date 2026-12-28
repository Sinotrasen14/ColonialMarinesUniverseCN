using System;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Round;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.RoundStatistics;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.CMU.Tests.NuclearWar;

[TestFixture]
public sealed class NuclearWarTest
{
    [Test]
    public void EliminationWaitsForSpawnAndAppliesDuringFinalDefense()
    {
        var rule = new CMUNuclearWarRuleComponent();
        Assert.That(rule.CheckElimination(true, false), Is.Null);
        Assert.That(rule.CheckElimination(true, true), Is.Null);
        Assert.That(rule.CheckElimination(true, false), Is.EqualTo(CMURoundStatisticsWinner.Govfor));
        Assert.That(rule.CheckElimination(false, false), Is.EqualTo(CMURoundStatisticsWinner.Draw));
        rule.Deadline = TimeSpan.FromMinutes(10);
        Assert.That(rule.CheckElimination(true, false), Is.EqualTo(CMURoundStatisticsWinner.Govfor));
        Assert.That(rule.CheckElimination(false, true), Is.Null);
        Assert.That(rule.TryReverse(TimeSpan.FromMinutes(1), 0), Is.True);
        Assert.That(rule.CheckElimination(false, true), Is.EqualTo(CMURoundStatisticsWinner.Xeno));
    }

    [Test]
    public void CompletedDetonationDoesNotEndRoundOnElimination()
    {
        var rule = new CMUNuclearWarRuleComponent { BombDetonated = true, HadMarines = true, HadXenos = true };
        Assert.That(rule.CheckElimination(true, false), Is.Null);
        Assert.That(rule.CheckElimination(false, true), Is.Null);
        Assert.That(rule.CheckElimination(false, false), Is.Null);
    }

    [TestCase(0, 15, 1)]
    [TestCase(14, 15, 1)]
    [TestCase(29, 15, 1)]
    [TestCase(30, 15, 2)]
    [TestCase(24, 5, 4)]
    [TestCase(24, 0, null)]
    public void QuotaFollowsGovforWithAtLeastOneSlot(int govfor, int perSlot, int? slots)
    {
        Assert.That(NuclearRules.QuotaSlots(govfor, perSlot), Is.EqualTo(slots));
    }

    [TestCase(18, 18, false)]
    [TestCase(19, 18, true)]
    [TestCase(0, 0, true)]
    public void QueenNeedsMoreGovforThanTheLimit(int govfor, int needed, bool allowed)
    {
        Assert.That(NuclearRules.AllowsQueen(govfor, needed), Is.EqualTo(allowed));
    }

    [TestCase(10, 0, 400, CMUBalanceVerdict.Even)] // a tier 1 and a tier 2
    [TestCase(0, 10, 160, CMUBalanceVerdict.Even)] // aboard ship they count for 40%
    [TestCase(10, 0, 320, CMUBalanceVerdict.Even)]
    [TestCase(10, 0, 319, CMUBalanceVerdict.GovforAhead)]
    [TestCase(10, 0, 199, CMUBalanceVerdict.GovforFarAhead)]
    [TestCase(10, 0, 501, CMUBalanceVerdict.XenosAhead)]
    [TestCase(10, 0, 801, CMUBalanceVerdict.XenosFarAhead)]
    [TestCase(0, 0, 0, CMUBalanceVerdict.Even)]
    public void FiveGovforMatchOneXenoBetweenTierOneAndTwo(int ground, int ship, int xenoPoints, CMUBalanceVerdict verdict)
    {
        var weights = CMUBalanceWeights.Default;
        Assert.That(weights.TierOne + weights.TierTwo, Is.EqualTo(weights.Ground * 10));
        Assert.That(Score(ground, ship, xenoPoints).Verdict, Is.EqualTo(verdict));
    }

    private static CMUBalanceScore Score(int ground, int ship, int xenoPoints) =>
        new(CMUBalanceWeights.Default with { TierOne = xenoPoints }, ground, ship, 0, 1, 0, 0, 0, 0);

    [Test]
    public void BalanceScoreAddsUpEveryUnit()
    {
        var score = new CMUBalanceScore(new CMUBalanceWeights(40, 24, 180, 220, 240, 260, 3), 13, 2, 1, 1, 1, 1, 1, 7);
        Assert.That(score.GovforPoints, Is.EqualTo(568));
        Assert.That(score.XenoPoints, Is.EqualTo(1001));
    }

    [TestCase(400, 0)]
    [TestCase(500, 0.32f)]
    [TestCase(320, -0.32f)]
    [TestCase(800, 1)]
    [TestCase(200, -1)]
    [TestCase(2000, 1)]
    [TestCase(0, -1)]
    public void BalanceShiftRunsFromMinusOneToOne(int xenoPoints, float shift)
    {
        Assert.That(Score(10, 0, xenoPoints).Shift, Is.EqualTo(shift).Within(0.001f));
    }

    [TestCase(1, 5, -5)]
    [TestCase(-1, 5, 5)]
    [TestCase(-0.2f, 5, 1)]
    [TestCase(0, 5, 0)]
    [TestCase(1, 0, 0)]
    public void BalanceShiftMovesArmor(float shift, int full, int armor)
    {
        Assert.That(CMUBalanceScore.ArmorShift(shift, full), Is.EqualTo(armor));
    }

    [TestCase(200, 0, 0.5f, -0.5f)]
    [TestCase(200, 1, 2, -1)]
    [TestCase(200, 1, 0, 1)]
    [TestCase(200, 0, 0.2f, -0.2f)]
    [TestCase(200, -0.9f, 0.2f, -1)]
    [TestCase(800, -1, 0.2f, -0.8f)]
    [TestCase(400, 0.1f, 0.2f, 0)]
    public void BalanceShiftMovesOneStepAtATime(int xenoPoints, float current, float step, float next)
    {
        Assert.That(Score(10, 0, xenoPoints).NextShift(current, step), Is.EqualTo(next).Within(0.001f));
    }

    [Test]
    public void ScansFollowRoundClockWithoutDuplicateReports()
    {
        var cycle = new NuclearHiveCycle();
        Assert.That(cycle.ScanDue(TimeSpan.FromSeconds(899)), Is.False);
        Assert.That(cycle.ScanDue(TimeSpan.FromMinutes(15)), Is.True);
        Assert.That(cycle.ScanDue(TimeSpan.FromMinutes(15)), Is.False);
        Assert.That(cycle.ScanDue(TimeSpan.FromMinutes(30)), Is.True);
        Assert.That(cycle.ScanDue(TimeSpan.FromMinutes(61)), Is.True);
        Assert.That(cycle.ScanDue(TimeSpan.FromMinutes(62)), Is.False);
    }

    [Test]
    public void CollapseHasInitialGraceAndRestorationResetsDeadline()
    {
        var cycle = new NuclearHiveCycle();
        cycle.Tick(TimeSpan.Zero, 0, 0, 1, 0);
        cycle.Tick(TimeSpan.FromSeconds(299), 0, 0, 1, 0);
        Assert.That(cycle.CollapseAt, Is.Null);
        cycle.Tick(TimeSpan.FromMinutes(5), 0, 0, 1, 0);
        Assert.That(cycle.SecondsLeft(TimeSpan.FromMinutes(5)), Is.EqualTo(300));
        cycle.Tick(TimeSpan.FromSeconds(599), 1, 0, 1, 0);
        Assert.That(cycle.CollapseAt, Is.Null);
        cycle.Tick(TimeSpan.FromMinutes(10), 0, 0, 1, 0);
        cycle.Tick(TimeSpan.FromSeconds(899), 0, 0, 1, 0);
        Assert.That(cycle.SecondsLeft(TimeSpan.FromSeconds(899)), Is.EqualTo(1));
        Assert.That(cycle.CollapseAt, Is.EqualTo(TimeSpan.FromMinutes(15)));
    }

    [TestCase(0, 30, 10, 0)]
    [TestCase(3, 0, 10, 0)]
    [TestCase(1, 15, 3, 1.05)]
    [TestCase(1, 30, 6, 2.1)]
    [TestCase(3, 30, 6, 3.627272727)]
    [TestCase(1, 30, 7, 1.8)]
    [TestCase(1, 30, 30, 1.47)]
    public void ProductionFollowsPopulationRatioAndStructureCount(int structures, int humans, int xenos, double expected)
    {
        Assert.That(NuclearHiveCycle.PointsPerMinute(structures, humans, xenos), Is.EqualTo(expected).Within(0.000001));
    }

    [Test]
    public void LarvaProductionPausesAndDoesNotBankPointsPastReserveLimit()
    {
        var cycle = new NuclearHiveCycle();
        cycle.Tick(TimeSpan.Zero, 3, 100, 10, 5);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(10), 3, 100, 10, 5), Is.Zero);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(10), 3, 100, 10, 4), Is.Zero);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(11), 3, 100, 10, 4), Is.EqualTo(1));
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(12), 3, 100, 10, 5), Is.Zero);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(12) + TimeSpan.FromSeconds(1), 3, 100, 10, 3), Is.Zero);
    }

    [Test]
    public void DisruptionCanOnlyReverseTheCurrentUnexpiredCountdownOnce()
    {
        var rule = new CMUNuclearWarRuleComponent { Deadline = TimeSpan.FromSeconds(600) };
        Assert.That(rule.TryReverse(TimeSpan.FromSeconds(599), 0), Is.True);
        Assert.That(rule.Deadline, Is.Null);
        Assert.That(rule.TryReverse(TimeSpan.FromSeconds(599), 0), Is.False);
        rule.Deadline = TimeSpan.FromSeconds(1200);
        Assert.That(rule.TryReverse(TimeSpan.FromSeconds(601), 0), Is.False);
        Assert.That(rule.TryReverse(TimeSpan.FromSeconds(1200), 1), Is.False);
        Assert.That(rule.Deadline, Is.EqualTo(TimeSpan.FromSeconds(1200)));
    }

    [Test]
    public void StagesRequireSeparateStartsAndCannotCompleteTwice()
    {
        var printer = new CMUNuclearPrinterComponent();
        var now = TimeSpan.Zero;
        for (var stage = 1; stage <= NuclearRules.Stages; stage++)
        {
            printer.StageEnd = now + TimeSpan.FromSeconds(NuclearRules.StageSeconds);
            now += TimeSpan.FromSeconds(90);
            Assert.That(printer.CompleteStageAndGetReward(now - TimeSpan.FromMilliseconds(1)), Is.Zero);
            Assert.That(printer.CompleteStageAndGetReward(now), Is.EqualTo(stage == 5 ? NuclearRules.FinalStageReward : NuclearRules.StageReward));
            Assert.That(printer.CompleteStageAndGetReward(now + TimeSpan.FromMinutes(5)), Is.Zero);
            Assert.That(printer.Completed, Is.EqualTo(stage));
        }
        Assert.That(now.TotalSeconds, Is.EqualTo(450));
        Assert.That(NuclearRules.FinalSeconds, Is.EqualTo(480));
    }

    [Test]
    public void InterruptionPreservesCheckpointsAndInvalidatesPendingInteractions()
    {
        var printer = new CMUNuclearPrinterComponent();
        printer.Completed = 3;
        printer.StageEnd = TimeSpan.FromSeconds(90);
        var revision = printer.Revision;
        Assert.That(printer.Progress(TimeSpan.FromSeconds(45)), Is.EqualTo(0.7f).Within(0.001f));
        Assert.That(printer.AbortStage(), Is.True);
        Assert.That(printer.Progress(TimeSpan.FromSeconds(45)), Is.EqualTo(0.6f).Within(0.001f));
        Assert.That(printer.CanRun, Is.True);
        Assert.That(printer.Revision, Is.Not.EqualTo(revision));
        Assert.That(printer.CompleteStageAndGetReward(TimeSpan.FromSeconds(100)), Is.Zero);
        Assert.That(printer.Completed, Is.EqualTo(3));
        Assert.That(AuRoundSystem.IsPostRoundstartThreatVotePreset(NuclearRules.Preset), Is.True);
    }

    [Test]
    public void ThreePrintersPayOnceEvenAfterDiskLoss()
    {
        var total = 0;
        for (var i = 0; i < 3; i++)
        {
            var printer = new CMUNuclearPrinterComponent();
            for (var stage = 1; stage <= NuclearRules.Stages; stage++)
            {
                var end = TimeSpan.FromSeconds(stage * NuclearRules.StageSeconds);
                printer.StageEnd = end;
                total += printer.CompleteStageAndGetReward(end);
            }
            printer.Printed = true;
            printer.Disks.Clear();
            Assert.That(printer.CompleteStageAndGetReward(TimeSpan.FromHours(1)), Is.Zero);
        }
        // Three printers of five stages: 4 x 375 + 1875 each, before scaling with the players online.
        Assert.That(total, Is.EqualTo(10125));
    }

    [Test]
    public void CompletedPrinterCanReprintWithExistingOrSubmittedDisks()
    {
        var printer = new CMUNuclearPrinterComponent();
        printer.Completed = printer.Total;
        printer.Printed = true;
        printer.Disks.Add(new EntityUid(1));
        printer.Disks.Add(new EntityUid(2));
        Assert.That(printer.CanRun, Is.True);

        printer.Submitted = true;
        Assert.That(printer.CanRun, Is.True);
    }

    [Test]
    public void PowerLossDropsOnlyTheRunningSegment()
    {
        var printer = new CMUNuclearPrinterComponent();
        printer.StageEnd = TimeSpan.FromSeconds(NuclearRules.StageSeconds);
        printer.CompleteStageAndGetReward(TimeSpan.FromSeconds(NuclearRules.StageSeconds));
        printer.StageEnd = TimeSpan.FromSeconds(NuclearRules.StageSeconds * 2);
        var revision = printer.Revision;

        Assert.That(printer.AbortStage(), Is.True);
        Assert.That(printer.StageEnd, Is.Null);
        Assert.That(printer.Completed, Is.EqualTo(1));
        Assert.That(printer.CanRun, Is.True);
        Assert.That(printer.Revision, Is.EqualTo(revision + 1));
        Assert.That(printer.AbortStage(), Is.False);
    }

    [Test]
    public void IncomeAddsUpPerSourceAndStartsOverAfterEachReport()
    {
        var income = new NuclearIncome();
        income.Add("drill", 80);
        income.Add("printer", 500);
        income.Add("drill", 160);
        income.Add("cash", 0);
        income.Add("other", -50);
        Assert.That(income.Take(), Is.EqualTo(new[] { ("printer", 500), ("drill", 240) }));
        Assert.That(income.Take(), Is.Empty);
    }

    [Test]
    public void DrillPaysEachMinuteAfterItsLastRepairUntilWrecked()
    {
        var drill = new CMUNuclearDrillComponent { Income = 80 };
        TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);
        foreach (var quality in new[] { "Welding", "Screwing", "Anchoring" })
        {
            Assert.That(drill.Running, Is.False);
            Assert.That(drill.CollectIncome(At(1000)), Is.Zero);
            Assert.That(drill.Repair.RequiredTool.Id, Is.EqualTo(quality));
            drill.CompleteRepairStep(At(100));
        }

        Assert.That(drill.Running, Is.True);
        Assert.That(drill.CollectIncome(At(159)), Is.Zero);
        Assert.That(drill.CollectIncome(At(160)), Is.EqualTo(80));
        Assert.That(drill.CollectIncome(At(161)), Is.Zero);
        Assert.That(drill.CollectIncome(At(220)), Is.EqualTo(80));

        for (var slash = 1; slash <= NuclearRules.DrillSlashes; slash++)
        {
            Assert.That(drill.Slash(), Is.EqualTo(slash == NuclearRules.DrillSlashes));
        }

        var revision = drill.Revision;
        drill.Break();
        Assert.That(drill.Slash(), Is.False);
        Assert.That(drill.Running, Is.False);
        Assert.That(drill.Revision, Is.Not.EqualTo(revision));
        Assert.That(drill.CollectIncome(At(1000)), Is.Zero);
        Assert.That(drill.Repair.RequiredTool.Id, Is.EqualTo("Welding"));
    }

    [TestCase(0, 0, 0)]
    [TestCase(1, 18, 93)]
    [TestCase(20, 375, 1875)]
    [TestCase(37, 693, 3468)]
    [TestCase(100, 1875, 9375)]
    public void StageRewardsFollowPlayersOnline(int players, int stage, int final)
    {
        Assert.That(NuclearRules.ScaledReward(NuclearRules.StageReward, players), Is.EqualTo(stage));
        Assert.That(NuclearRules.ScaledReward(NuclearRules.FinalStageReward, players), Is.EqualTo(final));
    }

    [Test]
    public void AdminStageCountsKeepStagesInRangeAndPayOnTheNewLastStage()
    {
        var printer = new CMUNuclearPrinterComponent { Channel = "Red" };
        printer.SetTotal(4);
        Assert.That(printer.Total, Is.EqualTo(4));
        for (var stage = 1; stage <= 4; stage++)
        {
            var end = TimeSpan.FromSeconds(stage * NuclearRules.StageSeconds);
            printer.StageEnd = end;
            Assert.That(printer.CompleteStageAndGetReward(end), Is.EqualTo(stage == 4 ? NuclearRules.FinalStageReward : NuclearRules.StageReward));
        }

        Assert.That(printer.Progress(TimeSpan.Zero), Is.EqualTo(1f));

        // Shrinking below the stages done drops the extra ones and stops a stage that has nothing left to run.
        printer.SetTotal(6);
        printer.StageEnd = TimeSpan.FromHours(1);
        printer.SetTotal(3);
        Assert.That(printer.Completed, Is.EqualTo(3));
        Assert.That(printer.StageEnd, Is.Null);

        printer.SetTotal(0);
        Assert.That(printer.Total, Is.EqualTo(1));
        printer.SetTotal(NuclearRules.MaxStages + 5);
        Assert.That(printer.Total, Is.EqualTo(NuclearRules.MaxStages));
        Assert.That(printer.Progress(TimeSpan.Zero), Is.EqualTo(1f / NuclearRules.MaxStages));
    }

    [Test]
    public void CorruptedReactorsHoldOffCollapseButMakeNoLarva()
    {
        var cycle = new NuclearHiveCycle();
        cycle.Tick(TimeSpan.Zero, 0, 100, 1, 0);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(5), 0, 100, 1, 0), Is.Zero);
        Assert.That(cycle.CollapseAt, Is.EqualTo(TimeSpan.FromMinutes(10)));

        // A corrupted reactor cancels the countdown, and keeps it off, without producing larva.
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(6), 0, 100, 1, 0, corruptedReactors: 1), Is.Zero);
        Assert.That(cycle.CollapseAt, Is.Null);
        Assert.That(cycle.Tick(TimeSpan.FromMinutes(30), 0, 100, 1, 0, corruptedReactors: 1), Is.Zero);
        Assert.That(cycle.CollapseAt, Is.Null);

        // Losing it starts the countdown again at once, as losing the last structure would.
        cycle.Tick(TimeSpan.FromMinutes(31), 0, 100, 1, 0);
        Assert.That(cycle.CollapseAt, Is.EqualTo(TimeSpan.FromMinutes(36)));
    }
}
