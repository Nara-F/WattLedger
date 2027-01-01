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
    private readonly Expander _sleepSummary = new() { Name = "SleepDetails", IsVisible = false };
    private readonly TextBlock _sleepLabel = ValueText("", 14, "TextBrush");
    private readonly TextBlock _sleepAlert = ValueText("High standby drain", 13, "OrangeBrush");
    private readonly TextBlock _dayCaption = DetailText("");
    private readonly TextBlock _dayUsed = ValueText("", 30, "TextBrush");
    private readonly TextBlock _dayActive = ValueText("", 16, "TextBrush");
    private readonly TextBlock _dayGaps = ValueText("", 16, "TextBrush");
    private readonly TextBlock _dayAvg = ValueText("", 16, "TextBrush");
    private readonly TextBlock _peak = DetailText("");
    private readonly TextBlock _half = DetailText("");
    private sealed record DayBar(RadioButton Button, Border Fill, TextBlock Tick);
    private readonly List<DayBar> _bars = [];
    private readonly Grid _dayBars = new() { Name = "DayBars" };
    private readonly StackPanel _dayChart = new() { Spacing = 22 };
    private readonly TextBlock _noDays = DetailText("No recorded days yet.");
    private DateOnly? _selectedDay;
    private readonly Border _periodSelector = new()
    {
        Background = Brush("CardBrush"),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(3),
        VerticalAlignment = VerticalAlignment.Center,
        IsVisible = false
    };
    private const string LedgerColumns = "1.55*,1.1*,1.2*,1*,1*";
    private readonly Grid _ledgerHeader = TableHeader(LedgerColumns, "Period", "Duration", "Battery level", "Avg. (W)", "Net (Wh)");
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
    private IReadOnlyList<HistoryRow>? _previousDays;

    private Control CreateHistoryPanel()
    {
        var today = new RadioButton { Name = "TodayPeriod", IsChecked = true, GroupName = "Records" };
        var month = new RadioButton { Name = "MonthPeriod", GroupName = "Records" };
        today.Classes.Add("period");
        month.Classes.Add("period");
        today.Bind(ContentControl.ContentProperty, Localized("Today"));
        month.Bind(ContentControl.ContentProperty, Localized("30 days"));
        _periodSelector.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { today, month } };
        _sleepHeading.TextWrapping = _sleepDetails.TextWrapping = TextWrapping.Wrap;
        _sleepSummary.HorizontalAlignment = HorizontalAlignment.Stretch;
        _sleepSummary.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _sleepSummary.Margin = new Thickness(0, 18, 0, 0);
        _sleepSummary.Header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { Aniterial.Icon("Moon", 18), _sleepLabel, _sleepAlert }
        };
        _insight.TextWrapping = _warningText.TextWrapping = TextWrapping.Wrap;
        _sleepSummary.Content = new StackPanel
        {
            Spacing = 6,
            Children = { _sleepHeading, _sleepDetails, _insight }
        };
        _standbyWarning.Classes.Add("command");
        _standbyWarning.Content = _warningText;
        _standbyWarning.Click += (_, _) =>
        {
            month.IsChecked = true;
            _sleepSummary.IsExpanded = true;
            Navigate(Page.Sessions);
        };
        var ledger = Table(_ledgerHeader, _ledgerRows);
        var history = new ScrollViewer
        {
            Classes = { "page" },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Margin = new Thickness(0, 0, 16, 0), Children = { CreateDayChart(), _noDays, _sleepSummary } }
        };
        history.IsVisible = false;
        month.IsCheckedChanged += (_, _) =>
        {
            history.IsVisible = month.IsChecked == true;
            ledger.IsVisible = !history.IsVisible;
        };
        var panel = PanelBorder(new Grid { Children = { ledger, history } });
        panel.VerticalAlignment = VerticalAlignment.Top;
        return panel;
    }

    private static void ReserveScrollGutter(Grid header, StackPanel rows, double width)
    {
        var margin = header.Margin;
        header.Margin = new Thickness(margin.Left, margin.Top, width, margin.Bottom);
        rows.Margin = new Thickness(0, 0, width, 0);
    }

    private static Grid Table(Grid header, StackPanel rows)
    {
        // Overlay scrollbars expand over the viewport on hover. Reserve the same
        // space in the fixed header and scrolling rows to keep columns aligned.
        ReserveScrollGutter(header, rows, 16);
        var scroll = new ScrollViewer { Name = "LedgerScroll", Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var table = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Classes = { "records" } };
        Grid.SetRow(scroll, 1);
        table.Children.Add(header);
        table.Children.Add(scroll);
        return table;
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
        _sleepLabel.Text = view.SleepLabel;
        _sleepAlert.IsVisible = _standbyWarning.IsVisible;
        _sleepSummary.IsVisible = view.Heading.Length > 0;
        if (_previousDays is not null && _previousDays.SequenceEqual(view.Days)) return;
        if (_previousDays is { Count: > 0 } && _selectedDay == _previousDays[^1].Date) _selectedDay = null;
        _previousDays = view.Days;
        _dayChart.IsVisible = view.Days.Count > 0;
        _noDays.IsVisible = !_dayChart.IsVisible;
        _peak.Text = $"{view.Scale:0.##}";
        _half.Text = $"{view.Scale / 2:0.##}";
        UpdateBars(view.Days);
    }

    private Control CreateDayChart()
    {
        var metrics = new Grid { ColumnDefinitions = new ColumnDefinitions("1.35*,*,1.2*,1*"), ColumnSpacing = 12 };
        _dayUsed.Name = "DayEnergy";
        var used = new Viewbox { Child = _dayUsed, HorizontalAlignment = HorizontalAlignment.Left, StretchDirection = StretchDirection.DownOnly };
        metrics.Children.Add(new StackPanel { Spacing = 3, Children = { _dayCaption, used } });
        void Metric(int column, string icon, string title, TextBlock reading)
        {
            var item = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 9, VerticalAlignment = VerticalAlignment.Center };
            var values = new StackPanel { Spacing = 4, Children = { DetailText(title), reading } };
            reading.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(values, 1);
            item.Children.Add(Aniterial.Icon(icon, 30));
            item.Children.Add(values);
            Grid.SetColumn(item, column);
            metrics.Children.Add(item);
        }
        Metric(1, "Monitor", "Active", _dayActive);
        Metric(2, "Moon", "Sleep / gaps", _dayGaps);
        Metric(3, "Bolt", "Gap avg.", _dayAvg);
        _dayChart.Children.Add(metrics);

        var plot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        var ticks = new[] { _peak, _half, DetailText("0") };
        for (var i = 0; i < ticks.Length; i++)
        {
            var tick = ticks[i];
            tick.VerticalAlignment = VerticalAlignment.Top;
            tick.HorizontalAlignment = HorizontalAlignment.Right;
            tick.FontSize = 12;
            tick.Margin = new Thickness(0, i * 82, 0, 0);
            Grid.SetColumn(tick, 1);
            plot.Children.Add(tick);
            plot.Children.Add(new Border
            {
                Height = 1,
                Background = Brush("ChartGridBrush"),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8 + i * 82, 0, 0)
            });
        }
        plot.Children.Add(_dayBars);
        _dayChart.Children.Add(plot);
        return _dayChart;
    }

    private void UpdateBars(IReadOnlyList<HistoryRow> days)
    {
        // Reuse controls when fresh readings arrive so keyboard focus stays on the chart.
        if (_bars.Count != days.Count)
        {
            _bars.Clear();
            _dayBars.Children.Clear();
            _dayBars.ColumnDefinitions.Clear();
            for (var i = 0; i < days.Count; i++)
            {
                _dayBars.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var bar = new Border { MaxWidth = 42, Margin = new Thickness(3, 0), CornerRadius = new CornerRadius(5, 5, 1, 1), VerticalAlignment = VerticalAlignment.Bottom };
                var label = new TextBlock { FontSize = 12, Foreground = Brush("MutedBrush"), TextAlignment = TextAlignment.Center };
                var button = new RadioButton
                {
                    GroupName = "HistoryDay",
                    Classes = { "day" },
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = new StackPanel
                    {
                        Spacing = 9,
                        Margin = new Thickness(0, 8, 0, 0),
                        Children = { new Grid { Height = 164, Children = { bar } }, label }
                    }
                };
                button.IsCheckedChanged += (_, _) =>
                {
                    if (button.IsChecked == true && button.Tag is HistoryRow day) SelectDay(day);
                };
                Grid.SetColumn(button, i);
                _bars.Add(new(button, bar, label));
                _dayBars.Children.Add(button);
            }
        }
        if (days.Count == 0) return;
        var selected = days.FirstOrDefault(day => day.Recorded && day.Date == _selectedDay) ?? days[^1];
        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            var (button, bar, label) = _bars[i];
            bar.Height = day.Height;
            bar.Background = Brush(day.BarBrush);
            label.Text = day.Tick;
            button.Tag = day;
            button.IsEnabled = day.Recorded;
            button.IsChecked = day.Date == selected.Date;
            ToolTip.SetTip(button, day.Recorded ? day.Details : null);
            Avalonia.Automation.AutomationProperties.SetName(button, day.Details);
        }
        SelectDay(selected);
    }

    private void SelectDay(HistoryRow day)
    {
        _selectedDay = day.Date;
        _dayCaption.Text = day.Caption;
        _dayUsed.Text = day.Used;
        _dayActive.Text = day.Active;
        _dayGaps.Text = day.Gaps;
        _dayAvg.Text = day.Average;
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

    private static Grid TableHeader(string columns, params string[] titles)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), Margin = new Thickness(0, 2, 0, 10) };
        for (var i = 0; i < titles.Length; i++)
        {
            var label = DetailText(titles[i]);
            label.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
            Grid.SetColumn(label, i);
            grid.Children.Add(label);
        }
        return grid;
    }

    private static void AddValue(Grid row, int column, string value, bool primary = false)
    {
        var text = new TextBlock
        {
            Text = value,
            FontSize = primary ? 16 : 14,
            TextAlignment = TextAlignment.Right,
            FontWeight = primary ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = Brush(primary || column != 3 ? "TextBrush" : "MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(text, column);
        row.Children.Add(text);
    }

    private static Border TableRow(Grid row, string details, int padding)
    {
        var border = new Border
        {
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0, padding),
            Child = row
        };
        ToolTip.SetTip(border, details);
        Avalonia.Automation.AutomationProperties.SetHelpText(border, details);
        return border;
    }

    private static Control LedgerRow(LedgerEntry entry)
    {
        var tint = Brush(entry.Accent);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(LedgerColumns) };
        row.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Aniterial.Icon(entry.Icon),
                new StackPanel
                {
                    Spacing = 3,
                    Children = { ValueText(entry.State, 14, "TextBrush"), DetailText(entry.Interval) }
                }
            }
        });
        AddValue(row, 1, entry.Duration);
        var battery = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 6,
            Children = { new TextBlock { Text = entry.Battery, TextAlignment = TextAlignment.Right } }
        };
        if (entry.EndLevel is { } level)
            battery.Children.Add(new Border
            {
                Width = 100,
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = Brush("ButtonBrush"),
                Child = new Border
                {
                    Name = "EndingCharge",
                    Background = tint,
                    Width = level,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(2)
                }
            });
        Grid.SetColumn(battery, 2);
        row.Children.Add(battery);
        AddValue(row, 3, entry.Average);
        AddValue(row, 4, entry.Energy, true);
        return TableRow(row, entry.Details, 12);
    }
}
