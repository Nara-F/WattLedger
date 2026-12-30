using WattLedger.Linux;

namespace WattLedger.Linux.Tests;

public sealed class StartupRegistrationTests
{
    private static readonly string[] Arguments = ["/opt/Watt Ledger/app", "--tray", "--backend=auto", "--db", "/tmp/50% 能耗.db"];

    [Fact]
    public void EntryMatchesTheCurrentApplicationBackendAndDatabaseOnly()
    {
        var lines = StartupRegistration.BuildDesktopEntry(Arguments).Split('\n');
        var expected = StartupRegistration.BuildExecValue(Arguments);
        Assert.Equal(StartupState.Enabled, StartupRegistration.Classify(lines, expected));
        foreach (var index in new[] { 0, 2, 4 })
        {
            var changed = (string[])Arguments.Clone();
            changed[index] += "-changed";
            Assert.Equal(StartupState.NeedsRepair, StartupRegistration.Classify(lines, StartupRegistration.BuildExecValue(changed)));
        }
    }

    [Theory]
    [InlineData("Hidden = true")]
    [InlineData("X-GNOME-Autostart-enabled=false")]
    public void DisabledEntriesRemainOffEvenIfTheExecutableMoved(string flag)
    {
        string[] lines = ["[Desktop Entry]", "Type=Application", "Exec=old", flag];
        Assert.Equal(StartupState.Disabled, StartupRegistration.Classify(lines, "current"));
    }

    [Fact]
    public void DesktopActionsCannotSupplyOrReplaceTheLoginCommand()
    {
        string[] action = ["[Desktop Action Test]", "Exec=current", "Hidden=true"];
        Assert.Equal(StartupState.NeedsRepair, StartupRegistration.Classify(["[Desktop Entry]", "Type=Application", .. action], "current"));
        Assert.Equal(StartupState.Enabled, StartupRegistration.Classify(["[Desktop Entry]", "Type=Application", "Exec=current", .. action], "current"));
    }

    [Fact]
    public void ReplacementLeavesOnlyOneCompleteDesktopFile()
    {
        var temporary = Directory.CreateTempSubdirectory("wattledger-test-");
        try
        {
            var file = Path.Combine(temporary.FullName, "autostart", "wattledger.desktop");
            var entry = StartupRegistration.BuildDesktopEntry(Arguments);
            StartupRegistration.WriteEntry(file, "old");
            StartupRegistration.WriteEntry(file, entry);
            Assert.Equal(entry, File.ReadAllText(file));
            Assert.Single(temporary.GetFiles("*", SearchOption.AllDirectories));
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }
}
