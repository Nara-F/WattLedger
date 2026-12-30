using WattLedger.Core.Models;

namespace WattLedger.Desktop;

/// <summary>Compact text for shells that expose either a tooltip or a menu, but not both.</summary>
internal static class TrayStatus
{
    public static string Describe(LedgerStatus? status, bool startupFailed, bool samplingError)
    {
        if (startupFailed) return AppText.Get("WattLedger · not recording");
        if (samplingError) return AppText.Get("WattLedger · sampling error");
        if (status is null) return "WattLedger";

        var battery = status.Battery;
        var percent = battery.Percent is { } p
            ? $"{(battery.PercentIsEstimated ? "≈" : "")}{p}%"
            : "—";
        var rate = battery switch
        {
            { IsDischarging: true, DischargeWatts: { } watts } => $"+{watts:0.0} W",
            { IsCharging: true, ChargeWatts: { } watts } => $"−{watts:0.0} W",
            { IsDischarging: true } => AppText.Get("Battery discharge"),
            { IsCharging: true } => AppText.Get("Charging"),
            { IsAcOnline: true } => AppText.Get("AC"),
            _ => AppText.Get("power unavailable")
        };
        return $"WattLedger · {percent} · {rate}";
    }
}
