using WattLedger.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using WattLedger.Linux;

namespace WattLedger.Linux.Tests;

public sealed class ThemeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_and_primary_actions_keep_readable_contrast(bool dark)
    {
        var palette = ThemePalette.Colors(dark);
        static double Linear(byte channel)
        {
            var value = channel / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        static double Contrast(string front, string back)
        {
            var a = Luminance(Color.Parse(front));
            var b = Luminance(Color.Parse(back));
            return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        }
        foreach (var background in new[] { "WindowBackgroundBrush", "CardBrush", "SidebarBrush", "FieldBrush", "FieldHoverBrush" })
            foreach (var foreground in new[] { "TextBrush", "MutedBrush" })
                Assert.True(Contrast(palette[foreground], palette[background]) >= 4.5, foreground + " on " + background);
        Assert.True(Contrast("#FFFFFF", palette["AccentButtonBrush"]) >= 4.5);
        Assert.True(Contrast(palette["FieldBorderBrush"], palette["FieldBrush"]) >= 3);
        Assert.True(Contrast(palette["BlueBrush"], palette["FieldBrush"]) >= 3);
    }

    [AvaloniaFact]
    public void Embedded_fonts_supply_both_weights_and_stable_figure_widths()
    {
        foreach (var weight in new[] { FontWeight.Normal, FontWeight.SemiBold })
        {
            var sans = new Typeface(ThemeResources.InterfaceFont, weight: weight);
            var han = new Typeface(new FontFamily("avares://WattLedger.Linux/Fonts#Ledger Han"), weight: weight);
            Assert.Equal("Ledger Sans", sans.GlyphTypeface.FamilyName);
            Assert.Equal("Ledger Han", han.GlyphTypeface.FamilyName);
            Assert.Equal(weight, sans.GlyphTypeface.Weight);
            Assert.Equal(weight, han.GlyphTypeface.Weight);
            double Width(string value) => new FormattedText(value, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, sans, 14, Brushes.Black).Width;
            Assert.Equal(Width("11:11:11"), Width("08:58:03"), 3);
        }
    }

    [AvaloniaFact]
    public void ThemeChangesUpdateLiveBrushesAndChartRendering()
    {
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = ThemeResources.CreateDictionary(false);
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = ThemeResources.CreateDictionary(true);
        var first = new DateTimeOffset(2026, 10, 24, 10, 0, 0, TimeSpan.FromHours(8));
        var chart = new PowerChart
        {
            Width = 480,
            Height = 200,
            Samples = [new(first, 5, 60), new(first.AddSeconds(30), -3, 61), new(first.AddSeconds(60), 8, 61)]
        };
        var background = ThemeResources.Brush("CardBrush");
        var label = ThemeResources.Brush("ChartLabelBrush");
        var panel = new Border { Width = 480, Height = 200, Background = background, Child = chart };
        var window = new Window { Content = panel };
        try
        {
            window.Show();
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = variant;
                ThemeResources.Refresh(app);
                window.UpdateLayout();
                Assert.Equal(variant == ThemeVariant.Light ? Color.Parse("#FFFFFF") : Color.Parse("#242427"), background.Color);
                Assert.Same(label, ThemeResources.Brush("ChartLabelBrush"));
                panel.Measure(new Size(480, 200));
                panel.Arrange(new Rect(0, 0, 480, 200));
                using var bitmap = new RenderTargetBitmap(new PixelSize(480, 200));
                bitmap.Render(panel);
                if (Environment.GetEnvironmentVariable("WATTLEDGER_THEME_SCREENSHOT_DIR") is { Length: > 0 } directory)
                {
                    Directory.CreateDirectory(directory);
                    bitmap.Save(Path.Combine(directory, $"theme-{variant.Key.ToString()!.ToLowerInvariant()}.png"), PngBitmapEncoderOptions.Default);
                }
            }
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = original;
            ThemeResources.Refresh(app);
        }
    }
}
