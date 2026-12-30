using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Win32;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using WattLedger.Desktop;
using PixelPoint = System.Drawing.Point;
using static WattLedger.Desktop.AppText;

namespace WattLedger.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _activation;
    private RegisteredWaitHandle? _activationWait;
    private WattLedgerService? _service;
    private MainWindow? _window;
    private TaskbarIcon? _tray;
    private MenuItem? _trayStatus;
    private PreviewWindow? _preview;
    private PixelPoint? _trayPoint;
    private PixelPoint? _previewAnchor;
    private bool _previewMoved;
    private bool _samplingError;
    private Task<bool>? _startupTask;
    private bool _exiting;
    private string? _startupFailureMessage;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppText.Initialize();
        AppText.LanguageChanged += OnLanguageChanged;
        InitializeTheme();

        try
        {
            // Create the auto-reset event before racing for the mutex. A request that
            // arrives during initialization stays signalled until the UI is ready.
            var startInTray = e.Args.Contains("--tray", StringComparer.OrdinalIgnoreCase);
            _activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WattLedger.Activate");
            _mutex = new Mutex(true, @"Local\WattLedger.SingleInstance", out var createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                if (!startInTray) _activation.Set();
                Shutdown();
                return;
            }

            _service = new WattLedgerService(GetOption(e.Args, "--db"));
            _service.Initialize();
            _service.StatusUpdated += OnStatusUpdated;
            _service.StandbyElevated += OnStandbyElevated;
            _service.Error += OnSamplingError;

            _window = new MainWindow(_service);
            MainWindow = _window;
            _tray = CreateTrayIcon();

            _activationWait = ThreadPool.RegisterWaitForSingleObject(
                _activation, (_, _) => Dispatcher.InvokeAsync(ShowMainWindow), null,
                Timeout.Infinite, executeOnlyOnce: false);
            if (!startInTray)
            {
                _window.Show();
            }

            // App owns startup, including when --tray never raises Window.Loaded.
            _startupTask = new SamplerStartup(() => _service.StartAsync(), ReportStartupFailure).StartAsync();
            await ContinueStartupAsync(_startupTask);
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex);
            ExitApplication();
        }
    }

    // Post-await startup logic lives here so OnStartup's try/catch keeps covering future additions.
    private async Task ContinueStartupAsync(Task<bool> startupTask)
    {
        if (await startupTask && !_exiting)
        {
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        // Logoff/shutdown run the same stop path as an explicit exit instead of skipping cleanup.
        ExitApplication();
    }

    private void ReportStartupFailure(Exception error)
    {
        if (_exiting) return;
        _startupFailureMessage = error.Message;
        UpdateTrayTooltip(null);
        _window?.SetStartupFailure(error.Message);
        // Use a dialog even when hidden: Windows can suppress tray balloons.
        MessageBox.Show(
            Format("WattLedger is not recording.\n\n{0}\n\nIf another sampler is using this database, stop it and restart WattLedger.", error.Message),
            Get("WattLedger could not start"),
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    public void ShowMainWindow()
    {
        if (_exiting) return;
        _preview?.Close();
        _window?.ShowFromTray();
    }

    internal void ShowPreview() => OpenPreview(null);

    private void ShowTrayPreview() => OpenPreview(_trayPoint ?? PreviewPlacement.Cursor());

    private void OpenPreview(PixelPoint? anchor)
    {
        if (_exiting) return;
        _previewAnchor = anchor;
        _previewMoved = false;
        if (_preview is null)
        {
            _preview = new PreviewWindow();
            _preview.Closed += (_, _) => _preview = null;
            _preview.Deactivated += (_, _) =>
            {
                // A tray preview is transient. The sidebar opens a movable reference panel.
                var panel = _preview;
                Dispatcher.InvokeAsync(() =>
                {
                    if (_previewAnchor.HasValue && ReferenceEquals(panel, _preview) &&
                        panel is { IsVisible: true, IsActive: false } && !_exiting) panel.Close();
                });
            };
            // A drag across displays takes precedence over the original tray anchor.
            _preview.LocationChanged += (_, _) =>
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) _previewMoved = true;
            };
            // Localized text, sampling state and mixed-DPI monitors can all resize the panel.
            _preview.SizeChanged += (_, _) => Dispatcher.InvokeAsync(PlacePreview);
            _preview.DpiChanged += (_, _) => Dispatcher.InvokeAsync(PlacePreview);
        }

        var panel = _preview;
        panel.Refresh(QuickPreview.From(_service?.Latest, _startupFailureMessage is not null, _samplingError));
        if (panel.WindowState == WindowState.Minimized) panel.WindowState = WindowState.Normal;
        if (!panel.IsVisible) panel.Show();
        PlacePreview();
        panel.Activate();
    }

    private void PlacePreview()
    {
        if (_preview is { IsVisible: true } panel && !_exiting && !_previewMoved)
            PreviewPlacement.Position(panel, _window, _previewAnchor);
    }

    public async void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
            _preview?.Close();
            // Finish database readers before disposing the shared service on shutdown.
            if (_window is not null) await _window.StopBackgroundWorkAsync();
            _window?.AllowClose();
            _window?.Close();
        }
        catch
        {
            // A cleanup failure must not leave the process alive.
        }
        Shutdown();
    }

    private TaskbarIcon CreateTrayIcon()
    {
        var tray = new TaskbarIcon
        {
            Icon = TrayIconFactory.Create(),
            ToolTipText = "WattLedger",
            Visibility = Visibility.Visible,
            // Hardcodet defers the single-click command until the system double-click
            // interval expires and cancels it on a double-click.
            LeftClickCommand = new TrayCommand(ShowTrayPreview)
        };

        // Capture the actual click, not the pointer's location after menu navigation.
        tray.TrayLeftMouseUp += (_, _) => _trayPoint = PreviewPlacement.Cursor();
        tray.TrayMouseDoubleClick += (_, _) => ShowMainWindow();
        tray.PreviewTrayContextMenuOpen += (_, _) => _trayPoint = PreviewPlacement.Cursor();
        tray.ContextMenu = CreateTrayMenu();
        return tray;
    }

    private sealed class TrayCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }

    private ContextMenu CreateTrayMenu()
    {
        var menu = new ContextMenu
        {
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 13,
            MinWidth = 226
        };
        menu.SetResourceReference(Control.BackgroundProperty, "CardBrush");
        menu.SetResourceReference(Control.BorderBrushProperty, "BorderBrush");
        menu.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        _trayStatus = new MenuItem { Header = "WattLedger", IsEnabled = false, FontWeight = FontWeights.SemiBold };
        _trayStatus.SetResourceReference(Control.ForegroundProperty, "MutedBrush");
        menu.Items.Add(_trayStatus);
        menu.Items.Add(new Separator());
        AddItem("Quick preview", DesktopGlyphs.Preview, ShowTrayPreview);
        AddItem("Open WattLedger", DesktopGlyphs.Overview, ShowMainWindow);
        var hideItem = AddItem("Hide window", DesktopGlyphs.Hide, () => _window?.HideToTray());
        AddItem("Settings", DesktopGlyphs.Settings, () =>
        {
            ShowMainWindow();
            _window?.OpenSettings();
        });
        AddItem("Open data folder", DesktopGlyphs.Folder, OpenDataFolder);
        menu.Items.Add(new Separator());
        AddItem("Quit", DesktopGlyphs.Quit, ExitApplication);
        menu.Opened += (_, _) => hideItem.IsEnabled = _window?.IsVisible == true;
        return menu;

        MenuItem AddItem(string label, string glyph, Action action)
        {
            var symbol = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(glyph),
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            symbol.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "BlueBrush");
            var item = new MenuItem
            {
                Header = Get(label),
                MinHeight = 32,
                Icon = new Viewbox
                {
                    Width = 18,
                    Height = 18,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new Canvas { Width = 24, Height = 24, Children = { symbol } }
                }
            };
            item.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
    }

    private void OpenDataFolder()
    {
        if (_service is null) return;
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(_service.DatabasePath))!;
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, Get("Cannot open data folder"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        if (_exiting || Dispatcher.HasShutdownStarted) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => OnLanguageChanged(sender, args)); return; }
        if (_tray is null) return;
        _tray.ContextMenu = CreateTrayMenu();
        UpdateTrayTooltip(_service?.Latest);
    }

    private void UpdateTrayTooltip(LedgerStatus? status)
    {
        if (_exiting || _tray is null) return;
        _preview?.Refresh(QuickPreview.From(status, _startupFailureMessage is not null, _samplingError));
        var text = TrayStatus.Describe(status, _startupFailureMessage is not null, _samplingError);
        if (_tray.ToolTipText != text) _tray.ToolTipText = text;
        if (_trayStatus is not null) _trayStatus.Header = text;
    }

    private void OnStatusUpdated(object? sender, LedgerStatus status) =>
        Dispatcher.BeginInvoke(() =>
        {
            _samplingError = false;
            UpdateTrayTooltip(status);
        });

    private void OnSamplingError(object? sender, string message) =>
        Dispatcher.BeginInvoke(() =>
        {
            _samplingError = true;
            UpdateTrayTooltip(null);
        });

    private void OnStandbyElevated(object? sender, StandbyAssessment assessment)
    {
        if (Dispatcher.HasShutdownStarted) return;
        // The sampler can raise this event while the window is hidden. Read
        // the switch on the UI thread, including changes made after resume.
        Dispatcher.InvokeAsync(() =>
        {
            if (_exiting || Dispatcher.HasShutdownStarted || _tray is null ||
                _window?.StandbyAlertsEnabled != true) return;
            try
            {
                _tray.ShowBalloonTip(AppText.Get("High standby drain"),
                    StandbyText.Notification(assessment), BalloonIcon.Warning);
            }
            catch (Exception ex)
            {
                // The system tray can disappear during a shell restart. The
                // finding remains available in the session history.
                Debug.WriteLine(ex.Message);
            }
        });
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _service?.NotifySuspend();
                break;
            case PowerModes.Resume:
                _service?.NotifyResume();
                _window?.InvalidateReport();
                break;
        }
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(args[i + 1]);
            }
        }

        return null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exiting = true;
        AppText.LanguageChanged -= OnLanguageChanged;
        ShutdownTheme();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _activationWait?.Unregister(null);
        _activation?.Dispose();
        if (_service is not null)
        {
            _service.StatusUpdated -= OnStatusUpdated;
            _service.StandbyElevated -= OnStandbyElevated;
            _service.Error -= OnSamplingError;
        }
        _service?.Dispose();
        _tray?.Dispose();

        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // Ignore shutdown races.
            }
        }

        _mutex?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>Keep HWND, cursor and work area in the same screen coordinates, including negative origins.</summary>
