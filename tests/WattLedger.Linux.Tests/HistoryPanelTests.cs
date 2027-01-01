using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class HistoryPanelTests
{
    [Theory]
    [InlineData("Battery", 96, 73, 73)]
    [InlineData("Charging", 66, 96, 96)]
    [InlineData("AC", 96, 96, 96)]
    [InlineData("SleepGap", null, 60, 60)]
    [InlineData("Battery", 6, 0, 0)]
    [InlineData("Charging", 99, 100, 100)]
    [InlineData("Battery", 6, null, null)]
    [InlineData("Battery", 6, 255, null)]
    public void Ledger_fills_to_the_measured_ending_level(string type, int? start, int? end, int? expected)
    {
        var entry = LedgerEntry.From(new SessionRecord { Type = type, StartPercent = start, EndPercent = end });
        Assert.Equal(expected, entry.EndLevel);
        if (type == "SleepGap") Assert.Equal("—", entry.Energy);
    }

    [Fact]
    public void Compact_ledger_keeps_seconds_for_short_sessions_and_does_not_repeat_unchanged_levels()
    {
        var start = new DateTimeOffset(DateTime.Today.AddHours(9));
        var session = new SessionRecord { Start = start, End = start.AddSeconds(12), Type = "AC", StartPercent = 82, EndPercent = 82 };
        var entry = LedgerEntry.From(session);
        Assert.Equal("82%", entry.Battery);
        Assert.Equal("09:00:00 – 09:00:12", entry.Interval);
        Assert.Equal($"{0:0.00}", entry.Energy);
        var longer = LedgerEntry.From(session with { End = start.AddSeconds(72) });
        Assert.Equal("09:00 – 09:01", longer.Interval);
        Assert.Contains("09:01:12", longer.Details);
    }

    [Fact]
    public void History_keeps_partial_and_inferred_flags_on_the_selected_day()
    {
        var day = new DailySummary
        {
            Date = new DateOnly(2026, 12, 31),
            ActiveWh = 2,
            StandbySeconds = 600,
            InferredSeconds = 600,
            StandbyEnergyIncomplete = true
        };
        var row = Assert.Single(HistoryView.Create(new HistoryReport([day], [])).Days);
        Assert.Contains(AppText.Get("Incomplete"), row.Caption);
        Assert.Contains(AppText.Get("Inferred"), row.Gaps);
        Assert.Contains("2026-12-31", row.Details);
        Assert.Equal("—", row.Average);
    }

    [Fact]
    public void Chart_distinguishes_missing_days_from_zero_and_scales_by_peak_discharge()
    {
        var today = new DailySummary { Date = new DateOnly(2027, 1, 1), ActiveWh = 8, ChargeWh = 4 };
        var rows = HistoryView.Create(new HistoryReport([today,
            today with { Date = today.Date.AddDays(-2), ActiveWh = 0 },
            today with { Date = today.Date.AddDays(-3), ActiveWh = 4 }], [])).Days;
        Assert.Equal(4, rows.Count);
        Assert.Equal(82, rows[0].Height);
        Assert.True(rows[1].Recorded);
        Assert.True(rows[1].Height > 0);
        Assert.False(rows[2].Recorded);
        Assert.Equal(0, rows[2].Height);
        Assert.Equal(164, rows[3].Height);
        Assert.Empty(HistoryView.Create(new HistoryReport([], [])).Days);
    }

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
                for (var i = 0; i < 16; i++)
                {
                    var interval = morning.AddMinutes(i * 7.5);
                    service.Database.UpsertSession(new SessionRecord
                    {
                        Type = "Battery",
                        Start = interval,
                        End = interval.AddMinutes(7.5),
                        StartPercent = 96 - i * 2,
                        EndPercent = 94 - i * 2,
                        EnergyWh = 1,
                        AverageWatts = 8
                    });
                }
                for (var i = 1; i < 30; i++)
                {
                    if (i == 11) continue; // Leave one unrecorded day on the time axis.
                    var start = morning.AddDays(-i);
                    var wh = 5 + (i * 17 % 23);
                    service.Database.UpsertSession(new SessionRecord
                    {
                        Type = "Battery",
                        Start = start,
                        End = start.AddMinutes(wh * 6),
                        EnergyWh = wh,
                        AverageWatts = 10
                    });
                }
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
            var month = window.GetVisualDescendants().OfType<RadioButton>().Single(x => x.Name == "MonthPeriod");
            Assert.True(month.IsChecked);
            var today = window.GetVisualDescendants().OfType<RadioButton>().Single(x => x.Name == "TodayPeriod");
            today.IsChecked = true;
            window.UpdateLayout();
            Assert.False(month.IsChecked);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
                t => t.IsEffectivelyVisible && t.Text?.StartsWith("Last sleep") == true);
            month.IsChecked = true;
            window.UpdateLayout();
            IEnumerable<string?> Visible() => window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
            Assert.Contains(Visible(), t => t?.StartsWith("Last sleep") == true);
            Assert.Contains(Visible(), t => t?.Contains($"{8:0.00} Wh") == true);
            var bars = window.GetVisualDescendants().OfType<Grid>().Single(x => x.Name == "DayBars");
            var previous = bars.Children.OfType<RadioButton>().Single(b => b.Tag is HistoryRow day && day.Date == DateOnly.FromDateTime(end.LocalDateTime));
            previous.IsChecked = true;
            Assert.Equal(((HistoryRow)previous.Tag!).Used, window.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.IsEffectivelyVisible && t.Name == "DayEnergy").Text);
            Assert.Contains(Visible(), t => t?.StartsWith("High standby drain") == true && t.Contains("4 earlier sleeps"));

            AppText.SetLanguage(AppLanguage.SimplifiedChinese);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Contains(Visible(), t => t?.StartsWith("上次睡眠") == true);
            Assert.Contains(Visible(), t => t?.StartsWith("待机耗电偏高") == true && t.Contains("此前 4 次睡眠"));
            Assert.True(month.IsChecked);
            Assert.True(previous.IsChecked);
            Assert.Equal(((HistoryRow)previous.Tag!).Used, window.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.IsEffectivelyVisible && t.Name == "DayEnergy").Text);
            var sleep = window.GetVisualDescendants().OfType<Expander>().Single(x => x.Name == "SleepDetails");
            Assert.True(sleep.IsExpanded);
            SettingsPageTests.Capture(window, "sleep-expanded");
            if (Environment.GetEnvironmentVariable("WATTLEDGER_HISTORY_SCREENSHOT") is { Length: > 0 })
            {
                var app = Application.Current!;
                var originalTheme = app.RequestedThemeVariant;
                try
                {
                    app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
                    ThemeResources.Refresh(app);
                    SettingsPageTests.Capture(window, "sleep-light");
                    today.IsChecked = true;
                    window.UpdateLayout();
                    SettingsPageTests.Capture(window, "ledger-scroll-light");
                    month.IsChecked = true;
                }
                finally
                {
                    app.RequestedThemeVariant = originalTheme;
                    ThemeResources.Refresh(app);
                }
            }
            sleep.IsExpanded = false;
            window.UpdateLayout();
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), x => x.IsEffectivelyVisible && x.Text?.Contains("此前 4 次睡眠") == true);
            if (Environment.GetEnvironmentVariable("WATTLEDGER_HISTORY_SCREENSHOT") is { Length: > 0 } path)
            {
                Assert.Equal(30, bars.Children.Count);
                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 780));
                bitmap.Render(window);
                using var output = File.Create(path);
                bitmap.Save(output, PngBitmapEncoderOptions.Default);
                window.Width = 780;
                window.Height = 560;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var compact = new RenderTargetBitmap(new PixelSize(780, 560));
                compact.Render(window);
                using var narrow = File.Create(Path.ChangeExtension(path, "narrow.png"));
                compact.Save(narrow, PngBitmapEncoderOptions.Default);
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
