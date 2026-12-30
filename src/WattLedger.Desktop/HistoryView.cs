using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using static WattLedger.Desktop.AppText;

namespace WattLedger.Desktop;

// Format on the UI thread so changing language can reuse the last snapshot.
// Daily totals and whole intervals are two views of the same energy, never summed.
public sealed record HistoryRow(string Date, string Used, string Active, string Gaps, string Average, string Evidence);

internal sealed record HistoryView(string Heading, string Details, IReadOnlyList<HistoryRow> Days)
{
    public static HistoryView Create(HistoryReport history)
    {
        var rows = history.Days.Select(day => new HistoryRow(
            day.Date.ToString("yyyy-MM-dd"),
            $"{day.DischargeWh:0.00} Wh" + (day.StandbyEnergyIncomplete ? "*" : ""),
            ReportBuilder.FormatDuration(day.ActiveSeconds),
            ReportBuilder.FormatDuration(day.StandbySeconds),
            day.HasStandbyAverage ? $"{day.AverageStandbyWatts:0.00} W" : "—",
            day.StandbyEnergyIncomplete ? Get("Partial") :
            day.InferredSeconds > 0 ? Get("Includes inferred gaps") :
            day.StandbySeconds > 0 ? Get("Confirmed") : "—")).ToArray();
        var sleep = history.LastSleep;
        if (sleep is null)
            return new(Get("No recent sleep or sampling gap"), Get("Keep WattLedger running through sleep to record the next interval."), rows);

        var start = sleep.Start.ToLocalTime();
        var end = sleep.End.ToLocalTime();
        var heading = Format("{0}   {1:MM-dd HH:mm} → {2:MM-dd HH:mm}   ·   {3}",
            sleep.IsSleepConfirmed ? Get("Last sleep") : Get("Last gap (inferred)"),
            start, end, ReportBuilder.FormatDuration(sleep.DurationSeconds));
        var percent = sleep.StartPercent.HasValue && sleep.EndPercent.HasValue
            ? $"{sleep.StartPercent}% → {sleep.EndPercent}%   ·   " : "";
        var energy = sleep.HasEnergy ? $"{sleep.EnergyWh:0.00} Wh   ·   {sleep.AverageWatts:0.00} W" : Get("Energy unavailable");
        var details = percent + energy + "   ·   " + (sleep.IsBatterySleep ? Get("On battery") : Get("AC or uncertain power source"));
        return new(heading, details, rows);
    }

    public static string State(SessionRecord session) => session.IsSleepGap
        ? Get(session.IsSleepConfirmed ? "Sleep (confirmed)" : "Gap (inferred)")
        : SessionState(session.Type);

    public static string Today(DayReport report) => Format("Active {0} · sleep/gaps {1}",
        ReportBuilder.FormatDuration(report.ActiveSeconds), ReportBuilder.FormatDuration(report.StandbySeconds))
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
        return assessment.Session.IsSleepConfirmed
            ? summary + " · " + Format("Wake hint: {0}", Get(hint ?? "Unavailable"))
            : summary;
    }
}
