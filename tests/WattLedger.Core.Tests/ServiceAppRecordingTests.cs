using System.Diagnostics;
using WattLedger.Core.Engine;
using WattLedger.Core.Processes;

namespace WattLedger.Core.Tests;

public sealed class ServiceAppRecordingTests
{
    [Fact]
    public void Meter_integrates_only_adjacent_cpu_readings_on_the_actual_cadence()
    {
        var first = new CpuMeterReading(DateTimeOffset.UtcNow, 0, 1, false, 4);
        var next = new CpuMeterReading(first.Timestamp.AddSeconds(5), 5 * Stopwatch.Frequency, 2, false, 8);
        Assert.True(next.Follows(first));
        Assert.Equal(6 * 5 / 3600.0, next.Integrate(first)!.Value, 10);
        Assert.False(next.IsFresh(next.Timestamp.AddSeconds(3)));
        Assert.False(next.IsFresh(first.Timestamp));
        Assert.False(next.Follows(first with { Sequence = 0 }));
        Assert.False(next.Follows(first with { Timestamp = next.Timestamp }));
        Assert.False(next.Follows(first with { Timestamp = first.Timestamp.AddSeconds(-2) }));
        Assert.Null(next.Integrate(first with { Watts = null }));
        Assert.Null(next.Integrate(first with { Watts = double.NaN }));
        Assert.Null(next.Integrate(first with { Watts = -1 }));

        var afterAc = next with { Ticks = 30 * Stopwatch.Frequency, Timestamp = first.Timestamp.AddSeconds(30) };
        Assert.False(afterAc.Follows(first));
        Assert.True(afterAc.Follows(first with { OnAc = true }));
        Assert.Equal(6 * 30 / 3600.0, afterAc.Integrate(first with { OnAc = true })!.Value, 10);
    }

    [Fact]
    public void Windows_cpu_energy_is_shared_once_and_missing_intervals_stay_cpu_only()
    {
        var split = AppEnergyAttribution.AttributeWindowsCpu(
            [new("Code", 3, 1), new("firefox", 1, 1)], 1);
        Assert.NotNull(split);
        Assert.Equal(0.75, split.Estimates[0].EstimatedWh);
        Assert.Equal(0.25, split.Estimates[1].EstimatedWh);
        Assert.Null(AppEnergyAttribution.AttributeWindowsCpu([new("idle", 0, 1)], 1));

        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var provider = new TestProcesses();
        var recorder = new ProcessResourceRecorder(fixture.Database, provider);
        recorder.CollectWindow(null);
        provider.Seconds = 13;
        recorder.CollectWindow(0.25);
        provider.Seconds = 16;
        recorder.CollectWindow(null);
        recorder.Flush();
        var cpu = fixture.Database.GetAppCpuTotals(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        var energy = fixture.Database.GetAppEnergyTotals(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        Assert.Equal("CPU (Windows Energy Meter)", Assert.Single(energy).EnergySource);
        var app = Assert.Single(AppCategories.ByApplication(cpu, energy));
        Assert.Equal(6, app.CpuSeconds);
        Assert.Equal(0.25, app.EstimatedWh);
        Assert.True(app.Partial);
    }

    [Fact]
    public async Task Default_is_off_and_disabling_flushes_cpu_only_rows_without_crossing_disabled_time()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var provider = new TestProcesses();
        using var service = Create(fixture, provider);
        var firstSample = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.SampleRecorded += (_, _) => firstSample.TrySetResult();
        await service.StartAsync();
        await firstSample.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(0, provider.Reads);

        service.SetAppRecording(true);
        await provider.ObserveAsync(10);
        await provider.ObserveAsync(12);
        service.SetAppRecording(false);
        Assert.Equal(2, CpuSeconds(service));

        provider.Seconds = 500;
        service.SetAppRecording(true);
        await provider.ObserveAsync(500);
        await provider.ObserveAsync(503);
        await service.StopAsync();
        Assert.Equal(5, CpuSeconds(service));
        Assert.Empty(service.Database.GetAppEnergyTotals(DateTimeOffset.MinValue, DateTimeOffset.MaxValue));
    }

    [Fact]
    public async Task Suspend_flushes_and_resume_rebaselines_even_without_a_suspend_notification()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var provider = new TestProcesses();
        using var service = Create(fixture, provider);
        service.SetAppRecording(true);
        await service.StartAsync();
        await provider.ObserveAsync(10);
        await provider.ObserveAsync(11);
        service.NotifySuspend();
        Assert.Equal(1, CpuSeconds(service));

        provider.Seconds = 100;
        service.NotifyResume();
        await provider.ObserveAsync(100);
        await provider.ObserveAsync(102);
        service.NotifyResume(confirmedByEvent: false);
        Assert.Equal(3, CpuSeconds(service));
        await provider.ObserveAsync(102);
        await provider.ObserveAsync(105);
        await service.StopAsync();
        Assert.Equal(6, CpuSeconds(service));
    }

    [Fact]
    public async Task Process_failure_reports_an_error_and_preserves_battery_sampling()
    {
        using var fixture = new LedgerDatabaseTests.DatabaseFixture();
        var provider = new TestProcesses { FailFirstRead = true };
        using var service = Create(fixture, provider);
        var error = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Error += (_, message) => error.TrySetResult(message);
        service.SetAppRecording(true);
        await service.StartAsync();
        Assert.Contains("process reader unavailable", await error.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        await provider.ObserveAsync(10);
        await provider.ObserveAsync(12);
        service.SampleOnce();
        await service.StopAsync();
        Assert.True(service.Database.GetSampleCount() > 0);
        Assert.Equal(2, CpuSeconds(service));
    }

    private static WattLedgerService Create(LedgerDatabaseTests.DatabaseFixture fixture, TestProcesses provider) =>
        new(fixture.Database.DatabasePath, new ServiceIntegrationTests.FakeSensorProvider(),
            provider, TimeSpan.FromMilliseconds(20));

    private static double CpuSeconds(WattLedgerService service) =>
        Assert.Single(service.Database.GetAppCpuTotals(DateTimeOffset.MinValue, DateTimeOffset.MaxValue)).CpuSeconds;

    private sealed class TestProcesses : IProcessResourceProvider
    {
        private int _reads;
        private double _seconds = 10;
        public bool FailFirstRead { get; init; }
        public int Reads => Volatile.Read(ref _reads);
        public double Seconds { set => Volatile.Write(ref _seconds, value); }

        public IReadOnlyList<ProcessCpuSnapshot> ReadCpuSnapshots()
        {
            var seconds = Volatile.Read(ref _seconds);
            if (Interlocked.Increment(ref _reads) == 1 && FailFirstRead)
            {
                throw new IOException("process reader unavailable");
            }

            return [new ProcessCpuSnapshot(1, 1, "Code", seconds, DateTimeOffset.Now)];
        }

        public async Task ObserveAsync(double seconds)
        {
            Seconds = seconds;
            // A read may already be in flight when the simulated counter changes.
            var target = Reads + 2;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (Reads < target)
            {
                await Task.Delay(10, timeout.Token);
            }
        }
    }
}
