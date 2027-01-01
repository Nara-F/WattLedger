using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using static WattLedger.Desktop.AppText;

namespace WattLedger.Desktop;

// Format on the UI thread so changing language can reuse the last snapshot.
// Daily totals and whole intervals are two views of the same energy, never summed.
public sealed record HistoryRow(DateOnly Date, string Tick, string Used, string Active, string Gaps, string Average,
    string Details, double Height, bool Recorded, bool Partial)
{
    public string Caption => $"{Date:MM-dd}  ·  {AppText.Get("Used")}" + (Partial ? " · " + AppText.Get("Incomplete") : "");
    public string BarBrush => Partial ? "OrangeBrush" : "BlueBrush";
}

public sealed record LedgerEntry(string State, string Duration, string Interval, string Battery,
    string Energy, string Average, string Icon, string Accent, int? EndLevel, string Details)
{
    public string IconPath => "/Aniterial/" + Icon + ".png";

    internal static LedgerEntry From(SessionRecord session)
    {
        var (icon, accent) = session.Type switch
        {
            "Battery" => ("mi_battery_full", "GreenBrush"),
            "Charging" => ("Bolt", "BlueBrush"),
            "AC" => ("mi_power", "BlueBrush"),
            _ when session.IsSleepConfirmed => ("Moon", "MutedBrush"),
            _ => ("mi_access_time", "MutedBrush")
        };
        static string Percent(int? value) => value is >= 0 and <= 100 ? $"{value}%" : "—";
        var from = session.StartPercent is >= 0 and <= 100 ? session.StartPercent : null;
        var to = session.EndPercent is >= 0 and <= 100 ? session.EndPercent : null;
        var battery = from == to ? Percent(from) : $"{Percent(from)} → {Percent(to)}";
        var start = session.Start.ToLocalTime();
        var end = session.End.ToLocalTime();
        var exact = $"{start:HH:mm:ss} – {end:HH:mm:ss}";
        var interval = session.DurationSeconds < 60 ? exact : $"{start:HH:mm} – {end:HH:mm}";
        var details = $"{HistoryView.State(session)} · {exact} · " + (session.HasEnergy
            ? $"{session.EnergyWh:0.00} Wh · {session.AverageWatts:0.00} W"
            : Get("Energy unavailable"));
        return new(session.IsSleepConfirmed ? Get("Sleep") : HistoryView.State(session),
            AppText.Duration(session.DurationSeconds), interval, battery,
            session.HasEnergy ? $"{session.EnergyWh:0.00}" : "—",
            session.HasEnergy ? $"{session.AverageWatts:0.00}" : "—",
            icon, accent, to, details);
    }
}

internal sealed record HistoryView(string Heading, string Details, string SleepLabel, IReadOnlyList<HistoryRow> Days, double Scale)
{
    public static HistoryView Create(HistoryReport history, StandbyAssessment? assessment = null)
    {
        var scale = history.Days.Count > 0 ? Math.Max(.02, history.Days.Max(day => day.DischargeWh)) : 0;
        var rows = BuildSeries(history.Days, scale);
        var sleep = history.LastSleep;
        if (sleep is null)
            return new("", "", "", rows, scale);

        var start = sleep.Start.ToLocalTime();
        var end = sleep.End.ToLocalTime();
        var label = Get(sleep.IsSleepConfirmed ? "Last sleep" : "Last gap (inferred)");
        var finish = start.Date == end.Date ? $"{end:HH:mm}" : $"{end:MM-dd HH:mm}";
        var heading = $"{start:MM-dd HH:mm} – {finish}";
        var percent = sleep.StartPercent.HasValue && sleep.EndPercent.HasValue
            ? $"{sleep.StartPercent}% → {sleep.EndPercent}%   ·   " : "";
        var energy = sleep.HasEnergy ? $"{sleep.EnergyWh:0.00} Wh" : Get("Energy unavailable");
        // Comparisons already start with the latest average power.
        if (sleep.HasEnergy && assessment?.Status is not (StandbyStatus.Normal or StandbyStatus.Elevated))
            energy += $"   ·   {sleep.AverageWatts:0.00} W";
        var details = percent + energy + "   ·   " + (sleep.IsBatterySleep ? Get("On battery") : Get("AC or uncertain power source"));
        return new(heading, details, label + "  ·  " + AppText.Duration(sleep.DurationSeconds), rows, scale);
    }

