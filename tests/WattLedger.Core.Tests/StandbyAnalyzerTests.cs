using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Reporting;

namespace WattLedger.Core.Tests;

public sealed class StandbyAnalyzerTests
{
    private static SessionRecord Sleep(int daysAgo, double watts, double hours = 8)
    {
        var end = new DateTimeOffset(2026, 7, 20, 6, 0, 0, TimeSpan.FromHours(8)).AddDays(-daysAgo);
        return new SessionRecord
        {
            Start = end.AddHours(-hours),
            End = end,
            Type = "SleepGap",
            Note = "Suspend/resume event confirmed; battery at both endpoints; energy estimated from capacity change",
            StartRemainingMwh = 50_000,
            EndRemainingMwh = 50_000 - (long)Math.Round(watts * hours * 1000),
            EnergyWh = watts * hours,
            AverageWatts = watts
        };
    }

    [Fact]
    public void Empty_and_active_intervals_are_not_sleep()
    {
        Assert.Null(StandbyAnalyzer.Analyze([]));
        Assert.Null(StandbyAnalyzer.Analyze([Sleep(1, 3) with { Type = "Battery" }, Sleep(0, 1, 0)]));
    }

    [Fact]
    public void Uses_event_confirmed_gaps_from_the_persisted_history()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var wake = new DateTimeOffset(2026, 12, 20, 7, 0, 0, TimeSpan.FromHours(-8));
        for (var day = 0; day < 4; day++)
        {
            var tracker = new SessionTracker();
            var end = wake.AddDays(-day);
            tracker.Add(new SampleRecord { Timestamp = end.AddHours(-8), RemainingMwh = 50_000 });
            var sample = new SampleRecord { Timestamp = end, RemainingMwh = day == 0 ? 42_000 : 48_000 };
            var gap = Assert.Single(tracker.Add(sample, "SleepGap", gapConfirmedBySuspendEvents: true).Completed);
            fixture.Database.UpsertSession(gap);
        }
        var history = ReportBuilder.BuildHistory(fixture.Database, wake);
        var result = StandbyAnalyzer.Analyze(history.SleepSessions);
        Assert.NotNull(result);
        Assert.Equal(wake, result.Session.End);
        Assert.Equal(0.25, result.BaselineWatts);
        Assert.True(result.IsAnomaly);
    }

    [Fact]
    public void Compares_latest_intact_overnight_to_seven_most_recent_eligible_intervals()
    {
        var latest = Sleep(0, 1.25);
        var result = StandbyAnalyzer.Analyze([
            Sleep(6, 0.4), Sleep(7, 0.5), Sleep(10, 0.7), Sleep(2, 0.1), latest,
            Sleep(3, 0.2), Sleep(9, 0.6), Sleep(5, 0.3), Sleep(11, 4),
            Sleep(8, 4, 0.25), Sleep(4, 4) with { Note = "Inferred sleep gap; battery at both endpoints;" },
            Sleep(1, 4) with { EndRemainingMwh = null }
        ]);
        Assert.NotNull(result);
        Assert.Same(latest, result.Session);
        Assert.Equal(7, result.SampleCount);
        Assert.Equal(0.4, result.BaselineWatts);
        Assert.Equal(StandbyStatus.Elevated, result.Status);
        Assert.True(result.IsAnomaly);
    }

    [Fact]
    public void Earlier_samples_must_not_overlap_or_include_AC_and_negative_deltas()
    {
        var latest = Sleep(0, 1);
        var previous = Sleep(1, 0.2);
        var result = StandbyAnalyzer.Analyze([
            previous, previous, latest, latest with { End = latest.End.AddSeconds(-1) },
            Sleep(2, 0.1) with { Note = "Suspend/resume event confirmed; AC state;" },
            Sleep(3, -0.2), Sleep(4, 0.2)
        ]);
        Assert.NotNull(result);
        Assert.Equal(StandbyStatus.InsufficientHistory, result.Status);
        Assert.Equal(2, result.SampleCount);
        Assert.Null(result.BaselineWatts);
        Assert.False(result.IsAnomaly);
    }

    [Fact]
    public void Ineligible_latest_record_explains_why_instead_of_replaying_a_previous_alarm()
    {
        var latest = Sleep(0, 1);
        void Check(SessionRecord sample, StandbyStatus reason)
        {
            var result = StandbyAnalyzer.Analyze([sample, Sleep(1, 2), Sleep(2, 0.3), Sleep(3, 0.2), Sleep(4, 0.2)]);
            Assert.NotNull(result);
            Assert.Same(sample, result.Session);
            Assert.Equal(reason, result.Status);
            Assert.False(result.IsAnomaly);
        }

        Check(latest with { Type = "ModernStandby", Note = "Battery" }, StandbyStatus.Unconfirmed);
        Check(latest with { Note = "Inferred sleep gap; battery at both endpoints;" }, StandbyStatus.Unconfirmed);
        Check(latest with { Note = "Suspend/resume event confirmed; battery state;" }, StandbyStatus.NotOnBattery);
        Check(latest with { Note = "Suspend/resume event confirmed; AC state;" }, StandbyStatus.NotOnBattery);
        Check(latest with { StartRemainingMwh = null }, StandbyStatus.MissingEnergy);
        Check(latest with { AverageWatts = double.NaN }, StandbyStatus.MissingEnergy);
        Check(Sleep(0, 1, 0.99), StandbyStatus.TooShort);
    }

    [Theory]
    [InlineData(0, 0.29, false)]
    [InlineData(0, 0.30, true)]
    [InlineData(0.1, 0.3, false)]
    [InlineData(0.8, 1.2, true)]
    [InlineData(1, 1.4, false)]
    [InlineData(1, 1.5, true)]
    public void Requires_both_absolute_and_relative_increase(double baseline, double current, bool elevated)
    {
        var result = StandbyAnalyzer.Analyze([
            Sleep(0, current, 1), Sleep(1, baseline), Sleep(2, baseline), Sleep(3, baseline)
        ]);
        Assert.NotNull(result);
        Assert.Equal(elevated, result.IsAnomaly);
        Assert.Equal(elevated ? StandbyStatus.Elevated : StandbyStatus.Normal, result.Status);
    }

    [Fact]
    public void Even_sized_history_averages_middle_pair()
    {
        var result = StandbyAnalyzer.Analyze([
            Sleep(0, 1.25), Sleep(1, 0.25), Sleep(2, 0.1), Sleep(3, 2), Sleep(4, 0.75)
        ]);
        Assert.Equal(0.5, result!.BaselineWatts);
    }
}
