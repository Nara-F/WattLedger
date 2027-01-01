using System.Diagnostics;

namespace WattLedger.Linux;

internal static class GnomePreviewInstaller
{
    internal const string Uuid = "tray-preview@wattledger.local";
    public static bool IsGnome => Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.Split(':')
        .Contains("GNOME", StringComparer.OrdinalIgnoreCase) == true;

    private static string DataHome => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } data
        && Path.IsPathFullyQualified(data) ? data :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

    private static string PendingFile => Path.Combine(DataHome, "gnome-shell", "extensions", Uuid, ".pending-enable");
    public static bool Pending => File.Exists(PendingFile);

    internal static void Install(string dataHome)
    {
        var directory = Path.Combine(dataHome, "gnome-shell", "extensions", Uuid);
        Directory.CreateDirectory(directory);
        foreach (var name in new[] { "extension.js", "metadata.json" })
        {
            using var resource = typeof(GnomePreviewInstaller).Assembly
                .GetManifestResourceStream("WattLedger.GnomePreview." + name)
                ?? throw new InvalidOperationException(name);
            var target = Path.Combine(directory, name);
            var temp = target + "." + Guid.NewGuid().ToString("N");
            try
            {
                using (var file = File.Create(temp)) resource.CopyTo(file);
                File.Move(temp, target, overwrite: true);
            }
            finally { File.Delete(temp); }
        }
    }

    // The shell may not discover a newly installed extension until the next login.
    public static async Task<bool> SetEnabledAsync(bool enabled)
    {
        if (enabled) Install(DataHome);
        else if (Pending) File.Delete(PendingFile);

        using var process = Process.Start(new ProcessStartInfo("gnome-extensions")
        {
            UseShellExecute = false,
            ArgumentList = { enabled ? "enable" : "disable", Uuid }
        }) ?? throw new InvalidOperationException("gnome-extensions");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw new TimeoutException("gnome-extensions");
        }
        // Only retry an explicit request that the shell has not discovered yet.
        // Never re-enable an extension the user later disabled in GNOME.
        if (enabled && process.ExitCode != 0) File.WriteAllText(PendingFile, "");
        else if (Pending) File.Delete(PendingFile);
        return process.ExitCode == 0;
    }
}
