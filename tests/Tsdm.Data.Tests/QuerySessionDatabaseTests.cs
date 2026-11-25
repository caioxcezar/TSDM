using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class QuerySessionDatabaseTests
{
    [Fact]
    public void QE005_BuildUseDatabaseSqlQuotesAndEscapesBrackets()
    {
        Assert.Equal("USE [msdb];", QuerySession.BuildUseDatabaseSql("msdb"));
        Assert.Equal("USE [App]]Db];", QuerySession.BuildUseDatabaseSql("App]Db"));
        Assert.Equal("USE [My Database];", QuerySession.BuildUseDatabaseSql("My Database"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void QE005_BuildUseDatabaseSqlRejectsBlankNames(string name)
    {
        Assert.Throws<ArgumentException>(() => QuerySession.BuildUseDatabaseSql(name));
    }

    [Fact]
    public void QE005_ListDatabasesSqlFiltersAccessibleOnlineDatabases()
    {
        Assert.Contains("FROM sys.databases", QuerySession.ListDatabasesSql, StringComparison.Ordinal);
        Assert.Contains("HAS_DBACCESS(name) = 1", QuerySession.ListDatabasesSql, StringComparison.Ordinal);
        Assert.Contains("state = 0", QuerySession.ListDatabasesSql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY name", QuerySession.ListDatabasesSql, StringComparison.Ordinal);
    }
}
