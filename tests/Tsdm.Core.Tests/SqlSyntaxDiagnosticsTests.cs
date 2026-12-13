using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class SqlSyntaxDiagnosticsTests
{
    [Theory]
    [InlineData("SELECT 1;\n/*", 10, 2, 1)]
    [InlineData("/*", 0, 1, 1)]
    [InlineData("SELECT 1;\r\nGO\r\nSELECT '/*'; /* closed */ /* outer /* inner */\r\nmore", 41, 3, 27)]
    public void QE004_09_MarksAndNavigatesToTheOpeningDelimiterOfAnUnterminatedComment(
        string sql, int offset, int line, int column)
    {
        var error = Assert.Single(SqlSyntaxDiagnostics.Analyze(sql, 16, "GO", quotedIdentifiers: true,
            TestContext.Current.CancellationToken));

        Assert.Equal(offset, error.Offset);
        Assert.Equal(line, error.Line);
        Assert.Equal(column, error.Column);
        Assert.Equal(offset, error.Start);
        Assert.Equal("/*", sql.Substring(error.Start, error.Length));
    }

    [Fact]
    public void QE004_09_MapsSyntaxErrorsAfterACustomBatchSeparator()
    {
        const string sql = "SELECT 'RUN';\r\nRUN 2 -- next batch\r\n  SELECT FROM dbo.Customers;";

        var error = Assert.Single(SqlSyntaxDiagnostics.Analyze(sql, 16, "RUN", quotedIdentifiers: true,
            TestContext.Current.CancellationToken));

        Assert.Equal(3, error.Line);
        Assert.Equal(10, error.Column);
        Assert.Equal(sql.IndexOf("FROM", StringComparison.Ordinal), error.Offset);
        Assert.Equal("FROM", sql.Substring(error.Start, error.Length));
    }

    [Fact]
    public void QE004_09_MarksAnIncompleteSelectWithoutAnExtraToken()
    {
        const string sql = "SELECT";

        var error = Assert.Single(SqlSyntaxDiagnostics.Analyze(sql, 16, "GO", quotedIdentifiers: true,
            TestContext.Current.CancellationToken));

        Assert.Equal(0, error.Offset);
        Assert.Equal("SELECT", sql.Substring(error.Start, error.Length));
    }

    [Fact]
    public void QE004_09_IgnoresUnsupportedFunctionBodiesAndParsesFollowingBatches()
    {
        const string sql = """
            CREATE OR ALTER FUNCTION dbo.f() RETURNS int AS
            BEGIN
                SELECT FROM dbo.Customers;
            END
            GO
            SELECT FROM dbo.Customers;
            """;

        var error = Assert.Single(SqlSyntaxDiagnostics.Analyze(sql, 16, "GO", quotedIdentifiers: true,
            TestContext.Current.CancellationToken));

        Assert.Equal(6, error.Line);
    }

    [Fact]
    public void QE004_09_ValidSqlHasNoDiagnostics()
    {
        const string sql = """
            DECLARE @v nvarchar(50) = 'SELECT FROM';
            SELECT @v; -- SELECT FROM
            GO
            SELECT [FROM] FROM dbo.Customers;
            """;

        Assert.Empty(SqlSyntaxDiagnostics.Analyze(sql, 17, "GO", quotedIdentifiers: true,
            TestContext.Current.CancellationToken));
    }
}
