using WattLedger.Core.Models;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class QuickPreviewTests
{
    private static readonly LedgerStatus Reading = new()
    {
        Battery = new BatterySnapshot
        {
            IsDischarging = true,
            Percent = 73,
            DischargeMw = 8450
        },
        Timestamp = new DateTimeOffset(DateTime.Today.AddHours(10)),
        EstimatedRemainingHours = 6.3
    };

    [Fact]
    public void Error_or_missing_reading_never_reuses_a_stale_value()
    {
        foreach (var preview in new[] { QuickPreview.From(null), QuickPreview.From(Reading, true), QuickPreview.From(Reading, false, true) })
        {
            Assert.Null(preview.Level);
            Assert.False(preview.Charging);
            Assert.Equal("—", preview.Power);
            Assert.Empty(preview.Estimate);
            Assert.Equal("—", preview.EstimateDisplay);
            Assert.Empty(preview.Updated);
        }
    }

    [Fact]
    public void Charging_shows_time_to_full_and_marks_estimated_percentage()
    {
        var view = QuickPreview.From(new LedgerStatus
        {
            Battery = new BatterySnapshot
            {
                IsCharging = true,
                Percent = 50,
                PercentIsEstimated = true,
                ChargeMw = 10000,
                RemainingCapacityMwh = 20000,
                FullChargeCapacityMwh = 40000
            }
        });
        Assert.Equal("≈50%", view.Battery);
        Assert.True(view.Charging);
        Assert.Equal($"−{10:0.0} W", view.Power);
        Assert.Equal(AppText.Format("About {0:0.0} h until full", 2), view.Estimate);
    }

    [Fact]
    public void Hover_text_includes_live_values_and_drops_stale_values_on_failure()
    {
        var reading = QuickPreview.From(Reading);
        Assert.StartsWith("WattLedger\n73%", reading.PanelText);
        Assert.Contains(reading.Power, reading.PanelText);
        Assert.Contains(reading.Estimate, reading.PanelText);
        Assert.Contains(reading.Updated, reading.PanelText);
        Assert.DoesNotContain("73%", QuickPreview.From(Reading, samplingError: true).PanelText);
    }
}
