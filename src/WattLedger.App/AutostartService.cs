using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using Microsoft.Win32;
using WattLedger.Core.Storage;

namespace WattLedger.App;

internal enum StartupState { Disabled, Enabled, NeedsRepair, Unavailable }

internal static class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WattLedger";

    [SupportedOSPlatform("windows")]
    public static bool IsEnabled => ReadState(null, checkCommand: false) == StartupState.Enabled;

    // This is the per-user registration. Windows Startup Apps can still suppress it.
    [SupportedOSPlatform("windows")]
    public static StartupState GetState(string? databasePath = null) => ReadState(databasePath, checkCommand: true);

    [SupportedOSPlatform("windows")]
    private static StartupState ReadState(string? databasePath, bool checkCommand)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            var value = key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value is null) return StartupState.Disabled;
            return Classify(value, checkCommand ? CurrentCommand(databasePath) : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   System.Security.SecurityException or InvalidOperationException or ArgumentException)
        {
            return StartupState.Unavailable;
        }
    }

    internal static StartupState Classify(object? value, string? expectedCommand) => value switch
    {
        null => StartupState.Disabled,
        string command when !string.IsNullOrWhiteSpace(command) && (expectedCommand is null ||
            command.Equals(expectedCommand, StringComparison.OrdinalIgnoreCase)) => StartupState.Enabled,
        _ => StartupState.NeedsRepair
    };

    [SupportedOSPlatform("windows")]
    public static void SetEnabled(bool enabled, string? databasePath = null)
    {
        if (!enabled)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            existing?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        var command = CurrentCommand(databasePath);
        // The documented limit applies to the entire Run value, including arguments.
        if (command.Length > 260)
            throw new InvalidOperationException("Windows login commands cannot exceed 260 characters. Use a shorter application or database path.");

        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true)
                        ?? throw new InvalidOperationException("Cannot open the Windows startup registry key.");
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    private static string CurrentCommand(string? databasePath)
    {
        var processPath = Environment.ProcessPath
                          ?? throw new InvalidOperationException("Cannot determine the WattLedger executable path.");
        string? assemblyPath = null;
        if (Path.GetFileName(processPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            var entryName = Assembly.GetEntryAssembly()?.GetName().Name;
            assemblyPath = Path.Combine(AppContext.BaseDirectory, entryName + ".dll");
            if (string.IsNullOrWhiteSpace(entryName) || !File.Exists(assemblyPath))
                throw new InvalidOperationException("Cannot locate the WattLedger assembly for login.");
        }
        // Keep previous registrations valid and avoid spending the Run budget on the default path.
        if (string.Equals(databasePath, LedgerDatabase.DefaultDatabasePath, StringComparison.OrdinalIgnoreCase))
            databasePath = null;
        return BuildCommand(processPath, assemblyPath, databasePath);
    }

    internal static string BuildCommand(string program, string? assemblyPath, string? databasePath)
    {
        static string QuoteFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.EndsWith('\\') || path.IndexOfAny(['"', '\r', '\n', '\0']) >= 0)
                throw new ArgumentException("Invalid file path for Windows login.", nameof(path));
            return $"\"{path}\"";
        }

        var command = QuoteFile(program);
        if (assemblyPath is not null) command += " " + QuoteFile(assemblyPath);
        command += " --tray";
        if (databasePath is not null) command += " --db " + QuoteFile(databasePath);
        return command;
    }
}
