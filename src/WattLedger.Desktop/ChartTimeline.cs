namespace WattLedger.Desktop;

// Project wall time to display time once per sample set. Using the same projection
// for the full day and each viewport keeps the pointer anchored during pan/zoom.
internal sealed class ChartTimeline
{
    private sealed record Fold(ChartTimeRange Actual, ChartTimeRange Display);
    private readonly List<Fold> _folds = [];

    public ChartTimeline(IReadOnlyList<PowerPoint> samples, TimeSpan? maximumGap = null)
    {
        var gaps = new List<ChartTimeRange>();
        PowerPoint? previous = null;
        foreach (var sample in samples)
        {
            if (sample.Watts is null && sample.BatteryPercent is null) continue;
            if (previous is not null)
            {
                var elapsed = sample.Timestamp - previous.Timestamp;
                if (elapsed >= TimeSpan.FromMinutes(5) && elapsed > (maximumGap ?? ChartSeries.MaximumGap))
                    gaps.Add(new(previous.Timestamp, sample.Timestamp));
            }
            previous = sample;
        }
        if (gaps.Count == 0) return;
        var active = (samples[^1].Timestamp - samples[0].Timestamp).TotalSeconds - gaps.Sum(g => g.Seconds);
        if (active < 60) return; // No meaningful continuous data to expand.
        var budget = active * Math.Min(.1, .35 / gaps.Count);
        var removed = TimeSpan.Zero;
        foreach (var gap in gaps)
        {
            var start = gap.Start - removed;
            var end = start.AddSeconds(Math.Min(budget, gap.Seconds * .25));
            _folds.Add(new(gap, new(start, end)));
            removed = gap.End - end;
        }
    }

    public DateTimeOffset Project(DateTimeOffset time) => Map(time, false);
    public DateTimeOffset Unproject(DateTimeOffset time) => Map(time, true);
    public ChartTimeRange Project(ChartTimeRange range) => new(Project(range.Start), Project(range.End));
    public ChartTimeRange Unproject(ChartTimeRange range) => new(Unproject(range.Start), Unproject(range.End));

    private DateTimeOffset Map(DateTimeOffset time, bool inverse)
    {
        var low = 0;
        var high = _folds.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            var fold = _folds[mid];
            if ((inverse ? fold.Display : fold.Actual).Start <= time) low = mid + 1;
            else high = mid;
        }
        if (low == 0) return time;
        var item = _folds[low - 1];
        var (from, to) = inverse ? (item.Display, item.Actual) : (item.Actual, item.Display);
        if (time >= from.End) return time + (to.End - from.End);
        return to.Start.AddTicks((long)Math.Round((time - from.Start).Ticks * (to.Seconds / from.Seconds)));
    }

    public IEnumerable<ChartTimeRange> VisibleGaps(ChartTimeRange range) =>
        _folds.Select(f => f.Actual).Where(g => g.Start < range.End && g.End > range.Start &&
            (g.Start > range.Start || g.End < range.End));
}

internal sealed record ChartGap(ChartTimeRange Range, double Left, double Right)
{
    public double Center => (Left + Right) / 2;
    public string Description => $"{AppText.Get("Gap")}  ·  {Range.Start.ToLocalTime():HH:mm:ss} – {Range.End.ToLocalTime():HH:mm:ss}  ·  {Duration}";

    public string Duration
    {
        get
        {
            var time = TimeSpan.FromSeconds(Range.Seconds);
            if (time.TotalHours >= 1) return time.Minutes == 0 ? $"{(int)time.TotalHours}h" : $"{(int)time.TotalHours}h {time.Minutes}m";
            return time.Seconds == 0 ? $"{time.Minutes}m" : $"{time.Minutes}m {time.Seconds}s";
        }
    }
}
