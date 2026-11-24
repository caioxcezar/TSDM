using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class TemplateGeneratorTests
{
    [Fact]
    public void OE006_7_SelectListsEveryColumnOnePerLineBracketQuoted()
    {
        var columns = new SmoTemplateColumn[]
        {
            new("ErrorLogID", "int", IsIdentity: true),
            new("ErrorTime", "datetime"),
            new("UserName", "sysname"),
            new("ErrorMessage", "nvarchar(4000)"),
            new("ComputedHash", "varbinary(32)", IsComputed: true),
            new("RowVer", "timestamp", IsRowVersion: true)
        };

        string script = SmoTemplateGenerator.GenerateSelect(
            "Sales",
            "dbo",
            "ErrorLog",
            columns,
            ScriptingSettings.Default);

        string expected = """
            USE [Sales]
            GO

            SELECT [ErrorLogID]
                  ,[ErrorTime]
                  ,[UserName]
                  ,[ErrorMessage]
                  ,[ComputedHash]
                  ,[RowVer]
              FROM [dbo].[ErrorLog]
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expected, script);
    }

    [Fact]
    public void OE006_8_InsertOmitsIdentityComputedRowVersionAndGeneratedAlways()
    {
        var columns = new SmoTemplateColumn[]
        {
            new("ErrorLogID", "int", IsIdentity: true),
            new("ErrorTime", "datetime"),
            new("UserName", "sysname"),
            new("ErrorMessage", "nvarchar(4000)"),
            new("FullText", "nvarchar(max)", IsComputed: true),
            new("RowVer", "timestamp", IsRowVersion: true),
            new("ValidFrom", "datetime2(7)", IsGeneratedAlways: true)
        };

        string script = SmoTemplateGenerator.GenerateInsert(
            "Sales",
            "dbo",
            "ErrorLog",
            columns,
            ScriptingSettings.Default);

        string expected = """
            USE [Sales]
            GO

            INSERT INTO [dbo].[ErrorLog]
                       ([ErrorTime]
                       ,[UserName]
                       ,[ErrorMessage])
                 VALUES
                       (<ErrorTime, datetime,>
                       ,<UserName, sysname,>
                       ,<ErrorMessage, nvarchar(4000),>)
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expected, script);
        Assert.DoesNotContain("[ErrorLogID]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("[FullText]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("[RowVer]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("[ValidFrom]", script, StringComparison.Ordinal);
    }

    [Fact]
    public void OE006_8_InsertWithOnlyGeneratedColumnsEmitsDefaultValues()
    {
        var columns = new SmoTemplateColumn[]
        {
            new("Id", "int", IsIdentity: true),
            new("Doubled", "int", IsComputed: true)
        };

        string script = SmoTemplateGenerator.GenerateInsert(
            "Sales",
            "dbo",
            "SequenceOnly",
            columns,
            ScriptingSettings.Default);

        string expected = """
            USE [Sales]
            GO

            INSERT INTO [dbo].[SequenceOnly] DEFAULT VALUES
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expected, script);
    }

    [Fact]
    public void OE006_9_ExecuteTwoParametersDeclaresBothAndPassesThem()
    {
        var parameters = new SmoTemplateParameter[]
        {
            new("@StartProductID", "int"),
            new("@CheckDate", "datetime")
        };

        string script = SmoTemplateGenerator.GenerateExecute(
            "AdventureWorks",
            "dbo",
            "uspGetBillOfMaterials",
            parameters,
            ScriptingSettings.Default);

        string expected = """
            USE [AdventureWorks]
            GO

            DECLARE @RC int
            DECLARE @StartProductID int
            DECLARE @CheckDate datetime

            -- TODO: Set parameter values here.

            EXECUTE @RC = [dbo].[uspGetBillOfMaterials]
               @StartProductID
              ,@CheckDate
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expected, script);
    }

    [Fact]
    public void OE006_9_ExecuteHandlesOutputReadOnlyAndNoParameters()
    {
        var parameters = new SmoTemplateParameter[]
        {
            new("@Items", "[dbo].[ItemIdList]", IsReadOnly: true),
            new("@ProcessedCount", "int", IsOutput: true)
        };

        string withParams = SmoTemplateGenerator.GenerateExecute(
            "Sales",
            "dbo",
            "uspProcessItems",
            parameters,
            ScriptingSettings.Default);

        Assert.Contains("DECLARE @Items [dbo].[ItemIdList]\n", withParams, StringComparison.Ordinal);
        Assert.Contains("DECLARE @ProcessedCount int\n", withParams, StringComparison.Ordinal);
        Assert.Contains("   @Items\n  ,@ProcessedCount OUTPUT\n", withParams, StringComparison.Ordinal);

        string noParams = SmoTemplateGenerator.GenerateExecute(
            "Sales",
            "dbo",
            "uspPing",
            [],
            ScriptingSettings.Default);

        string expectedNoParams = """
            USE [Sales]
            GO

            DECLARE @RC int

            -- TODO: Set parameter values here.

            EXECUTE @RC = [dbo].[uspPing]
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expectedNoParams, noParams);
    }

    [Fact]
    public void O30_UpdateOmitsNonWritableColumnsAndDeleteMatchesSpecShape()
    {
        var columns = new SmoTemplateColumn[]
        {
            new("ErrorLogID", "int", IsIdentity: true),
            new("ErrorTime", "datetime"),
            new("UserName", "sysname"),
            new("RowVer", "timestamp", IsRowVersion: true)
        };

        string update = SmoTemplateGenerator.GenerateUpdate(
            "Sales",
            "dbo",
            "ErrorLog",
            columns,
            ScriptingSettings.Default);

        string expectedUpdate = """
            USE [Sales]
            GO

            UPDATE [dbo].[ErrorLog]
               SET [ErrorTime] = <ErrorTime, datetime,>
                  ,[UserName] = <UserName, sysname,>
             WHERE <Search Conditions,,>
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expectedUpdate, update);

        string delete = SmoTemplateGenerator.GenerateDelete(
            "Sales",
            "dbo",
            "ErrorLog",
            ScriptingSettings.Default);

        string expectedDelete = """
            USE [Sales]
            GO

            DELETE FROM [dbo].[ErrorLog]
                  WHERE <Search Conditions,,>
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expectedDelete, delete);
    }

    [Fact]
    public void O30_SelectScalarAndTableValuedFunctions()
    {
        var parameters = new SmoTemplateParameter[]
        {
            new("@Amount", "money"),
            new("@Rate", "decimal(5,2)")
        };

        string scalar = SmoTemplateGenerator.GenerateSelectScalarFunction(
            "Sales",
            "dbo",
            "ufnGetDiscount",
            parameters,
            ScriptingSettings.Default);

        string expectedScalar = """
            USE [Sales]
            GO

            SELECT [dbo].[ufnGetDiscount] (
               <@Amount, money,>
              ,<@Rate, decimal(5,2),>)
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expectedScalar, scalar);

        string scalarNoParams = SmoTemplateGenerator.GenerateSelectScalarFunction(
            "Sales",
            "dbo",
            "ufnCurrentRate",
            [],
            ScriptingSettings.Default with { ScriptUseDatabase = false });

        Assert.Equal("SELECT [dbo].[ufnCurrentRate] ()\nGO\n", scalarNoParams);

        var columns = new SmoTemplateColumn[]
        {
            new("OrderID", "int"),
            new("Total", "money")
        };

        string tvf = SmoTemplateGenerator.GenerateSelectTableValuedFunction(
            "Sales",
            "dbo",
            "ufnGetOrders",
            columns,
            [new("@CustomerID", "int")],
            ScriptingSettings.Default);

        string expectedTvf = """
            USE [Sales]
            GO

            SELECT [OrderID]
                  ,[Total]
              FROM [dbo].[ufnGetOrders] (
               <@CustomerID, int,>)
            GO

            """.ReplaceLineEndings("\n");

        Assert.Equal(expectedTvf, tvf);
    }

    [Fact]
    public void OE006_12_OptionsControlUseBatchSchemaQualifyAndDelimiters()
    {
        var settings = ScriptingSettings.Default with
        {
            ScriptUseDatabase = false,
            SchemaQualify = false,
            DelimitStatements = false
        };

        string script = SmoTemplateGenerator.GenerateSelect(
            "Sales",
            "dbo",
            "Orders",
            [new("OrderID", "int")],
            settings);

        Assert.Equal("SELECT [OrderID]\n  FROM [Orders]\n", script);
        Assert.DoesNotContain("USE ", script, StringComparison.Ordinal);
        Assert.DoesNotContain("GO", script, StringComparison.Ordinal);
    }

    [Fact]
    public void OE006_14_IdentifiersContainingRightBracketAreDoubled()
    {
        string script = SmoTemplateGenerator.GenerateSelect(
            "Db]Name",
            "sch]1",
            "Order]Items",
            [new("Unit]Price", "money")],
            ScriptingSettings.Default);

        Assert.Contains("USE [Db]]Name]\n", script, StringComparison.Ordinal);
        Assert.Contains("SELECT [Unit]]Price]\n", script, StringComparison.Ordinal);
        Assert.Contains("  FROM [sch]]1].[Order]]Items]\n", script, StringComparison.Ordinal);
    }

    [Fact]
    public void O30_FormatDataTypeCoversCommonAndUserDefinedTypes()
    {
        Assert.Equal("int", SmoTemplateGenerator.FormatDataType(DataType.Int));
        Assert.Equal("varchar(50)", SmoTemplateGenerator.FormatDataType(DataType.VarChar(50)));
        Assert.Equal("varchar(max)", SmoTemplateGenerator.FormatDataType(DataType.VarCharMax));
        Assert.Equal("nvarchar(4000)", SmoTemplateGenerator.FormatDataType(DataType.NVarChar(4000)));
        Assert.Equal("nvarchar(max)", SmoTemplateGenerator.FormatDataType(DataType.NVarCharMax));
        Assert.Equal("varbinary(max)", SmoTemplateGenerator.FormatDataType(DataType.VarBinaryMax));
        Assert.Equal("decimal(12,4)", SmoTemplateGenerator.FormatDataType(DataType.Decimal(4, 12)));
        Assert.Equal("datetime2(7)", SmoTemplateGenerator.FormatDataType(DataType.DateTime2(7)));
        Assert.Equal("float", SmoTemplateGenerator.FormatDataType(DataType.Float));
        Assert.Equal("sysname", SmoTemplateGenerator.FormatDataType(DataType.SysName));
        Assert.Equal("sql_variant", SmoTemplateGenerator.FormatDataType(DataType.Variant));
        Assert.Equal("[dbo].[ItemList]", SmoTemplateGenerator.FormatDataType(DataType.UserDefinedTableType("ItemList", "dbo")));
    }

    [Fact]
    public void O30_TemplateActionAvailabilityMatrixMatchesSpec()
    {
        // Table and View: SELECT, INSERT, UPDATE, DELETE enabled; EXECUTE disabled.
        foreach (SmoObjectFamily family in new[] { SmoObjectFamily.Table, SmoObjectFamily.View })
        {
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Select));
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Insert));
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Update));
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Delete));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Execute));

            // System objects: only SELECT enabled (OE-006 §5).
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Select, isSystemObject: true));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Insert, isSystemObject: true));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Update, isSystemObject: true));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Delete, isSystemObject: true));
        }

        // Stored procedure: EXECUTE only (including system procedures).
        Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.StoredProcedure, SmoTemplateAction.Execute));
        Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.StoredProcedure, SmoTemplateAction.Execute, isSystemObject: true));
        Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.StoredProcedure, SmoTemplateAction.Select));

        // Scalar and TVF: SELECT only.
        foreach (SmoObjectFamily family in new[] { SmoObjectFamily.ScalarFunction, SmoObjectFamily.TableValuedFunction })
        {
            Assert.True(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Select));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Insert));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(family, SmoTemplateAction.Execute));
        }

        // Other families: all template actions disabled.
        foreach (SmoTemplateAction action in Enum.GetValues<SmoTemplateAction>())
        {
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.Database, action));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.Trigger, action));
            Assert.False(SmoObjectFamilyMetadata.IsTemplateActionSupported(SmoObjectFamily.Login, action));
        }

        // Calling SmoScripter with an unsupported template action throws NotSupportedException.
        var server = new Server();
        Assert.Throws<NotSupportedException>(() =>
            SmoScripter.ScriptTableTemplate(server, "Sales", "dbo", "Orders", ScriptingSettings.Default, SmoTemplateAction.Execute));
    }
}
