using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ServerSecurityAdvancedModelTests
{
    internal static ServerConfigurationSnapshot Sample(
        ServerSecuritySettings? security = null, ServerAdvancedSettings? advanced = null)
    {
        var basic = ServerConfigurationModelTests.Sample();
        return basic with
        {
            Options =
            [
                .. basic.Options,
                new("common criteria compliance enabled", 0, 0, 0, 1, false, true),
                new("c2 audit mode", 0, 0, 0, 1, false, true),
                new("cross db ownership chaining", 0, 0, 0, 1, true, false),
                new("contained database authentication", 0, 0, 0, 1, true, false),
                new("filestream access level", 0, 0, 0, 2, true, false),
                new("nested triggers", 1, 1, 0, 1, true, false),
                new("blocked process threshold (s)", 0, 0, 0, 86400, true, true),
                new("priority boost", 0, 0, 0, 1, false, true),
                new("cursor threshold", -1, -1, -1, 2147483647, true, true),
                new("default full-text language", 1033, 1033, 0, 2147483647, true, true),
                new("default language", 0, 0, 0, 9999, true, false),
                new("max text repl size (B)", 65536, 65536, -1, 2147483647, true, false),
                new("optimize for ad hoc workloads", 0, 0, 0, 1, true, true),
                new("scan for startup procs", 0, 0, 0, 1, false, true),
                new("two digit year cutoff", 2049, 2049, 1753, 9999, true, true),
                new("lightweight pooling", 0, 0, 0, 1, false, true),
                new("network packet size (B)", 4096, 4096, 512, 32767, true, true),
                new("remote login timeout (s)", 10, 10, 0, 2147483647, true, false),
                new("cost threshold for parallelism", 5, 5, 0, 32767, true, true),
                new("locks", 0, 0, 5000, 2147483647, false, true),
                new("max degree of parallelism", 0, 0, 0, 32767, true, true),
                new("query wait (s)", -1, -1, -1, 2147483647, true, true)
            ],
            Security = security ?? new ServerSecuritySettings(ServerAuthenticationMode.Mixed, ServerLoginAuditing.FailedOnly, null),
            Advanced = advanced ?? new ServerAdvancedSettings("MSSQLSERVER", null,
                [new(0, "English"), new(1, "German")], [])
        };
    }

    private static string Localize(string key) => key switch
    {
        "ServerPropertiesValueOutOfRange" => "The value {0} for '{1}' must be between {2} and {3}.",
        "ServerPropertiesValueNotNumber" => "'{0}' is not a valid number for {1}.",
        "ServerAdvancedLocks" => "Locks",
        _ => key
    };

    private static ServerConfigurationModel Loaded(ServerSecuritySettings? security = null, ServerAdvancedSettings? advanced = null)
    {
        var model = new ServerConfigurationModel();
        model.Load(Sample(security, advanced));
        return model;
    }

    [Fact]
    public void DLG003_9_ChangingAuthenticationModeWritesLoginModeAndRequiresRestart()
    {
        var model = Loaded();
        Assert.Equal(ServerAuthenticationMode.Mixed, model.AuthenticationMode);
        Assert.False(model.HasChanges);

        model.AuthenticationMode = ServerAuthenticationMode.Windows;

        Assert.True(model.HasChanges);
        Assert.True(model.ChangesStartupSecurity);
        Assert.True(model.RequiresRestart);
        Assert.Equal(
            "EXEC master.dbo.xp_instance_regwrite N'HKEY_LOCAL_MACHINE', N'Software\\Microsoft\\MSSQLServer\\MSSQLServer', N'LoginMode', REG_DWORD, 1;\n",
            model.BuildScript()!.ReplaceLineEndings("\n"));

        model.AuthenticationMode = ServerAuthenticationMode.Mixed;
        Assert.False(model.HasChanges);
        Assert.False(model.RequiresRestart);
    }

    [Fact]
    public void DLG003_7_5_ChangingLoginAuditingWritesAuditLevelAndRequiresRestart()
    {
        var model = Loaded();
        model.LoginAuditing = ServerLoginAuditing.Both;

        Assert.True(model.RequiresRestart);
        Assert.Contains("N'AuditLevel', REG_DWORD, 3;", model.BuildScript(), StringComparison.Ordinal);
    }

    [Fact]
    public void DLG003_7_5_WriteCheckDetectsARegistryValueTheServerDidNotKeep()
    {
        var model = Loaded();
        model.AuthenticationMode = ServerAuthenticationMode.Windows;

        Assert.False(model.IsStartupSecurityKept(new(ServerAuthenticationMode.Mixed, ServerLoginAuditing.FailedOnly, null)));
        Assert.True(model.IsStartupSecurityKept(new(ServerAuthenticationMode.Windows, ServerLoginAuditing.FailedOnly, null)));
    }

    [Fact]
    public void DLG003_11_SecurityOptionsScriptCommonCriteriaC2AndCrossDbChaining()
    {
        var model = Loaded();
        model.SetValue(ServerConfigurationNames.CommonCriteriaCompliance, 1);
        model.SetValue(ServerConfigurationNames.C2AuditMode, 1);
        model.SetValue(ServerConfigurationNames.CrossDbOwnershipChaining, 1);

        var script = model.BuildScript()!.ReplaceLineEndings("\n");

        Assert.Equal(
            "EXEC sys.sp_configure N'show advanced options', N'1'; RECONFIGURE WITH OVERRIDE;\n" +
            "EXEC sys.sp_configure N'common criteria compliance enabled', N'1';\n" +
            "EXEC sys.sp_configure N'c2 audit mode', N'1';\n" +
            "EXEC sys.sp_configure N'cross db ownership chaining', N'1';\n" +
            "RECONFIGURE WITH OVERRIDE;\n" +
            "EXEC sys.sp_configure N'show advanced options', N'0'; RECONFIGURE WITH OVERRIDE;\n",
            script);
        Assert.True(model.RequiresRestart);
    }

    [Fact]
    public void DLG003_11_ProxyAccountRequiresNameAndPasswordAndScriptHidesThePassword()
    {
        var model = Loaded();
        model.ProxyEnabled = true;
        Assert.Equal("ServerPropertiesProxyAccountRequired", model.ValidateSecurity(Localize));
        model.ProxyAccount = "svc_o'brien";
        Assert.Equal("ServerPropertiesProxyPasswordRequired", model.ValidateSecurity(Localize));
        model.ProxyPassword = "S3cret!";
        Assert.Null(model.ValidateSecurity(Localize));

        Assert.Contains("EXEC sys.sp_xp_cmdshell_proxy_account N'svc_o''brien', N'********';", model.BuildScript(), StringComparison.Ordinal);
        Assert.DoesNotContain("S3cret!", model.BuildScript(), StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_xp_cmdshell_proxy_account N'svc_o''brien', N'S3cret!';",
            model.BuildScript(includeSecrets: true), StringComparison.Ordinal);
        Assert.False(model.RequiresRestart);
    }

    [Fact]
    public void DLG003_11_DisablingAnExistingProxyDropsTheCredential()
    {
        var model = Loaded(new ServerSecuritySettings(ServerAuthenticationMode.Mixed, ServerLoginAuditing.FailedOnly, "svc"));
        Assert.True(model.ProxyEnabled);
        Assert.Equal("svc", model.ProxyAccount);
        Assert.False(model.HasChanges);

        model.ProxyEnabled = false;

        Assert.Null(model.ValidateSecurity(Localize));
        Assert.Equal("EXEC sys.sp_xp_cmdshell_proxy_account NULL;\n", model.BuildScript()!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void DLG003_4_AdvancedGridListsVersion22CategoriesAndRowsInOrder()
    {
        var model = Loaded();
        var grid = new ServerAdvancedGridModel(model);

        var entries = grid.Build(key => key, running: false);

        Assert.Equal(
            ["Containment", "Filestream", "Miscellaneous", "Network", "Parallelism"],
            entries.Select(entry => entry.Category.Id).Distinct().ToArray());
        Assert.Equal(21, entries.Count);
        Assert.Equal("MSSQLSERVER", entries.Single(entry => entry.Id == "FilestreamShareName").Value);
        Assert.Equal(PropertyEditorKind.ReadOnly, entries.Single(entry => entry.Id == "FilestreamShareName").Editor);
        Assert.Equal(PropertyEditorKind.Boolean, entries.Single(entry => entry.Id == "AllowTriggersToFireOthers").Editor);
        Assert.Equal("True", entries.Single(entry => entry.Id == "AllowTriggersToFireOthers").Value);
        Assert.Equal(PropertyEditorKind.Choice, entries.Single(entry => entry.Id == "DefaultLanguage").Editor);
        // Full-text search not installed: upgrade option read-only, full-text language typed as an LCID.
        Assert.Equal(PropertyEditorKind.ReadOnly, entries.Single(entry => entry.Id == "FullTextUpgradeOption").Editor);
        Assert.Equal(PropertyEditorKind.Text, entries.Single(entry => entry.Id == "DefaultFullTextLanguage").Editor);
        Assert.Equal("2049", entries.Single(entry => entry.Id == "TwoDigitYearCutoff").Value);
    }

    [Fact]
    public void DLG003_4_AdvancedEditsScriptSpConfigureAndValidateRanges()
    {
        var model = Loaded();
        var grid = new ServerAdvancedGridModel(model);
        var entries = grid.Build(Localize, running: false);

        entries.Single(entry => entry.Id == "CostThresholdForParallelism").Value = "50";
        entries.Single(entry => entry.Id == "AllowTriggersToFireOthers").Value = "False";
        entries.Single(entry => entry.Id == "FilestreamAccessLevel").Value = "2";

        var script = model.BuildScript()!;
        Assert.Contains("EXEC sys.sp_configure N'cost threshold for parallelism', N'50';", script, StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_configure N'nested triggers', N'0';", script, StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_configure N'filestream access level', N'2';", script, StringComparison.Ordinal);
        Assert.Null(grid.Validate(Localize));

        entries.Single(entry => entry.Id == "Locks").Value = "abc";
        Assert.Equal("'abc' is not a valid number for Locks.", grid.Validate(Localize));
        entries.Single(entry => entry.Id == "Locks").Value = "0";
        Assert.Null(grid.Validate(Localize));
        entries.Single(entry => entry.Id == "Locks").Value = "100";
        Assert.Equal("The value 100 for 'locks' must be between 5000 and 2147483647.", grid.Validate(Localize));
    }

    [Fact]
    public void DLG003_7_2_AdvancedRunningValuesAreReadOnlyAndPendingEditsSurvive()
    {
        var model = Loaded();
        var grid = new ServerAdvancedGridModel(model);
        grid.Build(Localize, running: false).Single(entry => entry.Id == "MaxDegreeOfParallelism").Value = "4";

        var running = grid.Build(Localize, running: true);
        Assert.All(running, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal("0", running.Single(entry => entry.Id == "MaxDegreeOfParallelism").Value);

        var configured = grid.Build(Localize, running: false);
        Assert.Equal("4", configured.Single(entry => entry.Id == "MaxDegreeOfParallelism").Value);
    }

    [Fact]
    public void DLG003_4_FullTextUpgradeOptionScriptsSpFulltextServiceWhenInstalled()
    {
        var model = Loaded(advanced: new ServerAdvancedSettings(null, 2, [], [new(1033, "English")]));
        var grid = new ServerAdvancedGridModel(model);
        var entries = grid.Build(key => key, running: false);
        var upgrade = entries.Single(entry => entry.Id == "FullTextUpgradeOption");
        Assert.Equal(PropertyEditorKind.Choice, upgrade.Editor);
        Assert.Equal(["2", "0", "1"], upgrade.Choices.Select(choice => choice.Value).ToArray());

        upgrade.Value = "0";

        Assert.Equal("EXEC sys.sp_fulltext_service N'upgrade_option', 0;\n", model.BuildScript()!.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void DLG003_6_AdvancedPropertyGridResetRestoresConfiguredValueAndClearsInvalidText()
    {
        var model = Loaded();
        var grid = new ServerAdvancedGridModel(model);
        var entries = grid.Build(Localize, running: false);

        var locks = entries.Single(entry => entry.Id == "Locks");
        Assert.True(locks.CanReset);
        Assert.False(entries.Single(entry => entry.Id == "FilestreamShareName").CanReset);
        locks.Value = "abc";
        Assert.NotNull(grid.Validate(Localize));

        locks.Reset();

        Assert.Equal("0", locks.Value);
        Assert.Null(grid.Validate(Localize));
        Assert.False(model.HasChanges);
    }
}
