using System.Text.Json;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Native;
using WattLedger.Core.Reporting;
using WattLedger.Core.Time;

namespace WattLedger.Core.Tests;

public sealed class HistoryTests
{
    private static readonly DateOnly Day = new(2026, 10, 20);
    private static readonly DateTimeOffset Midnight = LocalDay.Start(Day);

    [Theory]
    [InlineData(20, true, true)]
    [InlineData(60, false, false)]
    [InlineData(61, false, true)]
    public void Windows_provider_distinguishes_event_pairs_from_a_sampling_stall(
        int seconds, bool confirmed, bool isGap)
    {
        var tracker = new SessionTracker();
        tracker.Add(Sample(Midnight, 50_000));
        var result = tracker.Add(Sample(Midnight.AddSeconds(seconds), 49_990), "ModernStandby", confirmed);
        if (!isGap)
        {
            Assert.Empty(result.Completed);
            Assert.Equal(seconds, result.Current!.DurationSeconds);
            return;
        }

        var gap = Assert.Single(result.Completed);
        Assert.Equal("SleepGap", gap.Type);
        Assert.Equal(confirmed, gap.IsSleepConfirmed);
        Assert.True(gap.IsBatterySleep);
        Assert.True(gap.HasEnergy);
    }

    [Fact]
    public void Windows_capacity_requires_every_enumerated_pack_and_preserves_measured_zero()
    {
        Assert.Null(BatteryReader.TotalCapacity([], 0));
        Assert.Null(BatteryReader.TotalCapacity([20_000, null], 2));
        Assert.Null(BatteryReader.TotalCapacity([20_000], 2));
        Assert.Equal(0L, BatteryReader.TotalCapacity([0], 1));
        Assert.Equal(20_000L, BatteryReader.TotalCapacity([0, 20_000], 2));
        Assert.Equal(40_000L, BatteryReader.TotalCapacity([20_000, 20_000], 2));
    }

