using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

/// <summary>O-31: Unit tests for Database, Login, ServerRole, User, DatabaseRole and Schema scripting (OE-006 §5).</summary>
public class DatabaseAndSecurityScriptingTests
{
    public static TheoryData<SmoObjectFamily, string> DatabaseAndSecurityFamilies => new()
    {
        { SmoObjectFamily.Database, "Database" },
        { SmoObjectFamily.Login, "Login" },
        { SmoObjectFamily.ServerRole, "Server Role" },
        { SmoObjectFamily.User, "User" },
        { SmoObjectFamily.DatabaseRole, "Database Role" },
        { SmoObjectFamily.Schema, "Schema" }
    };

    [Theory]
    [MemberData(nameof(DatabaseAndSecurityFamilies))]
    public void O31_DatabaseAndSecurityFamiliesMatchAvailabilityMatrix(SmoObjectFamily family, string expectedDisplayType)
    {
        Assert.Equal(expectedDisplayType, SmoObjectFamilyMetadata.GetDisplayTypeName(family));

        // OE-006 §5: CREATE, DROP, DROP And CREATE enabled; ALTER, CREATE OR ALTER disabled.
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Create));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Drop));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.DropAndCreate));
        Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Alter));
        Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.CreateOrAlter));

        // OE-006 §5: All DML and EXECUTE template actions disabled.
        foreach (SmoTemplateAction templateAction in Enum.GetValues<SmoTemplateAction>())
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, templateAction));
    }

    [Theory]
    [InlineData(SmoDdlAction.Alter)]
    [InlineData(SmoDdlAction.CreateOrAlter)]
    public void O31_UnsupportedDdlActionsThrowNotSupported(SmoDdlAction action)
    {
        var server = new Server();

        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptDatabase(server, "Sales", ScriptingSettings.Default, action));
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptLogin(server, "app_login", ScriptingSettings.Default, action));
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptServerRole(server, "app_server_role", ScriptingSettings.Default, action));
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptUser(server, "Sales", "app_user", ScriptingSettings.Default, action));
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptDatabaseRole(server, "Sales", "app_role", ScriptingSettings.Default, action));
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptSchema(server, "Sales", "sales", ScriptingSettings.Default, action));
    }

    [Fact]
    public void O31_EmptyNamesThrowArgumentException()
    {
        var server = new Server();

        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptDatabase(server, " ", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptLogin(server, "", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptServerRole(server, "", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptUser(server, "", "u", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptUser(server, "Sales", "", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptDatabaseRole(server, "", "r", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptDatabaseRole(server, "Sales", "", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptSchema(server, "", "s", ScriptingSettings.Default));
        Assert.Throws<ArgumentException>(() =>
            SmoScripter.ScriptSchema(server, "Sales", "", ScriptingSettings.Default));
    }

    [Fact]
    public void O31_ServerAndDatabaseTargetsFormatDisplayName()
    {
        Assert.Equal("Sales", new SmoObjectTarget(SmoObjectFamily.Database, "Sales", "Sales").DisplayName);
        Assert.Equal("app_login", new SmoObjectTarget(SmoObjectFamily.Login, string.Empty, "app_login").DisplayName);
        Assert.Equal("app_server_role", new SmoObjectTarget(SmoObjectFamily.ServerRole, string.Empty, "app_server_role").DisplayName);
        Assert.Equal("app_user", new SmoObjectTarget(SmoObjectFamily.User, "Sales", "app_user").DisplayName);
        Assert.Equal("app_role", new SmoObjectTarget(SmoObjectFamily.DatabaseRole, "Sales", "app_role").DisplayName);
        Assert.Equal("sales", new SmoObjectTarget(SmoObjectFamily.Schema, "Sales", "sales").DisplayName);
    }

    [Fact]
    public void O31_OptionsMapperEnablesDatabaseRoleMemberships()
    {
        var options = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default);
        Assert.True(options.IncludeDatabaseRoleMemberships);
    }
}
