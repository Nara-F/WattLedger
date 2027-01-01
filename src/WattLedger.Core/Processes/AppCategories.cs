namespace WattLedger.Core.Processes;

/// <summary>CPU usage and optional estimates for one executable, across all sources.</summary>
public sealed record AppUsageTotal(
    string Name, double CpuSeconds, int Windows, int MaxProcessCount,
    double? EstimatedWh, IReadOnlyList<string> EnergySources, bool Partial)
{
    public string Sources => string.Join("/", EnergySources);
}

/// <summary>Only recorded estimates contribute to Wh. Partial indicates that some
/// CPU activity within a category has no corresponding estimate.</summary>
public sealed record AppCategoryTotal(
    string Name, IReadOnlyList<string> Apps, double CpuSeconds,
    double? EstimatedWh, string Sources, bool Partial);

public static class AppCategories
{
    /// <summary>Best-effort categories from executable names only. Match exact aliases to
    /// avoid classifying arbitrary tools by substring. Unknowns remain visible in Other.</summary>
    public static string Classify(string name)
    {
        var key = name.Trim().ToLowerInvariant();
        if (key.EndsWith(".exe", StringComparison.Ordinal))
        {
            key = key[..^4];
        }

        return key switch
        {
            "chrome" or "chromium" or "google-chrome" or "firefox" or "firefox-esr" or "msedge" or
                "brave" or "brave-browser" or "vivaldi" or "opera" or "web content" or "isolated web co" => "Browsers",
            "slack" or "discord" or "teams" or "ms-teams" or "zoom" or "telegram" or "telegram-deskto" or
                "wechat" or "weixin" or "qq" or "signal" or "thunderbird" or "outlook" => "Communication",
            "code" or "code-insiders" or "codium" or "devenv" or "idea" or "idea64" or "rider64" or
                "pycharm" or "pycharm64" or "cursor" or "msbuild" or "gcc" or "clang" or "rustc" => "Development",
            "vlc" or "mpv" or "spotify" or "obs" or "obs64" or "ffmpeg" or "audacity" or "blender" => "Media",
            "winword" or "excel" or "powerpnt" or "onenote" or "soffice" or "soffice.bin" or
                "libreoffice" or "wps" or "notion" or "obsidian" => "Productivity",
            "steam" or "steamwebhelper" or "epicgameslauncher" or "lutris" or "gamescope" => "Games",
            "system" or "svchost" or "dwm" or "explorer" or "msmpeng" or "runtimebroker" or
                "systemd" or "systemd-journal" or "gnome-shell" or "plasmashell" or "kwin_wayland" or
                "kwin_x11" or "xorg" or "xwayland" or "pipewire" or "pulseaudio" => "System",
            _ => "Other"
        };
    }

    /// <summary>Reconcile SQLite's case-sensitive groups with the recorder's case-insensitive
    /// identity before joining, so spelling variants cannot count the same estimate twice.</summary>
    public static IReadOnlyList<AppUsageTotal> ByApplication(
        IReadOnlyList<AppCpuTotal> cpuTotals, IReadOnlyList<AppEnergyTotal> energyTotals)
    {
        var energy = energyTotals.ToLookup(row => row.Name, StringComparer.OrdinalIgnoreCase);
        return cpuTotals.GroupBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var estimates = energy[group.Key];
                var windows = group.Sum(row => row.Windows);
                var hasEstimate = estimates.Any();
                return new AppUsageTotal(
                    group.Key, group.Sum(row => row.CpuSeconds), windows, group.Max(row => row.MaxProcessCount),
                    hasEstimate ? estimates.Sum(row => row.EstimatedWh) : null,
                    estimates.Select(row => row.EnergySource).Distinct().Order(StringComparer.Ordinal).ToArray(),
                    hasEstimate && estimates.Sum(row => row.Windows) < windows);
            })
            .OrderByDescending(app => app.CpuSeconds)
            .ThenBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<AppCategoryTotal> Summarize(
        IReadOnlyList<AppCpuTotal> cpuTotals, IReadOnlyList<AppEnergyTotal> energyTotals) =>
        Summarize(ByApplication(cpuTotals, energyTotals));

    /// <summary>Group the full set of applications before applying any display limit.
    /// Without a readable energy source the ranking falls back to CPU seconds.</summary>
    public static IReadOnlyList<AppCategoryTotal> Summarize(IReadOnlyList<AppUsageTotal> apps,
        Func<string, string>? classify = null) =>
        apps.GroupBy(app => (classify ?? Classify)(app.Name), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var hasEstimate = group.Any(app => app.EstimatedWh.HasValue);
                var sources = group.SelectMany(app => app.EnergySources).Distinct().Order(StringComparer.Ordinal);
                return new AppCategoryTotal(
                    group.Key, group.Select(app => app.Name).ToArray(), group.Sum(app => app.CpuSeconds),
                    hasEstimate ? group.Sum(app => app.EstimatedWh) : null, string.Join("/", sources),
                    hasEstimate && group.Any(app => app.Partial || app.EstimatedWh is null));
            })
            .OrderByDescending(category => category.EstimatedWh)
            .ThenByDescending(category => category.CpuSeconds)
            .ThenBy(category => category.Name, StringComparer.Ordinal)
            .ToArray();
}