    private static IReadOnlyList<HistoryRow> BuildSeries(IReadOnlyList<DailySummary> days, double scale)
    {
        if (days.Count == 0) return [];
        // A blank slot is a missing date. A short baseline mark is a measured zero.
        var byDate = days.ToDictionary(day => day.Date);
        var first = byDate.Keys.Min();
        var count = byDate.Keys.Max().DayNumber - first.DayNumber + 1;
        var step = (int)Math.Ceiling(count / 9d);
        var result = new List<HistoryRow>(count);
        for (var i = 0; i < count; i++)
        {
            var date = first.AddDays(i);
            var tick = count <= 10 ? date.ToString("MM-dd") :
                (count - i - 1) % step == 0 ? date.ToString("dd") : "";
            if (!byDate.TryGetValue(date, out var day))
            {
                result.Add(new(date, tick, "", "", "", "", "", 0, false, false));
                continue;
            }
            var active = DayDuration(day.ActiveSeconds);
            var gaps = DayDuration(day.StandbySeconds);
            if (day.InferredSeconds > 0) gaps += " · " + Get("Inferred");
            var average = day.HasStandbyAverage ? $"{day.AverageStandbyWatts:0.00} W" : "—";
            var used = $"{day.DischargeWh:0.00} Wh";
            var details = $"{date:yyyy-MM-dd} · {used}";
            if (day.StandbyEnergyIncomplete) details += " · " + Get("Partial");
            details += $"\n{Get("Active")}  {active}   ·   {Get("Sleep / gaps")}  {gaps}";
            if (day.StandbySeconds > 0)
            {
                if (day.InferredSeconds == 0) details += " · " + Get("Confirmed");
                details += $"\n{Get("Gap avg.")}  {average}   " + Get("Gap averages use battery intervals only.");
            }
            result.Add(new(date, tick, used, active, gaps, average, details,
                Math.Max(2, day.DischargeWh / scale * 164), true, day.StandbyEnergyIncomplete));
        }
        return result;
    }

    private static string DayDuration(double seconds)
    {
        if (seconds <= 0) return "—";
        var span = TimeSpan.FromSeconds(seconds);
        if (span.TotalHours >= 1 && span.Minutes > 0)
            return Format("{0}h {1}m", (int)span.TotalHours, span.Minutes);
        if (span.TotalHours < 1 && span.Minutes > 0 && span.Seconds > 0)
            return Format("{0}m {1}s", span.Minutes, span.Seconds);
        return AppText.Duration(seconds);
    }

    public static string State(SessionRecord session) => session.IsSleepGap
        ? Get(session.IsSleepConfirmed ? "Sleep (confirmed)" : "Gap (inferred)")
        : SessionState(session.Type);

    public static string Today(DayReport report) => Format("Active {0} · sleep/gaps {1}",
        AppText.Duration(report.ActiveSeconds), AppText.Duration(report.StandbySeconds))
        + (report.StandbyEnergyIncomplete ? Get(" · partial") : "");
}

internal static class StandbyText
{
    public static string Notification(StandbyAssessment assessment) =>
        Format("Last sleep {0:0.00} W · median {1:0.00} W over {2} earlier sleeps",
            assessment.Session.AverageWatts, assessment.BaselineWatts, assessment.SampleCount);

    public static string Describe(StandbyAssessment? assessment, string? hint)
    {
        if (assessment is null) return "";
        var summary = assessment.Status switch
        {
            StandbyStatus.Elevated => Get("High standby drain") + " · " + Notification(assessment),
            StandbyStatus.Normal => Get("Within usual range") + " · " + Notification(assessment),
            StandbyStatus.InsufficientHistory => Format("Building your baseline · {0} of {1} previous sleeps",
                assessment.SampleCount, StandbyAnalyzer.MinimumSamples),
            StandbyStatus.Unconfirmed => Get("Inferred gaps are excluded from the baseline."),
            StandbyStatus.NotOnBattery => Get("Comparison requires battery power at both ends."),
            StandbyStatus.MissingEnergy => Get("No comparable capacity change."),
            StandbyStatus.TooShort => Get("Comparison requires at least one hour of sleep."),
            _ => ""
        };
        return assessment.Session.IsSleepConfirmed && !string.IsNullOrEmpty(hint) && hint != "Unavailable"
            ? summary + " · " + Format("Wake hint: {0}", Get(hint))
            : summary;
    }
}
