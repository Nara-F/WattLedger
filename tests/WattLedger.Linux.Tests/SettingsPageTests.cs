using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
        db.InsertSample(new SampleRecord { Timestamp = start, FullChargeMwh = 73000 });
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
        db.UpsertSession(new SessionRecord
        {
            Type = "SleepGap",
            Start = start.AddHours(1),
            End = start.AddHours(6),
            Note = "Suspend/resume event confirmed; battery at both endpoints; energy estimated from capacity change",
            StartPercent = 68,
            EndPercent = 66,
            StartRemainingMwh = 49640,
            EndRemainingMwh = 48180,
            EnergyWh = 1.46,
            AverageWatts = .292
        });
        db.UpsertSession(new SessionRecord
        {
            Type = "Charging",
            Start = start.AddHours(6),
            End = start.AddHours(7.5),
            StartPercent = 66,
            EndPercent = 96,
            EnergyWh = -21.9,
            AverageWatts = -14.6
        });
        db.UpsertSession(new SessionRecord
        {
            Type = "AC",
            Start = start.AddHours(7.5),
            End = start.AddHours(8),
            StartPercent = 96,
            EndPercent = 96
        });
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
            var results = window.GetVisualDescendants().OfType<Border>().Single(x => x.Name == "SelectionResults");
            Assert.False(results.IsVisible);
            Capture(window, "dashboard");
            await VerifyIconHover(window);
            if (Environment.GetEnvironmentVariable("WATTLEDGER_SETTINGS_SCREENSHOT_DIR") is { Length: > 0 } &&
                chart.Samples.Count > 4)
            {
                var end = chart.Samples[^1].Timestamp;
                chart.SelectRange(end.AddMinutes(-22), end.AddMinutes(-7));
                window.UpdateLayout();
                Assert.True(results.IsEffectivelyVisible);
                Capture(window, "selection");
                analysis.IsExpanded = true;
                Capture(window, "analysis");
                analysis.IsExpanded = false;
                chart.ClearSelection();
                Assert.False(results.IsVisible);
            }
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
            var appRows = window.GetVisualDescendants().OfType<StackPanel>().Single(x => x.Name == "AppRows");
            Assert.Equal(6, appRows.Children.Count);
            Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "firefox");
            Assert.Equal(5, window.GetVisualDescendants().OfType<Grid>().Single(x => x.Name == "EnergyPie").Children.Count);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == $"{1.25 / 73:0.00%}");
            Capture(window, "per-app");
            var pie = window.GetVisualDescendants().OfType<Grid>().Single(x => x.Name == "EnergyPie");
            var total = window.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "EnergyTotal");
            var label = window.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "SliceName");
            Point Ring(double x, double y) => pie.TranslatePoint(new Point(x, y), window)!.Value;
            Assert.True(Ring(144, 72).X - Ring(0, 72).X > 300);
            window.MouseMove(Ring(130, 52));
            window.UpdateLayout();
            Assert.Equal("firefox", label.Text);
            Assert.Equal($"{1.25:0.00} Wh", total.Text);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == $"{1.25 / 3.36:0.0%}");
            Capture(window, "hover");
            window.MouseMove(Ring(72, 134));
            Assert.Equal("chrome", label.Text);
            window.MouseMove(Ring(72, 72));
            Assert.False(label.IsVisible);
            Assert.Equal($"{3.36:0.00} Wh", total.Text);
            group.IsChecked = true;
            Assert.Equal(4, window.GetVisualDescendants().OfType<Grid>().Single(x => x.Name == "EnergyPie").Children.Count);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == $"{2.07 / 73:0.00%}");
            Assert.Equal(5, appRows.Children.Count);
            Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "浏览器（2）");
            Assert.DoesNotContain(appRows.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == $"{2.07 / 3.36:0.0%}");
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.IsEffectivelyVisible && text.Text is "能耗占比" or "CPU 能耗估算可能包含接电用电");
            Assert.DoesNotContain(appRows.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.StartsWith("CPU ") == true);
            Capture(window, "applications");
            Click("OpenSettings");
            Click("CloseSettings");
            Assert.True(group.IsEffectivelyVisible);
            Click("SessionsButton");
            window.UpdateLayout();
            Capture(window, "sessions");
            Assert.Equal(new double[] { 73, 96, 96, 66 }, window.GetVisualDescendants().OfType<Border>()
                .Where(b => b.IsEffectivelyVisible && b.Name == "EndingCharge").Select(b => b.Bounds.Width));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), x => x.IsEffectivelyVisible && x.Text == "96% → 73%");
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), x => x.IsEffectivelyVisible && x.Text == "2 小时");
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
            var updates = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CheckUpdates");
            Assert.True(updates.IsEffectivelyVisible && updates.IsEnabled);
            Assert.Equal("检查更新", updates.Content);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), x => x.Text == $"WattLedger {UpdateCheck.Current}");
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
            if (Environment.GetEnvironmentVariable("WATTLEDGER_SETTINGS_SCREENSHOT_DIR") is { Length: > 0 })
            {
                var app = Application.Current!;
                var theme = app.RequestedThemeVariant;
                try
                {
                    app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
                    ThemeResources.Refresh(app);
                    AppText.SetLanguage(AppLanguage.English);
                    window.Width = 1080;
                    window.Height = 800;
                    analysis.IsExpanded = false;
                    Capture(window, "overview-en");
                    Click("OpenSettings");
                    Capture(window, "settings-en");
                    Assert.Equal("Check for updates", updates.Content);
                    Click("CloseSettings");
                    analysis.IsExpanded = true;
                    window.Width = 780;
                    window.Height = 580;
                    Capture(window, "light");
                    Click("SessionsButton");
                    Capture(window, "light-sessions");
                    Click("ApplicationsButton");
                    Capture(window, "light-apps");
                }
                finally
                {
                    app.RequestedThemeVariant = theme;
                    ThemeResources.Refresh(app);
                }
            }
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

    [AvaloniaFact]
    public async Task Compact_app_list_scrolls_independently_and_hides_missing_energy()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-apps-");
        using var service = new WattLedgerService(Path.Combine(root.FullName, "ledger.sqlite"));
        var db = service.Database;
        db.Initialize();
        var start = new DateTimeOffset(DateTime.Today);
        var names = Enumerable.Range(1, 24).Select(i => $"example-with-a-long-display-name-{i}").ToArray();
        db.InsertAppCpuSamples(names.Select(name => new AppCpuSample(start, name, 10, 1, 1)).ToArray());
        var window = new MainWindow(service, false, () => { }, monitorTrayHost: false,
            recordingPreference: new RecordingPreference(Path.Combine(root.FullName, "preferences.json")))
        {
            Width = 780,
            Height = 580
        };
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ApplicationsButton")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var pie = window.GetVisualDescendants().OfType<Grid>().Single(x => x.Name == "EnergyPie");
            var list = window.GetVisualDescendants().OfType<StackPanel>().Single(x => x.Name == "AppRows");
            var scroll = list.FindAncestorOfType<ScrollViewer>()!;
            Assert.False(pie.IsEffectivelyVisible);
            Assert.Equal(names.Length, list.Children.Count);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.DoesNotContain(list.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "—");
            Capture(window, "cpu-only");

            window.Hide();
            db.InsertAppEnergySamples(names.Select((name, i) => new AppEnergySample(start, name, i + 1, 10,
                "core", AppEnergyAttribution.ModelVersion, 1)).ToArray());
            var sample = new SampleRecord { Timestamp = DateTimeOffset.Now, FullChargeMwh = 73000 };
            db.InsertSample(sample);
            window.OnSampleRecorded(service, sample);
            await Dispatcher.UIThread.InvokeAsync(() => { });
            window.ShowWindow();
            await window.ReportRefreshTask;
            window.UpdateLayout();
            Assert.True(pie.IsEffectivelyVisible);
            Assert.Equal(6, pie.Children.Count);
            Assert.Equal(names.Length, list.Children.Count);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
            Capture(window, "long-list");
        }
        finally
        {
            await window.DisposeAsync();
            window.Hide();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            root.Delete(true);
        }
    }

    [AvaloniaFact]
    public void Every_aniterial_icon_has_a_complete_replay_sheet()
    {
        var folder = new Uri("avares://WattLedger.Linux/Aniterial/");
        var stills = AssetLoader.GetAssets(folder, null)
            .Where(uri => uri.AbsolutePath.EndsWith(".png") && !uri.AbsolutePath.Contains("/motion/")).ToList();
        Assert.NotEmpty(stills);
        foreach (var still in stills)
        {
            var sheet = new Uri(folder, "motion/" + Path.GetFileName(still.AbsolutePath));
            using var stream = AssetLoader.Open(sheet);
            using var image = new Bitmap(stream);
            Assert.Equal(new PixelSize(IconFrames.Size * 8, IconFrames.Size * 6), image.PixelSize);
        }
    }

    private static async Task VerifyIconHover(Window window)
    {
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("navigation")).ToArray();
        Assert.Equal(5, buttons.Length);
        Assert.All(buttons, b => Assert.NotNull(Assert.Single(b.GetVisualDescendants().OfType<Image>()).Source));
        var settings = buttons.Single(b => b.Name == "OpenSettings");
        var gear = settings.GetVisualDescendants().OfType<Image>().Single();
        var metrics = window.GetVisualDescendants().OfType<StackPanel>().Where(p => p.IsEffectivelyVisible && p.Classes.Contains("iconHost")).ToArray();
        Assert.Equal(3, metrics.Length);
        var bolt = metrics.SelectMany(p => p.GetVisualDescendants().OfType<Image>()).First();
        var initial = gear.Bounds;
        async Task Hover(Control target)
        {
            // Finish layout and hit testing for the previous frame before moving the pointer.
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
            window.MouseMove(point);
            await RenderUntil(() => target.IsPointerOver);
        }

        var stillGear = gear.Source;
        var stillBolt = bolt.Source;
        await Hover(gear);
        Assert.Same(stillGear, gear.Source);
        window.Classes.Add("motion");
        await Hover(bolt);
        var strike = Assert.IsType<CroppedBitmap>(bolt.Source);
        await Hover(gear);
        var turn = Assert.IsType<CroppedBitmap>(gear.Source);
        Assert.NotSame(strike.Source, turn.Source);
        Assert.Same(stillBolt, bolt.Source);
        Assert.Equal(initial, gear.Bounds);
        async Task RenderUntil(Func<bool> done)
        {
            for (var i = 0; i < 100 && !done(); i++)
            {
                await Task.Delay(15);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(done());
        }

        await RenderUntil(() => turn.SourceRect.Y >= IconFrames.Size * 3);
        Capture(window, "icon-hover");
        window.Classes.Remove("motion");
        await RenderUntil(() => gear.Source == stillGear);
        window.Classes.Add("motion");
        await Hover(bolt);
        Assert.IsType<CroppedBitmap>(bolt.Source);
        await RenderUntil(() => bolt.Source == stillBolt);
        Assert.True(bolt.IsPointerOver);
        window.Classes.Remove("motion");
        window.MouseMove(new Point(2, 2));
    }

    internal static void Capture(Window window, string name)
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
