using System.ComponentModel;
using System.Diagnostics;

namespace WattLedger.Linux;

internal static class DesktopMotion
{
    // A single, bounded lookup at startup. Desktops without a common
    // animation setting can opt out through the environment.
    internal static async Task<bool> IsEnabledAsync()
    {
        if (Environment.GetEnvironmentVariable("WATTLEDGER_REDUCE_MOTION") == "1")
            return false;

        const string settings = "/usr/bin/gsettings";
        if (!OperatingSystem.IsLinux() || !File.Exists(settings)) return true;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(settings)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "get", "org.gnome.desktop.interface", "enable-animations" }
            });
            if (process is null) return false;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                return process.ExitCode != 0 || (await process.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false)) == "true";
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill();
                return false;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
