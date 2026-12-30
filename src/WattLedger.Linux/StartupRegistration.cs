using System.Reflection;
using System.Text;

namespace WattLedger.Linux;

internal enum StartupState { Disabled, Enabled, NeedsRepair, Unavailable }

internal static class StartupRegistration
{
    public static string EntryPath
    {
        get
        {
            var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(configHome) || !Path.IsPathRooted(configHome))
            {
                configHome = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            }

            return Path.Combine(configHome, "autostart", "wattledger.desktop");
        }
    }

    public static bool IsEnabled => ReadState(null, checkCommand: false) == StartupState.Enabled;

    public static StartupState GetState(string? databasePath = null) => ReadState(databasePath, checkCommand: true);

    private static StartupState ReadState(string? databasePath, bool checkCommand)
    {
        try
        {
            var lines = File.ReadAllLines(EntryPath);
            var expected = checkCommand ? BuildExecValue(GetLaunchArguments(databasePath)) : null;
            return Classify(lines, expected);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return StartupState.Disabled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return StartupState.Unavailable;
        }
    }

    internal static StartupState Classify(IEnumerable<string> lines, string? expectedExec)
    {
        // A desktop action can contain its own Exec. Only the primary group controls login.
        var inEntry = false;
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var text = line.Trim();
            if (text.StartsWith('['))
            {
                if (inEntry) break;
                inEntry = text == "[Desktop Entry]";
                continue;
            }
            if (!inEntry || text.StartsWith('#')) continue;
            var separator = text.IndexOf('=');
            if (separator > 0) fields[text[..separator].TrimEnd()] = text[(separator + 1)..].TrimStart();
        }

        if ((bool.TryParse(fields.GetValueOrDefault("Hidden"), out var hidden) && hidden) ||
            (bool.TryParse(fields.GetValueOrDefault("X-GNOME-Autostart-enabled"), out var enabled) && !enabled))
            return StartupState.Disabled;

        var exec = fields.GetValueOrDefault("Exec");
        return fields.GetValueOrDefault("Type") == "Application" && !string.IsNullOrWhiteSpace(exec) &&
               (expectedExec is null || exec == expectedExec)
            ? StartupState.Enabled
            : StartupState.NeedsRepair;
    }

    public static void SetEnabled(bool enabled, string? databasePath = null)
    {
        if (!enabled)
        {
            try { File.Delete(EntryPath); }
            catch (DirectoryNotFoundException) { }
            return;
        }

        WriteEntry(EntryPath, BuildDesktopEntry(GetLaunchArguments(databasePath)));
    }

    internal static void WriteEntry(string path, string entry)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        // Keep the previous entry intact until its replacement is completely written.
        var temporary = Path.Combine(directory, Path.GetRandomFileName());
        var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write);
        try
        {
            using (file)
            {
                file.Write(Encoding.UTF8.GetBytes(entry));
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    private static List<string> GetLaunchArguments(string? databasePath)
    {
        var (program, assemblyPath) = GetLaunchTarget();
        var launchArguments = new List<string> { program };
        if (assemblyPath is not null) launchArguments.Add(assemblyPath);
        launchArguments.Add("--tray");
        launchArguments.Add($"--backend={DesktopBackendOptions.StartupPreference.ToString().ToLowerInvariant()}");
        if (!string.IsNullOrWhiteSpace(databasePath))
        {
            launchArguments.Add("--db");
            launchArguments.Add(databasePath);
        }

        return launchArguments;
    }

    internal static string BuildDesktopEntry(IEnumerable<string> arguments)
    {
        var exec = BuildExecValue(arguments);
        // Desktop entry files are LF-separated by spec; AppendLine would emit CRLF on Windows.
        return new StringBuilder()
            .Append("[Desktop Entry]\n")
            .Append("Type=Application\n")
            .Append("Name=WattLedger\n")
            .Append("Comment=Local battery energy journal\n")
            .Append($"Exec={exec}\n")
            .Append("Terminal=false\n")
            .Append("X-GNOME-Autostart-enabled=true\n")
            .ToString();
    }

    internal static string DesktopQuote(string value)
    {
        if (value.Contains('\n') || value.Contains('\r') || value.Contains('\0'))
        {
            throw new ArgumentException("Desktop entry arguments cannot contain newlines or NUL.", nameof(value));
        }

        var escaped = value.Replace("%", "%%", StringComparison.Ordinal)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    internal static string BuildExecValue(IEnumerable<string> arguments) =>
        DesktopValueEscape(string.Join(" ", arguments.Select(DesktopQuote)));

    private static string DesktopValueEscape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal);

    private static (string Program, string? AssemblyPath) GetLaunchTarget()
    {
        var program = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate the running executable.");
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var assemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
            if (string.IsNullOrWhiteSpace(assemblyName))
            {
                throw new InvalidOperationException("Could not locate the application assembly for startup registration.");
            }

            var assembly = Path.Combine(AppContext.BaseDirectory, $"{assemblyName}.dll");
            if (!File.Exists(assembly))
            {
                throw new InvalidOperationException($"The application assembly was not found at {assembly}.");
            }

            return (program, assembly);
        }

        return (program, null);
    }
}
