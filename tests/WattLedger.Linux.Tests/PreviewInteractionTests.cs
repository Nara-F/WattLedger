using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class PreviewInteractionTests
{
    [Fact]
    public void Gnome_companion_installs_locally_with_the_expected_id()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-gnome-");
        try
        {
            GnomePreviewInstaller.Install(root.FullName);
            var path = Path.Combine(root.FullName, "gnome-shell", "extensions", GnomePreviewInstaller.Uuid);
            Assert.Contains(GnomePreviewInstaller.Uuid, File.ReadAllText(Path.Combine(path, "metadata.json")));
            Assert.Contains("notify::hover", File.ReadAllText(Path.Combine(path, "extension.js")));
        }
        finally { root.Delete(true); }
    }

    [AvaloniaFact]
    public async Task Hover_and_close_actions_persist_and_tray_restores_navigation()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-preview-");
        var prefs = new RecordingPreference(Path.Combine(root.FullName, "preferences.json"));
        var close = new ClosePreference(prefs.FilePath);
        using var service = new WattLedgerService(Path.Combine(root.FullName, "ledger.sqlite"));
        service.Database.Initialize();
        var quit = false;
        var detector = new TrayHostDetector();
        var window = new MainWindow(service, false, () => quit = true, false, detector, prefs);
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(b => b.Name == name);
            void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(CloseAction.Tray, close.Load());
            detector.SetAvailability(false);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.IsVisible);
            Assert.False(quit);
            detector.SetAvailability(true);
            Click("SessionsButton");
            var chart = window.GetVisualDescendants().OfType<PowerChart>().Single();
            Assert.False(chart.IsEffectivelyVisible);
            var button = Find<Button>("SessionsButton");
            ToolTip.SetIsOpen(button, true);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.False(ToolTip.GetIsOpen(button));
            Assert.False(window.IsVisible);
            Assert.False(quit);
            window.ShowWindow();
            Assert.False(chart.IsEffectivelyVisible);
            Click("OpenSettings");
            window.UpdateLayout();
            var toggle = Find<ToggleSwitch>("TrayHoverPreview");
            Assert.False(toggle.IsChecked);
            toggle.IsChecked = true;
            Click("TrayHoverPreview");
            Assert.True(prefs.LoadTrayPreview());
            Find<ComboBox>("CloseActionSelector").SelectedItem = CloseAction.Quit;
            Assert.Equal(CloseAction.Quit, close.Load());
            Assert.True(prefs.LoadTrayPreview());
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.True(quit);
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
