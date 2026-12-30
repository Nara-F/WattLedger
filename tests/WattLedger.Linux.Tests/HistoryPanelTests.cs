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
                ThemeResources.Refresh(Application.Current!);
            window = new MainWindow(service, false, () => { }, monitorTrayHost: false,
                recordingPreference: new RecordingPreference(Path.Combine(root.FullName, "prefs.json")))
            {
                Width = 1120,
                Height = 960
            };
            window.Show();
            await window.ReportRefreshTask;
            var sessions = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "SessionsButton");
            sessions.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var expander = window.GetVisualDescendants().OfType<Expander>().Single(x => x.Name == "HistoryExpander");
            expander.IsExpanded = true;
            window.UpdateLayout();
            IEnumerable<string?> Visible() => window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
            Assert.Contains(Visible(), t => t?.StartsWith("Last sleep") == true);
            Assert.Contains(Visible(), t => t?.Contains($"{8:0.00} Wh") == true);
            Assert.Contains($"{7:0.00} Wh", Visible());

            AppText.SetLanguage(AppLanguage.SimplifiedChinese);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Contains(Visible(), t => t?.StartsWith("上次睡眠") == true);
            Assert.True(expander.IsExpanded);
            if (Environment.GetEnvironmentVariable("WATTLEDGER_HISTORY_SCREENSHOT") is { Length: > 0 } path)
            {
                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 960));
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
