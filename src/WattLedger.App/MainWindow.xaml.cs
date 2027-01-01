using DesktopThemeMode = WattLedger.Desktop.ThemeMode;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WattLedger.Core.Engine;
using WattLedger.Core.Reporting;
using WattLedger.Core.Time;
using WattLedger.Desktop;
using static WattLedger.Desktop.AppText;

namespace WattLedger.App;

public partial class MainWindow : Window
{
    public static readonly DependencyProperty IsSidebarCompactProperty = DependencyProperty.Register(
        nameof(IsSidebarCompact), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public bool IsSidebarCompact => (bool)GetValue(IsSidebarCompactProperty);
    internal bool TrayPreviewEnabled => TrayHoverPreview.IsChecked == true;
    internal bool StandbyAlertsEnabled => StandbyAlerts.IsChecked == true;

    private readonly WattLedgerService _service;
    private readonly MainViewModel _viewModel;
    private Button _lastPage;
    private readonly ClosePreference _closePreference = new();
    private CloseAction _closeAction;
    private readonly RecordingPreference _recordingPreference = new();
    private DispatcherTimer? _liveTimer;
    private DispatcherTimer? _reportTimer;
    private bool _loaded;
    private bool _allowClose;
    private bool _stopping;
    private bool _updatingPreferences;
    private string? _selectionError;
    // WPF cannot resolve DisplayMemberPath on members of this private nested record, so the
    // theme/language combo boxes fell back to the raw record ToString. Overriding ToString
    // makes the label the displayed text everywhere while SelectedValuePath keeps reading
    // Value for the actual selection.
    private sealed record PreferenceChoice(object Value, string Label)
    {
        public override string ToString() => Label;
    }
    private Task _refreshTask = Task.CompletedTask;
    private Task _exportTask = Task.CompletedTask;
    private bool CanRefresh => !_stopping && IsVisible && WindowState != WindowState.Minimized;

    public MainWindow(WattLedgerService service)
    {
        InitializeComponent();
        _service = service;
        _closeAction = _closePreference.Load();
        var recording = _recordingPreference.Load();
        RecordAppUsage.IsChecked = recording;
        StandbyAlerts.IsChecked = _recordingPreference.LoadStandbyAlerts();
        CheckOnStartup.IsChecked = _recordingPreference.LoadUpdateChecks();
        TrayHoverPreview.IsChecked = _recordingPreference.LoadTrayPreview();
        _service.SetAppRecording(recording);
        _viewModel = new MainViewModel(service);
        DataContext = _viewModel;
        _viewModel.AppsChanged += UpdateChecks;
        _viewModel.EnergySlices.CollectionChanged += (_, _) =>
        {
            if (_viewModel.EnergySlices.Count == 0) HighlightSlice(null);
            else if (EnergyChart.IsMouseOver)
                Dispatcher.InvokeAsync(() => HighlightSlice(EnergyChart.IsMouseOver ? Mouse.GetPosition(PieSectors) : null),
                    DispatcherPriority.Loaded);
        };
        // DataGrid columns are outside the visual tree and have no inherited data context.
        BindingOperations.SetBinding(AppNameColumn, DataGridColumn.HeaderProperty,
            new Binding(nameof(MainViewModel.AppsHeader)) { Source = _viewModel });
        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.CpuOnly)) return;
            CpuColumn.Visibility = _viewModel.CpuOnly ? Visibility.Visible : Visibility.Collapsed;
            EnergyColumn.Visibility = BatteryColumn.Visibility =
                _viewModel.CpuOnly ? Visibility.Collapsed : Visibility.Visible;
        };
        RangeMark.Data = Geometry.Parse(DesktopGlyphs.Range);
        BrandBolt.Data = Geometry.Parse(DesktopGlyphs.Bolt);
        foreach (var button in new[] { OverviewButton, ApplicationsButton, SessionsButton, ActionsButton, SettingsButton })
        {
            button.ApplyTemplate();
            if (button.Template.FindName("Glyph", button) is Image icon)
                AttachIconHover(button, icon);
        }
        AttachIconHover(PowerMetric, PowerMark);
        AttachIconHover(TodayMetric, TodayMark);
        AttachIconHover(AppsHeading, AppsMark);
        _lastPage = OverviewButton;
        AddHandler(Expander.ExpandedEvent, new RoutedEventHandler(DisclosureChanged));
        AddHandler(Expander.CollapsedEvent, new RoutedEventHandler(DisclosureChanged));
        ShowPage(OverviewButton);
        BatteryMark.Update(null, false);
        _viewModel.BatteryUpdated += BatteryMark.Update;
        UpdatePreferenceSelectors();
        SetChartMode(Chart.InteractionMode);
        _updates.Changed += RefreshUpdates;
        _ = _updates.CheckOnStartupAsync(CheckOnStartup.IsChecked == true);
        _updates.ExitRequested += () => ((App)Application.Current).ExitApplication();
        RefreshUpdates();
        AppText.LanguageChanged += OnLanguageChanged;
        if (Application.Current is App app) app.ThemeChanged += OnThemeChanged;
        Closed += (_, _) =>
        {
            if (Application.Current is App current) current.ThemeChanged -= OnThemeChanged;
            _updates.Dispose();
            AppText.LanguageChanged -= OnLanguageChanged;
        };

        var workArea = SystemParameters.WorkArea;
        Width = Math.Clamp(workArea.Width - 40, MinWidth, 1120);
        Height = Math.Clamp(workArea.Height - 40, MinHeight, 1000);
        UpdateSidebar(Width);
        SizeChanged += (_, args) => UpdateSidebar(args.NewSize.Width);

        using (var icon = TrayIconFactory.Create())
        {
            Icon = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
        }

        _viewModel.ChartUpdated += (_, _) =>
        {
            Chart.Samples = _viewModel.ChartSamples;
            UpdateChartRange();
        };
        Chart.SelectionChanged += (_, _) =>
        {
            if (RangeEditor.IsVisible && (Chart.IsKeyboardFocused || Chart.Selection is null)) CloseRangeEditor();
            UpdateSelectionSummary();
        };
        Chart.ViewChanged += (_, _) => UpdateChartRange();
        UpdateChartRange();
        UpdateSelectionSummary();
        IsVisibleChanged += (_, _) => RefreshIfVisible();
        StateChanged += (_, _) => RefreshIfVisible();
        Loaded += OnLoaded;
        Activated += (_, _) => UpdateAutostartButton();
        Closing += OnClosing;
    }

    private void UpdateSidebar(double width)
    {
        if (width <= 0) return;
        var compact = width < 940;
        if (compact == IsSidebarCompact) return;
        SetValue(IsSidebarCompactProperty, compact);
        SidebarColumn.Width = new GridLength(compact ? 68 : 192);
        BrandCaption.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        PageContent.Margin = compact ? new Thickness(16, 18, 16, 18) : new Thickness(26, 22, 26, 26);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        UpdateTitleBarTheme();
    }

    private void UpdateTitleBarTheme()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var dark = (Application.Current as App)?.IsDarkTheme == true ? 1 : 0;
            if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            }
        }
        catch
        {
            // Dark title bar is cosmetic; ignore on older Windows builds.
        }
    }

    private void OnThemeChanged(object? sender, EventArgs args)
    {
        UpdateTitleBarTheme();
        _viewModel.RefreshTheme();
        BatteryMark.InvalidateVisual();
        DrawChart();
    }

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingPreferences || Application.Current is not App app || ThemeSelector.SelectedValue is not DesktopThemeMode mode || mode == app.CurrentThemeMode) return;
        try { app.SetThemeMode(mode); }
        catch (Exception ex)
        {
            UpdatePreferenceSelectors();
            MessageBox.Show(this, ex.Message, Get("Could not save theme preference"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UpdatePreferenceSelectors()
    {
        _updatingPreferences = true;
        try
        {
            ThemeSelector.ItemsSource = Enum.GetValues<DesktopThemeMode>()
                .Select(mode => new PreferenceChoice(mode, Get(mode.ToString()))).ToArray();
            ThemeSelector.SelectedValue = (Application.Current as App)?.CurrentThemeMode ?? DesktopThemeMode.System;
            LanguageSelector.ItemsSource = new[]
            {
                new PreferenceChoice(AppLanguage.System, Get("System")),
                new PreferenceChoice(AppLanguage.English, "English"),
                new PreferenceChoice(AppLanguage.SimplifiedChinese, "简体中文")
            };
            LanguageSelector.SelectedValue = AppText.CurrentLanguage;
            CloseActionSelector.ItemsSource = new[]
            {
                new PreferenceChoice(CloseAction.Tray, Get("Hide to tray")),
                new PreferenceChoice(CloseAction.Quit, Get("Quit application"))
            };
            CloseActionSelector.SelectedValue = _closeAction;
        }
        finally { _updatingPreferences = false; }
    }

    private void CloseActionSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingPreferences || CloseActionSelector.SelectedValue is not CloseAction action || action == _closeAction) return;
        try
        {
            _closePreference.Save(action);
            _closeAction = action;
        }
        catch (Exception ex)
        {
            CloseActionSelector.SelectedValue = _closeAction;
            MessageBox.Show(this, ex.Message, Get("Could not save close action"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LanguageSelector_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingPreferences || LanguageSelector.SelectedValue is not AppLanguage mode || mode == AppText.CurrentLanguage) return;
        try { AppText.SetLanguage(mode); }
        catch (Exception ex)
        {
            UpdatePreferenceSelectors();
            MessageBox.Show(this, ex.Message, Get("Could not save language preference"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private readonly UpdateCheck _updates = new();

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e) => await _updates.ActivateAsync();

    private void RefreshUpdates()
    {
        CheckUpdates.IsEnabled = _updates.CanActivate;
        CheckUpdates.Content = _updates.Caption;
        UpdateLabel.Text = _updates.Label;
    }

    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        if (_stopping || Dispatcher.HasShutdownStarted) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => OnLanguageChanged(sender, args)); return; }
        UpdatePreferenceSelectors();
        _viewModel.RefreshLanguage();
        RefreshUpdates();
        UpdateAutostartButton();
        SetChartMode(Chart.InteractionMode);
        UpdateChartRange();
        UpdateSelectionSummary();
        Chart.InvalidateTheme();
    }

    public void AllowClose() => _allowClose = true;

    public void ShowFromTray()
    {
        Show();
        if (SettingsPage.IsVisible) ShowSettings(false);
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        RefreshIfVisible();
    }

    public void HideToTray() => Hide();

    public void SetStartupFailure(string message) => _viewModel.SetStartupFailure(message);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        RefreshIfVisible();

        _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _liveTimer.Tick += (_, _) => { if (CanRefresh) _viewModel.RefreshLive(); };
        _liveTimer.Start();

        _reportTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _reportTimer.Tick += (_, _) => RefreshIfVisible();
        _reportTimer.Start();

        UpdateAutostartButton();
        DrawChart();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_allowClose)
        {
            _liveTimer?.Stop();
            _reportTimer?.Stop();
            return;
        }

        e.Cancel = true;
        if (_closeAction == CloseAction.Quit && Application.Current is App app)
            Dispatcher.InvokeAsync(app.ExitApplication);
        else Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            ShowSettings(true);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (SelectionStart.IsKeyboardFocused || SelectionEnd.IsKeyboardFocused))
        {
            CalculateSelection_Click(this, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && RangeEditor.IsVisible)
        {
            CloseRangeEditor();
            Chart.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && SettingsPage.IsVisible)
        {
            ShowSettings(false);
            e.Handled = true;
        }
    }

    internal void OpenSettings() => ShowSettings(true);
    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void Done_Click(object sender, RoutedEventArgs e) => ShowSettings(false);

    private void Navigate_Click(object sender, RoutedEventArgs e) => ShowPage((Button)sender);

    private void ShowStandbyHistory_Click(object sender, RoutedEventArgs e)
    {
        MonthPeriod.IsChecked = true;
        SleepDetails.IsExpanded = true;
        ShowPage(SessionsButton);
        SessionsButton.Focus();
    }

    private void ShowPage(Button selected)
    {
        if (selected != SettingsButton) _lastPage = selected;
        PageHeading.SetBinding(TextBlock.TextProperty, new Binding(nameof(Button.Content)) { Source = selected });
        void ActivatePage(Button button, FrameworkElement content)
        {
            var active = button == selected;
            Selector.SetIsSelected(button, active);
            var visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (content.Visibility == visibility) return;
            content.Visibility = visibility;
            Reveal(content, active);
            Reveal(button, active);
        }
        ActivatePage(OverviewButton, DashboardPage);
        ActivatePage(ApplicationsButton, ApplicationsPage);
        ActivatePage(SessionsButton, SessionsPage);
        ActivatePage(SettingsButton, SettingsPage);
        DoneButton.Visibility = SettingsPage.Visibility;
    }

    private bool MotionEnabled => IsLoaded && CanRefresh &&
        SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects &&
        !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession &&
        RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly && RenderCapability.Tier > 0;

    private static DoubleAnimation Transition(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    // Visibility, focus and hit testing take effect immediately. Leaving cancels
    // an unfinished fade so rapidly revisiting a page cannot stack animations.
    private void Reveal(UIElement content, bool entering) =>
        content.BeginAnimation(OpacityProperty, entering && MotionEnabled ? Transition(0.6, 1, 135) : null);

    private static readonly IconCache<ObjectAnimationUsingKeyFrames> IconAnimations = new(path =>
    {
        var uri = new Uri("pack://application:,,,/Aniterial/motion/" + System.IO.Path.GetFileName(path));
        var sheet = new BitmapImage(uri);
        var animation = new ObjectAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds((double)IconFrames.Count / IconFrames.Rate),
            FillBehavior = FillBehavior.Stop
        };
        for (var i = 0; i < IconFrames.Count; i++)
        {
            var rect = new Int32Rect(IconFrames.X(i), IconFrames.Y(i), IconFrames.Size, IconFrames.Size);
            var frame = new CroppedBitmap(sheet, rect);
            var time = TimeSpan.FromSeconds((double)i / IconFrames.Rate);
            animation.KeyFrames.Add(new DiscreteObjectKeyFrame(frame, KeyTime.FromTimeSpan(time)));
        }
        animation.Freeze();
        return animation;
    });

    private void AttachIconHover(FrameworkElement host, Image icon)
    {
        host.MouseEnter += (_, args) => ReplayIcon(icon, args);
        host.MouseLeave += (_, args) => ResetIcon(icon, args);
    }

    private void ReplayIcon(object sender, MouseEventArgs e)
    {
        if (MotionEnabled && sender is Image { Tag: string path } icon)
            icon.BeginAnimation(Image.SourceProperty, IconAnimations.Get(path));
    }

    private void ResetIcon(object sender, MouseEventArgs e) =>
        ((Image)sender).BeginAnimation(Image.SourceProperty, null);

    private void PeriodChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded) Reveal((UIElement)sender, (bool)e.NewValue);
    }

    private void AppLayoutChanged(object sender, SizeChangedEventArgs e) =>
        EnergyChart.Width = AppEnergyChart.Diameter(e.NewSize.Width, 422);

    private AppEnergySlice? _highlight;
    private void PieMoved(object sender, MouseEventArgs e) => HighlightSlice(e.GetPosition(PieSectors));
    private void PieLeft(object sender, MouseEventArgs e) => HighlightSlice(null);

    private void HighlightSlice(Point? point)
    {
        var slices = _viewModel.EnergySlices;
        var index = point is { } p ? AppEnergyChart.HitTest(slices, p.X, p.Y) : -1;
        var active = index < 0 ? null : slices[index];
        if (ReferenceEquals(_highlight, active)) return;
        _highlight = active;
        SliceName.Visibility = SliceShare.Visibility = active is null ? Visibility.Collapsed : Visibility.Visible;
        SliceName.Text = active?.Label;
        SliceShare.Text = active?.Percentage;
        EnergyChart.ToolTip = active?.Label.Length > 14 ? active.Label : null;
        if (active is null) PieAmount.SetBinding(TextBlock.TextProperty, nameof(MainViewModel.EnergyTotal));
        else PieAmount.Text = active.Amount;
        for (var i = 0; i < slices.Count; i++)
        {
            if (PieSectors.ItemContainerGenerator.ContainerFromIndex(i) is not UIElement sector) continue;
            var opacity = index < 0 || index == i ? 1 : .36;
            var from = sector.Opacity;
            sector.Opacity = opacity;
            sector.BeginAnimation(OpacityProperty, MotionEnabled ? Transition(from, opacity, 120) : null);
        }
    }

    private string[]? _batchNames;

    private void SearchApps(object sender, TextChangedEventArgs e)
    {
        if (_viewModel is null) return;
        _viewModel.Browser.Query = AppSearch.Text;
        _viewModel.RefreshApps();
    }

    private void ExpandApps(object sender, RoutedEventArgs e)
    {
        _viewModel.Browser.Toggle(((AppRow)((Button)sender).DataContext).Category!);
        _viewModel.RefreshApps();
    }

    private void CheckApp(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        var name = ((AppRow)box.DataContext).Name;
        if (box.IsChecked == true) _viewModel.Browser.Selected.Add(name);
        else _viewModel.Browser.Selected.Remove(name);
        _viewModel.RefreshApps();
    }

    private void Checks_Click(object sender, RoutedEventArgs e)
    {
        var browser = _viewModel.Browser;
        if (sender == SelectVisible) browser.Selected.UnionWith(browser.Visible);
        else browser.Selected.Clear();
        _viewModel.RefreshApps();
    }

    private void UpdateChecks()
    {
        var browser = _viewModel.Browser;
        ClearChecks.Visibility = BatchTags.Visibility = browser.Selected.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BatchTags.Content = Format("Edit {0} tags", browser.Selected.Count);
        SelectVisible.IsEnabled = browser.Visible.Length > 0;
        NoMatches.Visibility = _viewModel.HasApps && _viewModel.Apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_batchNames is not null && !browser.Selected.SetEquals(_batchNames)) TagEditor.Visibility = Visibility.Collapsed;
    }

    private void EditTags_Click(object sender, RoutedEventArgs e)
    {
        var names = _viewModel.TagApplications;
        if (names.Length == 0) return;
        var row = ((Button)sender).DataContext as AppRow;
        _batchNames = sender == BatchTags ? _viewModel.Browser.Selected.ToArray() : null;
        TagApp.Visibility = _batchNames is null ? Visibility.Visible : Visibility.Collapsed;
        BatchSummary.Visibility = _batchNames is null ? Visibility.Collapsed : Visibility.Visible;
        BatchSummary.Text = _batchNames is null ? "" : Format("Selected apps: {0}", _batchNames.Length);
        TagApp.ItemsSource = names;
        var selected = row?.Name ?? names[0];
        TagApp.SelectedItem = selected;
        TagName.Text = _batchNames is null ? _viewModel.Tags.Tag(selected) : "";
        TagError.Visibility = Visibility.Collapsed;
        TagEditor.Visibility = Visibility.Visible;
        if (row is null && _batchNames is null) TagApp.Focus();
        else { TagName.Focus(); TagName.SelectAll(); }
    }

    private void TagApp_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (TagApp.SelectedItem is not string name) return;
        TagName.Text = _viewModel.Tags.Tag(name);
        TagError.Visibility = Visibility.Collapsed;
    }

    private void ChooseTag_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = PlacementMode.Bottom };
        foreach (var label in _viewModel.Tags.Choices)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => TagName.Text = label;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void SaveTag_Click(object sender, RoutedEventArgs e) => SaveTag(TagName.Text);
    private void ResetTag_Click(object sender, RoutedEventArgs e) => SaveTag(null);
    private void CancelTag_Click(object sender, RoutedEventArgs e) => TagEditor.Visibility = Visibility.Collapsed;

    private void SaveTag(string? value)
    {
        if (TagApp.SelectedItem is not string name) return;
        if (_viewModel.SaveTag(_batchNames ?? [name], value) is { } error)
        {
            TagError.Text = error;
            TagError.Visibility = Visibility.Visible;
            return;
        }
        TagEditor.Visibility = Visibility.Collapsed;
    }

    private void TagEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) TagEditor.Visibility = Visibility.Collapsed;
        else if (e.Key == Key.Enter && TagName.IsKeyboardFocused) SaveTag(TagName.Text);
        else return;
        e.Handled = true;
    }

    private void GroupApps_Click(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.HasItems) AppsGrid.ScrollIntoView(AppsGrid.Items[0]);
        Reveal(EnergyChart, true);
        Reveal(AppsGrid, true);
    }

    private void DisclosureChanged(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Expander { Content: UIElement body } expander)
            Reveal(body, expander.IsExpanded && expander.IsVisible);
    }

    private void SlideSwitch(CheckBox toggle)
    {
        if (!MotionEnabled || !toggle.IsVisible ||
            toggle.Template.FindName("Thumb", toggle) is not FrameworkElement thumb ||
            VisualTreeHelper.GetParent(thumb) is not Border track) return;

        // The template has already selected the final alignment. Offset from
        // that position, preserving any motion in progress on a quick reversal.
        var travel = track.ActualWidth - track.Padding.Left - track.Padding.Right - thumb.ActualWidth;
        if (travel <= 0) return;
        var from = thumb.RenderTransform.Value.OffsetX + (toggle.IsChecked == true ? -travel : travel);
        var slide = new TranslateTransform();
        thumb.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty, Transition(from, 0, 120));
    }

    private void ShowSettings(bool open)
    {
        ShowPage(open ? SettingsButton : _lastPage);
        if (open)
        {
            UpdateAutostartButton();
            SettingsPage.ScrollToTop();
            DoneButton.Focus();
        }
        else
        {
            _lastPage.Focus();
            RefreshIfVisible();
        }
    }

    private void TrayHoverPreview_Click(object sender, RoutedEventArgs e)
    {
        var enabled = TrayPreviewEnabled;
        try { _recordingPreference.SaveTrayPreview(enabled); }
        catch (Exception ex)
        {
            TrayHoverPreview.IsChecked = !enabled;
            MessageBox.Show(this, ex.Message, Get("Could not update tray preview"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        (Application.Current as App)?.RefreshTrayPreview();
        SlideSwitch(TrayHoverPreview);
    }

    private void CheckOnStartup_Click(object sender, RoutedEventArgs e)
    {
        var enabled = CheckOnStartup.IsChecked == true;
        try { _recordingPreference.SaveUpdateChecks(enabled); }
        catch (Exception ex)
        {
            CheckOnStartup.IsChecked = !enabled;
            MessageBox.Show(this, ex.Message, Get("Could not save update preference"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        SlideSwitch(CheckOnStartup);
    }

    private void StandbyAlerts_Click(object sender, RoutedEventArgs e)
    {
        var enabled = StandbyAlertsEnabled;
        try { _recordingPreference.SaveStandbyAlerts(enabled); }
        catch (Exception ex)
        {
            StandbyAlerts.IsChecked = !enabled;
            MessageBox.Show(this, ex.Message, Get("Could not save notification preference"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        SlideSwitch(StandbyAlerts);
    }

    private void RecordAppUsage_Click(object sender, RoutedEventArgs e)
    {
        var enabled = RecordAppUsage.IsChecked == true;
        try
        {
            _recordingPreference.Save(enabled);
            _service.SetAppRecording(enabled);
            InvalidateReport();
        }
        catch (Exception ex)
        {
            RecordAppUsage.IsChecked = !enabled;
            MessageBox.Show(this, ex.Message, Get("Could not save recording preference"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        SlideSwitch(RecordAppUsage);
    }

    private void Hide_Click(object sender, RoutedEventArgs e) => Hide();

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app) app.ExitApplication();
    }

    private void OpenMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = button == ActionsButton ? PlacementMode.Right : PlacementMode.Bottom;
        menu.HorizontalOffset = button == ActionsButton ? 8 : 0;
        menu.VerticalOffset = button == ActionsButton ? 0 : 4;
        menu.IsOpen = true;
    }

    private void RefreshIfVisible()
    {
        if (!_loaded || !CanRefresh) return;
        _viewModel.RefreshLive();
        if (_refreshTask.IsCompleted) _refreshTask = _viewModel.RefreshReportAsync();
    }

    public void InvalidateReport()
    {
        _viewModel.InvalidateReport();
        if (!Dispatcher.CheckAccess()) Dispatcher.BeginInvoke(RefreshIfVisible);
        else RefreshIfVisible();
    }

    public async Task StopBackgroundWorkAsync()
    {
        _stopping = true;
        await _updates.StopAsync();
        _liveTimer?.Stop();
        _reportTimer?.Stop();
        try
        {
            // Bounded wait: a stuck export must never block exit; the work is abandoned, not cancelled.
            await Task.WhenAll(_refreshTask, _exportTask).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch { /* Timeouts and task failures: export/report handlers already surface operation failures. */ }
    }

    private async void ExportCsv_Click(object sender, RoutedEventArgs e) => await ExportAsync("csv");
    private async void ExportReport_Click(object sender, RoutedEventArgs e) => await ExportAsync("md");
    private async void ExportJson_Click(object sender, RoutedEventArgs e) => await ExportAsync("json");

    private async Task ExportAsync(string format)
    {
        if (!_exportTask.IsCompleted || _stopping) return;
        var dialog = new SaveFileDialog
        {
            Title = Get("Export today's data"),
            Filter = Get(format switch { "csv" => "CSV (*.csv)|*.csv", "json" => "JSON (*.json)|*.json", _ => "Markdown (*.md)|*.md" }),
            FileName = $"wattledger-{DateTime.Now:yyyy-MM-dd}.{format}"
        };
        if (dialog.ShowDialog(this) != true || _stopping) return;
        try
        {
            var date = DateOnly.FromDateTime(DateTime.Today);
            var end = DateTimeOffset.Now;
            var path = dialog.FileName;
            _exportTask = Task.Run(() =>
            {
                if (format == "csv")
                {
                    var start = LocalDay.Start(date);
                    ReportBuilder.ExportCsv(_service.GetSamples(start, end), path);
                }
                else if (format == "json") ReportBuilder.ExportJson(_service.GetReport(date), path);
                else ReportBuilder.ExportMarkdown(_service.GetReport(date), path);
            });
            await _exportTask;
            if (!_stopping) MessageBox.Show(this, Format("Exported to:\n{0}", path), "WattLedger", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            if (!_stopping) MessageBox.Show(this, ex.Message, Get("Export failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_service.DatabasePath}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Get("Cannot open data folder"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoginSwitch_Click(object sender, RoutedEventArgs e)
    {
        var enabled = LoginSwitch.IsChecked == true;
        ChangeStartup(enabled);
        if (LoginSwitch.IsChecked == enabled) SlideSwitch(LoginSwitch);
    }

    private void Autostart_Click(object sender, RoutedEventArgs e) => ChangeStartup(true);

    private void RemoveStartup_Click(object sender, RoutedEventArgs e) => ChangeStartup(false);

    private void ChangeStartup(bool enabled)
    {
        try
        {
            AutostartService.SetEnabled(enabled, _service.DatabasePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Get("Cannot update startup setting"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { UpdateAutostartButton(); }
    }

    private void UpdateAutostartButton()
    {
        var state = AutostartService.GetState(_service.DatabasePath);
        var normal = state is StartupState.Enabled or StartupState.Disabled;
        LoginSwitch.Visibility = normal ? Visibility.Visible : Visibility.Collapsed;
        LoginSwitch.IsChecked = state == StartupState.Enabled;
        AutostartButton.Visibility = normal ? Visibility.Collapsed : Visibility.Visible;
        AutostartButton.Content = Get(state == StartupState.NeedsRepair ? "Repair login command" : "Login registration unavailable");
        AutostartButton.IsEnabled = state != StartupState.Unavailable;
        RemoveStartup.Visibility = state == StartupState.NeedsRepair ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DrawChart() => Chart.InvalidateTheme();

    private void ChartModeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Chart is not null && Enum.TryParse<ChartInteractionMode>(ChartModeSelector.SelectedValue as string, out var mode))
            SetChartMode(mode);
    }
    private void SetChartMode(ChartInteractionMode mode)
    {
        Chart.InteractionMode = mode;
        Chart.Cursor = mode == ChartInteractionMode.Pan ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Cross;
        ChartModeSelector.SelectedValue = mode.ToString();
    }
    private void Earlier_Click(object sender, RoutedEventArgs e) => Chart.Pan(-Chart.VisibleRange.Seconds * .2);
    private void Later_Click(object sender, RoutedEventArgs e) => Chart.Pan(Chart.VisibleRange.Seconds * .2);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => Chart.Zoom(.8);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => Chart.Zoom(1.25);
    private void ResetChart_Click(object sender, RoutedEventArgs e) => Chart.ResetView();
    private void FollowLive_Click(object sender, RoutedEventArgs e) => Chart.FollowLive();
    private void FitSelection_Click(object sender, RoutedEventArgs e) => Chart.ZoomToSelection();
    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        Chart.ClearSelection();
        Chart.Focus();
    }
    private void UpdateChartRange()
    {
        var range = Chart.VisibleRange;
        var hasSamples = Chart.Samples.Count > 0;
        var fullRange = !Chart.CanPanEarlier && !Chart.CanPanLater;
        var boundary = fullRange ? Get("All today's data fits; zoom in to pan") :
            !Chart.CanPanEarlier ? Get("At the earliest recorded data") : !Chart.CanPanLater ? Get("At the latest recorded data") : Get("Earlier and later data available");
        ChartRange.Text = OverviewReadings.Range(range, Chart.Samples.Count, Chart.Selection);
        FollowButton.ToolTip = hasSamples ? Format("{0:N0} samples", Chart.Samples.Count) + " · " + boundary : null;
        EarlierMenuItem.IsEnabled = hasSamples && Chart.CanPanEarlier;
        LaterMenuItem.IsEnabled = hasSamples && Chart.CanPanLater;
        ChartFooter.Visibility = FollowButton.Visibility = hasSamples ? Visibility.Visible : Visibility.Collapsed;
        var live = Chart.IsFollowingLive && hasSamples;
        FollowButton.Content = Get(live ? "Live ✓" : "Resume live");
        FollowButton.SetResourceReference(BackgroundProperty, live ? "SelectionBrush" : "CardBrush");
    }
    private void ToggleRangeEditor_Click(object sender, RoutedEventArgs e)
    {
        if (RangeEditor.IsVisible) { CloseRangeEditor(); Chart.Focus(); return; }
        var range = Chart.VisibleRange;
        SelectionStart.Text = (Chart.Selection?.Start ?? range.Start).ToLocalTime().ToString("HH:mm:ss");
        SelectionEnd.Text = (Chart.Selection?.End ?? range.End).ToLocalTime().ToString("HH:mm:ss");
        RangeEditor.Visibility = Visibility.Visible;
        SelectionStart.Focus();
        SelectionStart.SelectAll();
    }
    private void CloseRangeEditor()
    {
        RangeEditor.Visibility = SelectionValidation.Visibility = Visibility.Collapsed;
        _selectionError = null;
    }
    private void UpdateSelectionSummary()
    {
        var stats = Chart.Selection;
        ChartRange.Text = OverviewReadings.Range(Chart.VisibleRange, Chart.Samples.Count, stats);
        var show = stats is { DurationSeconds: > 0 };
        if (show != (SelectionResults.Visibility == Visibility.Visible))
            Reveal(SelectionResults, show);
        FitRange.Visibility = SelectionResults.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ClearRange.Visibility = stats is null ? Visibility.Collapsed : Visibility.Visible;
        if (_selectionError is not null)
        {
            SelectionValidation.Visibility = Visibility.Visible;
            SelectionValidation.Text = Get(_selectionError);
            SelectionValidation.BringIntoView();
        }
        if (stats is null)
        {
            SelectionContext.Text = "";
            return;
        }
        var readings = SelectionReadings.From(stats);
        SelectionContext.Text = readings.Context;
        if (!show) return;
        SelectionDuration.Text = readings.Duration;
        SelectionNet.Text = readings.Net;
        SelectionAverage.Text = readings.Average;
        SelectionCoverage.Text = readings.Coverage;
        SelectionCoverage.SetResourceReference(TextBlock.ForegroundProperty, stats.Coverage < 1 ? "OrangeBrush" : "TextBrush");
        SelectionSummary.Text = readings.Details;
    }

    private void CalculateSelection_Click(object sender, RoutedEventArgs e)
    {
        string[] formats = ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"];
        if (!TimeOnly.TryParseExact(SelectionStart.Text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
            !TimeOnly.TryParseExact(SelectionEnd.Text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || end <= start)
        {
            _selectionError = "Enter two times as HH:mm or HH:mm:ss, with the end after the start. Both times must stay within the same day; ranges crossing midnight are not supported.";
            UpdateSelectionSummary();
            return;
        }
        var date = Chart.Samples.Count > 0 ? DateOnly.FromDateTime(Chart.Samples[0].Timestamp.LocalDateTime) : DateOnly.FromDateTime(DateTime.Today);
        var from = new DateTimeOffset(date.ToDateTime(start, DateTimeKind.Local));
        var to = new DateTimeOffset(date.ToDateTime(end, DateTimeKind.Local));
        if (Chart.Samples.Count == 0 || to < Chart.Samples[0].Timestamp || from > Chart.Samples[^1].Timestamp)
        {
            _selectionError = "Choose a range that overlaps today's recorded samples.";
            UpdateSelectionSummary();
            return;
        }
        CloseRangeEditor();
        Chart.SelectRange(from, to);
        Chart.Focus();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
