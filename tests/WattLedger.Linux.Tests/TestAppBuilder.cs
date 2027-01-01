using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

[assembly: AvaloniaTestApplication(typeof(WattLedger.Linux.Tests.TestAppBuilder))]

namespace WattLedger.Linux.Tests;

public sealed class TestAppBuilder : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        Resources.ThemeDictionaries[ThemeVariant.Light] = ThemeResources.CreateDictionary(false);
        Resources.ThemeDictionaries[ThemeVariant.Dark] = ThemeResources.CreateDictionary(true);
        var styles = new Uri("avares://WattLedger.Linux/DesktopStyles.axaml");
        Styles.Add(new StyleInclude(styles) { Source = styles });
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestAppBuilder>()
            .UseSkia()
            .UseHarfBuzz()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = Environment.GetEnvironmentVariable("WATTLEDGER_SETTINGS_SCREENSHOT_DIR") is { Length: > 0 } });
}
