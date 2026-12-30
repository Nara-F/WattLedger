using System.Diagnostics;
using WattLedger.Core.Models;
using WattLedger.Core.Native;
using WattLedger.Core.Processes;
using WattLedger.Core.Storage;

namespace WattLedger.Core.Engine;

/// <summary>Shares the service's writer lease and lifetime, but never takes its battery
/// sample lock. No process access or periodic wakeups until explicitly enabled.</summary>
internal sealed class AppRecordingLoop(
    LedgerDatabase database,
    Func<IReadOnlyList<EnergyDomainSnapshot>> readDomains,
    Action<string> reportError,
    IProcessResourceProvider? provider,
    TimeSpan? interval) : IDisposable
{
    private readonly object _gate = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private ProcessResourceRecorder? _recorder;
    private DateTimeOffset _lastRead;
    private CpuMeterReading? _pendingMeter;
    private CpuMeterReading? _previousMeter;
    private long _sequence;
    private bool _enabled;
    private bool _suspended;
    private bool _stopped;

    public void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            if (_stopped || _enabled == enabled) return;
            _enabled = enabled;
            ResetAndWake();
        }
    }

    public void SetSuspended(bool suspended)
    {
        lock (_gate)
        {
            if (_stopped) return;
            _suspended = suspended;
            // Resume may arrive without a corresponding suspend event.
            if (_enabled) ResetAndWake();
        }
    }

    private void ResetAndWake()
    {
        _pendingMeter = null;
        FlushAndReset();
        if (interval.HasValue && _wake.CurrentCount == 0) _wake.Release();
    }

    // Windows follows the PDH sampler's actual 5 s / 30 s cadence. Never block the
    // battery sampler on a process scan. A skipped reading breaks the sequence.
    public void OnMeterSample(RaplSnapshot meter, bool onAc)
    {
        if (interval.HasValue) return;
        var sequence = Interlocked.Increment(ref _sequence);
        if (!Monitor.TryEnter(_gate)) return;
        try
        {
            if (!_enabled || _suspended || _stopped) return;
            _pendingMeter = new CpuMeterReading(DateTimeOffset.UtcNow, Stopwatch.GetTimestamp(),
                sequence, onAc, meter.Available ? meter.CpuWatts : null);
            if (_wake.CurrentCount == 0) _wake.Release();
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var delay = Timeout.InfiniteTimeSpan;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await _wake.WaitAsync(delay, cancellationToken).ConfigureAwait(false);
                lock (_gate)
                {
                    if (_stopped || cancellationToken.IsCancellationRequested) break;
                    if (!_enabled || _suspended)
                    {
                        delay = Timeout.InfiniteTimeSpan;
                        continue;
                    }

                    delay = interval ?? Timeout.InfiniteTimeSpan;
                    try
                    {
                        var now = DateTimeOffset.UtcNow;
                        double? windowsCpuWh = null;
                        if (interval is null)
                        {
                            if (_pendingMeter is not { } current) continue;
                            _pendingMeter = null;
                            if (!current.IsFresh(now))
                            {
                                FlushAndReset();
                                continue;
                            }
                            if (_previousMeter is { } previous)
                            {
                                if (!current.Follows(previous)) FlushAndReset();
                                else windowsCpuWh = current.Integrate(previous);
                            }
                            _previousMeter = current;
                        }
                        else if (_recorder is not null && (now < _lastRead || now - _lastRead > TimeSpan.FromSeconds(30)))
                        {
                            FlushAndReset();
                        }
                        _lastRead = now;
                        _recorder ??= new ProcessResourceRecorder(
                            database, provider ?? ProcessResourceProvider.Create(),
                            readEnergyDomains: interval.HasValue ? readDomains : null);
                        _recorder.CollectWindow(windowsCpuWh);
                    }
                    catch (Exception ex)
                    {
                        FlushAndReset();
                        reportError($"App sampling failed: {ex.Message}");
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The service is stopping.
        }
        finally
        {
            lock (_gate)
            {
                _stopped = true;
                FlushAndReset();
            }
        }
    }

    private void FlushAndReset()
    {
        var recorder = _recorder;
        _recorder = null;
        _previousMeter = null;
        try
        {
            recorder?.Flush();
        }
        catch (Exception ex)
        {
            reportError($"App recording flush failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            _wake.Dispose();
        }
    }
}

internal readonly record struct CpuMeterReading(
    DateTimeOffset Timestamp, long Ticks, long Sequence, bool OnAc, double? Watts)
{
    public bool IsFresh(DateTimeOffset now) =>
        (now - Timestamp).TotalSeconds is >= 0 and <= 2;

    public bool Follows(CpuMeterReading previous)
    {
        var elapsed = Stopwatch.GetElapsedTime(previous.Ticks, Ticks).TotalSeconds;
        var wall = (Timestamp - previous.Timestamp).TotalSeconds;
        // Allow scheduling jitter, but never bridge a missed period or wall-clock jump.
        return Sequence == previous.Sequence + 1 && wall > 0 && elapsed > 0 &&
               elapsed <= (previous.OnAc ? 35 : 8) && Math.Abs(wall - elapsed) < 1;
    }

    public double? Integrate(CpuMeterReading previous)
    {
        if (Watts is not > 0 || previous.Watts is not > 0) return null;
        var hours = Stopwatch.GetElapsedTime(previous.Ticks, Ticks).TotalHours;
        var wh = (previous.Watts.Value + Watts.Value) * 0.5 * hours;
        return double.IsFinite(wh) ? wh : null;
    }
}
