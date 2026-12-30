using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed partial class MainWindow
{
    private readonly RecordingPreference _recording;
    private readonly ScrollViewer _dashboard = new();
    private readonly ScrollViewer _settings = new() { IsVisible = false, Name = "SettingsPage" };
    private readonly ToggleSwitch _login = new() { Name = "StartAtLogin" };
    private readonly Button _startup = new();
    private readonly Button _removeStartup = new() { [!ContentControl.ContentProperty] = Localized("Disable start at login") };
    private readonly ToggleSwitch _standbyAlerts = new() { Name = "StandbyAlerts" };
    private readonly ToggleSwitch _recordApps = new() { Name = "RecordAppUsage" };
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
        _login.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Start at login"));
        _login.Bind(ToggleSwitch.OnContentProperty, Localized("On"));
        _login.Bind(ToggleSwitch.OffContentProperty, Localized("Off"));
        _login.Click += (_, _) => ChangeStartup(_login.IsChecked == true);
        _startup.Click += (_, _) => ChangeStartup(true);
        _removeStartup.Click += (_, _) => ChangeStartup(false);
        var startup = new StackPanel { Spacing = 6, Children = { _login, _startup, _removeStartup } };

        _recordApps.Bind(Avalonia.Automation.AutomationProperties.NameProperty, Localized("Record app usage"));
        _recordApps.Bind(ToggleSwitch.OnContentProperty, Localized("On"));
        _recordApps.Bind(ToggleSwitch.OffContentProperty, Localized("Off"));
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
        _standbyAlerts.Bind(ToggleSwitch.OnContentProperty, Localized("On"));
        _standbyAlerts.Bind(ToggleSwitch.OffContentProperty, Localized("Off"));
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

        var appearance = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                SettingRow("Theme", CreateThemeSelector()),
                new Border { Height = 1, Background = Brush("BorderBrush") },
                SettingRow("Language", CreateLanguageSelector())
            }
        };
        return new StackPanel
        {
            MaxWidth = 660,
            Spacing = 12,
            Children =
            {
                ValueText("Appearance", 14, "MutedBrush"),
                PanelBorder(appearance),
                ValueText("Startup", 14, "MutedBrush"),
                PanelBorder(SettingRow("Start at login", startup, "Start in the tray after signing in.")),
                ValueText("Privacy", 14, "MutedBrush"),
                PanelBorder(SettingRow("Record app usage", _recordApps,
                    "Store app names and CPU time locally. Energy estimates require supported counters.")),
                ValueText("Notifications", 14, "MutedBrush"),
                PanelBorder(SettingRow("Standby drain alerts", _standbyAlerts,
                    "Show a system notification when a confirmed sleep uses more battery than usual.")),
                _settingsError
            }
        };
    }

    private static Grid SettingRow(string label, Control control, string? description = null)
    {
        var text = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(ValueText(label, 14, "TextBrush"));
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
