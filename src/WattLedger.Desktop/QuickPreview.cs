using WattLedger.Core.Models;

namespace WattLedger.Desktop;

/// <summary>A live view of one sample. Never opens the ledger or starts another sampler.</summary>
internal sealed record QuickPreview(string State, string Battery, int? Level, string Power, string Estimate, string Updated)
{
    public static string Watts(double? value) => value is { } watts ? $"{watts:0.0} W" : "—";

    public bool Charging { get; init; }
    public string EstimateDisplay => string.IsNullOrEmpty(Estimate) ? "—" : Estimate;

    public string PanelText => string.Join("\n", new[]
    {
        "WattLedger", Level is null && Power == "—" ? "" : $"{Battery}   ·   {Power}", State, Estimate, Updated
    }.Where(line => line.Length > 0));

    public static QuickPreview From(LedgerStatus? status, bool startupFailed = false, bool samplingError = false)
    {
        if (startupFailed || samplingError || status is null)
        {
            var message = startupFailed ? "NOT RECORDING" : samplingError ? "Sampling interrupted" : "Waiting for the first sample";
            return new QuickPreview(AppText.Get(message), "—", null, "—", "", "");
        }

        var battery = status.Battery;
        var state = battery.IsDischarging ? "ON BATTERY" : battery.IsCharging ? "CHARGING" :
            battery.IsAcOnline ? "AC POWER" : battery.BatteryCount == 0 ? "NO BATTERY" : "STATE UNKNOWN";
        var level = battery.Percent is >= 0 and <= 100 ? battery.Percent : null;
        var percent = level is null ? "—" : $"{(battery.PercentIsEstimated ? "≈" : "")}{level}%";
        var power = battery switch
        {
            { IsDischarging: true, DischargeWatts: { } discharge } => $"+{discharge:0.0} W",
            { IsCharging: true, ChargeWatts: { } charge } => $"−{charge:0.0} W",
            _ => "—"
        };
        var estimate = "";
        if (battery.IsDischarging && status.EstimatedRemainingHours is >= 0 and < double.PositiveInfinity)
            estimate = AppText.Format("About {0:0.0} h remaining", status.EstimatedRemainingHours);
        else if (battery.IsCharging && battery.ChargeWatts is { } watts && watts > 0.1 &&
                 battery.FullChargeCapacityMwh is { } full && battery.RemainingCapacityMwh is { } remaining &&
                 full >= remaining && remaining >= 0)
            estimate = AppText.Format("About {0:0.0} h until full", (full - remaining) / (1000 * watts));

        return new QuickPreview(AppText.Get(state), percent, level, power, estimate,
            AppText.Format("Last sample {0:HH:mm:ss}", status.Timestamp.ToLocalTime()))
        {
            Charging = battery.IsCharging && !battery.IsDischarging
        };
    }
}
