using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WattLedger.Desktop;

public enum ThemeMode { System, Light, Dark }

/// <summary>UI-only preference shared by both desktop frontends; never stored in the ledger.</summary>
public sealed class ThemePreference
{
    public ThemePreference(string? path = null) => FilePath = path ?? DefaultPath;
    public string FilePath { get; }

    public static string DefaultPath => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattLedger", "preferences.json")
        : Path.Combine(ConfigHome(), "wattledger", "preferences.json");

    private static string ConfigHome()
    {
        var configured = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrWhiteSpace(configured) && Path.IsPathFullyQualified(configured)
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
    }

    public ThemeMode Load()
    {
        try
        {
            var text = JsonNode.Parse(File.ReadAllText(FilePath))?["theme"]?.GetValue<string>();
            return Enum.TryParse<ThemeMode>(text, true, out var mode) && Enum.IsDefined(mode)
                ? mode : ThemeMode.System;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return ThemeMode.System;
        }
    }

    public void Save(ThemeMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        PreferenceFile.Update(FilePath, "theme", mode.ToString());
    }
}

/// <summary>Semantic colors, shared so custom charts and both desktop shells use the same contrast.</summary>
public static class ThemePalette
{
    public static IReadOnlyDictionary<string, string> Colors(bool dark) => dark ? Dark : Light;

    private static readonly IReadOnlyDictionary<string, string> Dark = new Dictionary<string, string>
    {
        ["WindowBackgroundBrush"] = "#161618",
        ["SidebarBrush"] = "#202023",
        ["AccentButtonBrush"] = "#0069D9",
        ["BatteryFillBrush"] = "#48D997",
        ["CardBrush"] = "#242427",
        ["CardAltBrush"] = "#1D1D20",
        ["BorderBrush"] = "#343438",
        ["TextBrush"] = "#F5F5F7",
        ["MutedBrush"] = "#ABABB4",
        ["GreenBrush"] = "#3DDC97",
        ["OrangeBrush"] = "#FFB454",
        ["BlueBrush"] = "#5AA9FF",
        ["RedBrush"] = "#FF6B6B",
        ["FieldBrush"] = "#1B1B1E",
        ["FieldHoverBrush"] = "#242428",
        ["FieldBorderBrush"] = "#727279",
        ["ButtonBrush"] = "#38383D",
        ["ButtonHoverBrush"] = "#45454B",
        ["ButtonPressedBrush"] = "#525259",
        ["SelectionBrush"] = "#234466",
        ["RowHoverBrush"] = "#2D3036",
        ["ChartGridBrush"] = "#3B3B40",
        ["ChartZeroBrush"] = "#687D94",
        ["ChartLabelBrush"] = "#ABABB4",
        ["ChartPowerBrush"] = "#3DDC97",
        ["ChartExtremaBrush"] = "#343DDC97",
        ["ChartBatteryBrush"] = "#5AA9FF",
        ["ChartSelectionBrush"] = "#405AA9FF",
        ["ChartHoverBrush"] = "#F2111924",
        ["ChartAreaTopColor"] = "#513DDC97",
        ["ChartAreaBottomColor"] = "#053DDC97"
    };
    private static readonly IReadOnlyDictionary<string, string> Light = new Dictionary<string, string>
    {
        ["WindowBackgroundBrush"] = "#F5F5F7",
        ["SidebarBrush"] = "#E9EBF0",
        ["AccentButtonBrush"] = "#0066D4",
        ["BatteryFillBrush"] = "#22B573",
        ["CardBrush"] = "#FFFFFF",
        ["CardAltBrush"] = "#FAFAFC",
        ["BorderBrush"] = "#DFDFE4",
        ["TextBrush"] = "#1D1D1F",
        ["MutedBrush"] = "#606068",
        ["GreenBrush"] = "#087C52",
        ["OrangeBrush"] = "#9A5300",
        ["BlueBrush"] = "#0066CC",
        ["RedBrush"] = "#BB263B",
        ["FieldBrush"] = "#FFFFFF",
        ["FieldHoverBrush"] = "#F8FAFE",
        ["FieldBorderBrush"] = "#898990",
        ["ButtonBrush"] = "#F0F0F3",
        ["ButtonHoverBrush"] = "#E4E4E9",
        ["ButtonPressedBrush"] = "#D9D9DF",
        ["SelectionBrush"] = "#D6E8FD",
        ["RowHoverBrush"] = "#F2F2F7",
        ["ChartGridBrush"] = "#DFE5ED",
        ["ChartZeroBrush"] = "#8B9CB1",
        ["ChartLabelBrush"] = "#606068",
        ["ChartPowerBrush"] = "#087C52",
        ["ChartExtremaBrush"] = "#34087C52",
        ["ChartBatteryBrush"] = "#0066CC",
        ["ChartSelectionBrush"] = "#301664B7",
        ["ChartHoverBrush"] = "#F7FFFFFF",
        ["ChartAreaTopColor"] = "#40087C52",
        ["ChartAreaBottomColor"] = "#05087C52"
    };
}
