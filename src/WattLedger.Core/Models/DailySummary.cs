namespace WattLedger.Core.Models;

public sealed record DailySummary
{
    public DateOnly Date { get; init; }
    public double ActiveWh { get; init; }
    public double StandbyWh { get; init; }
    public double ChargeWh { get; init; }
    public double ActiveSeconds { get; init; }
    public double StandbySeconds { get; init; }
    public double InferredSeconds { get; init; }
    public double BatteryStandbySeconds { get; init; }
    public double BatteryStandbyWh { get; init; }
    public bool StandbyEnergyIncomplete { get; init; }

    public double DischargeWh => ActiveWh + StandbyWh;
    public double ActiveHours => ActiveSeconds / 3600.0;
    public double StandbyHours => StandbySeconds / 3600.0;
    public double AverageActiveWatts => ActiveHours > 0 ? ActiveWh / ActiveHours : 0;
    public bool HasStandbyAverage => BatteryStandbySeconds > 0 && !StandbyEnergyIncomplete;
    public double AverageStandbyWatts => HasStandbyAverage ? BatteryStandbyWh * 3600 / BatteryStandbySeconds : 0;

    // Shared by the single-day report and multi-day history. The input has
    // already been clipped to one local day by SessionSlicer.
    internal static DailySummary FromSessions(DateOnly date, IEnumerable<SessionRecord> sessions)
    {
        double activeWh = 0, standbyWh = 0, chargeWh = 0, batteryStandbyWh = 0;
        double activeSeconds = 0, standbySeconds = 0, batteryStandbySeconds = 0, inferredSeconds = 0;
        var incomplete = false;
        foreach (var session in sessions)
        {
            var discharged = Math.Max(0, session.EnergyWh);
            if (session.Type == "Battery")
            {
                activeSeconds += session.DurationSeconds;
                activeWh += discharged;
            }
            else if (session.IsSleepGap)
            {
                standbySeconds += session.DurationSeconds;
                standbyWh += discharged;
                if (!session.IsSleepConfirmed) inferredSeconds += session.DurationSeconds;
                if (!session.HasEnergy) incomplete = true;
                // A charger or a source change can mask discharge. Keep any
                // net capacity change in the ledger, outside the battery mean.
                if (session.IsBatterySleep && session.HasEnergy && session.EnergyWh >= 0)
                {
                    batteryStandbyWh += discharged;
                    batteryStandbySeconds += session.DurationSeconds;
                }
            }
            chargeWh += Math.Max(0, -session.EnergyWh);
        }

        return new DailySummary
        {
            Date = date,
            ActiveWh = activeWh,
            StandbyWh = standbyWh,
            ChargeWh = chargeWh,
            ActiveSeconds = activeSeconds,
            StandbySeconds = standbySeconds,
            InferredSeconds = inferredSeconds,
            BatteryStandbySeconds = batteryStandbySeconds,
            BatteryStandbyWh = batteryStandbyWh,
            StandbyEnergyIncomplete = incomplete
        };
    }
}
