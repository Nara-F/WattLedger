using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WattLedger.Desktop;
using Path = Avalonia.Controls.Shapes.Path;

namespace WattLedger.Linux;

internal sealed class PreviewWindow : Window
{
    internal bool DismissOnDeactivate { get; set; }
    private readonly TextBlock _state = Label(13, "MutedBrush", true);
    private readonly TextBlock _battery = Label(36, "TextBrush", true);
    private readonly TextBlock _powerLabel = Label(13, "MutedBrush");
    private readonly TextBlock _power = Label(14, "TextBrush", true);
    private readonly TextBlock _estimateLabel = Label(13, "MutedBrush");
    private readonly TextBlock _estimate = Label(14, "TextBrush", true);
    private readonly TextBlock _updated = Label(13, "MutedBrush");
    private readonly BatteryGlyph _gauge = new() { Width = 68, Height = 36, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _open = new()
    {
        IsDefault = true,
        Height = 36,
        CornerRadius = new CornerRadius(7),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        Background = ThemeResources.Brush("AccentButtonBrush"),
        Foreground = Brushes.White,
        FontSize = 14,
        FontWeight = FontWeight.SemiBold,
        BorderThickness = new Thickness(0)
    };
    private readonly Button _close = new()
    {
        Width = 26,
        Height = 26,
        MinHeight = 0,
        MinWidth = 0,
        CornerRadius = new CornerRadius(13),
        Background = ThemeResources.Brush("ButtonBrush"),
        Padding = new Thickness(0),
        BorderThickness = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        Content = new Path
        {
            Data = Geometry.Parse("M1,1 L11,11 M11,1 L1,11"),
            Stroke = ThemeResources.Brush("MutedBrush"),
            StrokeLineCap = PenLineCap.Round,
            StrokeThickness = 1.6,
            Width = 12,
            Height = 12
        }
    };

    public PreviewWindow(Action showDashboard)
    {
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);
        Width = 360;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.None;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        TransparencyBackgroundFallback = ThemeResources.Brush("CardBrush");

        _open.Click += (_, _) => { Close(); showDashboard(); };
        _close.Click += (_, _) => Close();
        // Wait for activation to settle. Deactivation can also occur while closing
        // the panel or switching from a tray request to a persistent dashboard view.
        Deactivated += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (DismissOnDeactivate && IsVisible && !IsActive) Close();
        });
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };

        var title = Label(16, "TextBrush", true);
        title.Text = "WattLedger";
        var handle = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9,
            Background = Brushes.Transparent,
            Children =
            {
                new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(7),
                    Background = Brush.Parse("#172331"),
                    Child = new Path
                    {
                        Data = Geometry.Parse(DesktopGlyphs.Bolt),
                        Fill = Brush.Parse("#3DDC97"),
                        Width = 24,
                        Height = 24,
                        Stretch = Stretch.None
                    }
                },
                title
            }
        };
        handle.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        Grid.SetColumn(_close, 1);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { handle, _close } };
        var level = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children = { _gauge, _battery }
        };
        _updated.Margin = new Thickness(0, 14, 0, 16);
        _updated.MinHeight = 16;

        Content = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = ThemeResources.Brush("CardBrush"),
            BorderBrush = ThemeResources.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20),
            Child = new StackPanel
            {
                Children =
                {
                    header,
                    Row(level, _state, new Thickness(0, 16)),
                    new Border { Height = 1, Background = ThemeResources.Brush("BorderBrush") },
                    Row(_powerLabel, _power, new Thickness(0, 14, 0, 10)),
                    Row(_estimateLabel, _estimate),
                    _updated,
                    _open
                }
            }
        };
    }

    internal static PixelPoint PositionFor(PixelRect work, PixelRect owner, PixelSize size, bool fromTray, int padding)
    {
        var x = fromTray ? work.Right - size.Width - padding : owner.X + (owner.Width - size.Width) / 2;
        var y = fromTray ? work.Y + padding : owner.Y + (owner.Height - size.Height) / 2;
        return new PixelPoint(
            Math.Clamp(x, work.X, Math.Max(work.X, work.Right - size.Width)),
            Math.Clamp(y, work.Y, Math.Max(work.Y, work.Bottom - size.Height)));
    }

    public void RefreshTheme() => _gauge.InvalidateVisual();

    public void Refresh(QuickPreview preview)
    {
        Title = AppText.Get("Quick preview");
        AutomationProperties.SetName(_close, AppText.Get("Close"));
        ToolTip.SetTip(_close, AppText.Get("Close"));
        AutomationProperties.SetName(_gauge, AppText.Get("Battery"));
        _open.Content = AppText.Get("Open WattLedger");
        _powerLabel.Text = AppText.Get("Live power");
        _estimateLabel.Text = AppText.Get("Estimate");
        _state.Text = preview.State;
        _battery.Text = preview.Battery;
        _power.Text = preview.Power;
        _gauge.Update(preview.Level, preview.Charging);
        _estimate.Text = preview.EstimateDisplay;
        _updated.Text = preview.Updated;
    }

    private static TextBlock Label(double size, string color, bool emphasized = false) => new()
    {
        FontSize = size,
        FontWeight = emphasized ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = ThemeResources.Brush(color),
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };

    private static Grid Row(Control left, TextBlock right, Thickness margin = default)
    {
        Grid.SetColumn(right, 1);
        right.TextAlignment = TextAlignment.Right;
        right.Margin = new Thickness(8, 0, 0, 0);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = margin, Children = { left, right } };
    }
}
