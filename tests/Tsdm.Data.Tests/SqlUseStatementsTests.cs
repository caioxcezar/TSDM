using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class SqlUseStatementsTests
{
    [Theory]
    [InlineData("SELECT 1;", 0)]
    [InlineData("USE tempdb;", 1)]
    [InlineData("use [tempdb]; WAITFOR DELAY '00:00:10';", 1)]
    [InlineData("USE tempdb\nUSE master", 2)]
    [InlineData("IF 1 = 0 USE tempdb;", 1)]
    [InlineData("USE", 1)]
    [InlineData("-- USE tempdb\nSELECT 'USE tempdb' AS [use]; /* USE x */", 0)]
    [InlineData("SELECT 1 OPTION (USE HINT ('DISABLE_OPTIMIZED_NESTED_LOOP'));", 0)]
    [InlineData("SELECT 1 OPTION (MAXDOP 1, USE PLAN N'<xml/>');", 0)]
    [InlineData("SELECT 1 OPTION (USE HINT ('X')); USE tempdb;", 1)]
    [InlineData("DECLARE @use int; SELECT @use;", 0)]
    [InlineData("USE hint; WAITFOR DELAY '00:00:10';", 1)]
    [InlineData("USE HINT", 1)]
    [InlineData("USE plan;", 1)]
    [InlineData("USE hint\nSELECT 1 OPTION (USE HINT ('X'));", 1)]
    [InlineData("SELECT 1 OPTION (USE HINT ('X')); USE hint;", 1)]
    [InlineData("SELECT 1 OPTION (\nUSE\nHINT ('X'));", 0)]
    public void QE003_CountsUseStatementsOnly(string sql, int expected) =>
        Assert.Equal(expected, SqlUseStatements.Count(sql));
}
