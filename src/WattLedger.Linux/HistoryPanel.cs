using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed partial class MainWindow
{
    private readonly TextBlock _sleepHeading = ValueText("", 15, "TextBrush");
    private readonly TextBlock _sleepDetails = DetailText("");
    private readonly StackPanel _historyRows = new() { Spacing = 6, MinWidth = 620 };
    private IReadOnlyList<HistoryRow>? _previousDays;

    private Control CreateHistoryPanel()
    {
        var panel = new StackPanel { Spacing = 6 };
        _sleepHeading.TextWrapping = _sleepDetails.TextWrapping = TextWrapping.Wrap;
        panel.Children.Add(_sleepHeading);
        panel.Children.Add(_sleepDetails);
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
                        MaxHeight = 220,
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

    private void ApplyHistory(HistoryView view)
    {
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

    private static Grid HistoryGrid(bool header, params string[] cells)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("1.1*,1.1*,1*,1.1*,1*,1.7*") };
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = new TextBlock
            {
                FontSize = 12,
                Foreground = Brush(header ? "MutedBrush" : "TextBrush"),
                TextWrapping = TextWrapping.Wrap
            };
            if (header) cell.Bind(TextBlock.TextProperty, Localized(cells[i]));
            else cell.Text = cells[i];
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }
}
