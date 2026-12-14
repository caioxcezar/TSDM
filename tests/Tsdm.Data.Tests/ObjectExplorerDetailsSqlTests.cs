using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class ObjectExplorerDetailsSqlTests
{
    [Fact]
    public void OE008_5_DetailsSqlSelectsOnlyVisibleColumns()
    {
        var sql = ObjectExplorerSession.BuildDetailsSql(ObjectExplorerSession.TablesDetails, ["rowCount", "schema", "bogus"]);

        Assert.NotNull(sql);
        Assert.Contains("AS [rowCount]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("AS [createDate]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[bogus]", sql, StringComparison.Ordinal);
        Assert.Null(ObjectExplorerSession.BuildDetailsSql(ObjectExplorerSession.TablesDetails, ["schema"]));
    }

    [Fact]
    public void OE008_5_DatabaseSpaceLoopRunsOnlyForSpaceColumns()
    {
        var cheap = ObjectExplorerSession.BuildDetailsSql(ObjectExplorerSession.DatabasesDetails, ["recoveryModel", "owner"]);
        var space = ObjectExplorerSession.BuildDetailsSql(ObjectExplorerSession.DatabasesDetails, ["dataSpaceUsedKb"]);

        Assert.NotNull(cheap);
        Assert.NotNull(space);
        Assert.DoesNotContain("WHILE", cheap, StringComparison.Ordinal);
        Assert.Contains("DECLARE @space", cheap, StringComparison.Ordinal);
        Assert.Contains("WHILE", space, StringComparison.Ordinal);
        Assert.Contains("HAS_DBACCESS", space, StringComparison.Ordinal);
    }
}
