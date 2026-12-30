using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WattLedger.Desktop;

namespace WattLedger.App;

public partial class PreviewWindow : Window
{
    public PreviewWindow()
    {
        InitializeComponent();
        Bolt.Data = Geometry.Parse(DesktopGlyphs.Bolt);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    internal void RefreshTheme() => BatteryIcon.InvalidateVisual();

    internal void Refresh(QuickPreview preview)
    {
        DataContext = preview;
        BatteryIcon.Update(preview.Level, preview.Charging);
    }

    private void MovePreview(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void Open(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowMainWindow();
    }
}
