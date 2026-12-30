using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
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
        Timestamp = DateTimeOffset.Now,
        EstimatedRemainingHours = 5.2
    };

    [Fact]
    public void Error_or_missing_reading_never_reuses_a_stale_value()
    {
        foreach (var preview in new[] { QuickPreview.From(null), QuickPreview.From(Reading, true), QuickPreview.From(Reading, false, true) })
        {
            Assert.Null(preview.Level);
            Assert.Equal("—", preview.Power);
            Assert.Empty(preview.Estimate);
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
        Assert.Equal($"−{10:0.0} W", view.Power);
        Assert.Equal(AppText.Format("About {0:0.0} h until full", 2), view.Estimate);
    }

    [AvaloniaFact]
    public void Live_updates_and_dashboard_action_work_without_a_sampler()
    {
        var opened = false;
        var preview = new PreviewWindow(() => opened = true);
        preview.Refresh(QuickPreview.From(Reading));
        preview.Show();
        try
        {
            var gauge = preview.GetVisualDescendants().OfType<ProgressBar>().Single();
            Assert.Equal(73, gauge.Value);
            if (Environment.GetEnvironmentVariable("WATTLEDGER_PREVIEW_SCREENSHOT") is { Length: > 0 } path)
            {
                preview.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(preview.Bounds.Size, 1));
                bitmap.Render(preview);
                using var output = File.Create(path);
                bitmap.Save(output, PngBitmapEncoderOptions.Default);
            }
            preview.Refresh(QuickPreview.From(null));
            Assert.False(gauge.IsVisible);
            var open = preview.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault);
            open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(opened);
            Assert.False(preview.IsVisible);
        }
        finally { if (preview.IsVisible) preview.Close(); }
    }
}
