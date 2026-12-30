using System.Diagnostics;
using WattLedger.Core.Reporting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed partial class MainWindow
{
    private readonly TextBlock _sleepHeading = ValueText("", 16, "TextBrush");
    private readonly TextBlock _sleepDetails = DetailText("");
    private readonly TextBlock _insight = DetailText("");
    private readonly TextBlock _warningText = ValueText("", 14, "OrangeBrush");
    private readonly Button _standbyWarning = new()
    {
        Name = "StandbyWarning",
        HorizontalAlignment = HorizontalAlignment.Stretch,
        IsVisible = false
    };
    private readonly StackPanel _historyRows = new() { MinWidth = 620 };
    private IReadOnlyList<HistoryRow>? _previousDays;

    private Control CreateHistoryPanel()
    {
        var panel = new StackPanel { Spacing = 6 };
        _sleepHeading.TextWrapping = _sleepDetails.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(_sleepHeading);
        panel.Children.Add(_sleepDetails);
        _insight.TextWrapping = _warningText.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(_insight);
        _standbyWarning.Classes.Add("command");
        _standbyWarning.Content = _warningText;
        _standbyWarning.Click += (_, _) => Navigate(Page.Sessions);
        panel.Children.Add(new Expander
        {
            Name = "HistoryExpander",
            [!Expander.HeaderProperty] = Localized("30-day history"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new ScrollViewer
                    {
                        MaxHeight = 256,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Content = _historyRows
                    },
                    DetailText("Recorded days only. * Partial total. Gap averages use battery intervals only.")
                }
            }
        });
        return PanelBorder(panel);
    }

    private void ApplyHistory(HistoryView view, DashboardSnapshot snapshot)
    {
        _insight.Text = StandbyText.Describe(snapshot.Assessment, snapshot.WakeHint);
        _insight.IsVisible = !string.IsNullOrEmpty(_insight.Text);
        _standbyWarning.IsVisible = snapshot.Assessment?.IsAnomaly == true;
        _insight.Foreground = Brush(_standbyWarning.IsVisible ? "OrangeBrush" : "MutedBrush");
        if (_standbyWarning.IsVisible)
        {
            _warningText.Text = _insight.Text + "  →";
            Avalonia.Automation.AutomationProperties.SetName(_standbyWarning, _warningText.Text);
        }
        _sleepHeading.Text = view.Heading;
        _sleepDetails.Text = view.Details;
        if (_previousDays is not null && _previousDays.SequenceEqual(view.Days)) return;
        _previousDays = view.Days;
        _historyRows.Children.Clear();
        if (view.Days.Count == 0)
        {
            _historyRows.Children.Add(DetailText("No recorded days yet."));
            return;
        }

        _historyRows.Children.Add(HistoryGrid(true, "Date", "Used", "Active", "Sleep / gaps", "Gap avg.", "Evidence"));
        foreach (var day in view.Days)
            _historyRows.Children.Add(HistoryGrid(false, day.Date, day.Used, day.Active, day.Gaps, day.Average, day.Evidence));
    }

    private void OnStandbyElevated(object? sender, StandbyAssessment assessment) => Post(() =>
    {
        if (_standbyAlerts.IsChecked == true && OperatingSystem.IsLinux())
            _ = SendAlertAsync(AppText.Get("High standby drain"), StandbyText.Notification(assessment));
    });

    private static async Task SendAlertAsync(string title, string message)
    {
        const string tool = "/usr/bin/notify-send";
        if (!File.Exists(tool)) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(tool)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "--app-name=WattLedger", "--", title, message }
            });
            if (process is null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { process.Kill(); }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Trace.TraceWarning("Desktop notification unavailable: {0}", ex.Message);
        }
    }

    private static Grid HistoryGrid(bool header, params string[] cells)
    {
        var grid = new Grid { MinHeight = 32, ColumnDefinitions = new ColumnDefinitions("1.1*,1.1*,1*,1.1*,1*,1.7*") };
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = new TextBlock
            {
                FontSize = 13,
                FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 6, 4),
                Foreground = Brush(header ? "MutedBrush" : "TextBrush"),
                TextWrapping = TextWrapping.Wrap
            };
            if (header) cell.Bind(TextBlock.TextProperty, Localized(cells[i]));
            else cell.Text = cells[i];
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        var separator = new Border
        {
            Height = 1,
            Background = Brush("BorderBrush"),
            VerticalAlignment = VerticalAlignment.Bottom
        };
        Grid.SetColumnSpan(separator, cells.Length);
        grid.Children.Add(separator);
        return grid;
    }
}
