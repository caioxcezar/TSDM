using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class ModuleActionMappingTests
{
    public static TheoryData<SmoObjectFamily> ModuleFamilies => new()
    {
        SmoObjectFamily.View,
        SmoObjectFamily.StoredProcedure,
        SmoObjectFamily.ScalarFunction,
        SmoObjectFamily.TableValuedFunction,
        SmoObjectFamily.Trigger,
        SmoObjectFamily.DatabaseTrigger
    };

    public static TheoryData<SmoObjectFamily> NonModuleFamilies => new()
    {
        SmoObjectFamily.Database,
        SmoObjectFamily.Table,
        SmoObjectFamily.Login,
        SmoObjectFamily.Index,
        SmoObjectFamily.Key,
        SmoObjectFamily.Constraint,
        SmoObjectFamily.Statistics,
        SmoObjectFamily.Synonym,
        SmoObjectFamily.Sequence,
        SmoObjectFamily.Type,
        SmoObjectFamily.Schema,
        SmoObjectFamily.DatabaseRole,
        SmoObjectFamily.ServerRole,
        SmoObjectFamily.User,
        SmoObjectFamily.Session
    };

    [Theory]
    [MemberData(nameof(ModuleFamilies))]
    public void O29_ModuleFamiliesSupportCreateAlterCreateOrAlterDropAndDropAndCreate(SmoObjectFamily family)
    {
        Assert.True(SmoObjectFamilyMetadata.IsModule(family));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Create));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Alter));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.CreateOrAlter));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Drop));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.DropAndCreate));
    }

    [Theory]
    [MemberData(nameof(NonModuleFamilies))]
    public void O29_NonModuleFamiliesDisableAlterAndCreateOrAlter(SmoObjectFamily family)
    {
        Assert.False(SmoObjectFamilyMetadata.IsModule(family));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Create));
        Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Alter));
        Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.CreateOrAlter));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.Drop));
        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(family, SmoDdlAction.DropAndCreate));
    }

    [Fact]
    public void O29_SystemObjectsAndIndexStatisticsDisableAllDdlActions()
    {
        foreach (SmoDdlAction action in Enum.GetValues<SmoDdlAction>())
        {
            Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(
                SmoObjectFamily.StoredProcedure, action, isSystemObject: true));
            Assert.False(SmoObjectFamilyMetadata.IsDdlActionSupported(
                SmoObjectFamily.Statistics, action, isIndexStatistic: true));
        }

        Assert.True(SmoObjectFamilyMetadata.IsDdlActionSupported(
            SmoObjectFamily.Statistics, SmoDdlAction.Create, isIndexStatistic: false));
    }

    [Fact]
    public void O29_AlterAndCreateOrAlterOptionsMapToSmoFlags()
    {
        var withExistence = ScriptingSettings.Default with { CheckObjectExistence = true };

        var alter = ScriptingOptionsMapper.ToSmoAlter(withExistence);
        Assert.True(alter.ScriptForAlter);
        Assert.False(alter.ScriptDrops);
        Assert.False(alter.ScriptForCreateOrAlter);
        Assert.True(alter.IncludeIfNotExists);
        Assert.True(alter.IncludeDatabaseContext);

        // OE-006 §7.6: Modify ignores Check for object existence and never emits DROP.
        var modify = ScriptingOptionsMapper.ToSmoAlter(withExistence, forModify: true);
        Assert.True(modify.ScriptForAlter);
        Assert.False(modify.ScriptDrops);
        Assert.False(modify.ScriptForCreateOrAlter);
        Assert.False(modify.IncludeIfNotExists);

        var createOrAlter = ScriptingOptionsMapper.ToSmoCreateOrAlter(ScriptingSettings.Default);
        Assert.True(createOrAlter.ScriptForCreateOrAlter);
        Assert.False(createOrAlter.ScriptForAlter);
        Assert.False(createOrAlter.ScriptDrops);
        Assert.True(createOrAlter.IncludeDatabaseContext);

        // Verify copy-construction preserves ScriptForAlter and ScriptForCreateOrAlter.
        Assert.True(new ScriptingOptions(alter).ScriptForAlter, "Copy ctor should preserve ScriptForAlter");
        Assert.True(new ScriptingOptions(createOrAlter).ScriptForCreateOrAlter, "Copy ctor should preserve ScriptForCreateOrAlter");
    }

    [Theory]
    [InlineData(SmoDdlAction.Alter)]
    [InlineData(SmoDdlAction.CreateOrAlter)]
    public void O29_UnsupportedDdlActionForTableThrowsNotSupported(SmoDdlAction action)
    {
        var server = new Server();
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptTable(server, "Sales", "dbo", "Orders", ScriptingSettings.Default, action));
    }

    [Fact]
    public void OE006_13_EncryptedExceptionFormatsSpecHeaderAndReason()
    {
        var ex = SmoScriptingException.Encrypted(SmoObjectFamily.StoredProcedure, "dbo.SecretProc");
        Assert.True(ex.IsEncrypted);
        Assert.Equal("Stored Procedure", ex.ObjectType);
        Assert.Equal("dbo.SecretProc", ex.ObjectName);
        Assert.Equal("The text is encrypted.", ex.Reason);
        Assert.Equal("Script failed for Stored Procedure 'dbo.SecretProc'.", ex.Header);
        Assert.Equal("Script failed for Stored Procedure 'dbo.SecretProc'. The text is encrypted.", ex.Message);

        var wrapped = SmoScriptingException.FromException(
            SmoObjectFamily.View,
            "dbo.SecretView",
            new InvalidOperationException(
                "Scripting failed.",
                new InvalidOperationException("Property TextHeader is not available. The text is encrypted.")));
        Assert.True(wrapped.IsEncrypted);
        Assert.Equal("The text is encrypted.", wrapped.Reason);
        Assert.Equal("Script failed for View 'dbo.SecretView'. The text is encrypted.", wrapped.Message);
    }
}
