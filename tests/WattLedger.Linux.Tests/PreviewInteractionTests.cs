using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;

namespace WattLedger.Linux.Tests;

public sealed class PreviewInteractionTests
{
    [Fact]
    public void Dashboard_centers_on_its_display_and_tray_uses_the_work_area_corner()
    {
        var work = new PixelRect(-1920, 40, 1920, 1040);
        var owner = new PixelRect(-1700, 100, 1000, 800);
        var size = new PixelSize(360, 300);
        Assert.Equal(new PixelPoint(-1380, 350), PreviewWindow.PositionFor(work, owner, size, false, 12));
        Assert.Equal(new PixelPoint(-372, 52), PreviewWindow.PositionFor(work, owner, size, true, 12));
        Assert.Equal(new PixelPoint(-360, 780), PreviewWindow.PositionFor(work,
            new PixelRect(-160, 850, 960, 600), size, false, 12));
    }

    [AvaloniaFact]
    public async Task Preview_reuses_the_window_and_restoring_closes_it_without_resetting_navigation()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-preview-");
        using var service = new WattLedgerService(Path.Combine(root.FullName, "ledger.sqlite"));
        service.Database.Initialize();
        var window = new MainWindow(service, false, () => { }, monitorTrayHost: false);
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SessionsButton")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var chart = window.GetVisualDescendants().OfType<PowerChart>().Single();
            Assert.False(chart.IsEffectivelyVisible);
            var panel = Assert.IsType<PreviewWindow>(window.OpenPreview(fromTray: true));
            Assert.True(panel.DismissOnDeactivate);
            Assert.Same(panel, window.OpenPreview(fromTray: false));
            Assert.False(panel.DismissOnDeactivate);
            Assert.True(panel.IsVisible);
            window.ShowWindow();
            Assert.False(panel.IsVisible);
            Assert.False(chart.IsEffectivelyVisible);
        }
        finally
        {
            await window.DisposeAsync();
            window.Hide();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            root.Delete(true);
        }
    }
}
