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
}
