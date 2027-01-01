namespace WattLedger.Desktop;

/// <summary>One row per app or category, including those with no energy reading.</summary>
public sealed record AppRow(string Name, string Details, string Cpu, double? CpuShare,
    double? Wh, string Energy, string Color, string BatteryLabel, double? BatteryFraction,
    bool Partial, string? Tag)
{
    public string? Category { get; init; }
    public bool Expanded { get; init; }
    public bool Checked { get; init; }
    public bool IsCategory => Category is not null;
    public bool IsChild { get; init; }
    public bool CanEditTag => Tag is not null;
}

internal sealed record AppBreakdown(IReadOnlyList<AppEnergySlice> Slices, IReadOnlyList<AppRow> Rows, string Total)
{
    public bool CpuOnly => Rows.All(row => row.Wh is null);
}

public sealed record AppEnergySlice(string Label, double Wh, double Share, string Color, string Path)
{
    public string Amount => AppResourceRow.FormatWh(Wh);
    public string Percentage => AppEnergyChart.FormatShare(Share);
    public string Description => $"{Label} · {Amount} · {Percentage}";
}

internal static class AppEnergyChart
{
    private static readonly string[] Colors = ["#3886EB", "#1DB58D", "#F2A343", "#A081EA", "#EB6B83", "#8493A8"];

    internal static string FormatShare(double share) => share is > 0 and < .001 ? "<0.1%" : $"{share:0.0%}";

    // Reserve room for the numeric columns and the gap before the list.
    public static double Diameter(double width, double reserved) =>
        Math.Clamp(Math.Min(width * .48, width - reserved), 156, 424);

    // Same 144-unit coordinate space and clockwise origin as Sector.
    public static int HitTest(IReadOnlyList<AppEnergySlice> slices, double x, double y)
    {
        var dx = x - 72;
        var dy = 72 - y;
        var radiusSquared = dx * dx + dy * dy;
        if (radiusSquared < 53 * 53 || radiusSquared > 71 * 71) return -1;
        var turn = Math.Atan2(dx, dy) / Math.Tau;
        if (turn < 0) turn++;
        for (var i = 0; i < slices.Count; i++)
        {
            turn -= slices[i].Share;
            if (turn < 0) return i;
        }
        return -1;
    }

    public static AppBreakdown Build(IReadOnlyList<AppResourceRow> rows, AppTags? tags = null)
    {
        // The ring and its legend use the same ordering. Preserve the CPU ranking
        // for ties and unmeasured apps, including days with no energy readings.
        static bool Measured(AppResourceRow row) => row.Wh is >= 0 and < double.PositiveInfinity;
        var ranked = rows.OrderByDescending(r => Measured(r) ? r.Wh : null).ToArray();
        var count = ranked.TakeWhile(r => r.Wh is > 0 and < double.PositiveInfinity).Count();
        var total = ranked.Take(count).Sum(r => r.Wh!.Value);
        var hasRing = total > 0 && double.IsFinite(total);
        var slices = new List<AppEnergySlice>();
        var entries = new List<AppRow>(ranked.Length);
        var start = 0d;
        for (var i = 0; i < ranked.Length; i++)
        {
            var row = ranked[i];
            var inRing = hasRing && i < count;
            var color = inRing ? Colors[Math.Min(i, Colors.Length - 1)] : "Transparent";
            if (inRing && i < Colors.Length)
            {
                var grouped = i == Colors.Length - 1 && count > Colors.Length;
                var label = grouped ? AppText.Get("Remaining entries") : row.Label;
                var wh = grouped ? ranked.Skip(i).Take(count - i).Sum(r => r.Wh!.Value) : row.Wh!.Value;
                var share = wh / total;
                var end = grouped || i == count - 1 ? 1 : start + share;
                slices.Add(new AppEnergySlice(label, wh, share, color, Sector(start, end)));
                start = end;
            }

            var measured = Measured(row);
            var details = row.Details;
            if (measured) details += " · " + row.Energy;
            if (inRing && i >= Colors.Length - 1 && count > Colors.Length)
                details += " · " + AppText.Get("Remaining entries");
            entries.Add(new AppRow(row.Label, details, row.CpuLabel, row.CpuShare,
                measured ? row.Wh : null, measured ? row.EnergyLabel : "—",
                color, row.BatteryLabel, row.BatteryFraction, measured && row.Partial,
                row.Members is null ? tags?.Tag(row.Name) : null)
            { Category = row.Members is null ? null : row.Name });
        }
        return new(slices, entries, hasRing ? AppResourceRow.FormatWh(total) : "—");
    }

    private static string Sector(double start, double end)
    {
        static string Point(double turn, int radius) => FormattableString.Invariant(
            $"{72 + radius * Math.Sin(turn * Math.Tau):0.######},{72 - radius * Math.Cos(turn * Math.Tau):0.######}");
        // Two arcs per edge also cover the single-app case. Reverse the
        // inner edge so the centre remains open with either fill rule.
        var middle = (start + end) / 2;
        return $"M{Point(start, 71)} A71,71 0 0 1 {Point(middle, 71)} A71,71 0 0 1 {Point(end, 71)} " +
               $"L{Point(end, 53)} A53,53 0 0 0 {Point(middle, 53)} A53,53 0 0 0 {Point(start, 53)} Z";
    }
}

internal sealed class AppBrowser
{
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Selected { get; } = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _collapsedMatches = new(StringComparer.OrdinalIgnoreCase);
    private string _query = "";
    public string Query
    {
        get => _query;
        set { _query = value.Trim(); _collapsedMatches.Clear(); }
    }
    public string[] Visible { get; private set; } = [];

    public void Toggle(string category)
    {
        var set = Query.Length == 0 ? _expanded : _collapsedMatches;
        if (!set.Add(category)) set.Remove(category);
    }

    public IReadOnlyList<AppRow> Rows(DashboardSnapshot snapshot, AppBreakdown breakdown, AppTags tags, bool grouped)
    {
        var query = Query;
        var apps = grouped ? AppEnergyChart.Build(snapshot.Apps, tags).Rows : breakdown.Rows;
        Selected.IntersectWith(apps.Select(a => a.Name));
        var matches = apps.Where(a => a.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            a.Tag!.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(a => a with { Checked = Selected.Contains(a.Name) }).ToArray();
        var rows = new List<AppRow>();
        if (!grouped) rows.AddRange(matches);
        else
        {
            var members = matches.ToLookup(a => tags.Category(a.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var group in breakdown.Rows)
            {
                var key = group.Category!;
                if (!members.Contains(key)) continue;
                var open = query.Length > 0 ? !_collapsedMatches.Contains(key) : _expanded.Contains(key);
                rows.Add(group with { Expanded = open });
                if (open) rows.AddRange(members[key].Select(a => a with { Color = "Transparent", IsChild = true }));
            }
        }
        Visible = rows.Where(a => a.CanEditTag).Select(a => a.Name).ToArray();
        return rows;
    }
}
