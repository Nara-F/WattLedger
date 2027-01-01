using WattLedger.Desktop;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using WattLedger.Core.Time;

namespace WattLedger.Linux;

internal sealed partial class MainWindow : Window
{
    private readonly WattLedgerService _service;
    private bool _startInTray;
    private readonly bool _monitorTrayHost;
    private readonly Action _shutdown;
    private readonly ReportRefreshGate _reportRefresh = new();
    private readonly DashboardDataLoader _dataLoader;
    private readonly TextBlock _power = ValueText("—", 34, "GreenBrush");
    private readonly TextBlock _powerDetail = DetailText("Waiting for the first sample");
    private readonly TextBlock _battery = ValueText("—", 42, "TextBrush");
    private readonly TextBlock _batteryDetail = DetailText("Battery state unavailable");
    private readonly TextBlock _remaining = DetailText("Battery level");
    private readonly TextBlock _today = ValueText("—", 34, "TextBrush");
    private readonly TextBlock _todayDetail = DetailText("No recorded battery use yet");
    private readonly TextBlock _status = DetailText("Starting local sampler…");
    private readonly TextBlock _platformStatus = DetailText("");
    private readonly TextBlock _powerState = DetailText("STARTING");
    private readonly Border _powerStateDot = new()
    {
        Width = 8,
        Height = 8,
        CornerRadius = new CornerRadius(4),
        Background = Brush("BlueBrush"),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly StackPanel _ledgerRows = new();
    private IReadOnlyList<LedgerEntry>? _entries;
    private readonly AppTags _tags;
    private readonly AppBrowser _browser = new();
    private readonly Button _batch = ActionButton("", null);
    private readonly Button _selectVisible = ActionButton("Select visible", null);
    private readonly Button _uncheck = ActionButton("Clear checks", null);
    private string[]? _batchNames;
    private readonly TextBlock _batchSummary = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeight.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly ComboBox _tagApp = new() { Name = "TagApp", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _tagName = new() { Name = "TagName", MaxLength = 48 };
    private readonly TextBlock _tagError = DetailText("");
    private readonly Border _tagEditor = new() { Name = "TagEditor", IsVisible = false };
    private readonly CheckBox _groupApps = new() { Name = "GroupApps" };
    private readonly TextBlock _energyTotal = ValueText("", 15, "TextBrush");
    private readonly TextBlock _sliceName = new()
    {
        Name = "SliceName",
        FontSize = 9,
        Foreground = Brush("MutedBrush"),
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly TextBlock _sliceShare = ValueText("", 10, "TextBrush");
    private AppBreakdown? _breakdown;
    private Point? _piePointer;
    private int _highlight = -1;
    private readonly Grid _appData = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
    private readonly StackPanel _appsEmpty = new() { Spacing = 14, Margin = new Thickness(0, 80), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _appsTitle = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 9,
        HorizontalAlignment = HorizontalAlignment.Left,
        Background = Brushes.Transparent,
        Classes = { "iconHost" }
    };
    private readonly Grid _energyPie = new() { Name = "EnergyPie", Width = 144, Height = 144 };
    private readonly Grid _energyChart = new() { Margin = new Thickness(0, 12, 26, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _appsHeader = new();
    private readonly ScrollViewer _appsScroll = new();
    private const string AppColumns = "*,110,108";
    private readonly StackPanel _appsRows = new() { Name = "AppRows" };
    private readonly PowerChart _chart = new();
    private ComboBox? _chartModeSelector;
    private ComboBox? _languageSelector;
    private ComboBox? _themeSelector;
    private Button? _followLiveButton;
    private MenuItem? _earlierMenuItem;
    private MenuItem? _laterMenuItem;
    private readonly TextBlock _chartNavigationHint = DetailText("Pan mode: drag left/right to explore today's data.");
    private readonly TextBlock _chartRange = DetailText("Waiting for samples");
    private readonly StackPanel _rangeEditor = new() { Name = "RangeEditor", IsVisible = false, Spacing = 6 };
    private readonly StackPanel _chartFooter = new();
    private readonly TextBlock _selectionContext = DetailText("");
    private readonly Button _fitSelection;
    private readonly StackPanel _selectionActions = new() { Orientation = Orientation.Horizontal, IsVisible = false };
    private readonly TextBlock _selectionSummary = DetailText("");
    private readonly Border _selectionResults = new() { Name = "SelectionResults", IsVisible = false };
    private readonly TextBlock _duration = ValueText("", 17, "TextBrush");
    private readonly TextBlock _net = ValueText("", 17, "TextBrush");
    private readonly TextBlock _average = ValueText("", 17, "TextBrush");
    private readonly TextBlock _coverage = ValueText("", 17, "TextBrush");
    private readonly TextBlock _selectionValidation = new()
    {
        Name = "SelectionValidation",
        FontSize = 13,
        Foreground = Brush("RedBrush"),
        TextWrapping = TextWrapping.Wrap,
        IsVisible = false
    };
    private readonly TextBox _selectionStart = new() { Name = "SelectionStart" };
    private readonly TextBox _selectionEnd = new() { Name = "SelectionEnd" };
    private readonly TrayIcon _trayIcon;
    private NativeMenuItem? _trayStatus;
    private NativeMenuItem? _trayHide;
    private bool _samplingError;
    private readonly DispatcherTimer _reportRefreshTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly TrayHostDetector _trayHostDetector;
    private bool _trayHostAvailable;
    private bool _trayRegistered;
    private bool _allowClose;
    private bool _disposed;
    private bool _checkingClose;
    private LedgerStatus? _latestStatus;
    private Task? _disposeTask;
    private Task _reportRefreshTask = Task.CompletedTask;
    private Task _exportTask = Task.CompletedTask;
    private bool _exportInProgress;
    private string? _startupError;
    private DashboardSnapshot? _lastSnapshot;
    private string _platformTemplate = "";
    private object?[] _platformArguments = [];
    private DateTimeOffset _lastReportRefreshUtc;
    private DateTimeOffset _lastRecordedTimestamp;
    internal IReadOnlyList<PowerPoint> ChartSamples => _chart.Samples;
    internal Task ReportRefreshTask => _reportRefreshTask;

    public MainWindow(
        WattLedgerService service,
        bool startInTray,
        Action shutdown,
        bool monitorTrayHost = true,
        TrayHostDetector? trayHostDetector = null,
        RecordingPreference? recordingPreference = null,
        UpdateCheck? updates = null)
    {
        _fitSelection = ActionButton("Fit selection", _chart.ZoomToSelection);
        _updates = updates ?? new UpdateCheck();
        _service = service;
        _dataLoader = new DashboardDataLoader(service);
        _startInTray = startInTray;
        _monitorTrayHost = monitorTrayHost;
        _trayHostDetector = trayHostDetector ?? new TrayHostDetector();
        _shutdown = shutdown;
        _recording = recordingPreference ?? new RecordingPreference();
        _tags = new AppTags(_recording.FilePath);
        _closePreference = new ClosePreference(_recording.FilePath);
        _closeAction = _closePreference.Load();
        _recordApps.IsChecked = _recording.Load();
        _service.SetAppRecording(_recordApps.IsChecked == true);
        KeyDown += OnSettingsKey;
        UpdateStartup();
        Activated += (_, _) => UpdateStartup();
        Title = "WattLedger";
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);
        _platformStatus.IsVisible = false;
        Background = Brush("WindowBackgroundBrush");
        Width = 1120;
        Height = 800;
        MinWidth = 780;
        MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = LedgerIcon.CreateWindowIcon();
        Content = CreateContent();
        _ = _updates.CheckOnStartupAsync(_recording.LoadUpdateChecks());
        if (Application.Current is App) _ = ConfigureMotionAsync();
        _trayIcon = CreateTrayIcon();
        UpdateTrayTooltip(null);

        _service.StatusUpdated += OnStatusUpdated;
        _service.StandbyElevated += OnStandbyElevated;
        _service.SampleRecorded += OnSampleRecorded;
        _service.Error += OnError;
        Opened += OnOpened;
        Closing += OnClosing;
        Closed += OnClosed;
        _reportRefreshTimer.Tick += OnReportRefresh;
        _trayHostDetector.AvailabilityChanged += OnTrayHostAvailabilityChanged;
        AppText.LanguageChanged += OnLanguageChanged;
        if (Application.Current is App app) app.ThemeChanged += OnThemeChanged;
        _chart.SelectionChanged += (_, _) =>
        {
            if (_rangeEditor.IsVisible && (_chart.IsFocused || _chart.Selection is null)) CloseRangeEditor();
            UpdateSelectionSummary();
        };
        _chart.ViewChanged += (_, _) => UpdateChartRange();
        PropertyChanged += (_, args) =>
        {
            if (args.Property != WindowStateProperty && args.Property != IsVisibleProperty) return;
            UpdateTrayActions();
            if (!CanRefresh)
            {
                _reportRefresh.SetVisible(false);
                _reportRefreshTimer.Stop();
            }
            else if (_reportRefresh.SetVisible(true)) RefreshReportNow();
        };
    }

    private bool CanRefresh => IsVisible && WindowState != WindowState.Minimized && !_disposed;

    public void SetStartupError(string message) => Post(() =>
    {
        _startupError = message;
        _status.Text = AppText.Format("Could not start sampling: {0}", message);
        _powerState.Text = AppText.Get("NOT RECORDING");
        _powerState.Foreground = Brush("OrangeBrush");
        _powerStateDot.Background = Brush("OrangeBrush");
        UpdateTrayTooltip(null);
        ShowWindow();
    });

    public void SetPlatformStatus(string message)
    {
        const string suspendError = "Could not update suspend state: ";
        if (message.StartsWith(suspendError, StringComparison.Ordinal))
            SetPlatformError("Could not update suspend state: {0}", message[suspendError.Length..]);
        else Post(() => SetPlatformMessage(message));
    }

    public void SetPlatformError(string template, params object?[] arguments) =>
        Post(() => SetPlatformMessage(template, arguments));

    private void SetPlatformMessage(string template, params object?[] arguments)
    {
        _platformTemplate = template;
        _platformArguments = arguments;
        _platformStatus.Text = AppText.Format(template, arguments);
        _platformStatus.IsVisible = _platformStatus.Text.Length > 0;
    }

    private void OnThemeChanged(object? sender, EventArgs args) => Post(() =>
    {
        _batteryMark.InvalidateVisual();
        if (Application.Current is App app && _themeSelector is not null && !Equals(_themeSelector.SelectedItem, app.CurrentThemeMode))
            _themeSelector.SelectedItem = app.CurrentThemeMode;
    });

    private void OnLanguageChanged(object? sender, EventArgs args) => Post(() =>
    {
        _heading.Text = AppText.Get(_page.ToString());
        RefreshUpdates();
        _trayIcon.Menu = CreateTrayMenu();
        if (_languageSelector is not null && !Equals(_languageSelector.SelectedItem, AppText.CurrentLanguage))
            _languageSelector.SelectedItem = AppText.CurrentLanguage;
        UpdateStartup();
        _platformStatus.Text = AppText.Format(_platformTemplate, _platformArguments);
        if (_lastSnapshot is not null) ApplyReport(_lastSnapshot, updateSamples: false);
        if (_startupError is not null)
        {
            _status.Text = AppText.Format("Could not start sampling: {0}", _startupError);
            _powerState.Text = AppText.Get("NOT RECORDING");
            UpdateTrayTooltip(null);
        }
        else if (_latestStatus is not null) ApplyStatus(_latestStatus);
        else UpdateTrayTooltip(null);
        ClearValidation();
        _chart.RefreshLanguage();
        UpdateChartRange();
        UpdateSelectionSummary();
    });

    private Control CreateChartPanel()
    {
        var legend = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        legend.Bind(ToolTip.TipProperty, Localized("Power: + discharge / − charging · blue dashed line: battery %"));
        legend.Children.Add(LegendItem("Power (W)", "ChartPowerBrush"));
        legend.Children.Add(LegendItem("Battery (%)", "ChartBatteryBrush", dashed: true));
        _chart.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Power & battery · today"));
        var tools = new WrapPanel { Name = "ChartToolbar", HorizontalAlignment = HorizontalAlignment.Right };
        _chartModeSelector = new ComboBox
        {
            Name = "ChartModeSelector",
            ItemsSource = Enum.GetValues<ChartInteractionMode>(),
            ItemTemplate = new FuncDataTemplate<ChartInteractionMode>((mode, _) => ChoiceText(mode.ToString())),
            SelectedItem = _chart.InteractionMode,
            MinWidth = 112,
            Margin = new Thickness(0, 0, 8, 0)
        };
        _chartModeSelector.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Chart interaction mode"));
        _chartModeSelector.SelectionChanged += (_, _) =>
        {
            if (_chartModeSelector.SelectedItem is ChartInteractionMode mode && mode != _chart.InteractionMode)
                _chart.InteractionMode = mode;
        };
        _chartModeSelector.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = _chartNavigationHint });
        _earlierMenuItem = ActionMenuItem("← Earlier", () => _chart.Pan(-_chart.VisibleRange.Seconds * .2));
        _laterMenuItem = ActionMenuItem("Later →", () => _chart.Pan(_chart.VisibleRange.Seconds * .2));
        _followLiveButton = ActionButton("Live ✓", _chart.FollowLive);
        _followLiveButton.Classes.Add("chart");
        tools.Children.Add(_chartModeSelector);
        tools.Children.Add(_followLiveButton);
        var actions = ActionMenu("Chart actions",
            ActionMenuItem("Zoom in", () => _chart.Zoom(.5)),
            ActionMenuItem("Zoom out", () => _chart.Zoom(2)),
            new Separator(),
            _earlierMenuItem,
            _laterMenuItem,
            new Separator(),
            ActionMenuItem("Fit today", _chart.ResetView),
            ActionMenuItem("Fit selection", _chart.ZoomToSelection),
            ActionMenuItem("Clear selection", ClearSelection));
        actions.Margin = new Thickness(0);
        actions.Classes.Add("chart");
        actions.Width = 36;
        actions.Padding = new Thickness(0);
        tools.Children.Add(actions);
        _chart.Bind(ToolTip.TipProperty, Localized("Horizontal scroll: pan · Vertical / Ctrl+wheel: zoom · Shift/middle drag: pan · Double-click / Home: fit today · End: follow live"));
        _selectionSummary.Bind(ToolTip.TipProperty, Localized("Range estimates use recorded power rates; missing readings and sleep gaps are excluded. Ledger totals also use capacity calibration."));
        Avalonia.Automation.AutomationProperties.SetLiveSetting(_selectionValidation, Avalonia.Automation.AutomationLiveSetting.Polite);
        _selectionSummary.Name = "SelectionSummary";
        _selectionSummary.TextAlignment = TextAlignment.Center;
        Grid.SetColumn(tools, 1);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { legend, tools } };
        var footer = CreateChartFooter();
        _chart.MinHeight = 154;
        _chart.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(_chart, 1);
        Grid.SetRow(footer, 2);
        UpdateChartRange();
        return PanelBorder(new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Children = { header, _chart, footer }
        });
    }

