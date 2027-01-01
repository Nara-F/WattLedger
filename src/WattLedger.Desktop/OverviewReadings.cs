using WattLedger.Core.Models;
using static WattLedger.Desktop.AppText;

namespace WattLedger.Desktop;

// Keep the three primary readings short. The two shells expose the same
// supporting measurements through tooltips and accessibility help.
internal sealed record OverviewReadings(string State, string StateDetail, string Notice,
    string Battery, string Estimate, string BatteryDetail, string Power, string PowerDetail)
{
    public static OverviewReadings From(LedgerStatus status)
    {
        var battery = status.Battery;
        var preview = QuickPreview.From(status);
        var power = preview.Power;
        var estimated = false;
        if (power == "—" && status.RecentAverageWatts is { } average && double.IsFinite(average) &&
            ((battery.IsDischarging && average > 0) || (battery.IsCharging && average < 0)))
        {
            power = $"≈{average:+0.0;−0.0;0.0} W";
            estimated = true;
        }

        var powerInfo = new List<string>();
        if (estimated) powerInfo.Add(Get("Estimated from capacity change"));
        if (power == "—") powerInfo.Add(Get("Power rate unavailable"));
        if (status.RecentAverageWatts is { } rate)
            powerInfo.Add(Format("recent average {0:0.0} W", rate));
        if (status.Rapl.PackageWatts is { } package) powerInfo.Add($"SoC {package:0.0} W");
        if (status.Rapl.CpuWatts is { } cpu) powerInfo.Add($"CPU {cpu:0.0} W");
        if (status.Rapl.GpuWatts is { } gpu) powerInfo.Add($"GPU {gpu:0.0} W");
        if (status.BrightnessPercent is { } brightness) powerInfo.Add(Format("{0}% brightness", brightness));
        if (status.ForegroundProcess is { Length: > 0 } process) powerInfo.Add(process);
        if (powerInfo.Count == 0) powerInfo.Add(Get(battery.IsCharging ? "Battery charging" : "Battery discharge"));

        var batteryInfo = new List<string>();
        if (battery.RemainingCapacityMwh is { } remaining && battery.FullChargeCapacityMwh is { } full)
            batteryInfo.Add($"{remaining / 1000d:0.0} / {full / 1000d:0.0} Wh");
        else batteryInfo.Add(battery.DeviceName ?? Get("Capacity unavailable"));
        if (battery.HealthPercent is { } health) batteryInfo.Add(Format("{0:0.0}% health", health));
        if (battery.CycleCount is { } cycles) batteryInfo.Add(Format("{0} cycles", cycles));

        var known = battery.IsCharging || battery.IsDischarging || battery.IsAcOnline;
        var detail = known ? Format("Recording locally · last sample {0:HH:mm:ss}", status.Timestamp.ToLocalTime())
            : Format("State unavailable · session tracking paused · last reading {0:HH:mm:ss}", status.Timestamp.ToLocalTime());
        var state = battery.IsDischarging ? Get("On battery") : battery.IsCharging ? Get("Charging") : preview.State;
        return new(state, detail, known ? "" : detail, preview.Battery,
            preview.Estimate.Length > 0 ? preview.Estimate : Get("Battery level"),
            string.Join(" · ", batteryInfo), power, string.Join(" · ", powerInfo));
    }

    public static string Range(ChartTimeRange range, int count, ChartSelectionStatistics? selection) => count == 0
        ? Get("No recorded samples today")
        : selection is null ? Format("Today  {0:HH:mm:ss} – {1:HH:mm:ss}", range.Start.ToLocalTime(), range.End.ToLocalTime())
        : $"{selection.Start.ToLocalTime():HH:mm:ss} – {selection.End.ToLocalTime():HH:mm:ss}";
}

internal sealed record SelectionReadings(string Duration, string Net, string Average, string Coverage, string Details)
{
    public static SelectionReadings From(ChartSelectionStatistics stats)
    {
        var details = stats.CoveredSeconds > 0
            ? Format("used {0:0.000} Wh · charged {1:0.000} Wh", stats.DischargeEnergyWh, stats.ChargeEnergyWh)
            : Get("No continuous power readings in this range");
        if (stats.MinimumWatts is { } min && stats.MaximumWatts is { } max)
            details += Format(" · min {0:0.00} / max {1:0.00} W", min, max);
        details += " · " + Format("{0:N0} samples", stats.SampleCount) +
            " · " + Format("Coverage {0}", AppText.Duration(stats.CoveredSeconds));
        return new(AppText.Duration(stats.DurationSeconds),
            stats.CoveredSeconds > 0 ? $"{stats.NetEnergyWh:+0.000;−0.000;0.000} Wh" : "—",
            stats.AverageWatts is { } average ? $"{average:0.00} W" : "—",
            stats.Coverage is > .999 and < 1 ? "<100%" : $"{stats.Coverage:0.#%}", details);
    }
}
