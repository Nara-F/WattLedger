namespace WattLedger.Desktop;

internal readonly record struct ChartCoordinate(double X, double Y);

internal sealed record PowerChartPoint(DateTimeOffset Timestamp, double Watts, int? BatteryPercent, ChartCoordinate Position);

internal sealed record PowerChartRun(bool IsCharging, IReadOnlyList<PowerChartPoint> Points,
    IReadOnlyList<PowerChartPoint>? Trend = null);

internal readonly record struct ChartSelectionBand(double Left, double Right, double? StartEdge, double? EndEdge);

internal sealed record PowerChartTimeTick(DateTimeOffset Timestamp, double X, string Label);

internal sealed record PowerChartLayout(
    DateTimeOffset TimeStart,
    DateTimeOffset TimeEnd,
    DateTimeOffset? ActualStart,
    DateTimeOffset? ActualEnd,
    double PlotLeft,
    double PlotRight,
    double PlotTop,
    double PlotBottom,
    double ZeroY,
    double PowerMinimum,
    double PowerMaximum,
    IReadOnlyList<PowerChartRun> PowerRuns,
    IReadOnlyList<IReadOnlyList<PowerChartPoint>> BatteryRuns,
    IReadOnlyList<PowerChartTimeTick> TimeTicks,
    ChartTimeline Timeline,
    ChartTimeRange DisplayRange,
    IReadOnlyList<ChartGap> Gaps)
{
    // In a mixed charge/discharge view both scales share a tick at zero watts.
    public int Divisions => PowerMinimum < 0 && PowerMaximum > 0 ? 4 : 5;

    public double XAt(DateTimeOffset time) => PlotLeft +
        (Timeline.Project(time) - DisplayRange.Start).TotalSeconds / DisplayRange.Seconds * (PlotRight - PlotLeft);

    public ChartSelectionBand? SelectionBand(ChartSelectionStatistics? selection)
    {
        if (selection is null || selection.End < TimeStart || selection.Start > TimeEnd) return null;
        var left = Math.Max(PlotLeft, XAt(selection.Start));
        var right = Math.Min(PlotRight, XAt(selection.End));
        // Keep the highlight faithful to the timestamps. Only the strokes move inward at the clip.
        double Edge(double x) => Math.Clamp(x, PlotLeft + .5, PlotRight - .5);
        var startVisible = selection.Start >= TimeStart;
        var endVisible = selection.End <= TimeEnd;
        if (startVisible && endVisible && right - left < 3)
            return new(left, right, Edge((left + right) / 2), null);
        return new(left, right, startVisible ? Edge(left) : null, endVisible ? Edge(right) : null);
    }

    public IEnumerable<(ChartGap Gap, double X)> GapLabels()
    {
        var last = PlotLeft - 56;
        foreach (var gap in Gaps)
        {
            if (gap.Center - last < 56 || gap.Center < PlotLeft + 24 || gap.Center > PlotRight - 24) continue;
            last = gap.Center;
            yield return (gap, gap.Center);
        }
    }

    public double HoverTextX(DateTimeOffset time, double width)
    {
        var x = XAt(time);
        var preferred = x + 14 + width <= PlotRight ? x + 14 : x - width - 14;
        return Math.Clamp(preferred, PlotLeft + 6, Math.Max(PlotLeft + 6, PlotRight - width - 6));
    }

    public ChartGap? GapAt(double x) => Gaps.FirstOrDefault(g => x > g.Left + 1 && x < g.Right - 1);

    public PowerPoint? Inspect(IReadOnlyList<PowerPoint> samples, double x, bool dragging = false)
    {
        var range = new ChartTimeRange(TimeStart, TimeEnd);
        var fraction = Math.Clamp((x - PlotLeft) / (PlotRight - PlotLeft), 0, 1);
        var time = Timeline.Unproject(DisplayRange.Start.AddSeconds(fraction * DisplayRange.Seconds));
        if (GapAt(x) is { } gap)
        {
            if (!dragging) return null;
            // A gap can contain empty records. Only its measured boundaries can be selected.
            time = x < gap.Center ? gap.Range.Start : gap.Range.End;
            if (time < TimeStart) time = gap.Range.End;
            if (time > TimeEnd) time = gap.Range.Start;
        }
        var nearest = ChartSeries.Nearest(samples, time, range);
        if (dragging || nearest is null || Math.Abs(XAt(nearest.Timestamp) - x) <= 8) return nearest;
        // Within a continuous segment snap to a sample, but do not jump across blank hours.
        var next = ChartSeries.LowerBound(samples, time);
        return next > 0 && next < samples.Count && !samples[next].BreakBefore &&
            samples[next].Timestamp - samples[next - 1].Timestamp <= ChartSeries.MaximumGap ? nearest : null;
    }

    private static readonly double[] TimeStepsSeconds =
    [
        1, 2, 5, 10, 15, 30,
        60, 120, 300, 600, 900, 1800,
        3600, 7200, 10800, 21600, 43200, 86400
    ];

    public static PowerChartLayout Calculate(
        IReadOnlyList<PowerPoint> samples,
        double width,
        double height,
        TimeSpan? maximumGap = null,
        ChartTimeRange? viewport = null) =>
        CalculatePrepared(ChartSeries.Normalize(samples), width, height, maximumGap, viewport);

    public static PowerChartLayout CalculatePrepared(
        IReadOnlyList<PowerPoint> samples, double width, double height,
        TimeSpan? maximumGap = null, ChartTimeRange? viewport = null, ChartTimeline? timeline = null)
    {
        const double left = 48;
        const double right = 48;
        const double top = 16;
        const double bottom = 38;

        var plotLeft = left;
        var plotRight = Math.Max(left + 1, width - right);
        var plotTop = top;
        var plotBottom = Math.Max(top + 1, height - bottom);
        var extent = ChartSeries.Extent(samples);
        var range = viewport is { Seconds: > 0 } requested ? requested : extent;
        var gapLimit = maximumGap ?? ChartSeries.MaximumGap;
        var ordered = ClipToRange(samples, range, gapLimit);

        var measuredPower = ordered.Where(sample => sample.Watts.HasValue)
            .Select(sample => sample.Watts!.Value).ToArray();
        var measuredMinimum = measuredPower.Length == 0 ? 0 : measuredPower.Min();
        var measuredMaximum = measuredPower.Length == 0 ? 0 : measuredPower.Max();
        var powerExtent = Math.Max(5, Math.Ceiling(Math.Max(Math.Abs(measuredMinimum), Math.Abs(measuredMaximum)) * 1.15 / 5) * 5);
        if (measuredMinimum < 0 && measuredMaximum > 0 && powerExtent > 5)
            powerExtent = Math.Ceiling(powerExtent / 10) * 10;
        var powerMinimum = measuredMinimum >= 0 ? 0 : -powerExtent;
        var powerMaximum = measuredMaximum <= 0 ? 0 : powerExtent;
        if (powerMinimum == powerMaximum) powerMaximum = 5;

        var first = ordered.Length == 0 ? range.Start : ordered[0].Timestamp;
        var last = ordered.Length == 0 ? range.End : ordered[^1].Timestamp;
        var timeStart = range.Start;
        var timeEnd = range.End;
        timeline ??= new ChartTimeline(samples, gapLimit);
        var display = timeline.Project(range);
        var plotWidth = plotRight - plotLeft;
        double X(DateTimeOffset time) => plotLeft + (timeline.Project(time) - display.Start).TotalSeconds / display.Seconds * plotWidth;
        var gaps = timeline.VisibleGaps(range)
            .Select(g => new ChartGap(g, Math.Max(plotLeft, X(g.Start)), Math.Min(plotRight, X(g.End)))).ToArray();
        var plotHeight = plotBottom - plotTop;
        var powerRange = powerMaximum - powerMinimum;
        var zeroY = plotBottom - (0 - powerMinimum) / powerRange * plotHeight;
        var points = ordered.Select(sample => new PowerChartPoint(
            sample.Timestamp,
            sample.Watts ?? 0,
            sample.BatteryPercent,
            new ChartCoordinate(
                X(sample.Timestamp),
                plotBottom - ((sample.Watts ?? 0) - powerMinimum) / powerRange * plotHeight))).ToArray();

        var powerRuns = BuildRuns(ordered, points, gapLimit, zeroY)
            .Select(PreparePowerRun).ToArray();
        var batteryRuns = BuildBatteryRuns(ordered, points, gapLimit, plotBottom, plotHeight)
            .Select(ReduceToPixels).ToArray();
        var ticks = BuildTimeTicks(timeStart, timeEnd, first, last, ordered.Length > 0, X, display.Seconds, gaps);

        return new PowerChartLayout(timeStart, timeEnd, ordered.Length == 0 ? null : first,
            ordered.Length == 0 ? null : last, plotLeft, plotRight, plotTop, plotBottom,
            zeroY, powerMinimum, powerMaximum, powerRuns, batteryRuns, ticks, timeline, display, gaps);
    }

    private static PowerPoint[] ClipToRange(IReadOnlyList<PowerPoint> samples, ChartTimeRange range, TimeSpan maximumGap)
    {
        var first = ChartSeries.LowerBound(samples, range.Start);
        var last = ChartSeries.LowerBound(samples, range.End);
        var result = new List<PowerPoint>();
        PowerPoint? Boundary(DateTimeOffset time, int index)
        {
            if (index == 0 || index == samples.Count || samples[index].Timestamp == time) return null;
            var a = samples[index - 1];
            var b = samples[index];
            if (b.BreakBefore || b.Timestamp - a.Timestamp > maximumGap) return null;
            var ratio = (time - a.Timestamp).TotalSeconds / (b.Timestamp - a.Timestamp).TotalSeconds;
            return new PowerPoint(time,
                a.Watts is { } aw && b.Watts is { } bw ? aw + (bw - aw) * ratio : null,
                a.BatteryPercent is { } ap && b.BatteryPercent is { } bp ? (int)Math.Round(ap + (bp - ap) * ratio) : null);
        }
        if (Boundary(range.Start, first) is { } left) result.Add(left);
        for (var i = first; i < samples.Count && samples[i].Timestamp <= range.End; i++) result.Add(samples[i]);
        if (Boundary(range.End, last) is { } right) result.Add(right);
        return result.ToArray();
    }

    private static PowerChartRun PreparePowerRun(PowerChartRun run)
    {
        var points = run.Points;
        var width = points[^1].Position.X - points[0].Position.X;
        if (points.Count < 8 || points.Count <= width)
            return run with { Points = ReduceToPixels(points) };

        // Draw the extrema in a lighter stroke behind a local mean. Compute the mean
        // before reduction, independently for each continuous run and power sign.
        var trend = new List<PowerChartPoint> { points[0] };
        for (var first = 0; first < points.Count;)
        {
            var end = first;
            double watts = 0, y = 0;
            while (end < points.Count && points[end].Position.X - points[first].Position.X < 3)
            {
                watts += points[end].Watts;
                y += points[end].Position.Y;
                end++;
            }
            var count = end - first;
            var middle = points[first + count / 2];
            trend.Add(middle with { Watts = watts / count, Position = middle.Position with { Y = y / count } });
            first = end;
        }
        trend.Add(points[^1]);
        return run with { Points = ReduceToPixels(points), Trend = trend };
    }

    // Keep temporal endpoints and both extrema per pixel column, including narrow spikes.
    // This operates on each continuous run only: missing readings and sleep gaps stay broken.
    private static IReadOnlyList<PowerChartPoint> ReduceToPixels(IReadOnlyList<PowerChartPoint> points)
    {
        if (points.Count < 4) return points;
        var result = new List<PowerChartPoint>();
        for (var first = 0; first < points.Count;)
        {
            var last = first;
            var min = first;
            var max = first;
            var pixel = Math.Floor(points[first].Position.X);
            while (last + 1 < points.Count && Math.Floor(points[last + 1].Position.X) == pixel)
            {
                last++;
                if (points[last].Position.Y < points[min].Position.Y) min = last;
                if (points[last].Position.Y > points[max].Position.Y) max = last;
            }
            result.Add(points[first]);
            if (min > max) (min, max) = (max, min);
            if (min > first && min < last) result.Add(points[min]);
            if (max > min && max < last) result.Add(points[max]);
            if (last > first) result.Add(points[last]);
            first = last + 1;
        }
        return result;
    }

    private static IReadOnlyList<PowerChartRun> BuildRuns(
        IReadOnlyList<PowerPoint> samples,
        IReadOnlyList<PowerChartPoint> points,
        TimeSpan gapLimit,
        double zeroY)
    {
        var result = new List<PowerChartRun>();
        var current = new List<PowerChartPoint>();
        bool? charging = null;

        void Flush()
        {
            if (current.Count > 0) result.Add(new PowerChartRun(charging ?? false, current.ToArray()));
            current.Clear();
            charging = null;
        }

        for (var i = 0; i < samples.Count; i++)
        {
            if (samples[i].Watts is not { } watts)
            {
                Flush();
                continue;
            }

            if (samples[i].BreakBefore || (i > 0 && samples[i].Timestamp - samples[i - 1].Timestamp > gapLimit)) Flush();
            var isCharging = watts < 0;
            var point = points[i];
            if (current.Count == 0)
            {
                charging = isCharging;
                current.Add(point);
                continue;
            }

            if (charging != isCharging)
            {
                var previous = current[^1];
                var ratio = Math.Abs(previous.Watts) / (Math.Abs(previous.Watts) + Math.Abs(watts));
                var crossing = new PowerChartPoint(
                    previous.Timestamp.AddTicks((long)((point.Timestamp - previous.Timestamp).Ticks * ratio)),
                    0,
                    null,
                    new ChartCoordinate(
                        previous.Position.X + (point.Position.X - previous.Position.X) * ratio,
                        zeroY));
                current.Add(crossing);
                Flush();
                charging = isCharging;
                current.Add(crossing);
            }

            current.Add(point);
        }

        Flush();
        return result;
    }

    private static IReadOnlyList<IReadOnlyList<PowerChartPoint>> BuildBatteryRuns(
        IReadOnlyList<PowerPoint> samples,
        IReadOnlyList<PowerChartPoint> points,
        TimeSpan gapLimit,
        double plotBottom,
        double plotHeight)
    {
        var result = new List<IReadOnlyList<PowerChartPoint>>();
        var current = new List<PowerChartPoint>();
        void Flush()
        {
            if (current.Count > 0) result.Add(current.ToArray());
            current.Clear();
        }

        for (var i = 0; i < samples.Count; i++)
        {
            if (samples[i].BatteryPercent is not { } percent)
            {
                Flush();
                continue;
            }
            if (samples[i].BreakBefore || (i > 0 && samples[i].Timestamp - samples[i - 1].Timestamp > gapLimit)) Flush();
            var point = points[i] with
            {
                Position = points[i].Position with
                {
                    Y = plotBottom - Math.Clamp(percent, 0, 100) / 100d * plotHeight
                }
            };
            current.Add(point);
        }
        Flush();
        return result;
    }

    private static IReadOnlyList<PowerChartTimeTick> BuildTimeTicks(
        DateTimeOffset start,
        DateTimeOffset end,
        DateTimeOffset actualStart,
        DateTimeOffset actualEnd,
        bool hasSamples,
        Func<DateTimeOffset, double> position,
        double spanSeconds,
        IReadOnlyList<ChartGap> gaps)
    {
        var left = position(start);
        var right = position(end);
        var targetStep = spanSeconds / Math.Clamp((right - left) / 92, 3, 10);
        var step = TimeStepsSeconds.FirstOrDefault(candidate => candidate >= targetStep);
        if (step == 0) step = Math.Ceiling(targetStep / 86400) * 86400;

        var ticks = new List<PowerChartTimeTick>();
        var labelSpacing = spanSeconds >= 86400 ? 82 : spanSeconds < 300 ? 54 : 42;
        if (hasSamples)
        {
            var actualStartX = position(actualStart);
            var actualEndX = position(actualEnd);
            ticks.Add(new PowerChartTimeTick(actualStart, actualStartX, FormatTime(actualStart, spanSeconds)));
            if (actualEnd != actualStart && actualEndX - actualStartX >= labelSpacing)
                ticks.Add(new PowerChartTimeTick(actualEnd, actualEndX, FormatTime(actualEnd, spanSeconds)));
        }
        // Prioritize the recording restart so a short segment after a long gap
        // still has an unambiguous wall-clock reference.
        foreach (var gap in gaps)
        {
            if (gap.Range.End > end || ticks.Any(t => Math.Abs(t.X - gap.Right) < labelSpacing + 12)) continue;
            ticks.Add(new(gap.Range.End, gap.Right, FormatTime(gap.Range.End, spanSeconds)));
        }
        var localStart = start.ToLocalTime();
        var firstTickSeconds = Math.Ceiling(localStart.DateTime.Ticks / (step * TimeSpan.TicksPerSecond)) * step;
        var firstTick = new DateTimeOffset(new DateTime((long)(firstTickSeconds * TimeSpan.TicksPerSecond), DateTimeKind.Unspecified),
            localStart.Offset).ToUniversalTime();
        for (var tick = firstTick; tick <= end && ticks.Count < 12; tick = tick.AddSeconds(step))
        {
            if (tick < start) continue;
            var x = position(tick);
            var gap = gaps.FirstOrDefault(g => tick > g.Range.Start && tick < g.Range.End);
            if (gap is not null)
            {
                tick = tick.AddSeconds(Math.Floor((gap.Range.End - tick).TotalSeconds / step) * step);
                continue;
            }
            if (ticks.Any(existing => Math.Abs(existing.X - x) < labelSpacing +
                (existing.X == left || existing.X == right ? labelSpacing / 2 : 0))) continue;
            ticks.Add(new PowerChartTimeTick(tick, x, FormatTime(tick, spanSeconds)));
        }

        if (ticks.Count == 0)
        {
            ticks.Add(new PowerChartTimeTick(start, position(start), start.ToLocalTime().ToString("HH:mm")));
            ticks.Add(new PowerChartTimeTick(end, position(end), end.ToLocalTime().ToString("HH:mm")));
        }

        return ticks.OrderBy(tick => tick.X).ToArray();
    }

    private static string FormatTime(DateTimeOffset timestamp, double spanSeconds)
    {
        var local = timestamp.ToLocalTime();
        return spanSeconds < 300
            ? local.ToString("HH:mm:ss")
            : spanSeconds >= 86400 ? local.ToString("MM-dd HH:mm") : local.ToString("HH:mm");
    }
}
