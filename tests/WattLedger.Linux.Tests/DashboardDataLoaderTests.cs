using WattLedger.Desktop;
using WattLedger.Core.Processes;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Linux;

namespace WattLedger.Linux.Tests;

public sealed class DashboardDataLoaderTests
{
    [Fact]
    public void Incremental_reads_keep_equal_timestamp_rows_and_mark_confirmed_short_sleep_gaps()
    {
        using var fixture = new Fixture();
        var start = new DateTimeOffset(DateTime.Today).AddHours(1);
        var loader = new DashboardDataLoader(fixture.Service);
        fixture.Add(start, 5000);
        var initial = loader.Load(start);
        Assert.Single(initial.Samples);
        fixture.Add(start, 7000);
        fixture.Add(start.AddSeconds(10), 9000);
        fixture.Service.Database.UpsertSession(new SessionRecord
        {
            Start = start,
            End = start.AddSeconds(10),
            Type = "SleepGap",
            Note = "Suspend/resume event confirmed"
        });

        var snapshot = loader.Load(start.AddSeconds(15));

        Assert.Equal(3, snapshot.Samples.Count);
        Assert.False(snapshot.Samples[1].BreakBefore);
        Assert.True(snapshot.Samples[2].BreakBefore);
        Assert.Equal(3, loader.Load(start.AddSeconds(20)).Samples.Count);
        Assert.Single(initial.Samples); // Background cache updates do not mutate published data.
    }

    [Fact]
    public void Midnight_and_backward_clock_changes_reload_the_correct_day()
    {
        using var fixture = new Fixture();
        var today = new DateTimeOffset(DateTime.Today);
        var yesterday = today.AddDays(-1).AddHours(23);
        var loader = new DashboardDataLoader(fixture.Service);
        fixture.Add(yesterday, 5000);
        fixture.Add(today.AddSeconds(5), 7000);
        fixture.Add(today.AddSeconds(15), 9000);

        Assert.Equal(5, Assert.Single(loader.Load(yesterday.AddSeconds(5)).Samples).Watts);
        Assert.Equal(2, loader.Load(today.AddSeconds(20)).Samples.Count);
        Assert.Equal(7, Assert.Single(loader.Load(today.AddSeconds(10)).Samples).Watts);
    }

    [Fact]
    public void Invalidation_includes_out_of_order_samples_after_clock_recovers()
    {
        using var fixture = new Fixture();
        var start = new DateTimeOffset(DateTime.Today).AddHours(1);
        var loader = new DashboardDataLoader(fixture.Service);
        fixture.Add(start, 5000);
        Assert.Single(loader.Load(start.AddSeconds(1)).Samples);
        fixture.Add(start.AddSeconds(-5), 7000);
        loader.Invalidate();

        var snapshot = loader.Load(start.AddSeconds(20));

        Assert.Equal(2, snapshot.Samples.Count);
        Assert.Equal(7, snapshot.Samples[0].Watts);
    }

    [Fact]
    public void Load_includes_top_app_rows_with_energy_text_when_available()
    {
        using var fixture = new Fixture();
        var start = new DateTimeOffset(DateTime.Today).AddHours(1);
        fixture.Service.Database.InsertAppCpuSamples(
        [
            new AppCpuSample(start, "worker", 60, 2, 3),
            new AppCpuSample(start, "browser", 30, 1, 2)
        ]);
        fixture.Service.Database.InsertAppEnergySamples(
        [
            new AppEnergySample(start, "worker", 1.5, 60, "core (powercap)", AppEnergyAttribution.ModelVersion, 2)
        ]);
        var loader = new DashboardDataLoader(fixture.Service);

        var snapshot = loader.Load(start);

        Assert.Equal(2, snapshot.Apps.Count);
        Assert.Equal("worker", snapshot.Apps[0].Name); // ordered by recorded CPU time
        Assert.Equal("1m 0s", snapshot.Apps[0].Cpu);
        Assert.Contains("1.50 Wh", snapshot.Apps[0].Energy);
        // Without attribution the row renders a placeholder, never a fabricated zero.
        Assert.Equal("", snapshot.Apps[1].Energy);
    }

