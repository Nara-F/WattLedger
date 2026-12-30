using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Processes;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class SettingsPageTests
{
    [AvaloniaFact]
    public async Task Settings_preserve_dashboard_and_only_record_when_requested()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-settings-");
        var preference = new RecordingPreference(Path.Combine(root.FullName, "preferences.json"));
        var original = AppText.CurrentLanguage;
        var language = new LanguagePreference(preference.FilePath);
        using var service = new WattLedgerService(Path.Combine(root.FullName, "ledger.sqlite"));
        var db = service.Database;
        db.Initialize();
        var start = new DateTimeOffset(DateTime.Today);
        db.InsertAppCpuSamples([new(start, "firefox", 426, 3, 7), new(start, "chrome", 311, 4, 7), new(start, "code", 202, 2, 7),
            new(start, "spotify", 167, 1, 7), new(start, "slack", 98, 2, 7), new(start, "soffice", 68, 1, 7)]);
        db.InsertAppEnergySamples(
        [
            new(start, "chrome", 0.82, 311, "core", AppEnergyAttribution.ModelVersion, 7),
            new(start, "firefox", 1.25, 426, "core", AppEnergyAttribution.ModelVersion, 7),
            new(start, "code", 0.56, 202, "core", AppEnergyAttribution.ModelVersion, 7),
            new(start, "spotify", 0.45, 167, "core", AppEnergyAttribution.ModelVersion, 7),
            new(start, "slack", 0.28, 98, "core", AppEnergyAttribution.ModelVersion, 7)
        ]);
        db.UpsertSession(new SessionRecord
        {
            Type = "Battery",
            Start = start.AddHours(8),
            End = start.AddHours(10),
            StartPercent = 96,
            EndPercent = 73,
            EnergyWh = 16.8,
            AverageWatts = 8.4
        });
        AppText.Initialize(language);
        AppText.SetLanguage(AppLanguage.SimplifiedChinese);
        if (Environment.GetEnvironmentVariable("WATTLEDGER_SETTINGS_SCREENSHOT_DIR") is { Length: > 0 })
        {
            ThemeResources.Refresh(Application.Current!);
            for (var i = 0; i <= 360; i++)
            {
                db.InsertSample(new SampleRecord
                {
                    Timestamp = start.AddHours(8).AddSeconds(i * 20),
                    IsDischarging = true,
                    PowerState = "Battery",
                    DischargeMw = (long)(1000 * (8 + 3 * Math.Sin(i / 22d) + 1.4 * Math.Sin(i / 5d) + (i % 57 < 5 ? 5 : 0))),
                    BatteryPercent = 96 - i * 23 / 360
                });
            }
        }
        var window = new MainWindow(service, false, () => { }, monitorTrayHost: false, recordingPreference: preference)
        {
            Width = 1080,
            Height = 800
        };
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            window.OnStatusUpdated(service, new LedgerStatus
            {
                Battery = new BatterySnapshot
                {
                    BatteryCount = 1,
                    Percent = 73,
                    IsDischarging = true,
                    DischargeMw = 8450,
                    RemainingCapacityMwh = 53300,
                    FullChargeCapacityMwh = 73000,
                    DesignCapacityMwh = 75000
                },
                Timestamp = start.AddHours(10),
                RecentAverageWatts = 8.4,
                EstimatedRemainingHours = 6.3
            });
            Dispatcher.UIThread.RunJobs();
            var chart = window.GetVisualDescendants().OfType<PowerChart>().Single();
            var analysis = window.GetVisualDescendants().OfType<Expander>().Single(x => x.Name == "SelectionAnalysis");
            analysis.IsExpanded = true;
            window.UpdateLayout();
            var fields = window.GetVisualDescendants().OfType<TextBox>().Where(x => x.Classes.Contains("time")).ToArray();
            Assert.Equal(2, fields.Length);
            Assert.All(fields, field => Assert.Equal(32, field.Bounds.Height));
            Assert.Equal(fields[0].Bounds.Width, fields[1].Bounds.Width);
            Capture(window, "overview");
            window.Width = 800;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var overview = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "OverviewButton");
            Assert.True(overview.Bounds.Width < 68);
            Assert.Equal("概览", Avalonia.Automation.AutomationProperties.GetName(overview));
            Capture(window, "compact");
            window.Width = 1080;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.True(overview.Bounds.Width > 100);
            Click("ApplicationsButton");
            window.UpdateLayout();
            Assert.False(chart.IsEffectivelyVisible);
            var group = window.GetVisualDescendants().OfType<CheckBox>().Single(x => x.Name == "GroupApps");
            group.IsChecked = true;
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "浏览器（2）");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.Contains('%') == true && text.Text.Contains('·'));
            Capture(window, "applications");
            Click("OpenSettings");
            Click("CloseSettings");
            Assert.True(group.IsEffectivelyVisible);
            Click("SessionsButton");
            window.UpdateLayout();
            Capture(window, "sessions");
            Click("OverviewButton");
            window.UpdateLayout();
            void Click(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("OpenSettings");
            window.Height = 680;
            window.Width = 980;
            window.UpdateLayout();
            var recording = window.GetVisualDescendants().OfType<ToggleSwitch>().Single(x => x.Name == "RecordAppUsage");
            Assert.False(recording.IsChecked);
            Assert.False(preference.Load());
            recording.IsChecked = true;
            Click("RecordAppUsage");
            Assert.True(preference.Load());
            Assert.Equal(AppLanguage.SimplifiedChinese, language.Load());
            Capture(window, "settings");
            Assert.Null(recording.KnobTransitions);
            window.Classes.Add("motion");
            Assert.NotNull(recording.KnobTransitions);
            Click("OverviewButton");
            Click("OpenSettings");
            window.Classes.Remove("motion");
            Assert.Null(recording.KnobTransitions);
            Assert.Equal(1, window.GetVisualDescendants().OfType<ScrollViewer>().Single(x => x.Name == "SettingsPage").Opacity);
            recording.IsChecked = false;
            Click("RecordAppUsage");
            Assert.False(preference.Load());
            Click("CloseSettings");
            Assert.True(group.IsChecked);
            Assert.True(chart.IsEffectivelyVisible);
        }
        finally
        {
            await window.DisposeAsync();
            window.Hide();
            AppText.SetLanguage(original);
            AppText.Initialize();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            root.Delete(true);
        }
    }

    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("WATTLEDGER_SETTINGS_SCREENSHOT_DIR") is not { Length: > 0 } directory) return;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.Bounds.Size, 1));
        bitmap.Render(window);
        using var output = File.Create(Path.Combine(directory, name + ".png"));
        bitmap.Save(output, PngBitmapEncoderOptions.Default);
    }
}
