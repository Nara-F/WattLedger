using WattLedger.Core.Models;

namespace WattLedger.Core.Reporting;

public enum StandbyStatus
{
    Unconfirmed,
    NotOnBattery,
    MissingEnergy,
    TooShort,
    InsufficientHistory,
    Normal,
    Elevated
}

public sealed record StandbyAssessment(
    SessionRecord Session,
    StandbyStatus Status,
    int SampleCount = 0,
    double? BaselineWatts = null)
{
    public bool IsAnomaly => Status == StandbyStatus.Elevated;
}

/// <summary>Compares the latest complete sleep interval with earlier sleeps in this ledger.
/// Pass whole sessions from HistoryReport.SleepSessions, never prorated daily slices.</summary>
public static class StandbyAnalyzer
{
    public const int HistoryDays = 30;
    public const int MinimumSamples = 3;
    public const int MaximumSamples = 7;
    private const int MinimumSeconds = 3600;

    public static StandbyAssessment? Analyze(IEnumerable<SessionRecord> sleepSessions)
    {
        var sessions = sleepSessions.Where(s => s.IsSleepGap && s.End > s.Start)
            .OrderByDescending(s => s.End).ToArray();
        if (sessions.Length == 0) return null;

        // Always explain the latest interval, even when it cannot be compared. Otherwise
        // an older high reading could trigger a warning after an unrelated resume.
        var latest = sessions[0];
        if (Exclusion(latest) is { } reason) return new(latest, reason);

        var watts = new List<double>(MaximumSamples);
        var before = latest.Start;
        foreach (var previous in sessions.Skip(1))
        {
            // Guard against overlapping imports and duplicate records.
            if (previous.End > before || Exclusion(previous) is not null) continue;
            watts.Add(previous.AverageWatts);
            before = previous.Start;
            if (watts.Count == MaximumSamples) break;
        }

        if (watts.Count < MinimumSamples)
            return new(latest, StandbyStatus.InsufficientHistory, watts.Count);

        watts.Sort();
        var median = (watts[(watts.Count - 1) / 2] + watts[watts.Count / 2]) / 2;
        // Require both a relative and an absolute increase. Firmware can quantize an
        // otherwise valid interval to zero, so a ratio alone is particularly unstable.
        var threshold = Math.Max(median * 1.5, median + 0.3);
        // Keep the boundary inclusive when e.g. 0.8 * 1.5 rounds just above 1.2.
        var status = latest.AverageWatts + 1e-9 >= threshold ? StandbyStatus.Elevated : StandbyStatus.Normal;
        return new(latest, status, watts.Count, median);
    }

    private static StandbyStatus? Exclusion(SessionRecord session)
    {
        if (!session.IsSleepConfirmed) return StandbyStatus.Unconfirmed;
        if (!session.IsBatterySleep) return StandbyStatus.NotOnBattery;
        if (!session.HasEnergy || !double.IsFinite(session.AverageWatts) || !double.IsFinite(session.EnergyWh) ||
            session.AverageWatts < 0 || session.EnergyWh < 0)
            return StandbyStatus.MissingEnergy;
        if (session.DurationSeconds < MinimumSeconds) return StandbyStatus.TooShort;
        return null;
    }
}