    [Fact]
    public void Categories_cover_apps_beyond_top_eight_without_counting_tomorrow()
    {
        using var fixture = new Fixture();
        var day = DateOnly.FromDateTime(DateTime.Today);
        var start = WattLedger.Core.Time.LocalDay.Start(day);
        var next = WattLedger.Core.Time.LocalDay.End(day);
        fixture.Service.Database.InsertAppCpuSamples(
        [
            .. Enumerable.Range(1, 8).Select(i => new AppCpuSample(start, $"worker{i}", 60, 1, 1)),
            new AppCpuSample(start, "firefox", 10, 1, 1),
            new AppCpuSample(start, "chrome", 5, 1, 1),
            new AppCpuSample(next, "chrome", 60, 1, 1)
        ]);
        fixture.Service.Database.InsertAppEnergySamples(
        [
            new AppEnergySample(start, "chrome", 1.5, 5, "core", AppEnergyAttribution.ModelVersion, 1)
        ]);

        var snapshot = new DashboardDataLoader(fixture.Service).Load(start);
        Assert.Equal(10, snapshot.Apps.Count);
        Assert.Equal(1d, snapshot.Apps.Sum(x => x.CpuShare!.Value), 8);
        Assert.Equal(1d, snapshot.Categories.Sum(x => x.CpuShare!.Value), 8);
        var browsers = snapshot.Categories.First();
        Assert.Equal("Browsers", browsers.Name);
        Assert.Equal("firefox, chrome", browsers.Details);
        Assert.Equal(1.5, browsers.Wh);
        Assert.Equal("0m 15s", browsers.Cpu);
        Assert.Equal(15d / 495, browsers.CpuShare);
        Assert.True(browsers.Partial);
        Assert.Null(snapshot.Categories.Last().Wh);
    }

    [Fact]
    public void Missing_counters_use_only_concurrent_discharge_and_keep_the_ledger_unchanged()
    {
        using var fixture = new Fixture();
        var db = fixture.Service.Database;
        var start = new DateTimeOffset(DateTime.Today).AddHours(1);
        db.InsertAppCpuSamples(
        [
            new(start, "chrome", 30, 2, 6),
            new(start, "firefox", 10, 1, 5),
            new(start.AddMinutes(1), "firefox", 15, 1, 3),
            new(start.AddMinutes(2), "plugged", 30, 1, 6),
            new(start.AddMinutes(3), "sleep", 10, 1, 1)
        ]);
        var sample = new SampleRecord
        {
            Timestamp = start,
            FullChargeMwh = 50000,
            DesignMwh = 60000,
            PowerState = "Battery",
            IsDischarging = true,
            DischargeMw = 12000
        };
        db.InsertSample(sample);
        db.InsertSample(sample with { Timestamp = start.AddMinutes(1), FullChargeMwh = null });
        db.InsertSample(sample with { Timestamp = start.AddMinutes(1.5), DischargeMw = 6000, FullChargeMwh = 0 });
        db.InsertSample(sample with { Timestamp = start.AddMinutes(2), IsAcOnline = true });
        db.InsertSample(sample with { Timestamp = start.AddMinutes(3) });
        db.InsertSample(sample with { Timestamp = start.AddMinutes(4), FullChargeMwh = null });
        db.UpsertSession(new SessionRecord { Start = start.AddMinutes(3), End = start.AddMinutes(4), Type = "SleepGap" });
        var result = new DashboardDataLoader(fixture.Service).Load(start.AddMinutes(4));
        Assert.True(result.UsesBatteryAllocation);
        var chrome = result.Apps.Single(row => row.Name == "chrome");
        Assert.Equal(.15, chrome.Wh!.Value, 8);
        Assert.Equal(.003, chrome.BatteryFraction!.Value, 8);
        Assert.False(chrome.Partial);
        var firefox = result.Apps.Single(row => row.Name == "firefox");
        Assert.Equal(.125, firefox.Wh!.Value, 8);
        Assert.True(firefox.Partial);
        Assert.Equal(.0055, result.Categories.Single(row => row.Name == "Browsers").BatteryFraction!.Value, 8);
        Assert.Null(result.Apps.Single(row => row.Name == "sleep").Wh);
        Assert.Null(result.Apps.Single(row => row.Name == "plugged").Wh);
        Assert.Empty(db.GetAppEnergyTotals(start, start.AddMinutes(5)));
    }

