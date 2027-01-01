using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace WattLedger.Desktop;

internal sealed record UpdateTarget(string Name, string Executable)
{
    internal const string Setup = "wattledger-setup-win-x64.exe";
    internal const string Debian = "wattledger-linux-x64.deb";
    internal const string WindowsZip = "wattledger-desktop-win-x64.zip";
    internal const string LinuxZip = "wattledger-desktop-linux-x64.zip";
    internal static string? RestartOnExit { get; set; }

    private static string InstallerCache => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattLedger", "Updates");

    internal static UpdateTarget? Detect()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || Environment.ProcessPath is not { } exe)
            return null;
        var windows = OperatingSystem.IsWindows();
        var binary = windows ? "WattLedger.exe" : "WattLedger.Linux";
        // Source builds have a companion DLL. Never replace dotnet, a test host or an unpackaged build.
        if (Path.GetFileName(exe) != binary || File.Exists(Path.Combine(AppContext.BaseDirectory,
            windows ? "WattLedger.dll" : "WattLedger.Linux.dll"))) return null;
        if (windows)
        {
            var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WattLedger", binary);
            if (!exe.Equals(installed, StringComparison.OrdinalIgnoreCase)) return new(WindowsZip, exe);
            // Setup can still be running on the first relaunch. Retry cleanup on the next launch.
            try { File.Delete(Path.Combine(InstallerCache, Setup)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new(Setup, exe);
        }
        if (!OperatingSystem.IsLinux()) return null;
        return new(exe == "/usr/lib/wattledger/desktop/WattLedger.Linux" ? Debian : LinuxZip, exe);
    }

    internal sealed record Installation(long Length, DateTime Modified);
    internal sealed class ChangedException : IOException;

    internal Installation? Snapshot()
    {
        try
        {
            var file = new FileInfo(Executable);
            return file.Exists ? new(file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal bool IsUnchanged(Installation? original)
    {
        // A package manager can replace the file while the old recorder keeps running.
        if (original is null) return false;
        if (OperatingSystem.IsLinux() && Executable == Environment.ProcessPath)
        {
            try
            {
                if (new FileInfo("/proc/self/exe").LinkTarget != Executable) return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
        return original == Snapshot();
    }

    // The Windows installer owns relaunch. Other targets can finish recording until the user restarts.
    internal async Task<bool> InstallAsync(string file, Installation? original)
    {
        if (!IsUnchanged(original)) throw new ChangedException();
        switch (Name)
        {
            case Setup:
                Directory.CreateDirectory(InstallerCache);
                var setup = Path.Combine(InstallerCache, Setup);
                File.Move(file, setup, overwrite: true);
                using (var installer = Process.Start(new ProcessStartInfo(setup)
                {
                    UseShellExecute = true,
                    WorkingDirectory = InstallerCache,
                    ArgumentList = { "/UPDATE" }
                }))
                {
                    if (installer is null) throw new IOException();
                    return true;
                }
            case Debian:
                // PolicyKit handles the system password. Never run the desktop as root.
                var command = new ProcessStartInfo("/usr/bin/pkexec")
                {
                    UseShellExecute = false,
                    ArgumentList = { "--disable-internal-agent", "/usr/bin/apt-get", "--no-remove", "-y", "install", file }
                };
                using (var apt = Process.Start(command) ?? throw new IOException())
                {
                    await apt.WaitForExitAsync();
                    if (apt.ExitCode != 0) throw new IOException();
                }
                return false;
            case WindowsZip:
            case LinuxZip:
                await Task.Run(() => ReplacePortable(file, original));
                return false;
            default:
                throw new InvalidDataException();
        }
    }

    private void ReplacePortable(string file, Installation? original)
    {
        // Only the single-file executable is needed. Never extract paths supplied by a ZIP.
        using var zip = ZipFile.OpenRead(file);
        var binary = Name == WindowsZip ? "WattLedger.exe" : "WattLedger.Linux";
        var entry = zip.GetEntry(binary);
        if (entry is null || entry.Length is <= 0 or > 512 * 1024 * 1024) throw new InvalidDataException();
        var staged = Executable + "." + Guid.NewGuid().ToString("N") + ".new";
        try
        {
            entry.ExtractToFile(staged);
            using var lease = new FileStream(Executable + ".update-lock", FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            if (!IsUnchanged(original)) throw new ChangedException();
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(staged, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                File.Move(staged, Executable, overwrite: true);
                return;
            }
            // A running Windows executable can be renamed but cannot be overwritten.
            var backup = Executable + ".wattledger-backup";
            File.Move(Executable, backup, overwrite: true);
            try { File.Move(staged, Executable); }
            catch
            {
                File.Move(backup, Executable);
                throw;
            }
        }
        finally
        {
            File.Delete(staged);
        }
    }

    internal static void RestartIfRequested()
    {
        if (RestartOnExit is not { } exe) return;
        RestartOnExit = null;
        var restart = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
            if (arg != "--tray") restart.ArgumentList.Add(arg);
        try { Process.Start(restart)?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Trace.TraceError("WattLedger could not restart: {0}", ex.Message);
        }
    }
}