    private Control CreateChartFooter()
    {
        var edit = ActionButton("", ToggleRangeEditor);
        edit.Name = "EditRange";
        edit.Classes.Add("chart");
        edit.Padding = new Thickness(6, 0);
        edit.Bind(ToolTip.TipProperty, Localized("Edit time range"));
        edit.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Edit time range"));
        _chartRange.VerticalAlignment = VerticalAlignment.Center;
        _chartRange.FontWeight = FontWeight.SemiBold;
        _chartRange.Foreground = Brush("TextBrush");
        edit.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Width = 16, Height = 16, Stretch = Stretch.Uniform,
                    Data = Geometry.Parse(DesktopGlyphs.Range), Stroke = Brush("BlueBrush"),
                    StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round
                },
                _chartRange
            }
        };

        _fitSelection.Classes.Add("chart");
        _fitSelection.Foreground = Brush("BlueBrush");
        var clear = ActionButton("", ClearSelection);
        clear.Bind(ToolTip.TipProperty, Localized("Clear selection"));
        clear.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Clear selection"));
        clear.Classes.Add("chart");
        clear.Width = 32;
        clear.Padding = clear.Margin = new Thickness(0);
        clear.Content = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(DesktopGlyphs.Quit),
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform,
            Stroke = Brush("MutedBrush"),
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round
        };
        _selectionActions.Children.Add(_fitSelection);
        _selectionActions.Children.Add(clear);
        _selectionContext.Name = "SelectionContext";
        _selectionContext.FontSize = 12;
        _selectionContext.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_selectionContext, 1);
        Grid.SetColumn(_selectionActions, 2);
        _chartFooter.Children.Add(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Children = { edit, _selectionContext, _selectionActions }
        });
        _rangeEditor.Children.Add(new WrapPanel
        {
            Children =
            {
                TimeField("From", "Selection start time", _selectionStart),
                TimeField("To", "Selection end time", _selectionEnd),
                ActionButton("Calculate", SelectEnteredRange),
                ActionButton("Cancel", () => { CloseRangeEditor(); edit.Focus(); })
            }
        });
        _rangeEditor.Children.Add(_selectionValidation);
        _rangeEditor.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            CloseRangeEditor();
            edit.Focus();
            e.Handled = true;
        };
        var panel = new Border { Classes = { "disclosure" }, Child = _rangeEditor };
        panel.Bind(IsVisibleProperty, _rangeEditor.GetObservable(IsVisibleProperty));
        _chartFooter.Children.Add(panel);
        _chartFooter.Children.Add(CreateSelectionResults());
        return _chartFooter;
    }

    private Control CreateSelectionResults()
    {
        static Control Reading(int column, string label, TextBlock value)
        {
            var caption = DetailText(label);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            var item = new Border
            {
                BorderBrush = Brush("BorderBrush"),
                BorderThickness = new Thickness(column == 0 ? 0 : 1, 0, 0, 0),
                Child = new StackPanel
                {
                    Spacing = 3,
                    Children = { caption, new Viewbox { Height = 24, StretchDirection = StretchDirection.DownOnly, Child = value } }
                }
            };
            Grid.SetColumn(item, column);
            return item;
        }
        _selectionResults.Background = Brush("CardAltBrush");
        _selectionResults.CornerRadius = new CornerRadius(12);
        _selectionResults.Margin = new Thickness(0, 6, 0, 0);
        _selectionResults.Padding = new Thickness(8, 10);
        _selectionResults.Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*,*,*"),
                    Children =
                    {
                        Reading(0, "Duration", _duration), Reading(1, "Net energy", _net),
                        Reading(2, "Average power", _average), Reading(3, "Coverage", _coverage)
                    }
                },
                _selectionSummary
            }
        };
        return _selectionResults;
    }

    private void ToggleRangeEditor()
    {
        if (_rangeEditor.IsVisible) { CloseRangeEditor(); return; }
        var range = _chart.VisibleRange;
        _selectionStart.Text = (_chart.Selection?.Start ?? range.Start).ToLocalTime().ToString("HH:mm:ss");
        _selectionEnd.Text = (_chart.Selection?.End ?? range.End).ToLocalTime().ToString("HH:mm:ss");
        _rangeEditor.IsVisible = true;
        _selectionStart.Focus();
        _selectionStart.SelectAll();
    }

    private void CloseRangeEditor()
    {
        _rangeEditor.IsVisible = false;
        ClearValidation();
    }

    private StackPanel TimeField(string label, string name, TextBox field)
    {
        field.Classes.Add("time");
        field.PlaceholderText = "HH:mm:ss";
        field.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized(name));
        field.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            SelectEnteredRange();
            e.Handled = true;
        };
        field.TextChanging += (_, _) => ClearValidation();
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 16, 0),
            Children =
            {
                new TextBlock
                {
                    [!TextBlock.TextProperty] = Localized(label),
                    FontSize = 14,
                    VerticalAlignment = VerticalAlignment.Center
                },
                field
            }
        };
    }

    private void ClearSelection()
    {
        _selectionStart.Text = _selectionEnd.Text = "";
        _chart.ClearSelection();
        _chart.Focus();
    }

    private void ClearValidation()
    {
        _selectionValidation.IsVisible = false;
        _selectionStart.Classes.Remove("invalid");
        _selectionEnd.Classes.Remove("invalid");
    }

    private void UpdateChartRange()
    {
        var range = _chart.VisibleRange;
        var hasSamples = _chart.Samples.Count > 0;
        var fullRange = !_chart.CanPanEarlier && !_chart.CanPanLater;
        var boundary = fullRange ? AppText.Get("All today's data fits; zoom in to pan") :
            !_chart.CanPanEarlier ? AppText.Get("At the earliest recorded data") : !_chart.CanPanLater ? AppText.Get("At the latest recorded data") : AppText.Get("Earlier and later data available");
        _chartFooter.IsVisible = hasSamples;
        _chartRange.Text = OverviewReadings.Range(range, _chart.Samples.Count, _chart.Selection);
        _chartNavigationHint.Text = _chart.InteractionMode == ChartInteractionMode.Pan
            ? AppText.Get("Pan mode: drag left/right to move through today's recorded data. Choose Select to measure a range.")
            : AppText.Get("Select mode: drag between two recorded points to calculate a range. Choose Pan to move the view.");
        if (_chartModeSelector is not null && !Equals(_chartModeSelector.SelectedItem, _chart.InteractionMode))
            _chartModeSelector.SelectedItem = _chart.InteractionMode;
        if (_earlierMenuItem is not null) _earlierMenuItem.IsEnabled = hasSamples && _chart.CanPanEarlier;
        if (_laterMenuItem is not null) _laterMenuItem.IsEnabled = hasSamples && _chart.CanPanLater;
        if (_followLiveButton is not null)
        {
            ToolTip.SetTip(_followLiveButton, hasSamples ? AppText.Format("{0:N0} samples", _chart.Samples.Count) + " · " + boundary : null);
            _followLiveButton.Classes.Set("live", _chart.IsFollowingLive && hasSamples);
            _followLiveButton.Content = AppText.Get(_chart.IsFollowingLive && hasSamples ? "Live ✓" : "Resume live");
            _followLiveButton.IsVisible = hasSamples;
        }
    }

    private void UpdateSelectionSummary()
    {
        var stats = _chart.Selection;
        _chartRange.Text = OverviewReadings.Range(_chart.VisibleRange, _chart.Samples.Count, stats);
        _selectionActions.IsVisible = stats is not null;
        _selectionResults.IsVisible = _fitSelection.IsVisible = stats is { DurationSeconds: > 0 };
        if (stats is null)
        {
            _selectionContext.Text = "";
            return;
        }
        var readings = SelectionReadings.From(stats);
        _selectionContext.Text = readings.Context;
        if (stats.Point is not null) return;
        _duration.Text = readings.Duration;
        _net.Text = readings.Net;
        _average.Text = readings.Average;
        _coverage.Text = readings.Coverage;
        _coverage.Foreground = Brush(stats.Coverage < 1 ? "OrangeBrush" : "TextBrush");
        _selectionSummary.Text = readings.Details;
    }

    private void SelectEnteredRange()
    {
        ClearValidation();
        string[] formats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"];
        var startOk = TimeOnly.TryParseExact(_selectionStart.Text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
        var endOk = TimeOnly.TryParseExact(_selectionEnd.Text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end);
        if (!startOk || !endOk || end <= start)
        {
            if (!startOk) _selectionStart.Classes.Add("invalid");
            if (!endOk || (startOk && end <= start)) _selectionEnd.Classes.Add("invalid");
            _selectionValidation.Text = AppText.Get("Enter two times as HH:mm or HH:mm:ss, with the end after the start. Both times must stay within the same day; ranges crossing midnight are not supported.");
            _selectionValidation.IsVisible = true;
            return;
        }
        var date = _chart.Samples.Count > 0 ? DateOnly.FromDateTime(_chart.Samples[0].Timestamp.LocalDateTime) : DateOnly.FromDateTime(DateTime.Today);
        var from = new DateTimeOffset(date.ToDateTime(start, DateTimeKind.Local));
        var to = new DateTimeOffset(date.ToDateTime(end, DateTimeKind.Local));
        if (_chart.Samples.Count == 0 || to < _chart.Samples[0].Timestamp || from > _chart.Samples[^1].Timestamp)
        {
            _selectionValidation.Text = AppText.Get("Choose a range that overlaps today's recorded samples.");
            _selectionValidation.IsVisible = true;
            return;
        }
        CloseRangeEditor();
        _chart.SelectRange(from, to);
        _chart.Focus();
    }

    private static Control LegendItem(string label, string color, bool dashed = false)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new Thickness(0, 0, 18, 0) };
        row.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(dashed ? "M0 1 H4 M7 1 H11 M14 1 H18" : "M0 1 H18"),
            Width = 18,
            Height = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Stroke = Brush(color),
            StrokeThickness = 2
        });
        row.Children.Add(new TextBlock { [!TextBlock.TextProperty] = Localized(label), FontSize = 13, Foreground = Brush("MutedBrush") });
        return row;
    }

    private static Border PanelBorder(Control child) => new()
    {
        Background = Brush("CardBrush"),
        BorderBrush = Brush("BorderBrush"),
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(22, 18),
        Child = child
    };

    private Control CreateAppsPanel()
    {
        _groupApps.Bind(ContentControl.ContentProperty, Localized("Group by category"));
        _groupApps.IsCheckedChanged += (_, _) =>
        {
            _appsScroll.Offset = default;
            if (_lastSnapshot is not null) RefreshApps(_lastSnapshot);
        };
        var edit = ActionButton("Edit tags", () => OpenTagEditor(null));
        edit.Name = "EditTags";
        edit.Bind(IsVisibleProperty, new Binding(nameof(IsVisible)) { Source = _groupApps });
        Grid.SetColumn(edit, 1);
        Grid.SetColumn(_groupApps, 2);
        var title = ValueText("Estimated energy today", 16, "TextBrush");
        title.VerticalAlignment = VerticalAlignment.Center;
        _appsTitle.Children.Add(Aniterial.Icon("mi_pie_chart", 24));
        _appsTitle.Children.Add(title);
        _appsTitle.VerticalAlignment = VerticalAlignment.Center;
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
            Children = { _appsTitle, edit, _groupApps }
        };
        _energyTotal.Name = "EnergyTotal";
        _sliceShare.HorizontalAlignment = HorizontalAlignment.Center;
        var center = new StackPanel
        {
            Width = 84,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Children =
            {
                _sliceName,
                new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = _energyTotal },
                _sliceShare
            }
        };
        var ring = new Grid { Width = 144, Height = 144, Children = { _energyPie, center } };
        _energyPie.Background = Brushes.Transparent;
        _energyPie.PointerMoved += (_, e) => HighlightSlice(e.GetPosition(_energyPie));
        _energyPie.PointerExited += (_, _) => HighlightSlice(null);
        _energyChart.Children.Add(new Viewbox { Child = ring });
        _energyChart.Width = 240;
        _appData.SizeChanged += (_, e) => _energyChart.Width = AppEnergyChart.Diameter(e.NewSize.Width, 422);
        // App cells already include eight pixels of trailing padding.
        ReserveScrollGutter(_appsHeader, _appsRows, 8);
        _appsScroll.Content = _appsRows;
        Grid.SetRow(_appsScroll, 1);
        var list = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 2),
            Children = { _appsHeader, _appsScroll }
        };
        Grid.SetColumn(list, 1);
        _appData.Children.Add(_energyChart);
        _appData.Children.Add(list);
        _appData.Classes.Add("appData");
        var search = new TextBox { Name = "AppSearch", Classes = { "tag" } };
        search.Bind(TextBox.PlaceholderTextProperty, Localized("Search apps or tags"));
        search.TextChanging += (_, _) =>
        {
            _browser.Query = search.Text ?? "";
            _appsScroll.Offset = default;
            RefreshAppList();
        };
        _selectVisible.Name = "SelectVisible";
        _selectVisible.Click += (_, _) => { _browser.Selected.UnionWith(_browser.Visible); RefreshAppList(); };
        _uncheck.Click += (_, _) => { _browser.Selected.Clear(); RefreshAppList(); };
        _batch.Name = "BatchTags";
        _batch.Click += (_, _) => OpenTagEditor(null, true);
        var filters = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"),
            Children = { search, _selectVisible, _uncheck, _batch }
        };
        search.Margin = new Thickness(0, 0, 8, 0);
        for (var i = 1; i < filters.Children.Count; i++) Grid.SetColumn(filters.Children[i], i);
        filters.Bind(IsVisibleProperty, new Binding(nameof(IsVisible)) { Source = _groupApps });
        Grid.SetRow(filters, 1);
        CreateTagEditor();
        Grid.SetRow(_tagEditor, 2);
        Grid.SetRow(_appData, 3);
        Grid.SetRow(_appsEmpty, 3);
        var panel = PanelBorder(new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            RowSpacing = 10,
            Children = { header, filters, _tagEditor, _appData, _appsEmpty }
        });
        panel.VerticalAlignment = VerticalAlignment.Top;
        return panel;
    }

    private void CreateTagEditor()
    {
        _tagApp.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Application"));
        _tagName.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("App tag"));
        _tagName.Bind(TextBox.PlaceholderTextProperty, Localized("App tag"));
        _tagName.Classes.Add("tag");
        _tagApp.SelectionChanged += (_, _) =>
        {
            if (_tagApp.SelectedItem is string name) _tagName.Text = _tags.Tag(name);
            _tagError.IsVisible = false;
        };
        var choose = ActionButton("", null);
        choose.Name = "ChooseTag";
        choose.Content = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M1,1 L5,5 L9,1"),
            Stroke = Brush("MutedBrush"),
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };
        choose.Bind(ToolTip.TipProperty, Localized("Choose tag"));
        choose.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Choose tag"));
        choose.Click += (_, _) =>
        {
            var menu = new ContextMenu();
            foreach (var label in _tags.Choices)
            {
                var item = new MenuItem { Header = label };
                item.Click += (_, _) => _tagName.Text = label;
                menu.Items.Add(item);
            }
            choose.ContextMenu = menu;
            menu.Open(choose);
        };
        var save = ActionButton("Save", () => SaveTag(false));
        save.Name = "SaveTag";
        var reset = ActionButton("Reset to automatic", () => SaveTag(true));
        reset.Name = "ResetTag";
        var cancel = ActionButton("Cancel", () => _tagEditor.IsVisible = false);
        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 6,
            Children = { _tagApp, _tagName, choose, save, reset, cancel }
        };
        for (var i = 0; i < fields.Children.Count; i++)
        {
            Grid.SetColumn(fields.Children[i], i);
            fields.Children[i].Margin = new Thickness(0);
        }
        _tagError.Foreground = Brush("RedBrush");
        _tagError.IsVisible = false;
        fields.Children.Add(_batchSummary);
        _tagEditor.Classes.Add("disclosure");
        _tagEditor.Child = new StackPanel { Spacing = 6, Children = { fields, _tagError } };
        _tagEditor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) _tagEditor.IsVisible = false;
            else if (e.Key == Key.Enter && _tagName.IsFocused) SaveTag(false);
            else return;
            e.Handled = true;
        };
    }

    private void RefreshAppList()
    {
        if (_lastSnapshot is not null) RefreshApps(_lastSnapshot);
    }

    private void UpdateBatch()
    {
        _batch.IsVisible = _uncheck.IsVisible = _browser.Selected.Count > 0;
        _batch.Content = AppText.Format("Edit {0} tags", _browser.Selected.Count);
        _selectVisible.IsEnabled = _browser.Visible.Length > 0;
        if (_batchNames is not null && !_browser.Selected.SetEquals(_batchNames)) _tagEditor.IsVisible = false;
    }

    private void OpenTagEditor(string? name, bool batch = false)
    {
        if (_lastSnapshot is not { Apps.Count: > 0 } snapshot) return;
        var names = snapshot.Apps.Select(a => a.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        _batchNames = batch ? _browser.Selected.ToArray() : null;
        _tagApp.IsVisible = !batch;
        _batchSummary.IsVisible = batch;
        _batchSummary.Text = batch ? AppText.Format("Selected apps: {0}", _browser.Selected.Count) : null;
        _tagApp.ItemsSource = names;
        var selected = name ?? names[0];
        _tagApp.SelectedItem = selected;
        _tagName.Text = batch ? "" : _tags.Tag(selected);
        _tagError.IsVisible = false;
        _tagEditor.IsVisible = true;
        if (!batch && name is null) _tagApp.Focus();
        else { _tagName.Focus(); _tagName.SelectAll(); }
    }

    private void SaveTag(bool reset)
    {
        if (_tagApp.SelectedItem is not string name || _lastSnapshot is null) return;
        var error = _tags.SaveMany(_batchNames ?? [name], reset ? null : _tagName.Text ?? "");
        if (error is not null)
        {
            _tagError.Text = error;
            _tagError.IsVisible = true;
            return;
        }
        _tagEditor.IsVisible = false;
        if (_batchNames is not null) _browser.Selected.Clear();
        _batchNames = null;
        RefreshApps(_lastSnapshot);
    }

    private void UpdateAppsHeader(bool cpuOnly)
    {
        _appsHeader.Children.Clear();
        _appsHeader.ColumnDefinitions = new ColumnDefinitions(cpuOnly ? "*,180" : AppColumns);
        string first = _groupApps.IsChecked == true ? "Category" : "Application";
        string[] headings = cpuOnly ? [first, "CPU time · share"] : [first, "Est. energy", "Battery equiv."];
        for (var index = 0; index < headings.Length; index++)
        {
            var label = DetailText(headings[index]);
            label.TextAlignment = index == 0 ? TextAlignment.Left : TextAlignment.Right;
            label.Margin = new Thickness(index == 0 && !cpuOnly ? 20 : 0, 0, 8, 9);
            Grid.SetColumn(label, index);
            _appsHeader.Children.Add(label);
        }
    }

    private ContextMenu CreateApplicationMenu() => new()
    {
        Placement = PlacementMode.RightEdgeAlignedBottom,
        HorizontalOffset = 8,
        MinWidth = 204,
        ItemsSource = new Control[]
        {
            ActionMenuItem("Export CSV", () => ExportAsync("csv"), "M5,1 H12 L16,5 V17 H2 V1 Z M5,8 H13 M5,11 H13 M9,8 V14"),
            ActionMenuItem("Export Markdown", () => ExportAsync("md"), "M2,1 H12 L16,5 V17 H2 Z M5,8 H13 M5,11 H13 M5,14 H10"),
            ActionMenuItem("Export JSON", () => ExportAsync("json"), "M6,2 Q4,2 4,5 V7 L2,9 L4,11 V13 Q4,16 6,16 M12,2 Q14,2 14,5 V7 L16,9 L14,11 V13 Q14,16 12,16"),
            new Separator(),
            ActionMenuItem("Settings", () => ShowSettings(true), "M2,5 H5 M9,5 H16 M2,13 H9 M13,13 H16 M5,5 A2,2 0 1 0 9,5 A2,2 0 1 0 5,5 M9,13 A2,2 0 1 0 13,13 A2,2 0 1 0 9,13"),
            ActionMenuItem("Open data folder", OpenDataFolder, "M1,4 H7 L9,6 H17 V15 H1 Z M1,8 H17"),
            ActionMenuItem("Hide to tray", () => Post(RequestTray), "M9,1 V11 M5,7 L9,11 L13,7 M2,12 V16 H16 V12"),
            new Separator(),
            ActionMenuItem("Quit", () => Post(Quit), "M9,1 V9 M5,4 A7,7 0 1 0 13,4")
        }
    };

    private Control CreateThemeSelector()
    {
        var selector = _themeSelector = new ComboBox
        {
            ItemsSource = Enum.GetValues<ThemeMode>(),
            ItemTemplate = new FuncDataTemplate<ThemeMode>((mode, _) => ChoiceText(mode.ToString())),
            SelectedItem = (Application.Current as App)?.CurrentThemeMode ?? ThemeMode.System,
            Width = 180,
            Margin = new Thickness(0)
        };
        selector.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Color theme"));
        selector.Bind(ToolTip.TipProperty, Localized("Color theme: System follows the desktop appearance"));
        selector.SelectionChanged += (_, _) =>
        {
            if (Application.Current is not App app || selector.SelectedItem is not ThemeMode mode || mode == app.CurrentThemeMode) return;
            try { app.SetThemeMode(mode); }
            catch (Exception ex)
            {
                SettingsError("Could not save theme preference: {0}", ex.Message);
                selector.SelectedItem = app.CurrentThemeMode;
            }
        };
        return selector;
    }

    private Control CreateLanguageSelector()
    {
        var selector = _languageSelector = new ComboBox
        {
            ItemsSource = Enum.GetValues<AppLanguage>(),
            SelectedItem = AppText.CurrentLanguage,
            Width = 180,
            Margin = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<AppLanguage>((language, _) =>
                ChoiceText(language == AppLanguage.System ? "System" : language == AppLanguage.English ? "English" : "简体中文"))
        };
        selector.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Language"));
        selector.SelectionChanged += (_, _) =>
        {
            if (selector.SelectedItem is not AppLanguage language || language == AppText.CurrentLanguage) return;
            try { AppText.SetLanguage(language); }
            catch (Exception ex)
            {
                SettingsError("Could not save language preference: {0}", ex.Message);
                selector.SelectedItem = AppText.CurrentLanguage;
            }
        };
        return selector;
    }

    private static Binding Localized(string text) => new(nameof(AppText.Revision))
    {
        Source = AppText.Instance,
        Converter = new FuncValueConverter<int, string>(_ => AppText.Get(text))
    };

    private static TextBlock ChoiceText(string value) => new()
    {
        [!TextBlock.TextProperty] = Localized(value),
        Foreground = Brush("TextBrush"),
        FontSize = 14,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static MenuItem ActionMenuItem(string text, Action action, string? icon = null)
    {
        var item = new MenuItem { [!MenuItem.HeaderProperty] = Localized(text) };
        if (icon is not null)
            item.Icon = new Avalonia.Controls.Shapes.Path
            {
                Width = 18,
                Height = 18,
                Data = Geometry.Parse(icon),
                Stroke = Brush("MutedBrush"),
                StrokeThickness = 1.5,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round
            };
        item.Click += (_, _) => action();
        return item;
    }

    private static Button ActionMenu(string label, params Control[] items)
    {
        var menu = new ContextMenu { ItemsSource = items };
        var button = ActionButton("•••", null);
        button.ContextMenu = menu;
        button.Click += (_, _) => menu.Open(button);
        button.Bind(ToolTip.TipProperty, Localized(label));
        button.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized(label));
        return button;
    }

    private static Button ActionButton(string text, Action? action)
    {
        var button = new Button
        {
            [!Button.ContentProperty] = Localized(text),
            Margin = new Thickness(0, 0, 8, 0)
        };
        button.Classes.Add("command");
        if (action is not null) button.Click += (_, _) => action();
        return button;
    }

    private TrayIcon CreateTrayIcon()
    {
        var tray = new TrayIcon
        {
            Icon = LedgerIcon.CreateWindowIcon(),
            ToolTipText = "WattLedger",
            IsVisible = true,
            Menu = CreateTrayMenu()
        };
        tray.Clicked += (_, _) => ShowWindow();
        try
        {
            TrayIcon.SetIcons(Application.Current!, new TrayIcons { tray });
            _trayRegistered = true;
        }
        catch (Exception ex)
        {
            SetPlatformMessage("System tray unavailable: {0}", ex.Message);
        }

        return tray;
    }

    private NativeMenu CreateTrayMenu()
    {
        var menu = new NativeMenu();
        _trayStatus = new NativeMenuItem(TrayStatus.Describe(_latestStatus, _startupError is not null, _samplingError))
        {
            IsEnabled = false
        };
        _trayHide = new NativeMenuItem(AppText.Get("Hide window"));
        _trayHide.Click += (_, _) => RequestTray();
        UpdateTrayActions();
        var show = new NativeMenuItem(AppText.Get("Open WattLedger"));
        show.Click += (_, _) => ShowWindow();
        var data = new NativeMenuItem(AppText.Get("Open data folder"));
        data.Click += (_, _) => OpenDataFolder();
        var exit = new NativeMenuItem(AppText.Get("Quit"));
        exit.Click += (_, _) => Quit();
        menu.Add(_trayStatus);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(show);
        menu.Add(_trayHide);
        var settings = new NativeMenuItem(AppText.Get("Settings"));
        settings.Click += (_, _) =>
        {
            ShowWindow();
            ShowSettings(true);
        };
        menu.Add(settings);
        menu.Add(data);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(exit);
        return menu;
    }

    private async Task ConfigureMotionAsync()
    {
        if (await DesktopMotion.IsEnabledAsync() && !_disposed)
            Classes.Add("motion");
    }

    private async void OnOpened(object? sender, EventArgs args)
    {
        _reportRefresh.SetVisible(true);
        RefreshReportNow();
        if (!_monitorTrayHost || _trayHostDetectorStarted) return;
        if (_trayPreview.IsChecked == true && GnomePreviewInstaller.IsGnome && GnomePreviewInstaller.Pending)
            _ = ChangeTrayPreviewAsync(retry: true);
        try
        {
            await _trayHostDetector.StartAsync();
            if (_disposed) return;
            _trayHostDetectorStarted = true;
            _trayHostAvailable = _trayRegistered && _trayHostDetector.IsAvailable == true;
            UpdateTrayActions();
            // Only the first opening may honor --tray. An explicit activation
            // during async host discovery must keep the window on screen.
            var hideAtLaunch = _startInTray && _trayHostAvailable && _startupError is null;
            _startInTray = false;
            if (hideAtLaunch) HideToTray();
        }
        catch (Exception ex)
        {
            if (_disposed) return;
            _startInTray = false;
            _trayHostAvailable = false;
            UpdateTrayActions();
            SetPlatformMessage("Could not confirm a tray host; window stays available. {0}", ex.Message);
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose || _disposed || args.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
        args.Cancel = true;
        // Finish the native close event before hiding or starting application shutdown.
        if (_closeAction == CloseAction.Quit) Post(Quit);
        else Post(RequestTray);
    }

    private async void RequestTray()
    {
        if (_checkingClose || _allowClose || !IsVisible) return;
        _checkingClose = true;
        try
        {
            if (_monitorTrayHost && !_trayHostDetectorStarted)
            {
                await _trayHostDetector.StartAsync();
                _trayHostDetectorStarted = true;
            }
            if (_disposed || _allowClose || !IsVisible) return;
            if (_trayRegistered && _trayHostDetector.IsAvailable == true) HideToTray();
            else
            {
                SetPlatformMessage("The tray is unavailable. To exit, choose Actions → Quit.");
                Navigate(Page.Overview);
            }
        }
        catch (Exception ex)
        {
            if (_disposed) return;
            SetPlatformMessage("Could not confirm a tray host; window stays available. {0}", ex.Message);
            Navigate(Page.Overview);
        }
        finally { _checkingClose = false; }
    }

    private void DismissPopups()
    {
        // GNOME disconnects the Wayland client if a tooltip/menu still owns an
        // xdg_popup when its parent toplevel is destroyed by Hide().
        foreach (var control in this.GetVisualDescendants().OfType<Control>().ToArray())
        {
            if (ToolTip.GetIsOpen(control)) ToolTip.SetIsOpen(control, false);
            if (control.ContextMenu is { IsOpen: true } menu) menu.Close();
            if (control is ComboBox { IsDropDownOpen: true } combo) combo.IsDropDownOpen = false;
        }
    }

    private void HideToTray()
    {
        DismissPopups();
        _reportRefresh.SetVisible(false);
        _reportRefreshTimer.Stop();
        Hide();
    }

    private bool _trayHostDetectorStarted;

    private void UpdateTrayActions()
    {
        if (_trayHide is not null) _trayHide.IsEnabled = IsVisible && _trayHostAvailable;
    }

    internal void OnTrayHostAvailabilityChanged(object? sender, bool available) => Post(() =>
    {
        available &= _trayRegistered;
        var disappeared = _trayHostAvailable && !available;
        if (available && _platformTemplate is "The tray is unavailable. To exit, choose Actions → Quit."
            or "No StatusNotifier host found. WattLedger stays available in this window.")
            SetPlatformMessage("");
        _trayHostAvailable = available;
        UpdateTrayActions();
        if (!available && !IsVisible && disappeared)
        {
            ShowWindow();
            SetPlatformMessage("System tray host disappeared; WattLedger window restored.");
        }
        else if (!available && IsVisible)
        {
            SetPlatformMessage("No StatusNotifier host found. WattLedger stays available in this window.");
        }
    });

    private void OnClosed(object? sender, EventArgs args)
    {
        _ = DisposeAsync();
    }

    public ValueTask DisposeAsync()
    {
        _disposeTask ??= DisposeCoreAsync();
        return new ValueTask(_disposeTask);
    }

    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        await _updates.StopAsync();
        _updates.Dispose();
        AppText.LanguageChanged -= OnLanguageChanged;
        if (Application.Current is App app) app.ThemeChanged -= OnThemeChanged;
        _reportRefreshTimer.Stop();
        _reportRefreshTimer.Tick -= OnReportRefresh;
        _trayHostDetector.AvailabilityChanged -= OnTrayHostAvailabilityChanged;
        _service.StatusUpdated -= OnStatusUpdated;
        _service.StandbyElevated -= OnStandbyElevated;
        _service.SampleRecorded -= OnSampleRecorded;
        _service.Error -= OnError;
        await _reportRefreshTask;
        try { await _exportTask; }
        catch (Exception ex) { Trace.TraceError("WattLedger export cleanup issue: {0}", ex); }
        await _trayHostDetector.DisposeAsync();
        _trayIcon.Dispose();
        TrayIcon.SetIcons(Application.Current!, new TrayIcons());
    }

    internal void OnStatusUpdated(object? sender, LedgerStatus status) => Post(() =>
    {
        _latestStatus = status;
        _samplingError = false;
        if (CanRefresh) ApplyStatus(status);
        else UpdateTrayTooltip(status);
    });

    internal void OnSampleRecorded(object? sender, SampleRecord sample) => Post(() =>
    {
        if (sample.Timestamp < _lastRecordedTimestamp ||
            (_chart.Samples.Count > 0 && sample.Timestamp < _chart.Samples[^1].Timestamp))
            _dataLoader.Invalidate();
        _lastRecordedTimestamp = sample.Timestamp;
        var becameVisible = _reportRefresh.SetVisible(CanRefresh);
        if (!CanRefresh)
        {
            _reportRefreshTimer.Stop();
        }

        if (becameVisible)
        {
            _reportRefresh.MarkDirty();
            RefreshReportNow();
            return;
        }

        if (_reportRefresh.MarkDirty())
        {
            ScheduleReportRefresh();
        }
    });

    private void OnError(object? sender, string message) => Post(() =>
    {
        if (IsVisible) _status.Text = AppText.Format("Sampling error: {0}", message);
        _samplingError = true;
        UpdateTrayTooltip(null);
    });

    private void ApplyStatus(LedgerStatus status)
    {
        var battery = status.Battery;
        _batteryMark.Update(battery.Percent, battery.IsCharging);
        var readings = OverviewReadings.From(status);
        _battery.Text = readings.Battery;
        _batteryDetail.Text = readings.BatteryDetail;
        _remaining.Text = readings.Estimate;
        _power.Text = readings.Power;
        _powerDetail.Text = readings.PowerDetail;
        _power.Foreground = Brush(battery.IsCharging ? "BlueBrush" : battery.IsDischarging ? "GreenBrush" : "MutedBrush");
        _powerState.Text = readings.State;
        _powerState.Foreground = Brush("MutedBrush");
        _powerStateDot.Background = Brush(battery.IsCharging || battery.IsAcOnline ? "BlueBrush" :
            battery.IsDischarging ? "GreenBrush" : "MutedBrush");
        ToolTip.SetTip(_powerState, readings.StateDetail);
        Avalonia.Automation.AutomationProperties.SetHelpText(_powerState, readings.StateDetail);
        _status.Text = readings.Notice;
        UpdateTrayTooltip(status);
    }

    private void OnReportRefresh(object? sender, EventArgs args)
    {
        _reportRefreshTimer.Stop();
        RefreshReportNow();
    }

    private void ScheduleReportRefresh()
    {
        var now = DateTimeOffset.UtcNow;
        var delay = TimeSpan.FromMilliseconds(350);
        if (_lastReportRefreshUtc != default)
        {
            var earliest = _lastReportRefreshUtc.AddSeconds(20) - now;
            if (earliest > delay) delay = earliest;
        }

        _reportRefreshTimer.Stop();
        _reportRefreshTimer.Interval = delay;
        _reportRefreshTimer.Start();
    }

    private void RefreshReportNow()
    {
        _reportRefresh.SetVisible(CanRefresh);
        if (!CanRefresh)
        {
            _reportRefreshTimer.Stop();
            return;
        }

        if (!_reportRefreshTask.IsCompleted || !_reportRefresh.TryConsumeRefresh()) return;
        _lastReportRefreshUtc = DateTimeOffset.UtcNow;
        _reportRefreshTask = LoadReportAsync();
    }

    private async Task LoadReportAsync()
    {
        try
        {
            var snapshot = await _dataLoader.LoadAsync(DateTimeOffset.Now);
            if (!CanRefresh)
            {
                _reportRefresh.MarkDirty();
                return;
            }
            _lastSnapshot = snapshot;
            ApplyReport(snapshot);
        }
        catch (Exception ex)
        {
            _reportRefresh.MarkDirty();
            if (!_disposed && _startupError is null) _status.Text = AppText.Format("Report unavailable: {0}", ex.Message);
        }
        finally
        {
            if (CanRefresh && _reportRefresh.IsDirty) ScheduleReportRefresh();
        }
    }

    private void ApplyReport(DashboardSnapshot snapshot, bool updateSamples = true)
    {
        var report = snapshot.Report;
        _today.Text = $"{report.DischargeWh:0.0} Wh" + (report.StandbyEnergyIncomplete ? "*" : "");
        _todayDetail.Text = HistoryView.Today(report);
        ApplyHistory(HistoryView.Create(snapshot.History, snapshot.Assessment), snapshot);

        if (updateSamples) _chart.Samples = snapshot.Samples;
        UpdateChartRange();
        var entries = report.Sessions.Where(session => session.DurationSeconds > 0)
            .OrderByDescending(session => session.Start).Take(60).Select(LedgerEntry.From).ToArray();
        if (_entries is null || !_entries.SequenceEqual(entries))
        {
            _entries = entries;
            _ledgerHeader.IsVisible = entries.Length > 0;
            _ledgerRows.Children.Clear();
            foreach (var entry in entries) _ledgerRows.Children.Add(LedgerRow(entry));
            if (entries.Length == 0) _ledgerRows.Children.Add(DetailText("No sessions recorded today"));
        }

        RefreshApps(snapshot);
    }

    private void RefreshApps(DashboardSnapshot snapshot)
    {
        if (!_applications.IsVisible) return;
        _appsRows.Children.Clear();
        _appsEmpty.Children.Clear();
        var rows = _groupApps.IsChecked == true ? snapshot.CategoryRows(_tags) : snapshot.Apps;
        if (rows.Count == 0) _tagEditor.IsVisible = false;
        _appsEmpty.IsVisible = rows.Count == 0;
        _groupApps.IsVisible = _appData.IsVisible = rows.Count > 0;
        _appData.Classes.Set("grouped", _groupApps.IsChecked == true);
        ToolTip.SetTip(_appsTitle, snapshot.EnergyNote);
        Avalonia.Automation.AutomationProperties.SetHelpText(_appsTitle, snapshot.EnergyNote);
        var breakdown = AppEnergyChart.Build(rows, _tags);
        RefreshEnergyChart(breakdown);
        var cpuOnly = breakdown.CpuOnly;
        UpdateAppsHeader(cpuOnly);
        var visible = _browser.Rows(snapshot, breakdown, _tags, _groupApps.IsChecked == true);
        UpdateBatch();
        foreach (var app in visible) _appsRows.Children.Add(AppsRow(app, cpuOnly));
        if (visible.Count == 0 && rows.Count > 0) _appsRows.Children.Add(DetailText("No matching apps"));

        if (snapshot.Apps.Count == 0)
        {
            if (_recordApps.IsChecked == true)
                _appsEmpty.Children.Add(DetailText("Waiting for app usage data"));
            else
            {
                _appsEmpty.Children.Add(DetailText("Recording is off"));
                var open = ActionButton("Open Settings", () => ShowSettings(true));
                open.HorizontalAlignment = HorizontalAlignment.Center;
                open.Margin = new Thickness(0);
                _appsEmpty.Children.Add(open);
            }
        }
    }

    private void RefreshEnergyChart(AppBreakdown breakdown)
    {
        if (_breakdown is not null && _breakdown.Slices.SequenceEqual(breakdown.Slices)) return;
        _breakdown = breakdown;
        _energyPie.Children.Clear();
        _energyChart.IsVisible = breakdown.Slices.Count > 0;
        foreach (var slice in breakdown.Slices)
        {
            var sector = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(slice.Path),
                Fill = new SolidColorBrush(Color.Parse(slice.Color)),
                Stroke = Brush("CardBrush"),
                StrokeThickness = breakdown.Slices.Count == 1 ? 0 : 1,
                IsHitTestVisible = false
            };
            sector.Classes.Add("sector");
            Avalonia.Automation.AutomationProperties.SetName(sector, slice.Description);
            _energyPie.Children.Add(sector);
        }
        HighlightSlice(breakdown.Slices.Count == 0 ? null : _piePointer, force: true);
    }

    private void HighlightSlice(Point? point, bool force = false)
    {
        _piePointer = point;
        if (_breakdown is null) return;
        var slices = _breakdown.Slices;
        var index = point is { } p ? AppEnergyChart.HitTest(slices, p.X, p.Y) : -1;
        if (!force && index == _highlight) return;
        _highlight = index;
        var active = index < 0 ? null : slices[index];
        _sliceName.IsVisible = _sliceShare.IsVisible = active is not null;
        _sliceName.Text = active?.Label;
        _energyTotal.Text = active?.Amount ?? _breakdown.Total;
        _sliceShare.Text = active?.Percentage;
        ToolTip.SetTip(_energyPie, active?.Label.Length > 14 ? active.Label : null);
        for (var i = 0; i < slices.Count; i++)
            _energyPie.Children[i].Opacity = index < 0 || index == i ? 1 : .36;
    }

    private Control AppsRow(AppRow app, bool cpuOnly)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(cpuOnly ? "*,180" : AppColumns),
            Margin = new Thickness(0, 8, 0, 8),
            MinHeight = 36
        };
        var title = new TextBlock
        {
            Text = app.Name,
            FontWeight = FontWeight.SemiBold,
            FontSize = 14,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Brush("TextBrush")
        };
        var name = new StackPanel
        {
            Margin = new Thickness(cpuOnly ? 0 : 20, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title }
        };
        if (app.Tag is { } tag)
        {
            var button = new Button
            {
                Classes = { "tagChip" },
                Padding = new Thickness(7, 0),
                MinHeight = 20,
                Margin = new Thickness(0, 3, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Content = new TextBlock
                {
                    Text = "# " + tag,
                    FontSize = 12,
                    Foreground = Brush("BlueBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            button.Click += (_, _) => OpenTagEditor(app.Name);
            ToolTip.SetTip(button, AppText.Get("Edit tags") + " · " + tag);
            Avalonia.Automation.AutomationProperties.SetName(button, $"{app.Name} · {AppText.Get("Edit tags")} · {tag}");
            name.Children.Add(button);
        }
        if (app.IsCategory)
        {
            var arrow = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(app.Expanded ? "M1 2 L5 6 L9 2" : "M3 1 L7 5 L3 9"),
                Stroke = Brush(app.Expanded ? "BlueBrush" : "MutedBrush"),
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round,
                VerticalAlignment = VerticalAlignment.Center
            };
            name.Margin = new Thickness(6, 0, 4, 0);
            Grid.SetColumn(name, 1);
            var toggle = new Button
            {
                Classes = { "category" },
                Padding = new Thickness(cpuOnly ? 8 : 26, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new Grid { ColumnDefinitions = new ColumnDefinitions("12,*"), Children = { arrow, name } }
            };
            toggle.Click += (_, _) => { _browser.Toggle(app.Category!); RefreshAppList(); };
            grid.Children.Add(toggle);
        }
        else
        {
            var check = new CheckBox { IsChecked = app.Checked, VerticalAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(check, app.Name);
            check.IsCheckedChanged += (_, _) =>
            {
                if (check.IsChecked == true) _browser.Selected.Add(app.Name);
                else _browser.Selected.Remove(app.Name);
                UpdateBatch();
            };
            var identity = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(app.IsChild ? 32 : cpuOnly ? 0 : 18, 0, 0, 0),
                Children = { check, name }
            };
            name.Margin = new Thickness(4, 0, 6, 0);
            Grid.SetColumn(name, 1);
            grid.Children.Add(identity);
        }
        if (!cpuOnly)
        {
            grid.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                Margin = new Thickness(app.IsCategory ? 8 : 0, 0, 0, 0),
                IsHitTestVisible = false,
                CornerRadius = new CornerRadius(5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.Parse(app.Color))
            });
        }

        string[] fields = cpuOnly ? [app.Cpu] : [app.Energy, app.BatteryLabel];
        for (var i = 0; i < fields.Length; i++)
        {
            var text = new TextBlock
            {
                Text = fields[i],
                FontSize = 13,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                Foreground = Brush(i == 1 ? "MutedBrush" : "TextBrush"),
                FontWeight = i == 0 ? FontWeight.SemiBold : FontWeight.Normal
            };
            Control field = text;
            if (!cpuOnly && i == 0 && app.Partial)
            {
                var partial = DetailText("Partial data");
                partial.TextWrapping = TextWrapping.NoWrap;
                partial.FontSize = 12;
                partial.Foreground = Brush("OrangeBrush");
                partial.TextAlignment = TextAlignment.Right;
                partial.Margin = text.Margin;
                field = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { text, partial } };
            }
            Grid.SetColumn(field, i + 1);
            grid.Children.Add(field);
        }
        ToolTip.SetTip(grid, app.Details);
        Avalonia.Automation.AutomationProperties.SetHelpText(title, app.Details);
        var row = new Border { Child = grid, Classes = { "appRow" } };
        if (app.IsChild) row.Classes.Add("nested");
        if (app.Expanded) row.Classes.Add("expanded");
        return row;
    }

    private async void ExportAsync(string format)
    {
        if (_exportInProgress || _disposed) return;
        _exportInProgress = true;
        try
        {
            var extension = format == "md" ? "md" : format;
            var type = format switch
            {
                "csv" => new FilePickerFileType("CSV") { Patterns = ["*.csv"] },
                "md" => new FilePickerFileType("Markdown") { Patterns = ["*.md"] },
                _ => new FilePickerFileType("JSON") { Patterns = ["*.json"] }
            };
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = AppText.Format("Export today as {0}", format.ToUpperInvariant()),
                SuggestedFileName = $"wattledger-{DateTime.Today:yyyy-MM-dd}.{extension}",
                FileTypeChoices = [type],
                DefaultExtension = extension
            });
            var path = file?.TryGetLocalPath();
            if (path is null || _disposed) return;

            _status.Text = AppText.Get("Exporting…");
            var date = DateOnly.FromDateTime(DateTime.Today);
            var now = DateTimeOffset.Now;
            _exportTask = Task.Run(() =>
            {
                switch (format)
                {
                    case "csv":
                        var start = LocalDay.Start(date);
                        ReportBuilder.ExportCsv(_service.GetSamples(start, now), path);
                        break;
                    case "md":
                        ReportBuilder.ExportMarkdown(_service.GetReport(date), path);
                        break;
                    default:
                        ReportBuilder.ExportJson(_service.GetReport(date), path);
                        break;
                }
            });
            await _exportTask;

            if (!_disposed) _status.Text = AppText.Format("Exported to {0}", path);
        }
        catch (Exception ex)
        {
            if (!_disposed) _status.Text = AppText.Format("Export failed: {0}", ex.Message);
        }
        finally
        {
            _exportInProgress = false;
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            var directory = Path.GetDirectoryName(_service.DatabasePath);
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new InvalidOperationException("The database folder is not available.");
            }

            Directory.CreateDirectory(directory);
            var start = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
            start.ArgumentList.Add(directory);
            Process.Start(start);
        }
        catch (Exception ex)
        {
            _status.Text = AppText.Format("Could not open data folder: {0}", ex.Message);
        }
    }

    private void ChangeStartup(bool enabled)
    {
        try
        {
            StartupRegistration.SetEnabled(enabled, _service.DatabasePath);
            _settingsError.Text = "";
        }
        catch (Exception ex)
        {
            SettingsError("Could not update start-at-login setting: {0}", ex.Message);
        }
        finally { UpdateStartup(); }
    }

    public void ShowWindow()
    {
        if (_disposed) return;
        _startInTray = false;
        if (_page == Page.Settings) ShowSettings(false);
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (_reportRefresh.SetVisible(CanRefresh)) RefreshReportNow();
        if (_latestStatus is not null) ApplyStatus(_latestStatus);
    }

    private void UpdateTrayTooltip(LedgerStatus? status)
    {
        var text = TrayStatus.Describe(status, _startupError is not null, _samplingError);
        var title = _trayPreview.IsChecked == true
            ? QuickPreview.From(status, _startupError is not null, _samplingError).PanelText : "WattLedger";
        if (_trayIcon.ToolTipText != title) _trayIcon.ToolTipText = title;
        if (_trayStatus is not null && _trayStatus.Header != text) _trayStatus.Header = text;
    }

    private void Quit()
    {
        if (_allowClose) return;
        _allowClose = true;
        DismissPopups();
        _shutdown();
    }

    private void Post(Action action)
    {
        if (_disposed) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) action();
        });
    }

    private static TextBlock ValueText(string value, double size, string color) => new()
    {
        [!TextBlock.TextProperty] = Localized(value),
        FontSize = size,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush(color)
    };

    private static TextBlock DetailText(string value) => new()
    {
        [!TextBlock.TextProperty] = Localized(value),
        FontSize = 13,
        Foreground = Brush("MutedBrush"),
        TextWrapping = TextWrapping.Wrap
    };

    private static SolidColorBrush Brush(string key) => ThemeResources.Brush(key);
}
