using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

    [AvaloniaFact]
    public void Live_updates_and_dashboard_action_work_without_a_sampler()
    {
        var opened = false;
        var preview = new PreviewWindow(() => opened = true);
        preview.Refresh(QuickPreview.From(Reading));
        preview.Show();
        try
        {
            Assert.Equal(WindowDecorations.None, preview.WindowDecorations);
            Assert.Equal(360, preview.Width);
            Assert.Equal(new CornerRadius(18), Assert.IsType<Border>(preview.Content).CornerRadius);
            var gauge = preview.GetVisualDescendants().OfType<BatteryGlyph>().Single();
            Assert.Equal(68, gauge.Width);
            Assert.Equal(36, gauge.Height);
            var labels = preview.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Contains(labels, label => label.Text == "73%" && label.FontSize == 36);
            Assert.Contains(labels, label => label.Text == AppText.Get("Live power"));
            Assert.Contains(labels, label => label.Text == AppText.Get("Estimate"));
            var close = preview.GetVisualDescendants().OfType<Button>().Single(button => !button.IsDefault);
            Assert.Equal(AppText.Get("Close"), AutomationProperties.GetName(close));
            if (Environment.GetEnvironmentVariable("WATTLEDGER_PREVIEW_SCREENSHOT") is { Length: > 0 } path)
            {
                preview.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(preview.Bounds.Size, 1));
                bitmap.Render(preview);
                using var output = File.Create(path);
                bitmap.Save(output, PngBitmapEncoderOptions.Default);
            }
            preview.Refresh(QuickPreview.From(null));
            Assert.DoesNotContain(labels, label => label.Text == "73%");
            Assert.Contains(labels, label => label.Text == "—" && label.FontSize == 36);
            Assert.Contains(labels, label => label.Text == AppText.Get("Waiting for the first sample"));
            var open = preview.GetVisualDescendants().OfType<Button>().Single(button => button.IsDefault);
            Assert.Equal(36, open.Height);
            Assert.Equal(AppText.Get("Open WattLedger"), open.Content);
            open.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(opened);
            Assert.False(preview.IsVisible);
        }
        finally { if (preview.IsVisible) preview.Close(); }
    }

    [AvaloniaFact]
    public void Escape_dismisses_the_preview_without_opening_the_dashboard()
    {
        var opened = false;
        var preview = new PreviewWindow(() => opened = true);
        preview.Refresh(QuickPreview.From(null));
        preview.Show();
        try
        {
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.False(preview.IsVisible);
            Assert.False(opened);
        }
        finally { if (preview.IsVisible) preview.Close(); }
    }
}
