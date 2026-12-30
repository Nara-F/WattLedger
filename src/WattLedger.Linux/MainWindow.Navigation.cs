using Avalonia;
using Avalonia.Controls;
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
    private readonly TextBlock _heading = ValueText("Overview", 24, "TextBrush");
    private readonly BatteryGlyph _batteryMark = new() { Width = 68, Height = 36, VerticalAlignment = VerticalAlignment.Center };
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
        _applications.IsVisible = page == Page.Applications;
        _sessions.IsVisible = page == Page.Sessions;
        _settings.IsVisible = _done.IsVisible = page == Page.Settings;
        foreach (var (key, button) in _navigation)
        {
            button.Background = key == page ? Brush("SelectionBrush") : Brushes.Transparent;
            button.FontWeight = key == page ? FontWeight.SemiBold : FontWeight.Normal;
        }
        if (page == Page.Settings) UpdateStartup();
        if (page == Page.Applications && _lastSnapshot is not null) RefreshApps(_lastSnapshot);
    }

    private Control CreateContent()
    {
        _dashboard.Content = new StackPanel
        {
            Spacing = 16,
            Children = { CreateMetrics(), _standbyWarning, CreateChartPanel(), _platformStatus }
        };
        _applications.VerticalContentAlignment = _sessions.VerticalContentAlignment = VerticalAlignment.Top;
        _applications.Content = CreateAppsPanel();
        _sessions.Content = new StackPanel
        {
            Spacing = 16,
            Children = { CreateHistoryPanel(), CreateLedgerPanel() }
        };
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
        _powerState.FontWeight = FontWeight.SemiBold;
        _powerState.Foreground = Brush("BlueBrush");
        _status.TextAlignment = TextAlignment.Right;
        _status.TextWrapping = TextWrapping.NoWrap;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.Bind(ToolTip.TipProperty, new Avalonia.Data.Binding(nameof(TextBlock.Text)) { Source = _status });
        var status = new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 7,
                    Children = { _powerStateDot, _powerState }
                },
                _status
            }
        };
        Grid.SetColumn(status, 1);
        Grid.SetColumn(_done, 2);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 12,
            Children = { _heading, status, _done }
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
        Button Link(Page page, string path)
        {
            var button = SidebarButton(page.ToString(), path, () => Navigate(page));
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
                Link(Page.Overview, DesktopGlyphs.Overview),
                Link(Page.Applications, DesktopGlyphs.Applications),
                Link(Page.Sessions, DesktopGlyphs.Sessions)
            }
        };
        var actions = SidebarButton("Actions", DesktopGlyphs.Actions);
        var menu = CreateApplicationMenu();
        actions.ContextMenu = menu;
        actions.Click += (_, _) => menu.Open(actions);
        var utilities = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                SidebarButton("Quick preview", DesktopGlyphs.Preview, ShowPreview),
                actions,
                new Border { Height = 1, Background = Brush("BorderBrush"), Margin = new Thickness(10, 8) },
                Link(Page.Settings, DesktopGlyphs.Settings)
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

    private Button SidebarButton(string label, string path, Action? action = null)
    {
        var title = new TextBlock { [!TextBlock.TextProperty] = Localized(label), VerticalAlignment = VerticalAlignment.Center };
        _sidebarLabels.Add(title);
        var button = new Button
        {
            Foreground = Brush("TextBrush"),
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Height = 36,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(12, 0),
            FontSize = 14,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    new Avalonia.Controls.Shapes.Path
                    {
                        Width = 20,
                        Height = 20,
                        Data = Geometry.Parse(path),
                        Stroke = Brush("BlueBrush"),
                        StrokeThickness = 1.8,
                        Stretch = Stretch.Uniform
                    },
                    title
                }
            }
        };
        button.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized(label));
        button.Bind(ToolTip.TipProperty, Localized(label));
        if (action is not null) button.Click += (_, _) => action();
        return button;
    }


    private Control CreateMetrics()
    {
        _remaining.Margin = new Thickness(0, 0, 8, 0);
        _remainingDetail.VerticalAlignment = VerticalAlignment.Center;
        var battery = new StackPanel
        {
            Spacing = 5,
            Margin = new Thickness(0, 0, 14, 0),
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Children = { _batteryMark, _battery }
                },
                new WrapPanel { Children = { _remaining, _remainingDetail } },
                _batteryDetail
            }
        };
        static Border Metric(int column, string label, TextBlock value, TextBlock detail)
        {
            var item = new Border
            {
                BorderBrush = Brush("BorderBrush"),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(20, 0, 8, 0),
                Child = new StackPanel
                {
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { ValueText(label, 13, "MutedBrush"), value, detail }
                }
            };
            Grid.SetColumn(item, column);
            return item;
        }
        var card = PanelBorder(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.4*,1.05*,*"),
            Children =
            {
                battery,
                Metric(1, "Live power", _power, _powerDetail),
                Metric(2, "Today", _today, _todayDetail)
            }
        });
        card.Padding = new Thickness(18, 16);
        return card;
    }
}
