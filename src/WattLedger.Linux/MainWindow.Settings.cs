using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed partial class MainWindow
{
    private readonly UpdateCheck _updates;
    private readonly Button _checkUpdates = new() { Name = "CheckUpdates" };
    private readonly TextBlock _updateLabel = DetailText("");
    private readonly ClosePreference _closePreference;
    private CloseAction _closeAction;
    private readonly RecordingPreference _recording;
    private readonly ScrollViewer _dashboard = new();
    private readonly ScrollViewer _settings = new() { IsVisible = false, Name = "SettingsPage" };
    private readonly ToggleSwitch _login = new() { Name = "StartAtLogin", OnContent = null, OffContent = null };
    private readonly Button _startup = new();
    private readonly Button _removeStartup = new() { [!ContentControl.ContentProperty] = Localized("Disable start at login") };
    private readonly ToggleSwitch _trayPreview = new() { Name = "TrayHoverPreview", OnContent = null, OffContent = null };
    private readonly TextBlock _previewNotice = DetailText("");
    private readonly ToggleSwitch _standbyAlerts = new() { Name = "StandbyAlerts", OnContent = null, OffContent = null };
    private readonly ToggleSwitch _recordApps = new() { Name = "RecordAppUsage", OnContent = null, OffContent = null };
    private readonly TextBlock _settingsError = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brush("RedBrush") };

    private void OnSettingsKey(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.OemComma && args.KeyModifiers == KeyModifiers.Control)
            ShowSettings(true);
        else if (args.Key == Key.Escape && _settings.IsVisible)
            ShowSettings(false);
        else return;
        args.Handled = true;
    }

    private void ShowSettings(bool show)
    {
        Navigate(show ? Page.Settings : _previousPage);
        if (show) _done.Focus();
        else _navigation[_page].Focus();
    }

    private Control CreateSettings()
    {
        _startup.Classes.Add("command");
        _removeStartup.Classes.Add("command");
        _login.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Start in tray at login"));
        _login.Click += (_, _) => ChangeStartup(_login.IsChecked == true);
        _startup.Click += (_, _) => ChangeStartup(true);
        _removeStartup.Click += (_, _) => ChangeStartup(false);
        var startup = new StackPanel { Spacing = 6, Children = { _login, _startup, _removeStartup } };

        _recordApps.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Record app usage"));
        _recordApps.Click += (_, _) =>
        {
            var enabled = _recordApps.IsChecked == true;
            try
            {
                _recording.Save(enabled);
                _service.SetAppRecording(enabled);
                _settingsError.Text = "";
                if (_lastSnapshot is not null) RefreshApps(_lastSnapshot);
            }
            catch (Exception ex)
            {
                _recordApps.IsChecked = !enabled;
                _settingsError.Text = AppText.Get("Could not save recording preference") + " · " + ex.Message;
            }
        };

        _standbyAlerts.IsChecked = _recording.LoadStandbyAlerts();
        _standbyAlerts.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Standby drain alerts"));
        _standbyAlerts.Click += (_, _) =>
        {
            var enabled = _standbyAlerts.IsChecked == true;
            try
            {
                _recording.SaveStandbyAlerts(enabled);
                _settingsError.Text = "";
            }
            catch (Exception ex)
            {
                _standbyAlerts.IsChecked = !enabled;
                _settingsError.Text = AppText.Get("Could not save notification preference") + " · " + ex.Message;
            }
        };

        var close = new ComboBox
        {
            Name = "CloseActionSelector",
            Width = 180,
            ItemsSource = Enum.GetValues<CloseAction>(),
            ItemTemplate = new FuncDataTemplate<CloseAction>((action, _) =>
                ChoiceText(action == CloseAction.Tray ? "Hide to tray" : "Quit application")),
            SelectedItem = _closeAction
        };
        close.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("When closing the window"));
        close.SelectionChanged += (_, _) =>
        {
            if (close.SelectedItem is not CloseAction action || action == _closeAction) return;
            try
            {
                _closePreference.Save(action);
                _closeAction = action;
                _settingsError.Text = "";
            }
            catch (Exception ex)
            {
                close.SelectedItem = _closeAction;
                _settingsError.Text = AppText.Get("Could not save close action") + " · " + ex.Message;
            }
        };

        _trayPreview.IsChecked = _recording.LoadTrayPreview();
        _trayPreview.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Tray hover preview"));
        _trayPreview.Click += async (_, _) => await ChangeTrayPreviewAsync();
        _previewNotice.IsVisible = false;
        static Control Section(string title, string icon, params Control[] rows)
        {
            var stack = new StackPanel { Spacing = 10 };
            foreach (var row in rows)
            {
                if (stack.Children.Count > 0)
                    stack.Children.Add(new Border { Height = 1, Background = Brush("BorderBrush") });
                stack.Children.Add(row);
            }
            var label = ValueText(title, 14, "MutedBrush");
            label.VerticalAlignment = VerticalAlignment.Center;
            var heading = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(8, 0, 0, 0),
                Children = { Aniterial.Icon(icon, 21), label }
            };
            return new StackPanel { Spacing = 8, Children = { heading, PanelBorder(stack) } };
        }

        var tray = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                SettingRow("Tray hover preview", _trayPreview, GnomePreviewInstaller.IsGnome
                    ? "Installs the GNOME extension for your account." : null),
                _previewNotice
            }
        };
        var automatic = new ToggleSwitch
        {
            Name = "CheckOnStartup",
            OnContent = null,
            OffContent = null,
            IsChecked = _recording.LoadUpdateChecks()
        };
        automatic.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Check for updates at startup"));
        automatic.Click += (_, _) =>
        {
            var enabled = automatic.IsChecked == true;
            try
            {
                _recording.SaveUpdateChecks(enabled);
                _settingsError.Text = "";
            }
            catch (Exception ex)
            {
                automatic.IsChecked = !enabled;
                _settingsError.Text = AppText.Get("Could not save update preference") + " · " + ex.Message;
            }
        };
        _checkUpdates.Classes.Add("command");
        _checkUpdates.Click += async (_, _) => await _updates.ActivateAsync();
        _updates.Changed += RefreshUpdates;
        _updates.ExitRequested += Quit;
        RefreshUpdates();
        Grid.SetColumn(_checkUpdates, 1);
        _updateLabel.VerticalAlignment = VerticalAlignment.Center;
        _settingsError.IsVisible = false;
        _settingsError.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty)
                _settingsError.IsVisible = !string.IsNullOrEmpty(_settingsError.Text);
        };
        return new StackPanel
        {
            MaxWidth = 680,
            Margin = new Thickness(0, 0, 16, 0),
            Spacing = 22,
            Children =
            {
                Section("General", "mi_tune",
                    SettingRow("Theme", CreateThemeSelector()),
                    SettingRow("Language", CreateLanguageSelector()),
                    tray,
                    SettingRow("Start in tray at login", startup),
                    SettingRow("When closing the window", close, "Quitting stops recording.")),
                Section("Recording and alerts", "Bell",
                    SettingRow("Standby drain alerts", _standbyAlerts),
                    SettingRow("Record app usage", _recordApps, "App names and CPU time stay on this device.")),
                Section("Updates", "Monitor",
                    SettingRow("Check for updates at startup", automatic,
                        "Checks GitHub for new versions. Downloads require confirmation."),
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                        ColumnSpacing = 12,
                        Children = { _updateLabel, _checkUpdates }
                    }),
                _settingsError
            }
        };
    }

    private void RefreshUpdates()
    {
        _checkUpdates.IsEnabled = _updates.CanActivate;
        _checkUpdates.Content = _updates.Caption;
        _updateLabel.Text = _updates.Label;
    }

    private async Task ChangeTrayPreviewAsync(bool retry = false)
    {
        var enabled = _trayPreview.IsChecked == true;
        _trayPreview.IsEnabled = false;
        _previewNotice.IsVisible = false;
        try
        {
            if (GnomePreviewInstaller.IsGnome && _monitorTrayHost)
            {
                var active = await GnomePreviewInstaller.SetEnabledAsync(enabled);
                if (enabled && !active)
                {
                    _previewNotice.Text = AppText.Get("Sign out and back in so GNOME can discover the extension. WattLedger will enable it on next launch.");
                    _previewNotice.IsVisible = true;
                }
            }
            if (!retry) _recording.SaveTrayPreview(enabled);
        }
        catch (Exception ex)
        {
            if (!retry) _trayPreview.IsChecked = !enabled;
            _previewNotice.Text = AppText.Get("Could not update tray preview") + " · " + ex.Message;
            _previewNotice.IsVisible = true;
        }
        finally
        {
            _trayPreview.IsEnabled = true;
            if (!_disposed) UpdateTrayTooltip(_latestStatus);
        }
    }

    private static Grid SettingRow(string label, Control control, string? description = null)
    {
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(ChoiceText(label));
        if (description is not null) text.Children.Add(DetailText(description));
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 20,
            Children = { text, control }
        };
    }

    private void SettingsError(string template, string message) => _settingsError.Text = AppText.Format(template, message);

    private void UpdateStartup()
    {
        var state = StartupRegistration.GetState(_service.DatabasePath);
        _login.IsVisible = state is StartupState.Enabled or StartupState.Disabled;
        _login.IsChecked = state == StartupState.Enabled;
        _startup.IsVisible = !_login.IsVisible;
        _startup.Content = AppText.Get(state == StartupState.NeedsRepair ? "Repair login command" : "Login registration unavailable");
        _startup.IsEnabled = state != StartupState.Unavailable;
        _removeStartup.IsVisible = state == StartupState.NeedsRepair;
    }
}
