using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using WattLedger.Core.Models;

namespace WattLedger.Core.Native;

/// <summary>Best-effort, local wake hints. Never expose event text, command lines, paths,
/// usernames or device identifiers. An empty result means no reliable match was found.</summary>
public static class WakeSourceReader
{
    private const string Provider = "Microsoft-Windows-Power-Troubleshooter";
    private const string IrqPrefix = "PM: Triggering wakeup from IRQ ";
    private static readonly SemaphoreSlim Gate = new(1);
    private static (DateTimeOffset Start, DateTimeOffset End, DateTimeOffset Expires, string? Hint) _cache;

    public static async Task<string?> ReadAsync(SessionRecord session, CancellationToken cancellationToken = default)
    {
        if (!session.IsSleepConfirmed || session.End <= session.Start) return null;
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache.Start == session.Start && _cache.End == session.End && _cache.Expires > DateTimeOffset.UtcNow)
                return _cache.Hint;

            var hint = await QueryAsync(session, cancellationToken).ConfigureAwait(false);
            // The OS may write the resume event slightly later than the first sample.
            var retry = hint is null && DateTimeOffset.UtcNow - session.End < TimeSpan.FromMinutes(2);
            _cache = (session.Start, session.End, DateTimeOffset.UtcNow.AddSeconds(retry ? 30 : 3600), hint);
            return hint;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<string?> QueryAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) return null;
        if (session.End < DateTimeOffset.UnixEpoch || session.End > DateTimeOffset.UtcNow.AddMinutes(1)) return null;
        var windows = OperatingSystem.IsWindows();
        var info = new ProcessStartInfo
        {
            FileName = windows ? Path.Combine(Environment.SystemDirectory, "wevtutil.exe") : "/usr/bin/journalctl",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = windows ? Encoding.Unicode : Encoding.UTF8
        };
        foreach (var argument in windows ? WindowsArguments(session.End) : LinuxArguments(session.End))
            info.ArgumentList.Add(argument);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        using var process = new Process { StartInfo = info };
        try
        {
            if (!process.Start()) return null;
            // Some OS pipe implementations cannot cancel a blocked read until the
            // writer exits. Stop only the child started for this lookup.
            void StopReader()
            {
                try { if (!process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            using var registration = timeout.Token.Register(StopReader);
            try
            {
                var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
                var buffer = new char[64 * 1024];
                var length = await process.StandardOutput.ReadBlockAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (length == buffer.Length) return null;
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                await errors.ConfigureAwait(false);
                timeout.Token.ThrowIfCancellationRequested();
                if (process.ExitCode != 0 || length == 0) return null;
                var output = new string(buffer, 0, length);
                return windows ? ParseWindows(session, output) : ParseLinux(session, output);
            }
            finally
            {
                StopReader();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or
            UnauthorizedAccessException or XmlException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static string[] WindowsArguments(DateTimeOffset end)
    {
        static string Utc(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var query = $"*[System[Provider[@Name='{Provider}'] and EventID=1 and " +
            $"TimeCreated[@SystemTime >= '{Utc(end.AddSeconds(-60))}' and @SystemTime <= '{Utc(end.AddSeconds(90))}']]]";
        return ["qe", "System", $"/q:{query}", "/f:xml", "/c:8", "/rd:true", "/e:Events", "/uni:true"];
    }

    internal static string? ParseWindows(SessionRecord session, string output)
    {
        var events = XDocument.Parse(output);
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        // Filter on the payload's actual sleep and wake times, not just the log publication time.
        foreach (var entry in events.Descendants(ns + "Event"))
        {
            var system = entry.Element(ns + "System");
            if (system?.Element(ns + "Provider")?.Attribute("Name")?.Value != Provider ||
                system.Element(ns + "EventID")?.Value != "1") continue;
            var data = entry.Element(ns + "EventData");
            string? Field(string name) => data?.Elements(ns + "Data").FirstOrDefault(f => (string?)f.Attribute("Name") == name)?.Value;
            if (!Matches(Field("SleepTime"), session.Start) || !Matches(Field("WakeTime"), session.End)) continue;
            return Field("WakeSourceType") switch
            {
                "1" => "Power button",
                "3" => "Hibernate transition",
                "5" => DeviceClass(Field("WakeSourceText") ?? ""),
                "6" => "Wake timer",
                _ => null
            };
        }
        return null;
    }

    private static bool Matches(string? value, DateTimeOffset expected) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var actual) &&
        (actual - expected).Duration() <= TimeSpan.FromSeconds(45);

    private static string DeviceClass(string text)
    {
        bool Has(string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);
        if (Has("keyboard") || Has("键盘")) return "Keyboard";
        if (Has("mouse") || Has("鼠标")) return "Mouse";
        if (Has("ethernet") || Has("Wi-Fi") || Has("network adapter") || Has("网络适配器")) return "Network adapter";
        return Has("USB") ? "USB device" : "Device";
    }

    private static string[] LinuxArguments(DateTimeOffset end) =>
    [
        "--quiet", "--no-pager", "--output=json", "--output-fields=MESSAGE,_TRANSPORT,_SYSTEMD_UNIT",
        "--lines=64", $"--since=@{end.ToUnixTimeSeconds() - 30}", $"--until=@{end.ToUnixTimeSeconds() + 6}",
        @"--grep=^(PM: Triggering wakeup from IRQ [0-9]+|Lid opened\.|Power key pressed\.)$",
        "_TRANSPORT=kernel", "+", "_SYSTEMD_UNIT=systemd-logind.service"
    ];

    internal static string? ParseLinux(SessionRecord session, string output)
    {
        string? irq = null;
        using var lines = new StringReader(output);
        while (lines.ReadLine() is { } line)
        {
            using var document = JsonDocument.Parse(line);
            var row = document.RootElement;
            string? Field(string key) => row.TryGetProperty(key, out var field) && field.ValueKind == JsonValueKind.String
                ? field.GetString() : null;
            if (!long.TryParse(Field("__REALTIME_TIMESTAMP"), CultureInfo.InvariantCulture, out var micros)) continue;
            var delta = micros / 1000 - session.End.ToUnixTimeMilliseconds();
            if (delta is < -30_000 or > 5_000 || micros / 1000 < session.Start.ToUnixTimeMilliseconds()) continue;
            if (Field("MESSAGE") is not { } message) continue;
            if (Field("_SYSTEMD_UNIT") == "systemd-logind.service")
            {
                if (message == "Lid opened.") return "Lid opened";
                if (message == "Power key pressed.") return "Power button";
            }
            if (Field("_TRANSPORT") == "kernel" && message.StartsWith(IrqPrefix, StringComparison.Ordinal) &&
                uint.TryParse(message.AsSpan(IrqPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                irq = $"IRQ {number}";
        }
        return irq;
    }
}
