using System.Globalization;
using System.Text;
using System.Text.Json;
using WattLedger.Core.Models;
using WattLedger.Core.Storage;
using WattLedger.Core.Time;

namespace WattLedger.Core.Reporting;

public sealed record DayReport
{
    public DateOnly Date { get; init; }
    public IReadOnlyList<SessionRecord> Sessions { get; init; } = Array.Empty<SessionRecord>();
    public double DischargeWh { get; init; }
    public double ChargeWh { get; init; }
    public double ActiveSeconds { get; init; }
    public double StandbySeconds { get; init; }
    public double InferredSeconds { get; init; }
    public double AcSeconds { get; init; }
    public double AverageActiveWatts { get; init; }
    public double AverageStandbyWatts { get; init; }
    public bool StandbyEnergyIncomplete { get; init; }
    public bool HasStandbyAverage { get; init; }
    public HealthRecord? Health { get; init; }
    public BatterySnapshot? Battery { get; init; }
}

public static class ReportBuilder
{
    /// <summary>One session query, no sample scans. Include today's partial
    /// local day and the preceding days up to the requested count.</summary>
    public static HistoryReport BuildHistory(LedgerDatabase database, DateTimeOffset now, int days = 7)
    {
        if (days is < 1 or > 366) throw new ArgumentOutOfRangeException(nameof(days));
        var start = LocalDay.Start(LocalDay.DateOf(now).AddDays(1 - days));
        var sessions = database.GetSessions(start, now);
        var summaries = LedgerDatabase.Summarize(sessions, start, now).Reverse().ToArray();
        // Include the entire gap on the day of resume even if suspension
        // preceded the window. A resume exactly at midnight belongs to today.
        var gaps = sessions
            .Where(s => s.IsSleepGap && s.DurationSeconds > 0 && s.End >= start && s.End <= now)
            .OrderByDescending(s => s.End)
            .ToArray();
        return new HistoryReport(summaries, gaps);
    }

    public static DayReport BuildDay(LedgerDatabase database, DateOnly date)
    {
        var (start, end) = LocalDay.Range(date);

        // GetSessions returns every session overlapping the day. Clip each one to the local
        // calendar day so a session crossing midnight is split and never counted twice.
        var sessions = database.GetSessions(start, end)
            .Select(session => SessionSlicer.Clip(session, start, end))
            .Where(session => session is { DurationSeconds: > 0 })
            .Select(session => session!)
            .ToArray();
        var summary = DailySummary.FromSessions(date, sessions);
        var acSeconds = sessions.Where(s => s.Type is "AC" or "Charging").Sum(s => s.DurationSeconds);

        var latest = database.GetLatestSample(start, end.AddTicks(-1));

        return new DayReport
        {
            Date = date,
            Sessions = sessions,
            DischargeWh = summary.DischargeWh,
            ChargeWh = summary.ChargeWh,
            ActiveSeconds = summary.ActiveSeconds,
            StandbySeconds = summary.StandbySeconds,
            InferredSeconds = summary.InferredSeconds,
            AcSeconds = acSeconds,
            AverageActiveWatts = summary.AverageActiveWatts,
            AverageStandbyWatts = summary.AverageStandbyWatts,
            StandbyEnergyIncomplete = summary.StandbyEnergyIncomplete,
            HasStandbyAverage = summary.HasStandbyAverage,
            Health = database.GetLatestHealth(),
            Battery = latest is null
                ? null
                : new BatterySnapshot
                {
                    Timestamp = latest.Timestamp,
                    Percent = latest.BatteryPercent,
                    RemainingCapacityMwh = latest.RemainingMwh,
                    FullChargeCapacityMwh = latest.FullChargeMwh,
                    DesignCapacityMwh = latest.DesignMwh,
                    CycleCount = latest.CycleCount,
                    DeviceName = latest.DeviceName,
                    IsAcOnline = latest.IsAcOnline,
                    IsCharging = latest.IsCharging,
                    IsDischarging = latest.IsDischarging
                }
        };
    }

