using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ServerConfigurationModelTests
{
    internal static ServerConfigurationSnapshot Sample(long showAdvanced = 0) => new(
    [
        new("show advanced options", showAdvanced, showAdvanced, 0, 1, true, false),
        new("min server memory (MB)", 0, 16, 0, 2147483647, true, true),
        new("max server memory (MB)", 2147483647, 2147483647, 128, 2147483647, true, true),
        new("index create memory (KB)", 0, 0, 704, 2147483647, true, true),
        new("min memory per query (KB)", 1024, 1024, 512, 2147483647, true, true),
        new("user connections", 0, 0, 0, 32767, false, true),
        new("query governor cost limit", 0, 0, 0, 2147483647, true, true),
        new("user options", 0, 0, 0, 32767, true, false),
        new("remote access", 1, 1, 0, 1, false, false),
        new("remote query timeout (s)", 600, 600, 0, 2147483647, true, false),
        new("remote proc trans", 0, 0, 0, 1, true, false),
        new("fill factor (%)", 0, 0, 0, 100, false, true),
        new("media retention", 0, 0, 0, 365, false, true),
        new("backup compression default", 0, 0, 0, 1, true, false),
        new("backup checksum default", 0, 0, 0, 1, true, false),
        new("recovery interval (min)", 0, 0, 0, 32767, true, true)
    ], new ServerDefaultLocations("/var/opt/mssql/data/", "/var/opt/mssql/data/", "/var/opt/mssql/data"));

    private static string Localize(string key) => key switch
    {
        "ServerPropertiesValueOutOfRange" => "The value {0} for '{1}' must be between {2} and {3}.",
        "ServerPropertiesMinMemoryGreaterThanMax" => "Minimum server memory ({0} MB) cannot be greater than maximum server memory ({1} MB).",
        _ => key
    };

    private static ServerConfigurationModel Loaded(long showAdvanced = 0)
    {
        var model = new ServerConfigurationModel();
        model.Load(Sample(showAdvanced));
        return model;
    }

    [Fact]
    public void DLG003_4_MaxServerMemoryScriptIsSpConfigureFollowedByReconfigureInsideAdvancedBracket()
    {
        var model = Loaded();
        model.SetValue("max server memory (MB)", 8192);

        var script = model.BuildScript();

        Assert.Equal(
            "EXEC sys.sp_configure N'show advanced options', N'1'; RECONFIGURE WITH OVERRIDE;\n" +
            "EXEC sys.sp_configure N'max server memory (MB)', N'8192';\n" +
            "RECONFIGURE WITH OVERRIDE;\n" +
            "EXEC sys.sp_configure N'show advanced options', N'0'; RECONFIGURE WITH OVERRIDE;\n",
            script!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void DLG003_4_AdvancedBracketIsOmittedWhenAlreadyShownOrOptionIsBasic()
    {
        var shown = Loaded(showAdvanced: 1);
        shown.SetValue("max server memory (MB)", 4096);
        Assert.DoesNotContain("show advanced options", shown.BuildScript(), StringComparison.Ordinal);

        var basic = Loaded();
        basic.SetValue("remote query timeout (s)", 300);
        Assert.Equal(
            "EXEC sys.sp_configure N'remote query timeout (s)', N'300';\nRECONFIGURE WITH OVERRIDE;\n",
            basic.BuildScript()!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void DLG003_4_ResettingAValueClearsTheChange()
    {
        var model = Loaded();
        model.SetValue("max server memory (MB)", 8192);
        Assert.True(model.HasChanges);

        model.SetValue("max server memory (MB)", 2147483647);
        Assert.False(model.HasChanges);
        Assert.Null(model.BuildScript());
    }

    [Fact]
    public void DLG003_7_MinimumMemoryGreaterThanMaximumIsRejected()
    {
        var model = Loaded();
        model.SetValue("min server memory (MB)", 4096);
        model.SetValue("max server memory (MB)", 2048);

        var message = model.Validate(ServerConfigurationNames.MemoryPage, Localize);

        Assert.Equal("Minimum server memory (4096 MB) cannot be greater than maximum server memory (2048 MB).", message);
    }

    [Fact]
    public void DLG003_5_ValuesOutsideTheServerRangeAreRejected()
    {
        var model = Loaded();
        model.SetValue("fill factor (%)", 120);

        var message = model.Validate(ServerConfigurationNames.DatabaseSettingsPage, Localize);

        Assert.Equal("The value 120 for 'fill factor (%)' must be between 0 and 100.", message);
        Assert.Null(model.Validate(ServerConfigurationNames.MemoryPage, Localize));
    }

    [Fact]
    public void DLG003_5_ZeroIsAcceptedForIndexCreationMemoryAndQueryGovernor()
    {
        var model = Loaded();
        model.SetValue("index create memory (KB)", 2048);
        model.SetValue("index create memory (KB)", 0);
        model.SetValue("query governor cost limit", 300);
        Assert.Null(model.Validate(ServerConfigurationNames.Editable, Localize));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 704)]
    [InlineData(703, 704)]
    [InlineData(704, 704)]
    [InlineData(5000, 5000)]
    public void DLG003_4_IndexCreationMemoryBelowFloorIsReplacedBy704(long value, long expected) =>
        Assert.Equal(expected, ServerConfigurationModel.NormalizeIndexCreateMemory(value));

    [Fact]
    public void DLG003_9_UserOptionsIsWrittenAsTheBitMaskOfCheckedOptions()
    {
        var model = Loaded();
        model.SetUserOption(2, true);
        model.SetUserOption(256, true);
        model.SetUserOption(16384, true);

        Assert.Equal(2 + 256 + 16384, model.GetValue("user options"));
        Assert.Contains("EXEC sys.sp_configure N'user options', N'16642';", model.BuildScript(), StringComparison.Ordinal);
        Assert.DoesNotContain("show advanced options", model.BuildScript(), StringComparison.Ordinal);

        model.SetUserOption(256, false);
        Assert.Equal(2 + 16384, model.GetValue("user options"));
        Assert.Equal(15, ServerConfigurationNames.DefaultConnectionOptions.Count);
    }

    [Fact]
    public void DLG003_5_AnsiNullDefaultOnAndOffTogetherAreRejected()
    {
        var model = Loaded();
        model.SetUserOption(ServerConfigurationNames.AnsiNullDefaultOnBit, true);
        model.SetUserOption(ServerConfigurationNames.AnsiNullDefaultOffBit, true);

        Assert.Equal("ServerPropertiesAnsiNullDefaultConflict",
            model.Validate(ServerConfigurationNames.ConnectionsPage, Localize));
    }

    [Fact]
    public void DLG003_9_DefaultLocationsAreWrittenThroughTheInstanceRegistry()
    {
        var model = Loaded();
        model.SetLocation(ServerDefaultLocationKind.Log, "/var/opt/mssql/log");
        model.SetLocation(ServerDefaultLocationKind.Data, "/var/opt/mssql/data/");

        Assert.Equal(
            "EXEC master.dbo.xp_instance_regwrite N'HKEY_LOCAL_MACHINE', N'Software\\Microsoft\\MSSQLServer\\MSSQLServer', N'DefaultLog', REG_SZ, N'/var/opt/mssql/log';\n",
            model.BuildScript()!.ReplaceLineEndings("\n"));
        Assert.True(model.RequiresRestart);

        model.SetLocation(ServerDefaultLocationKind.Backup, "  ");
        Assert.Equal("ServerPropertiesDefaultLocationRequired",
            model.Validate(ServerConfigurationNames.DatabaseSettingsPage, Localize, includeLocations: true));
    }

    [Fact]
    public void DLG003_7_RestartIsRequiredOnlyForStaticOptions()
    {
        var model = Loaded();
        model.SetValue("max server memory (MB)", 8192);
        Assert.False(model.RequiresRestart);

        model.SetValue("remote access", 0);
        Assert.True(model.RequiresRestart);
    }

    [Fact]
    public void DLG003_7_RunningValuesComeFromValueInUse()
    {
        var model = Loaded();
        model.SetValue("min server memory (MB)", 512);

        Assert.Equal(512, model.GetValue("min server memory (MB)"));
        Assert.Equal(16, model.GetRunningValue("min server memory (MB)"));
    }
}
