using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed partial class MainWindow
{
    private enum Page { Overview, Applications, Sessions, Settings }

    private readonly ScrollViewer _applications = new() { IsVisible = false };
    private readonly ScrollViewer _sessions = new() { IsVisible = false };
    private readonly Dictionary<Page, Button> _navigation = [];
    private readonly TextBlock _heading = ValueText("Overview", 26, "TextBrush");
    private readonly BatteryGlyph _batteryMark = new() { Width = 60, Height = 32, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _done = new()
    {
        Name = "CloseSettings",
        [!ContentControl.ContentProperty] = Localized("Done"),
        IsVisible = false,
        MinWidth = 76,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(14, 0, 0, 0)
    };
    private readonly List<TextBlock> _sidebarLabels = [];
    private Page _page;
    private Page _previousPage;

    private void Navigate(Page page)
    {
        if (_page != Page.Settings) _previousPage = _page;
        _page = page;
        _heading.Text = AppText.Get(page.ToString());
        _dashboard.IsVisible = page == Page.Overview;
        _powerState.IsVisible = _powerStateDot.IsVisible = page == Page.Overview;
        if (_page != Page.Applications) HighlightSlice(null);
        _applications.IsVisible = page == Page.Applications;
        _periodSelector.IsVisible = _sessions.IsVisible = page == Page.Sessions;
        _settings.IsVisible = _done.IsVisible = page == Page.Settings;
        foreach (var (key, button) in _navigation)
        {
            button.Classes.Set("selected", key == page);
            button.FontWeight = key == page ? FontWeight.SemiBold : FontWeight.Normal;
        }
        if (page == Page.Settings) UpdateStartup();
        if (page == Page.Applications && _lastSnapshot is not null) RefreshApps(_lastSnapshot);
    }

    private Control CreateContent()
    {
        var chart = CreateChartPanel();
        Grid.SetRow(_standbyWarning, 1);
        Grid.SetRow(chart, 2);
        Grid.SetRow(_platformStatus, 3);
        _standbyWarning.Margin = new Thickness(0, 0, 0, 16);
        _platformStatus.Margin = new Thickness(0, 12, 0, 0);
        _dashboard.Content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            Children = { CreateMetrics(), _standbyWarning, chart, _platformStatus }
        };
        _sessions.VerticalContentAlignment = VerticalAlignment.Top;
        _applications.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        _applications.Content = CreateAppsPanel();
        _sessions.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        _sessions.Content = CreateHistoryPanel();
        _settings.Content = CreateSettings();
        var pages = new Grid { Children = { _dashboard, _applications, _sessions, _settings } };
        foreach (var page in pages.Children) page.Classes.Add("page");
        Grid.SetRow(pages, 1);
        var workspace = new Grid
        {
            Margin = new Thickness(26, 22, 26, 20),
            RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 20,
            Children = { CreateHeader(), pages }
        };
        Grid.SetColumn(workspace, 1);
        var shell = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("192,*"),
            Children = { CreateSidebar(), workspace }
        };
        SizeChanged += (_, e) =>
        {
            var compact = e.NewSize.Width < 940;
            workspace.Margin = compact ? new Thickness(16, 18) : new Thickness(26, 22, 26, 20);
            shell.ColumnDefinitions[0].Width = new GridLength(compact ? 68 : 192);
            foreach (var label in _sidebarLabels) label.IsVisible = !compact;
        };
        return shell;
    }

    private Control CreateHeader()
    {
        _done.Classes.Add("command");
        _done.Click += (_, _) => ShowSettings(false);
        _heading.VerticalAlignment = VerticalAlignment.Center;
        _powerState.FontSize = 13;
        _powerState.Foreground = Brush("MutedBrush");
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.TextWrapping = TextWrapping.NoWrap;
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.TextAlignment = TextAlignment.Right;
        _status.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = _status });
        var state = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Children = { _powerStateDot, _powerState }
        };
        Grid.SetColumn(state, 1);
        var status = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _status, state }
        };
        Grid.SetColumn(status, 1);
        Grid.SetColumn(_done, 2);
        Grid.SetColumn(_periodSelector, 2);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 12,
            Children = { _heading, status, _done, _periodSelector }
        };
    }

    private Control CreateSidebar()
    {
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(8, 0, 0, 26),
            Spacing = 9,
            Children =
            {
                new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.Parse("#172331")),
                    Child = new Avalonia.Controls.Shapes.Path
                    {
                        Data = Geometry.Parse(DesktopGlyphs.Bolt),
                        Stretch = Stretch.Uniform,
                        Width = 16,
                        Height = 20,
                        Fill = new SolidColorBrush(Color.Parse("#3DDC97"))
                    }
                },
                new TextBlock
                {
                    Text = "WattLedger",
                    FontSize = 16,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brush("TextBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        _sidebarLabels.Add((TextBlock)brand.Children[1]);
        Button Link(Page page, string icon)
        {
            var button = SidebarButton(page.ToString(), icon, () => Navigate(page));
            button.Name = page == Page.Settings ? "OpenSettings" : page + "Button";
            _navigation.Add(page, button);
            return button;
        }

        var main = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                brand,
                Link(Page.Overview, "Activity"),
                Link(Page.Applications, "mi_apps"),
                Link(Page.Sessions, "History")
            }
        };
        var actions = SidebarButton("Actions", "More");
        var menu = CreateApplicationMenu();
        actions.Name = "ActionsButton";
        actions.ContextMenu = menu;
        actions.Click += (_, _) => menu.Open(actions);
        var utilities = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                actions,
                new Border { Height = 1, Background = Brush("BorderBrush"), Margin = new Thickness(10, 8) },
                Link(Page.Settings, "Settings")
            }
        };
        Grid.SetRow(utilities, 1);
        Navigate(Page.Overview);
        return new Border
        {
            Background = Brush("SidebarBrush"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12, 26, 12, 18),
            Child = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { main, utilities } }
        };
    }

    private Button SidebarButton(string label, string icon, Action? action = null)
    {
        var title = new TextBlock { [!TextBlock.TextProperty] = Localized(label), VerticalAlignment = VerticalAlignment.Center };
        _sidebarLabels.Add(title);
        var button = new Button
        {
            Foreground = Brush("TextBrush"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Height = 40,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 0),
            FontSize = 14,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    Aniterial.Icon(icon, 26),
                    title
                }
            }
        };
        button.Classes.Add("navigation");
        button.Classes.Add("iconHost");
        button.Bind(AutomationProperties.NameProperty, Localized(label));
        button.Bind(ToolTip.TipProperty, Localized(label));
        if (action is not null) button.Click += (_, _) => action();
        return button;
    }

    private Control CreateMetrics()
    {
        static Control Metric(int column, Control icon, TextBlock reading, TextBlock caption, TextBlock detail)
        {
            caption.TextAlignment = TextAlignment.Center;
            reading.VerticalAlignment = VerticalAlignment.Center;
            var value = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { icon, reading }
            };
            var stack = new StackPanel
            {
                Spacing = 4,
                Margin = new Thickness(10, 0),
                Background = Brushes.Transparent,
                Children =
                {
                    new Viewbox
                    {
                        Height = 52,
                        StretchDirection = StretchDirection.DownOnly,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Child = value
                    },
                    caption
                }
            };
            stack.Classes.Add("iconHost");
            stack.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = detail });
            reading.Bind(AutomationProperties.HelpTextProperty, new Binding(nameof(TextBlock.Text)) { Source = detail });
            Grid.SetColumn(stack, column);
            return stack;
        }
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.15*,*,*"),
            Margin = new Thickness(0, 8, 0, 30),
            Children =
            {
                Metric(0, _batteryMark, _battery, _remaining, _batteryDetail),
                Metric(1, Aniterial.Icon("Bolt", 40), _power, DetailText("Live power"), _powerDetail),
                Metric(2, Aniterial.Icon("mi_bar_chart", 40), _today, DetailText("Used today"), _todayDetail)
            }
        };
    }
}
