using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WattLedger.Desktop;

namespace WattLedger.Linux;

internal sealed class PreviewWindow : Window
{
    private readonly TextBlock _state = Label(12, "MutedBrush");
    private readonly TextBlock _battery = Label(30, "TextBrush");
    private readonly TextBlock _power = Label(30, "BlueBrush");
    private readonly TextBlock _estimate = Label(14, "TextBrush");
    private readonly TextBlock _updated = Label(12, "MutedBrush");
    private readonly ProgressBar _gauge = new() { Height = 6, Foreground = ThemeResources.Brush("GreenBrush") };
    private readonly Button _open = new() { IsDefault = true };
    private readonly Button _close = new();

    public PreviewWindow(Action showDashboard)
    {
        Width = 356;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        CanResize = false;
        Background = ThemeResources.Brush("CardBrush");
        var title = Label(15, "TextBrush");
        title.Text = "WattLedger";
        _open.Click += (_, _) => { Close(); showDashboard(); };
        _close.Click += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Content = new StackPanel
        {
            Margin = new Thickness(20, 14, 20, 20),
            Spacing = 10,
            Children =
            {
                Row(title, _state),
                Row(_battery, _power),
                _gauge,
                _estimate,
                _updated,
                Row(_close, _open)
            }
        };
    }

    public void Refresh(QuickPreview preview)
    {
        Title = AppText.Get("Quick preview");
        _close.Content = AppText.Get("Close");
        _open.Content = AppText.Get("Open WattLedger");
        _state.Text = preview.State;
        _battery.Text = preview.Battery;
        _power.Text = preview.Power;
        _gauge.IsVisible = preview.Level.HasValue;
        _gauge.Value = preview.Level ?? 0;
        Avalonia.Automation.AutomationProperties.SetName(_gauge, AppText.Get("Battery"));
        _estimate.Text = preview.Estimate;
        _updated.Text = preview.Updated;
    }

    private static TextBlock Label(double size, string color) => new()
    {
        FontSize = size,
        FontWeight = size >= 14 ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = ThemeResources.Brush(color),
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };

    private static Grid Row(Control left, Control right)
    {
        Grid.SetColumn(right, 1);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { left, right } };
    }
}
