using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Processes;
using WattLedger.Core.Reporting;
using WattLedger.Core.Time;

namespace WattLedger.Desktop;

internal sealed record DashboardSnapshot(DayReport Report, IReadOnlyList<PowerPoint> Samples, IReadOnlyList<AppResourceRow> Apps, IReadOnlyList<AppResourceRow> Categories, HistoryReport History)
{
    public StandbyAssessment? Assessment { get; init; }
    public string? WakeHint { get; init; }
}

/// <summary>One pre-formatted row of the desktop "apps today" panel. Energy text is empty
/// when no attribution exists (no powercap domains, or recording was off) — the UI renders
/// a placeholder, never a fabricated zero.</summary>
internal sealed record AppResourceRow(string Name, string Cpu, double? Wh, string Sources, bool Partial,
    IReadOnlyList<string>? Members = null, double? CpuShare = null)
{
    public string CpuLabel => CpuShare is { } share ? $"{Cpu} · {share:0.#%}" : Cpu;
    public string Energy => Wh is { } value
        ? AppText.Format("{0:0.00} Wh · {1}", value, Sources) + (Partial ? AppText.Get(" · partial") : "")
        : "";

    public string Label => Members is null ? Name :
        AppText.Format("{0} ({1})", AppText.Get(Name == "System" ? "System services" : Name), Members.Count);
    public string Details => Members is null ? Name : string.Join(", ", Members);
}

/// <summary>Used by one background refresh at a time; only reads new samples after the initial load.</summary>
internal sealed class DashboardDataLoader(WattLedgerService service)
{
    private readonly List<SampleRecord> _samples = [];
    private DateOnly? _date;
    private DateTimeOffset _lastRead;
    private int _invalidation;
    private int _loadedVersion;

    public void Invalidate() => Interlocked.Increment(ref _invalidation);

    public async Task<DashboardSnapshot> LoadAsync(DateTimeOffset now)
    {
        var snapshot = await Task.Run(() => Load(now)).ConfigureAwait(false);
        if (snapshot.Assessment is not { Session.IsSleepConfirmed: true } assessment) return snapshot;
        var hint = await WattLedger.Core.Native.WakeSourceReader.ReadAsync(assessment.Session).ConfigureAwait(false);
        return snapshot with { WakeHint = hint };
    }

    public DashboardSnapshot Load(DateTimeOffset now)
    {
        var date = LocalDay.DateOf(now);
        var version = Volatile.Read(ref _invalidation);
        if (_date != date || now < _lastRead || version != _loadedVersion)
        {
            _samples.Clear();
            _date = date;
        }

        var start = LocalDay.Start(date);
        // Re-read the last timestamp: SQLite stores milliseconds and multiple rows may share one.
        var from = _samples.Count == 0 ? start : _samples[^1].Timestamp;
        var incoming = service.GetSamples(from, now);
        var report = service.GetReport(date);
        if (_samples.Count > 0)
        {
            var tail = _samples.Count;
            while (tail > 0 && _samples[tail - 1].Timestamp >= from) tail--;
            _samples.RemoveRange(tail, _samples.Count - tail);
        }
        _samples.AddRange(incoming);
        _lastRead = now;
        _loadedVersion = version;

        // Precondition: sessions never overlap and the OrderBy(Start) makes gaps strictly ordered, so the single
        // cursor below is correct — the first gap ending after the previous sample is the only candidate.
        var gaps = report.Sessions.Where(s => s.Type is "SleepGap" or "ModernStandby")
            .OrderBy(s => s.Start).ToArray();
        var points = new PowerPoint[_samples.Count];
        var gapIndex = 0;
        for (var i = 0; i < _samples.Count; i++)
        {
            var sample = _samples[i];
            var breakBefore = false;
            if (i > 0)
            {
                var previous = _samples[i - 1].Timestamp;
                while (gapIndex < gaps.Length && gaps[gapIndex].End <= previous) gapIndex++;
                breakBefore = gapIndex < gaps.Length && gaps[gapIndex].Start < sample.Timestamp &&
                              gaps[gapIndex].End > previous;
            }
            points[i] = new PowerPoint(sample.Timestamp, sample.NetDischargeWatts, sample.BatteryPercent, breakBefore);
        }
        // SQLite queries include their upper bound. Keep the next midnight out of today.
        var end = LocalDay.End(date).AddTicks(-1);
        var usage = AppCategories.ByApplication(service.Database.GetAppCpuTotals(start, end),
            service.Database.GetAppEnergyTotals(start, end));
        var totalSeconds = usage.Sum(x => x.CpuSeconds);
        double? Share(double seconds) => totalSeconds > 0 ? Math.Clamp(seconds / totalSeconds, 0, 1) : null;
        var apps = usage.Select(app => new AppResourceRow(app.Name,
            ReportBuilder.FormatDuration(app.CpuSeconds), app.EstimatedWh, app.Sources, app.Partial,
            CpuShare: Share(app.CpuSeconds))).ToArray();
        var categories = AppCategories.Summarize(usage).Select(group => new AppResourceRow(group.Name,
            ReportBuilder.FormatDuration(group.CpuSeconds), group.EstimatedWh, group.Sources, group.Partial,
            group.Apps, Share(group.CpuSeconds))).ToArray();
        var history = service.GetHistory(now, StandbyAnalyzer.HistoryDays);
        return new DashboardSnapshot(report, points, apps, categories, history)
        {
            Assessment = StandbyAnalyzer.Analyze(history.SleepSessions)
        };
    }
}
