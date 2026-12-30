using System.Windows;
using System.Windows.Input;
using WattLedger.Desktop;

namespace WattLedger.App;

public partial class PreviewWindow : Window
{
    public PreviewWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    internal void Refresh(QuickPreview preview)
    {
        DataContext = preview;
        Gauge.Visibility = preview.Level.HasValue ? Visibility.Visible : Visibility.Collapsed;
        Gauge.Value = preview.Level ?? 0;
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void Open(object sender, RoutedEventArgs e)
    {
        Close();
        (Application.Current as App)?.ShowMainWindow();
    }
}
