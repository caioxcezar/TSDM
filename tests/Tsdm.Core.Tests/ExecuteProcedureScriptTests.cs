using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ExecuteProcedureScriptTests
{
    private static ExecuteProcedureParameterValue Row(
        string name,
        string dataType,
        bool isOutput = false,
        string? value = null,
        bool passNull = false,
        string? baseType = null,
        bool isTableType = false) =>
        new(new ExecuteProcedureParameter(name, dataType, baseType ?? dataType.Split('(')[0], isOutput, isTableType))
        {
            Value = value ?? string.Empty,
            PassNull = passNull
        };

    private static string Normalize(string script) => script.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public void O22_BuildsExecBatchWithInputsOutputsAndReturnValue()
    {
        var script = ExecuteProcedureScript.Build(
            "Sales",
            "dbo",
            "GetCustomerOrders",
            [
                Row("@CustomerId", "int", value: "42"),
                Row("@From", "datetime", passNull: true),
                Row("@Count", "int", isOutput: true, value: "5"),
                Row("@Name", "nvarchar(50)", value: "O'Brien")
            ]);

        Assert.Equal(
            "USE [Sales]\n" +
            "GO\n" +
            "\n" +
            "DECLARE @return_value int,\n" +
            "        @Count int\n" +
            "\n" +
            "SELECT @Count = 5\n" +
            "\n" +
            "EXEC @return_value = [dbo].[GetCustomerOrders]\n" +
            "        @CustomerId = 42,\n" +
            "        @From = NULL,\n" +
            "        @Count = @Count OUTPUT,\n" +
            "        @Name = N'O''Brien'\n" +
            "\n" +
            "SELECT @Count AS N'@Count'\n" +
            "\n" +
            "SELECT 'Return Value' = @return_value\n" +
            "\n" +
            "GO\n",
            Normalize(script));
    }

    [Fact]
    public void O22_ProcedureWithoutParametersExecutesWithReturnValueOnly()
    {
        var script = ExecuteProcedureScript.Build("Sales", "sales", "Ping]Now", []);

        Assert.Equal(
            "USE [Sales]\n" +
            "GO\n" +
            "\n" +
            "DECLARE @return_value int\n" +
            "\n" +
            "EXEC @return_value = [sales].[Ping]]Now]\n" +
            "\n" +
            "SELECT 'Return Value' = @return_value\n" +
            "\n" +
            "GO\n",
            Normalize(script));
    }

    [Fact]
    public void O22_BlankInputValueIsOmittedSoTheDefaultApplies()
    {
        var script = Normalize(ExecuteProcedureScript.Build(
            "Sales",
            "dbo",
            "P",
            [Row("@A", "int", value: "1"), Row("@B", "int"), Row("@C", "varchar(10)", value: "x")]));

        Assert.Contains("EXEC @return_value = [dbo].[P]\n        @A = 1,\n        @C = 'x'\n", script, StringComparison.Ordinal);
        Assert.DoesNotContain("@B", script, StringComparison.Ordinal);
    }

    [Fact]
    public void O22_OutputWithoutValueIsDeclaredButNotInitialized()
    {
        var script = Normalize(ExecuteProcedureScript.Build(
            null, "dbo", "P", [Row("@Out", "decimal(10,2)", isOutput: true)]));

        Assert.StartsWith("DECLARE @return_value int,\n        @Out decimal(10,2)\n\nEXEC", script, StringComparison.Ordinal);
        Assert.Contains("@Out = @Out OUTPUT", script, StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT @Out =", script, StringComparison.Ordinal);
    }

    [Fact]
    public void O22_TableValuedParameterIsDeclaredAndPassedEmpty()
    {
        var script = Normalize(ExecuteProcedureScript.Build(
            "Sales", "dbo", "P", [Row("@Rows", "[dbo].[IdList]", baseType: "IdList", isTableType: true, value: "ignored")]));

        Assert.Contains("DECLARE @return_value int,\n        @Rows [dbo].[IdList]\n", script, StringComparison.Ordinal);
        Assert.Contains("        @Rows = @Rows\n", script, StringComparison.Ordinal);
        Assert.DoesNotContain("ignored", script, StringComparison.Ordinal);
        Assert.DoesNotContain("AS N'@Rows'", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("int", " 7 ", "7")]
    [InlineData("bit", "1", "1")]
    [InlineData("varbinary", "0x0A", "0x0A")]
    [InlineData("money", "12.50", "12.50")]
    [InlineData("nvarchar", "abc", "N'abc'")]
    [InlineData("sysname", "t", "N't'")]
    [InlineData("xml", "<a/>", "N'<a/>'")]
    [InlineData("varchar", "it's", "'it''s'")]
    [InlineData("date", "2026-01-31", "'2026-01-31'")]
    [InlineData("datetime2", "2026-01-31 10:00", "'2026-01-31 10:00'")]
    [InlineData("uniqueidentifier", "6F9619FF-8B86-D011-B42D-00C04FC964FF", "'6F9619FF-8B86-D011-B42D-00C04FC964FF'")]
    public void O22_ValueLiteralFollowsTheBaseType(string baseType, string value, string expected)
    {
        Assert.Equal(expected, ExecuteProcedureScript.FormatValue(Row("@p", baseType, value: value)));
    }

    [Fact]
    public void O22_PassNullWinsOverTypedValueAndDisablesTheValueCell()
    {
        var row = Row("@p", "nvarchar(10)", value: "abc", passNull: true);

        Assert.Equal("NULL", ExecuteProcedureScript.FormatValue(row));
        Assert.False(row.CanEditValue);
        Assert.Null(ExecuteProcedureScript.FormatValue(Row("@p", "int")));
    }

    [Fact]
    public void O22_AliasTypeQuotesByItsBaseTypeAndTypedXmlDeclaresAsXml()
    {
        var alias = ExecuteProcedureParameter.FromCatalog(
            new ParameterCatalogEntry("@Phone", 1, "Phone", "[dbo].[Phone]", 50, 0, 0, false, false, false),
            "nvarchar",
            isTableType: false,
            hasDefault: true);
        Assert.Equal("[dbo].[Phone]", alias.DataType);
        Assert.Equal("nvarchar", alias.BaseTypeName);
        Assert.True(alias.HasDefault);
        Assert.Equal("N'555'", ExecuteProcedureScript.FormatValue(new ExecuteProcedureParameterValue(alias) { Value = "555" }));

        var typedXml = ExecuteProcedureParameter.FromCatalog(
            new ParameterCatalogEntry("@Doc", 2, "xml", null, -1, 0, 0, true, true, false),
            null,
            isTableType: false,
            hasDefault: false);
        Assert.Equal("xml", typedXml.DataType);
        Assert.True(typedXml.IsOutput);

        var nvarchar = ExecuteProcedureParameter.FromCatalog(
            new ParameterCatalogEntry("@Name", 3, "nvarchar", null, 100, 0, 0, false, false, false),
            null,
            isTableType: false,
            hasDefault: false);
        Assert.Equal("nvarchar(50)", nvarchar.DataType);
    }
}
