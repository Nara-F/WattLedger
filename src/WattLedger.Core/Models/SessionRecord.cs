namespace WattLedger.Core.Models;

public sealed record SessionRecord
{
    public long Id { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    public string Type { get; init; } = "Unknown";
    public string? Note { get; init; }
    public int? StartPercent { get; init; }
    public int? EndPercent { get; init; }
    public long? StartRemainingMwh { get; init; }
    public long? EndRemainingMwh { get; init; }
    public double EnergyWh { get; init; }
    public double AverageWatts { get; init; }
    public double PeakWatts { get; init; }

    public long DurationSeconds => Math.Max(0, (long)(End - Start).TotalSeconds);

    // Notes are the existing on-disk encoding of sleep evidence. Keep the tokens
    // invariant, including when the desktop language changes. A legacy Windows
    // "ModernStandby" row describes a sampling gap, not a verified power state.
    internal const string ConfirmedGap = "Suspend/resume event confirmed";
    internal const string InferredGap = "Inferred sleep gap";
    internal const string BatteryState = "battery at both endpoints";
    public bool IsSleepGap => Type is "SleepGap" or "ModernStandby";
    public bool IsSleepConfirmed => Type == "SleepGap" &&
        Note?.StartsWith(ConfirmedGap + ";", StringComparison.Ordinal) == true;
    // Pre-0.3 notes ("Battery" or "battery state") only describe the wake sample.
    // Their energy stays in the ledger but cannot qualify for battery-only means.
    public bool IsBatterySleep => IsSleepGap &&
        Note?.Contains("; " + BatteryState + ";", StringComparison.Ordinal) == true;

    // The schema uses a numeric zero for a missing capacity delta. An actual
    // unchanged capacity has two valid endpoints and is distinguishable here.
    public bool HasEnergy => !IsSleepGap || (StartRemainingMwh.HasValue && EndRemainingMwh.HasValue);
}
