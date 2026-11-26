using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class ObjectExplorerSessionSqlTests
{
    [Theory]
    [InlineData("Sales", "[Sales]")]
    [InlineData("My Database", "[My Database]")]
    [InlineData("My]Db", "[My]]Db]")]
    [InlineData("a]]b", "[a]]]]b]")]
    [InlineData("O'Brien; DROP DATABASE master--", "[O'Brien; DROP DATABASE master--]")]
    public void QuoteIdentifierEscapesClosingBrackets(string input, string expected)
    {
        Assert.Equal(expected, ObjectExplorerSession.QuoteIdentifier(input));
    }

    [Fact]
    public void BuildDatabaseScopedSqlSkipsUseWhenAlreadyInTargetDatabase()
    {
        const string query = "SELECT 1;";
        Assert.Equal(query, ObjectExplorerSession.BuildDatabaseScopedSql("Master", "master", query));
    }

    [Fact]
    public void BuildDatabaseScopedSqlPrependsQuotedUseWhenSwitchingDatabase()
    {
        const string query = "SELECT 1;";
        Assert.Equal(
            "USE [Sales]]2026];\nSELECT 1;",
            ObjectExplorerSession.BuildDatabaseScopedSql("Sales]2026", "master", query));
    }

    [Fact]
    public void OE005_ApplyFilterToSql_AppendsParameterizedNameAndSchemaPredicatesWithEscape()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "50%_Cust"),
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterOperator.Equals, "Sales")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.UserTablesSql,
            filter,
            nameColumn: "t.name",
            schemaColumn: "s.name");

        Assert.Contains("AND t.name LIKE N'%' + @filter_name_0 + N'%' ESCAPE N'\\'", sql, StringComparison.Ordinal);
        Assert.Contains("AND s.name = @filter_schema_1", sql, StringComparison.Ordinal);
        Assert.EndsWith(";", sql, StringComparison.Ordinal);
        Assert.Equal(2, parameters.Count);
        Assert.Equal(("@filter_name_0", @"50\%\_Cust"), parameters[0]);
        Assert.Equal(("@filter_schema_1", "Sales"), parameters[1]);
    }

    [Fact]
    public void OE005_ApplyFilterToSql_AddsWhereClauseWhenBaseSqlHasNoWhere()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.DoesNotContain, "temp")
        ]);

        var (sql, parameters) = ObjectExplorerSession.ApplyFilterToSql(
            ObjectExplorerSession.SchemasSql,
            filter,
            nameColumn: "name");

        Assert.Contains("\nWHERE name NOT LIKE N'%' + @filter_name_0 + N'%' ESCAPE N'\\';", sql, StringComparison.Ordinal);
        Assert.Single(parameters);
        Assert.Equal(("@filter_name_0", "temp"), parameters[0]);
    }
}
