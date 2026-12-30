using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class HistoryPanelTests
{
    [Fact]
    public void Alert_preference_is_opt_in_and_independent_of_recording()
    {
        var root = Directory.CreateTempSubdirectory("wl-alerts");
        try
        {
            var prefs = new RecordingPreference(Path.Combine(root.FullName, "prefs.json"));
            Assert.False(prefs.LoadStandbyAlerts());
            prefs.Save(true);
            Assert.False(prefs.LoadStandbyAlerts());
            prefs.SaveStandbyAlerts(true);
            Assert.True(prefs.Load());
            prefs.Save(false);
            Assert.True(new RecordingPreference(prefs.FilePath).LoadStandbyAlerts());
        }
        finally { root.Delete(recursive: true); }
    }

    [AvaloniaFact]
    public async Task Complete_sleep_and_daily_totals_are_kept_separate_and_retranslate()
    {
        var root = Directory.CreateTempSubdirectory("wl-history");
        var original = AppText.CurrentLanguage;
        using var service = new WattLedgerService(Path.Combine(root.FullName, "test.db"));
        MainWindow? window = null;
        try
        {
            AppText.Initialize(new LanguagePreference(Path.Combine(root.FullName, "prefs.json")));
            AppText.SetLanguage(AppLanguage.English);
            service.Initialize();
            var end = new DateTimeOffset(DateTime.Today.AddDays(-1).AddHours(7));
            for (var i = 0; i < 5; i++)
            {
                var wh = i == 0 ? 8 : 3;
                service.Database.UpsertSession(new SessionRecord
                {
                    Start = end.AddDays(-i).AddHours(-8),
                    End = end.AddDays(-i),
                    StartPercent = 80,
                    EndPercent = 80 - wh * 2,
                    StartRemainingMwh = 40000,
                    EndRemainingMwh = 40000 - wh * 1000,
                    Type = "SleepGap",
                    Note = "Suspend/resume event confirmed; battery at both endpoints; energy estimated from capacity change",
                    EnergyWh = wh,
                    AverageWatts = wh / 8.0
                });
            }
            if (Environment.GetEnvironmentVariable("WATTLEDGER_HISTORY_SCREENSHOT") is { Length: > 0 })
            {
                ThemeResources.Refresh(Application.Current!);
                var morning = new DateTimeOffset(DateTime.Today.AddHours(8));
                service.Database.UpsertSession(new SessionRecord
                {
                    Type = "Battery",
                    Start = morning,
                    End = morning.AddHours(2),
                    StartPercent = 96,
                    EndPercent = 64,
                    EnergyWh = 16,
                    AverageWatts = 8
                });
                for (var i = 0; i <= 120; i++)
                    service.Database.InsertSample(new SampleRecord
                    {
                        Timestamp = morning.AddMinutes(i),
                        IsDischarging = true,
                        PowerState = "Battery",
                        DischargeMw = 8000,
                        BatteryPercent = 96 - i * 32 / 120
                    });
            }
            window = new MainWindow(service, false, () => { }, monitorTrayHost: false,
                recordingPreference: new RecordingPreference(Path.Combine(root.FullName, "prefs.json")))
            {
                Width = 1120,
                Height = 780
            };
            window.Show();
            await window.ReportRefreshTask;
            window.OnStatusUpdated(service, new LedgerStatus
            {
                Battery = new BatterySnapshot
                {
                    BatteryCount = 1,
                    Percent = 64,
                    IsDischarging = true,
                    DischargeMw = 8000,
                    RemainingCapacityMwh = 32000,
                    FullChargeCapacityMwh = 50000
                },
                RecentAverageWatts = 8,
                EstimatedRemainingHours = 4
            });
            Dispatcher.UIThread.RunJobs();
            var warning = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "StandbyWarning");
            Assert.True(warning.IsVisible);
            warning.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var expander = window.GetVisualDescendants().OfType<Expander>().Single(x => x.Name == "HistoryExpander");
            expander.IsExpanded = true;
            window.UpdateLayout();
            IEnumerable<string?> Visible() => window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
            Assert.Contains(Visible(), t => t?.StartsWith("Last sleep") == true);
            Assert.Contains(Visible(), t => t?.Contains($"{8:0.00} Wh") == true);
            Assert.Contains($"{7:0.00} Wh", Visible());
            Assert.Contains(Visible(), t => t?.StartsWith("High standby drain") == true && t.Contains("4 earlier sleeps"));

            AppText.SetLanguage(AppLanguage.SimplifiedChinese);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Contains(Visible(), t => t?.StartsWith("上次睡眠") == true);
            Assert.Contains(Visible(), t => t?.StartsWith("待机耗电偏高") == true && t.Contains("此前 4 次睡眠"));
            Assert.True(expander.IsExpanded);
            if (Environment.GetEnvironmentVariable("WATTLEDGER_HISTORY_SCREENSHOT") is { Length: > 0 } path)
            {
                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 780));
                bitmap.Render(window);
                using var output = File.Create(path);
                bitmap.Save(output, PngBitmapEncoderOptions.Default);
            }
        }
        finally
        {
            if (window is not null) await window.DisposeAsync();
            AppText.SetLanguage(original);
            AppText.Initialize();
            service.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            root.Delete(recursive: true);
        }
    }
}