internal static class PreviewPlacement
{
    public static PixelPoint? Cursor() => GetCursorPos(out var point) ? point : null;

    public static void Position(Window panel, Window? dashboard, PixelPoint? tray)
    {
        var handle = new WindowInteropHelper(panel).Handle;
        if (!GetWindowRect(handle, out var bounds)) return;
        PixelPoint anchor;
        if (tray is { } point) anchor = point;
        else if (dashboard is { IsVisible: true } && GetWindowRect(new WindowInteropHelper(dashboard).Handle, out var owner))
            anchor = new PixelPoint((owner.Left + owner.Right) / 2, (owner.Top + owner.Bottom) / 2);
        else return;

        const uint nearest = 2;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromPoint(anchor, nearest), ref info)) return;
        var work = info.Work;
        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var gap = (int)Math.Round(10 * VisualTreeHelper.GetDpi(panel).DpiScaleX);
        var x = anchor.X - width / 2;
        var y = anchor.Y - height / 2;
        if (tray.HasValue)
        {
            // Place beside vertical taskbars, above/below horizontal ones.
            if (anchor.X < work.Left) x = work.Left + gap;
            else if (anchor.X >= work.Right) x = work.Right - width - gap;
            else y = anchor.Y < (work.Top + work.Bottom) / 2 ? anchor.Y + gap : anchor.Y - height - gap;
        }

        static int Fit(int value, int size, int start, int end, int margin)
        {
            var spare = Math.Max(0, end - start - size);
            var inset = Math.Min(margin, spare / 2);
            return Math.Clamp(value, start + inset, start + spare - inset);
        }

        x = Fit(x, width, work.Left, work.Right, gap);
        y = Fit(y, height, work.Top, work.Bottom, gap);
        const uint noSizeOrZOrderOrActivate = 0x0001 | 0x0004 | 0x0010;
        if (x != bounds.Left || y != bounds.Top)
            SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, noSizeOrZOrderOrActivate);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out PixelPoint point);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(PixelPoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
