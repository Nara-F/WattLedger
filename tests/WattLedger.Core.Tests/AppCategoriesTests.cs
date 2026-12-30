using WattLedger.Core.Processes;

namespace WattLedger.Core.Tests;

public sealed class AppCategoriesTests
{
    [Theory]
    [InlineData("MsEdge.EXE", "Browsers")]
    [InlineData("firefox-esr", "Browsers")]
    [InlineData("Weixin", "Communication")]
    [InlineData("code-insiders", "Development")]
    [InlineData("obs64.exe", "Media")]
    [InlineData("soffice.bin", "Productivity")]
    [InlineData("steamwebhelper", "Games")]
    [InlineData("gnome-shell", "System")]
    [InlineData("my-chrome-backup", "Other")]
    [InlineData("", "Other")]
    public void Classification_uses_exact_executable_aliases(string name, string expected) =>
        Assert.Equal(expected, AppCategories.Classify(name));

    [Fact]
    public void Groups_all_apps_before_ranking_and_counts_each_source_once()
    {
        var apps = AppCategories.ByApplication(
            [
                new("chrome", 4, 1, 3),
                new("Chrome", 2, 1, 4),
                new("firefox", 1, 1, 2),
                new("Code", 20, 1, 5),
                new("unknown", 80, 1, 1)
            ],
            [
                new("CHROME", "package", 0.5, 4, 1),
                new("chrome", "core", 0.25, 2, 1),
                new("firefox", "core", 0.5, 1, 1),
                new("code", "core", 1, 20, 1)
            ]);

        Assert.Equal(4, apps.Count);
        Assert.Equal("unknown", apps[0].Name);
        var chrome = apps.Single(app => app.Name == "chrome");
        Assert.Equal(6, chrome.CpuSeconds);
        Assert.Equal(2, chrome.Windows);
        Assert.Equal(4, chrome.MaxProcessCount);
        Assert.Equal(0.75, chrome.EstimatedWh);

        var categories = AppCategories.Summarize(apps);
        Assert.Equal(new[] { "Browsers", "Development", "Other" }, categories.Select(row => row.Name));
        var browsers = categories[0];
        Assert.Equal(new[] { "chrome", "firefox" }, browsers.Apps);
        Assert.Equal(7, browsers.CpuSeconds);
        Assert.Equal(1.25, browsers.EstimatedWh);
        Assert.Equal("core/package", browsers.Sources);
        Assert.False(browsers.Partial);
        Assert.Null(categories[2].EstimatedWh);
        Assert.Equal(2.25, categories.Sum(row => row.EstimatedWh));
        Assert.Equal(107, categories.Sum(row => row.CpuSeconds));
    }

    [Fact]
    public void Missing_windows_or_apps_mark_estimates_partial_without_extrapolation()
    {
        var categories = AppCategories.Summarize(
            [new("vlc", 6, 3, 1), new("teams", 2, 1, 1), new("slack", 2, 1, 1)],
            [new("vlc", "core", 0.5, 2, 1), new("teams", "core", 0.25, 2, 1)]);

        Assert.Equal(2, categories.Count);
        Assert.All(categories, row => Assert.True(row.Partial));
        Assert.Equal(0.5, categories[0].EstimatedWh);
        Assert.Equal(0.25, categories[1].EstimatedWh);
    }

    [Fact]
    public void Cpu_only_categories_keep_missing_energy_distinct_from_zero()
    {
        Assert.Empty(AppCategories.Summarize([], []));
        var categories = AppCategories.Summarize(
            [new("steam", 1, 1, 1), new("dwm", 5, 1, 1), new("other", 5, 1, 1)], []);

        Assert.Equal(new[] { "Other", "System", "Games" }, categories.Select(row => row.Name));
        Assert.All(categories, row =>
        {
            Assert.Null(row.EstimatedWh);
            Assert.Empty(row.Sources);
            Assert.False(row.Partial);
        });
    }
}
