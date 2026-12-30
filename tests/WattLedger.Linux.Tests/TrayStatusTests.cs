using WattLedger.Core.Models;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class TrayStatusTests
{
    [Theory]
    [InlineData(true, "+")]
    [InlineData(false, "−")]
    public void Rates_follow_chart_signs_and_mark_estimated_percent(bool discharge, string sign)
    {
        var status = new LedgerStatus
        {
            Battery = new BatterySnapshot
            {
                IsDischarging = discharge,
                IsCharging = !discharge,
                Percent = 41,
                PercentIsEstimated = true,
                DischargeMw = discharge ? 4200L : null,
                ChargeMw = discharge ? null : 4200L
            }
        };

        Assert.Equal($"WattLedger · ≈41% · {sign}{4.2:0.0} W", TrayStatus.Describe(status, false, false));
    }

    [Fact]
    public void Missing_rate_does_not_display_a_recent_average_as_measured_power()
    {
        var status = new LedgerStatus
        {
            Battery = new BatterySnapshot { IsCharging = true, IsAcOnline = true },
            RecentAverageWatts = -9.5
        };

        Assert.Equal($"WattLedger · — · {AppText.Get("Charging")}", TrayStatus.Describe(status, false, false));
        Assert.Equal("WattLedger", TrayStatus.Describe(null, false, false));
    }

    [Fact]
    public void Startup_failure_has_priority_over_transient_errors_and_old_readings()
    {
        var status = new LedgerStatus { Battery = new BatterySnapshot { Percent = 86, IsAcOnline = true } };

        Assert.Equal(AppText.Get("WattLedger · not recording"), TrayStatus.Describe(status, true, true));
        Assert.Equal(AppText.Get("WattLedger · sampling error"), TrayStatus.Describe(status, false, true));
        Assert.Equal($"WattLedger · 86% · {AppText.Get("AC")}", TrayStatus.Describe(status, false, false));
    }

    [Fact]
    public async Task Losing_the_host_or_bus_only_reports_real_state_changes()
    {
        await using var detector = new TrayHostDetector();
        var states = new List<bool>();
        detector.AvailabilityChanged += (_, state) => states.Add(state);
        Assert.Null(detector.IsAvailable);
        detector.SetAvailability(true);
        detector.SetAvailability(true);
        detector.NotifyConnectionLost();
        detector.NotifyConnectionLost();
        Assert.False(detector.IsAvailable);
        detector.SetAvailability(true);
        await detector.DisposeAsync();
        Assert.False(detector.IsAvailable);
        Assert.Equal([true, false, true, false], states);
    }
}
