using WattLedger.Core.Models;

namespace WattLedger.Core.Reporting;

/// <summary>
/// Days with recorded activity and complete sleep gaps ending in the window,
/// both newest first. Gaps are never sliced or re-added to daily totals.
/// </summary>
public sealed record HistoryReport(
    IReadOnlyList<DailySummary> Days,
    IReadOnlyList<SessionRecord> SleepSessions)
{
    public SessionRecord? LastSleep => SleepSessions.FirstOrDefault();
}
