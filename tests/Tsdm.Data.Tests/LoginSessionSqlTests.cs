using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class LoginSessionSqlTests
{
    [Fact]
    public void DLG007_D39_SecurablesSqlUsesVersionSpecificServerStateAndViewSelectChecks()
    {
        var sql = SqlLoginSession.SecurablesSql;

        Assert.Contains("CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16", sql, StringComparison.Ordinal);
        Assert.Contains("THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("OR HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER PERFORMANCE STATE')", sql, StringComparison.Ordinal);
        Assert.Contains("HAS_PERMS_BY_NAME('sys.dm_hadr_availability_replica_states', 'OBJECT', 'SELECT') = 1", sql, StringComparison.Ordinal);
        Assert.Contains("HAS_PERMS_BY_NAME('sys.availability_groups', 'OBJECT', 'SELECT') = 1", sql, StringComparison.Ordinal);
        Assert.Contains("HAS_PERMS_BY_NAME('sys.availability_replicas', 'OBJECT', 'SELECT') = 1", sql, StringComparison.Ordinal);
        Assert.Contains("BEGIN TRY", sql, StringComparison.Ordinal);
        Assert.Contains("END TRY", sql, StringComparison.Ordinal);
        Assert.Contains("BEGIN CATCH", sql, StringComparison.Ordinal);
        Assert.Contains("END CATCH;", sql, StringComparison.Ordinal);
        Assert.Contains("CONVERT(nvarchar(172), sid, 2)", sql, StringComparison.Ordinal);
        Assert.Contains("CONVERT(nvarchar(172), endpoint_id)", sql, StringComparison.Ordinal);
        Assert.Contains("CONVERT(nvarchar(172), ag.group_id)", sql, StringComparison.Ordinal);
    }
}
