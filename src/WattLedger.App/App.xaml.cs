using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.Win32;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Desktop;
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

    internal void ShowPreview()
    {
        if (_exiting) return;
        if (_preview is null)
        {
            _preview = new PreviewWindow();
            _preview.Closed += (_, _) => _preview = null;
        }
        _preview.Refresh(QuickPreview.From(_service?.Latest, _startupFailureMessage is not null, _samplingError));
        _preview.Show();
        _preview.Activate();
    }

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
        if (!_exiting) _window?.ShowFromTray();
    }

    public async void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        try
        {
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
            Visibility = Visibility.Visible
        };

        tray.TrayMouseDoubleClick += (_, _) => ShowMainWindow();

        tray.ContextMenu = CreateTrayMenu();
        return tray;
    }

    private ContextMenu CreateTrayMenu()
    {
        var menu = new ContextMenu();
        _trayStatus = new MenuItem { Header = "WattLedger", IsEnabled = false };
        var openItem = new MenuItem { Header = Get("Open WattLedger") };
        openItem.Click += (_, _) => ShowMainWindow();
        var hideItem = new MenuItem { Header = Get("Hide window") };
        hideItem.Click += (_, _) => _window?.HideToTray();
        menu.Opened += (_, _) => hideItem.IsEnabled = _window?.IsVisible == true;
        var exitItem = new MenuItem { Header = Get("Exit") };
        exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(_trayStatus);
        menu.Items.Add(new Separator());
        var preview = new MenuItem { Header = Get("Quick preview") };
        preview.Click += (_, _) => ShowPreview();
        menu.Items.Add(preview);
        menu.Items.Add(openItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        return menu;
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
