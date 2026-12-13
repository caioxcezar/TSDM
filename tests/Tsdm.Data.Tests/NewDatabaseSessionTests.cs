using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class NewDatabaseSessionTests
{
    [Fact]
    public void DLG005_PagesToMbAndParseAutogrowthConvertSqlServerUnits()
    {
        Assert.Equal(8, SqlNewDatabaseSession.PagesToMb(1024));
        Assert.Equal(64, SqlNewDatabaseSession.PagesToMb(8192));
        Assert.Equal(1, SqlNewDatabaseSession.PagesToMb(0));

        var mbUnlimited = SqlNewDatabaseSession.ParseAutogrowth(8192, isPercent: false, maxSizeRaw: -1);
        Assert.True(mbUnlimited.Enabled);
        Assert.False(mbUnlimited.IsPercent);
        Assert.Equal(64, mbUnlimited.GrowthValue);
        Assert.Null(mbUnlimited.MaxSizeMb);

        var pctLimited = SqlNewDatabaseSession.ParseAutogrowth(10, isPercent: true, maxSizeRaw: 262_144);
        Assert.True(pctLimited.Enabled);
        Assert.True(pctLimited.IsPercent);
        Assert.Equal(10, pctLimited.GrowthValue);
        Assert.Equal(2048, pctLimited.MaxSizeMb);

        var disabled = SqlNewDatabaseSession.ParseAutogrowth(0, isPercent: false, maxSizeRaw: -1);
        Assert.False(disabled.Enabled);
        Assert.Equal(0, disabled.GrowthValue);
    }

    [Fact]
    public void DLG005_NormalizeDirectoryPreservesRootsAndTrimsTrailingSeparators()
    {
        Assert.Equal("/var/opt/mssql/data", SqlNewDatabaseSession.NormalizeDirectory("/var/opt/mssql/data/"));
        Assert.Equal("/", SqlNewDatabaseSession.NormalizeDirectory("/"));
        Assert.Equal(@"C:\Program Files\MSSQL\DATA", SqlNewDatabaseSession.NormalizeDirectory(@"C:\Program Files\MSSQL\DATA\"));
        Assert.Equal(@"C:\", SqlNewDatabaseSession.NormalizeDirectory(@"C:\"));
    }

    [Fact]
    public void DLG005_OptionsScopedSqlGuardsDatabaseAccessForRestrictedLogins()
    {
        Assert.Contains("HAS_DBACCESS(name) = 1", SqlDatabasePropertiesSession.OptionsScopedSql, StringComparison.Ordinal);
        Assert.Contains("state_desc = N'ONLINE'", SqlDatabasePropertiesSession.OptionsScopedSql, StringComparison.Ordinal);
    }
}