    [Fact]
    public void Counter_estimates_take_priority_and_pie_uses_all_energy_even_without_battery_capacity()
    {
        using var fixture = new Fixture();
        var start = new DateTimeOffset(DateTime.Today).AddHours(1);
        fixture.Add(start, 5000);
        fixture.Add(start.AddSeconds(30), 5000);
        var db = fixture.Service.Database;
        db.InsertAppCpuSamples(Enumerable.Range(0, 9).Select(i => new AppCpuSample(start, $"app{i}", 10, 1, 1)).ToArray());
        db.InsertAppEnergySamples(Enumerable.Range(1, 8).Select(i =>
            new AppEnergySample(start, $"app{i}", i, 10, "core", AppEnergyAttribution.ModelVersion, 1)).ToArray());
        var snapshot = new DashboardDataLoader(fixture.Service).Load(start.AddMinutes(1));
        Assert.False(snapshot.UsesBatteryAllocation);
        Assert.Null(snapshot.Apps.Single(a => a.Name == "app0").Wh);
        Assert.All(snapshot.Apps, app => Assert.Equal("—", app.BatteryLabel));
        var breakdown = AppEnergyChart.Build(snapshot.Apps);
        var pie = breakdown.Slices;
        Assert.Equal(6, pie.Count);
        Assert.Equal("app8", pie[0].Label);
        Assert.Equal(6, pie[^1].Wh);
        Assert.Equal(36, pie.Sum(s => s.Wh));
        Assert.Equal(1, pie.Sum(s => s.Share), 9);
        Assert.Equal(1, Assert.Single(AppEnergyChart.Build(snapshot.Categories).Slices).Share);
        Assert.Empty(AppEnergyChart.Build([snapshot.Apps[0] with { Wh = 0 }]).Slices);
        Assert.Equal(9, breakdown.Rows.Count);
        Assert.Equal("app8", breakdown.Rows[0].Name);
        Assert.Equal(pie[0].Color, breakdown.Rows[0].Color);
        Assert.All(breakdown.Rows.Skip(5).Take(3), row => Assert.Equal(pie[^1].Color, row.Color));
        Assert.Equal($"{6d / 36:0.0%}", pie[^1].Percentage);
        Assert.Equal(5, AppEnergyChart.HitTest(pie, 45, 17));
        Assert.Equal(-1, AppEnergyChart.HitTest(pie, 72, 72));
        Assert.Equal(-1, AppEnergyChart.HitTest(pie, 0, 0));
        Assert.Equal("Transparent", breakdown.Rows[8].Color);
        Assert.Equal("—", breakdown.Rows[8].Energy);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"wattledger-dashboard-{Guid.NewGuid():N}");
        public WattLedgerService Service { get; }

        public Fixture()
        {
            Service = new WattLedgerService(Path.Combine(_root, "ledger.sqlite"));
            Service.Database.Initialize();
        }

        public void Add(DateTimeOffset timestamp, long milliwatts) => Service.Database.InsertSample(new SampleRecord
        {
            Timestamp = timestamp,
            PowerState = "Battery",
            IsDischarging = true,
            DischargeMw = milliwatts,
            BatteryPercent = 80
        });

        public void Dispose()
        {
            Service.Dispose();
            // Pooled SQLite connections keep the file open on Windows; drop them before deleting.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(_root, recursive: true);
        }
    }
}
