using WattLedger.App;

namespace WattLedger.App.Tests;

public sealed class AutostartServiceTests
{
    [Fact]
    public void PublishedAppKeepsTheExistingTrayCommand()
    {
        const string program = @"C:\Apps\Watt Ledger\WattLedger.exe";
        var command = AutostartService.BuildCommand(program, null, null);
        Assert.Equal($"\"{program}\" --tray", command);
        Assert.Equal(StartupState.Enabled, AutostartService.Classify(command.ToUpperInvariant(), command));
        Assert.Equal(StartupState.Disabled, AutostartService.Classify(null, command));
        Assert.Equal(StartupState.NeedsRepair, AutostartService.Classify("", command));
        Assert.Equal(StartupState.NeedsRepair, AutostartService.Classify(1, command));
        Assert.Equal(StartupState.NeedsRepair, AutostartService.Classify(command.Replace("Apps", "Old"), command));
    }

    [Fact]
    public void DotnetLaunchPreservesTheAssemblyAndCustomDatabaseAsSeparateArguments()
    {
        const string host = @"C:\Program Files\dotnet\dotnet.exe";
        const string assembly = @"C:\My Apps\WattLedger.dll";
        const string database = @"D:\能耗记录\50% test.db";
        var command = AutostartService.BuildCommand(host, assembly, database);
        Assert.Equal($"\"{host}\" \"{assembly}\" --tray --db \"{database}\"", command);
        var previous = AutostartService.BuildCommand(host, assembly, null);
        Assert.Equal(StartupState.NeedsRepair, AutostartService.Classify(previous, command));
    }

    [Theory]
    [InlineData("bad\"name")]
    [InlineData("broken\nline")]
    [InlineData("directory\\")]
    [InlineData("embedded\0null")]
    public void InvalidFilePathsAreRejectedBeforeRegistration(string path)
    {
        Assert.Throws<ArgumentException>(() => AutostartService.BuildCommand("WattLedger.exe", null, path));
    }
}