    [Theory]
    [InlineData("ModernStandby", "Battery")]
    [InlineData("SleepGap", "Suspend/resume event confirmed; battery state; energy estimated from capacity change")]
    public void Legacy_wake_only_power_evidence_preserves_energy_but_never_qualifies_for_a_battery_mean(
        string type, string note)
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var db = fixture.Database;
        db.UpsertSession(Gap(Midnight, Midnight.AddHours(1), 47_000) with { Type = type, Note = note });
        db.UpsertSession(Gap(Midnight.AddHours(1), Midnight.AddHours(3), 49_000));
        var history = ReportBuilder.BuildHistory(db, Midnight.AddHours(4));
        Assert.False(history.SleepSessions[1].IsBatterySleep);
        Assert.True(history.SleepSessions[0].IsBatterySleep);
        var daily = Assert.Single(history.Days);
        Assert.Equal(4, daily.StandbyWh);
        Assert.Equal(0.5, daily.AverageStandbyWatts);
    }

    [Fact]
    public void Charging_evidence_excludes_a_gap_even_when_the_ac_flag_is_false()
    {
        var tracker = new SessionTracker();
        tracker.Add(Sample(Midnight, 50_000) with { IsCharging = true, IsDischarging = false });
        var result = tracker.Add(Sample(Midnight.AddHours(2), 49_000), "SleepGap", true);
        Assert.False(Assert.Single(result.Completed).IsBatterySleep);
    }

    [Fact]
    public void History_keeps_the_entire_overnight_gap_but_splits_daily_energy_once()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var database = fixture.Database;
        var start = Midnight.AddHours(-1);
        var wake = Midnight.AddHours(7);
        database.UpsertSession(Gap(start, wake, 46_000));
        Assert.Equal(0, database.GetSampleCount());

        var today = ReportBuilder.BuildHistory(database, wake, 1);
        var gap = Assert.Single(today.SleepSessions);
        Assert.Same(gap, today.LastSleep);
        Assert.Equal(start, gap.Start);
        Assert.Equal(wake, gap.End);
        Assert.Equal(8 * 3600, gap.DurationSeconds);
        Assert.Equal(4, gap.EnergyWh);
        Assert.True(gap.IsSleepConfirmed);
        Assert.Equal(3.5, Assert.Single(today.Days).StandbyWh, 8);

        var week = ReportBuilder.BuildHistory(database, wake);
        Assert.Single(week.SleepSessions);
        Assert.Equal(new[] { Day, Day.AddDays(-1) }, week.Days.Select(d => d.Date));
        Assert.Equal(4, week.Days.Sum(d => d.DischargeWh), 8);
        Assert.All(week.Days, d => Assert.Equal(0.5, d.AverageStandbyWatts, 8));
    }

    [Fact]
    public void History_includes_a_midnight_resume_and_omits_future_resumes()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var database = fixture.Database;
        database.UpsertSession(Gap(Midnight.AddHours(-3), Midnight.AddHours(-2), 49_900));
        database.UpsertSession(Gap(Midnight.AddHours(-1), Midnight, 49_900));
        database.UpsertSession(Gap(Midnight.AddHours(1), Midnight.AddHours(2), 49_000));
        var report = ReportBuilder.BuildHistory(database, Midnight, 1);
        Assert.Empty(report.Days);
        Assert.Equal(Midnight, Assert.Single(report.SleepSessions).End);
        var next = ReportBuilder.BuildHistory(database, Midnight.AddHours(2), 1);
        Assert.Equal(Midnight.AddHours(2), next.LastSleep!.End);
        Assert.Equal(2, next.SleepSessions.Count);
        Assert.Equal(1, Assert.Single(next.Days).StandbyWh);
    }

    [Fact]
    public void Missing_capacity_is_unknown_in_the_legacy_ledger_history_and_exports()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var database = fixture.Database;
        database.UpsertSession(new SessionRecord
        {
            Start = Midnight,
            End = Midnight.AddHours(1),
            Type = "ModernStandby",
            Note = "Battery",
            StartRemainingMwh = 50_000
        });

        var day = ReportBuilder.BuildDay(database, Day);
        var history = ReportBuilder.BuildHistory(database, Midnight.AddHours(2));
        var daily = Assert.Single(history.Days);
        var gap = Assert.Single(history.SleepSessions);
        Assert.True(gap.IsSleepGap);
        Assert.False(gap.HasEnergy);
        Assert.False(gap.IsSleepConfirmed);
        Assert.Equal(3600, daily.InferredSeconds);
        Assert.Equal(daily.InferredSeconds, day.InferredSeconds);
        Assert.True(day.StandbyEnergyIncomplete);
        Assert.True(daily.StandbyEnergyIncomplete);
        Assert.False(day.HasStandbyAverage);
        Assert.False(daily.HasStandbyAverage);

        var markdown = database.DatabasePath + ".md";
        var json = database.DatabasePath + ".json";
        ReportBuilder.ExportMarkdown(day, markdown);
        ReportBuilder.ExportJson(day, json);
        Assert.Contains("| unavailable | unavailable |", File.ReadAllText(markdown));
        using var doc = JsonDocument.Parse(File.ReadAllText(json));
        Assert.False(doc.RootElement.GetProperty("Sessions")[0].GetProperty("HasEnergy").GetBoolean());
    }

    [Fact]
    public void Standby_mean_excludes_ac_source_changes_and_gains_but_includes_a_known_zero()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var db = fixture.Database;
        db.UpsertSession(Gap(Midnight, Midnight.AddHours(1), 49_000));
        db.UpsertSession(Gap(Midnight.AddHours(1), Midnight.AddHours(2), 50_000));
        db.UpsertSession(Gap(Midnight.AddHours(2), Midnight.AddHours(9), 50_000, true, true));
        db.UpsertSession(Gap(Midnight.AddHours(9), Midnight.AddHours(10), 49_500, true, false));
        db.UpsertSession(Gap(Midnight.AddHours(10), Midnight.AddHours(11), 51_000));

        var day = ReportBuilder.BuildDay(db, Day);
        var summary = Assert.Single(ReportBuilder.BuildHistory(db, Midnight.AddHours(12)).Days);
        Assert.True(day.HasStandbyAverage);
        Assert.True(summary.HasStandbyAverage);
        Assert.Equal(0.5, day.AverageStandbyWatts);
        Assert.Equal(day.AverageStandbyWatts, summary.AverageStandbyWatts);
        Assert.Equal(11 * 3600, summary.StandbySeconds);
        Assert.Equal(2 * 3600, summary.BatteryStandbySeconds);
        Assert.Equal(0, summary.InferredSeconds);
        Assert.Equal(1.5, summary.DischargeWh);
        Assert.Equal(1, summary.ChargeWh);
    }

    [Fact]
    public void Empty_history_has_no_synthetic_days_or_last_sleep_and_bounds_the_window()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var db = fixture.Database;
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportBuilder.BuildHistory(db, Midnight, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportBuilder.BuildHistory(db, Midnight, 367));
        var report = ReportBuilder.BuildHistory(db, Midnight, 366);
        Assert.Empty(report.Days);
        Assert.Empty(report.SleepSessions);
        Assert.Null(report.LastSleep);
    }

    private static SessionRecord Gap(DateTimeOffset start, DateTimeOffset end, long remaining,
        bool acBefore = false, bool acAfter = false)
    {
        var tracker = new SessionTracker();
        tracker.Add(Sample(start, 50_000, acBefore));
        return Assert.Single(tracker.Add(Sample(end, remaining, acAfter), "SleepGap", true).Completed);
    }

    private static SampleRecord Sample(DateTimeOffset time, long remaining, bool ac = false) => new()
    {
        Timestamp = time,
        IsAcOnline = ac,
        IsDischarging = !ac,
        RemainingMwh = remaining
    };
}
