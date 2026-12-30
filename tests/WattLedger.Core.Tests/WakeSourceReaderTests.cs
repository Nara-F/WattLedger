using System.Text.Json;
using WattLedger.Core.Models;
using WattLedger.Core.Native;

namespace WattLedger.Core.Tests;

public sealed class WakeSourceReaderTests
{
    private static readonly SessionRecord Sleep = new()
    {
        Start = new DateTimeOffset(2026, 11, 1, 23, 0, 0, TimeSpan.FromHours(-8)),
        End = new DateTimeOffset(2026, 11, 2, 7, 0, 0, TimeSpan.FromHours(-8)),
        Type = "SleepGap",
        Note = "Suspend/resume event confirmed; battery at both endpoints; energy estimated from capacity change"
    };

    [Fact]
    public async Task Unconfirmed_gaps_never_query_logs_and_cancelled_requests_stop()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Null(await WakeSourceReader.ReadAsync(Sleep with { Note = "Inferred sleep gap;" }, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WakeSourceReader.ReadAsync(Sleep, cancellation.Token));
    }

    private static string WindowsEvent(int type, string text) => $"""
        <Events>
          <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
            <System>
              <Provider Name="Microsoft-Windows-Power-Troubleshooter"/>
              <EventID>1</EventID>
            </System>
            <EventData>
              <Data Name="SleepTime">2026-11-02T07:00:07.0000000Z</Data>
              <Data Name="WakeTime">2026-11-02T14:59:58.0000000Z</Data>
              <Data Name="WakeSourceType">{type}</Data>
              <Data Name="WakeSourceText">{text}</Data>
            </EventData>
          </Event>
        </Events>
        """;

    [Theory]
    [InlineData(0, "Undetermined", null)]
    [InlineData(1, "", "Power button")]
    [InlineData(3, "", "Hibernate transition")]
    [InlineData(5, "Ethernet adapter #private-123", "Network adapter")]
    [InlineData(5, "USB Keyboard #private-123", "Keyboard")]
    [InlineData(5, "USB 鼠标 (private serial)", "Mouse")]
    [InlineData(5, "Other private device", "Device")]
    [InlineData(6, @"NT TASK\private_user\task-name", "Wake timer")]
    public void Windows_returns_only_allowlisted_categories(int type, string text, string? expected) =>
        Assert.Equal(expected, WakeSourceReader.ParseWindows(Sleep, WindowsEvent(type, text)));

    [Fact]
    public void Windows_matches_provider_event_and_both_boundaries()
    {
        var xml = WindowsEvent(5, "USB controller");
        Assert.Equal("USB device", WakeSourceReader.ParseWindows(Sleep, xml));
        Assert.Null(WakeSourceReader.ParseWindows(Sleep with { End = Sleep.End.AddMinutes(2) }, xml));
        Assert.Null(WakeSourceReader.ParseWindows(Sleep with { Start = Sleep.Start.AddMinutes(2) }, xml));
        Assert.Null(WakeSourceReader.ParseWindows(Sleep, xml.Replace("Power-Troubleshooter", "Other")));
        Assert.Null(WakeSourceReader.ParseWindows(Sleep, xml.Replace("1</EventID>", "42</EventID>")));
    }

    private static string LinuxEvent(string message, int seconds, string transport = "kernel", string? unit = null) =>
        JsonSerializer.Serialize(new
        {
            __REALTIME_TIMESTAMP = (Sleep.End.AddSeconds(seconds).ToUnixTimeMilliseconds() * 1000).ToString(),
            _TRANSPORT = transport,
            _SYSTEMD_UNIT = unit,
            MESSAGE = message
        });

    [Fact]
    public void Linux_requires_trusted_origin_and_proximity_to_the_selected_resume()
    {
        const string trigger = "PM: Triggering wakeup from IRQ 9";
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, LinuxEvent(trigger, -31)));
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, LinuxEvent(trigger, 6)));
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, LinuxEvent(trigger, 0, "stdout")));
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, LinuxEvent(trigger + " private", 0)));
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, LinuxEvent("Lid opened.", -1, "journal", "other.service")));
        Assert.Null(WakeSourceReader.ParseLinux(Sleep, "{}"));
        var irq = LinuxEvent(trigger, -4);
        Assert.Equal("IRQ 9", WakeSourceReader.ParseLinux(Sleep, irq));
        var lid = LinuxEvent("Lid opened.", -2, "journal", "systemd-logind.service");
        Assert.Equal("Lid opened", WakeSourceReader.ParseLinux(Sleep, irq + "\n" + lid));
        Assert.Equal("Power button", WakeSourceReader.ParseLinux(Sleep, LinuxEvent("Power key pressed.", 0, "journal", "systemd-logind.service")));
    }
}