    public static void ExportCsv(IEnumerable<SampleRecord> samples, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine("timestamp_local,timestamp_utc,power_state,battery_percent,remaining_mwh,full_charge_mwh,voltage_mv,discharge_mw,charge_mw,ac_online,charging,discharging,rapl_pkg_w,rapl_cpu_w,rapl_gpu_w,rapl_dram_w,brightness_pct,foreground_process,cycle_count,device_name");
        foreach (var sample in samples)
        {
            writer.WriteLine(string.Join(",",
                Csv(sample.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                Csv(sample.Timestamp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
                Csv(sample.PowerState),
                Csv(sample.BatteryPercent),
                Csv(sample.RemainingMwh),
                Csv(sample.FullChargeMwh),
                Csv(sample.VoltageMv),
                Csv(sample.DischargeMw),
                Csv(sample.ChargeMw),
                Csv(sample.IsAcOnline),
                Csv(sample.IsCharging),
                Csv(sample.IsDischarging),
                Csv(sample.RaplPackageWatts),
                Csv(sample.RaplCpuWatts),
                Csv(sample.RaplGpuWatts),
                Csv(sample.RaplDramWatts),
                Csv(sample.BrightnessPercent),
                Csv(sample.ForegroundProcess),
                Csv(sample.CycleCount),
                Csv(sample.DeviceName)));
        }
    }

    public static void ExportJson(DayReport report, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    public static void ExportMarkdown(DayReport report, string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var builder = new StringBuilder();
        builder.AppendLine($"# WattLedger — {report.Date:yyyy-MM-dd}");
        builder.AppendLine();
        builder.AppendLine($"- Battery energy used{(report.StandbyEnergyIncomplete ? " (partial; sleep energy unavailable for some gaps)" : "")}: **{report.DischargeWh:0.00} Wh**");
        builder.AppendLine($"- Battery energy charged: **{report.ChargeWh:0.00} Wh**");
        builder.AppendLine($"- Active on battery: **{FormatDuration(report.ActiveSeconds)}**");
        builder.AppendLine($"- Sleep and sampling gaps: **{FormatDuration(report.StandbySeconds)}** ({FormatDuration(report.InferredSeconds)} inferred)");
        builder.AppendLine($"- Average active power: **{report.AverageActiveWatts:0.0} W**");
        builder.AppendLine($"- Average gap power on battery: **{(report.HasStandbyAverage ? $"{report.AverageStandbyWatts:0.00} W" : "unavailable")}**");
        if (report.Health?.HealthPercent is { } health)
        {
            builder.AppendLine($"- Battery health: **{health:0.0}%**");
        }

        builder.AppendLine();
        builder.AppendLine("| Start | End | State | Duration | Battery | Energy | Avg W | Note |");
        builder.AppendLine("|---|---|---|---|---:|---:|---:|---|");
        foreach (var session in report.Sessions)
        {
            var energy = session.HasEnergy ? $"{session.EnergyWh:0.00} Wh" : "unavailable";
            var power = session.HasEnergy ? $"{session.AverageWatts:0.0} W" : "unavailable";
            builder.AppendLine(
                $"| {session.Start.ToLocalTime():HH:mm:ss} | {session.End.ToLocalTime():HH:mm:ss} | {StateLabel(session.Type)} | {FormatDuration(session.DurationSeconds)} | {FormatPercent(session.StartPercent)} → {FormatPercent(session.EndPercent)} | {energy} | {power} | {session.Note?.Replace("|", "\\|") ?? ""} |");
        }

        builder.AppendLine();
        builder.AppendLine("_Energy is integrated from the battery's discharge rate and calibrated against its remaining-capacity counter. Sleep-gap energy is estimated from capacity changes when available; rows without a capacity delta are marked as unavailable._");

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    public static string FormatDuration(double seconds)
    {
        var value = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return value.TotalHours >= 1
            ? $"{(int)value.TotalHours}h {value.Minutes}m"
            : $"{value.Minutes}m {value.Seconds}s";
    }

    public static string StateLabel(string type) => type switch
    {
        "Battery" => "Battery · 清醒",
        "ModernStandby" => "Inferred gap · 推断缺口",
        "SleepGap" => "Sleep gap",
        "AC" => "AC · 插电",
        "Charging" => "Charging · 充电",
        _ => type
    };

    private static string FormatPercent(int? value) => value is null ? "?" : $"{value}%";

    private static string Csv(object? value)
    {
        if (value is null)
        {
            return "";
        }

        var text = value switch
        {
            bool b => b ? "1" : "0",
            double d => d.ToString("0.###", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

        // Spreadsheet applications treat a leading =, +, -, @ or tab as a formula. Free-text
        // columns (process and device names) are prefixed with an apostrophe so exported data
        // stays inert; numeric columns are unaffected.
        if (value is string && text.Length > 0 && "=+-@\t".Contains(text[0]))
        {
            text = "'" + text;
        }

        return text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }
}
