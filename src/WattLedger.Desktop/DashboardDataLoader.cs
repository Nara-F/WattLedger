using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Processes;
using WattLedger.Core.Reporting;
using WattLedger.Core.Time;

namespace WattLedger.Desktop;

internal sealed record DashboardSnapshot(DayReport Report, IReadOnlyList<PowerPoint> Samples, IReadOnlyList<AppResourceRow> Apps, IReadOnlyList<AppUsageTotal> Usage, HistoryReport History)
{
    public StandbyAssessment? Assessment { get; init; }
    public string? WakeHint { get; init; }
    public double? FullChargeWh { get; init; }
    public bool UsesBatteryAllocation { get; init; }

    public IReadOnlyList<AppResourceRow> Categories => CategoryRows(null);

    public IReadOnlyList<AppResourceRow> CategoryRows(AppTags? tags)
    {
        var total = Usage.Sum(app => app.CpuSeconds);
        return AppCategories.Summarize(Usage, tags is null ? null : tags.Category)
            .Select(group => new AppResourceRow(group.Name, ReportBuilder.FormatDuration(group.CpuSeconds),
                group.EstimatedWh, group.Sources, group.Partial, group.Apps,
                total > 0 ? Math.Clamp(group.CpuSeconds / total, 0, 1) : null, group.EstimatedWh / FullChargeWh))
            .ToArray();
    }

    public string EnergyNote => Apps.Count == 0 ? "" :
        !Apps.Any(row => row.Wh > 0) ? AppText.Get("No energy estimates yet. A readable energy counter or recorded discharge is needed.") :
        (UsesBatteryAllocation
            ? AppText.Get("Whole-device discharge, including the screen, is split by CPU time each minute.")
            : AppText.Get("Estimates use CPU or package counters and can include AC power.")) +
        " " + (FullChargeWh is { } wh
            ? AppText.Format("Battery equivalent uses {0:0.00} Wh per full charge.", wh)
            : AppText.Get("Full charge capacity unavailable."));
}

/// <summary>CPU share and full-charge equivalent have different denominators.
/// Missing estimates or capacity yield placeholders instead of fabricated zeroes.</summary>
internal sealed record AppResourceRow(string Name, string Cpu, double? Wh, string Sources, bool Partial,
    IReadOnlyList<string>? Members = null, double? CpuShare = null, double? BatteryFraction = null)
{
    public string CpuLabel => CpuShare is { } share ? $"{Cpu} · {share:0.#%}" : Cpu;
    public string BatteryLabel => BatteryFraction is not { } fraction ? "—" :
        fraction is > 0 and < .000001 ? "<0.0001%" :
        fraction is > 0 and < .0001 ? $"{fraction:0.00##%}" : $"{fraction:0.00%}";
    public static string FormatWh(double wh) => wh is > 0 and < .001 ? "<0.001 Wh" :
        wh is > 0 and < .01 ? $"{wh:0.000} Wh" : $"{wh:0.00} Wh";
    public string EnergyLabel => Wh is { } wh ? FormatWh(wh) : "—";
    public string Energy => Wh is { } value
        ? $"{FormatWh(value)} · {AppText.Get(Sources)}" + (Partial ? AppText.Get(" · partial") : "")
        : "";

    public string Label => Members is null ? Name :
        AppText.Format("{0} ({1})", AppTags.Label(Name), Members.Count);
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
        var cpu = service.Database.GetAppCpuTotals(start, end);
        var energy = service.Database.GetAppEnergyTotals(start, end);
        var allocate = energy.Count == 0 && cpu.Count > 0 && _samples.Any(IsOnBattery);
        if (allocate) energy = AllocateDischarge(start, end, points);
        var usage = AppCategories.ByApplication(cpu, energy);
        var capacity = _samples.LastOrDefault(s => s.FullChargeMwh > 0)?.FullChargeMwh / 1000d;
        var totalSeconds = usage.Sum(x => x.CpuSeconds);
        double? Share(double seconds) => totalSeconds > 0 ? Math.Clamp(seconds / totalSeconds, 0, 1) : null;
        var apps = usage.Select(app => new AppResourceRow(app.Name,
            ReportBuilder.FormatDuration(app.CpuSeconds), app.EstimatedWh, app.Sources, app.Partial,
            CpuShare: Share(app.CpuSeconds), BatteryFraction: app.EstimatedWh / capacity)).ToArray();
        var history = service.GetHistory(now, StandbyAnalyzer.HistoryDays);
        return new DashboardSnapshot(report, points, apps, usage, history)
        {
            FullChargeWh = capacity,
            UsesBatteryAllocation = allocate && energy.Count > 0,
            Assessment = StandbyAnalyzer.Analyze(history.SleepSessions)
        };
    }

    private static bool IsOnBattery(SampleRecord sample) =>
        sample.IsDischarging && !sample.IsAcOnline && !sample.IsCharging && sample.DischargeMw > 0;

    // Display-only fallback. Never mix whole-device Wh with counter estimates, or
    // allocate energy from a minute without any recorded application activity.
    private IReadOnlyList<AppEnergyTotal> AllocateDischarge(DateTimeOffset start, DateTimeOffset end, PowerPoint[] points)
    {
        var battery = points.Select((point, index) => IsOnBattery(_samples[index])
            ? point : point with { Watts = null }).ToArray();
        var totals = new Dictionary<string, (double Wh, double Cpu, int Windows)>(StringComparer.OrdinalIgnoreCase);
        var minute = new List<AppCpuSample>();
        void AllocateMinute()
        {
            var from = minute[0].Minute;
            var stats = ChartSeries.Summarize(battery, from, from.AddMinutes(1));
            var cpu = minute.Sum(row => row.CpuSeconds);
            if (stats.DischargeEnergyWh <= 0 || cpu <= 0) return;
            foreach (var row in minute)
            {
                var total = totals.GetValueOrDefault(row.AppName);
                totals[row.AppName] = (total.Wh + stats.DischargeEnergyWh * row.CpuSeconds / cpu,
                    total.Cpu + row.CpuSeconds, total.Windows + (stats.Coverage >= 1 ? row.Windows : 0));
            }
        }
        foreach (var row in service.Database.GetAppCpuSamples(start, end))
        {
            if (minute.Count > 0 && minute[0].Minute != row.Minute)
            {
                AllocateMinute();
                minute.Clear();
            }
            if (row.CpuSeconds > 0) minute.Add(row);
        }
        if (minute.Count > 0) AllocateMinute();
        return totals.Select(pair => new AppEnergyTotal(pair.Key, "Device share", pair.Value.Wh,
            pair.Value.Cpu, pair.Value.Windows)).ToArray();
    }
}
