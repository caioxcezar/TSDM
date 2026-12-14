using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class SqlIntelliSenseMetadataSourceTests
{
    [Fact]
    public void QE004_CatalogQueriesMatchSpecAndSeparateSystemFromDatabaseObjects()
    {
        Assert.Contains("HAS_DBACCESS(name) = 1", SqlIntelliSenseMetadataSource.DatabasesSql, StringComparison.Ordinal);

        Assert.Contains("sys.all_objects", SqlIntelliSenseMetadataSource.SystemCatalogSql, StringComparison.Ordinal);
        Assert.Contains("object_id < 0", SqlIntelliSenseMetadataSource.SystemCatalogSql, StringComparison.Ordinal);
        Assert.Contains("sys.all_columns", SqlIntelliSenseMetadataSource.SystemCatalogSql, StringComparison.Ordinal);
        Assert.Contains("sys.all_parameters", SqlIntelliSenseMetadataSource.SystemCatalogSql, StringComparison.Ordinal);

        Assert.Contains("sys.schemas", SqlIntelliSenseMetadataSource.DatabaseCatalogSql, StringComparison.Ordinal);
        Assert.Contains("sys.types", SqlIntelliSenseMetadataSource.DatabaseCatalogSql, StringComparison.Ordinal);
        Assert.Contains("object_id >= 0", SqlIntelliSenseMetadataSource.DatabaseCatalogSql, StringComparison.Ordinal);
        Assert.EndsWith("SELECT SCHEMA_NAME();", SqlIntelliSenseMetadataSource.DatabaseCatalogSql.TrimEnd(), StringComparison.Ordinal);
        foreach (var code in new[] { "'U'", "'V'", "'P'", "'FN'", "'IF'", "'TF'", "'SN'", "'S'", "'PC'", "'FS'", "'FT'", "'X'" })
            Assert.Contains(code, SqlIntelliSenseMetadataSource.DatabaseCatalogSql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("U ", IntelliSenseObjectKind.UserTable)]
    [InlineData("V ", IntelliSenseObjectKind.View)]
    [InlineData("P ", IntelliSenseObjectKind.StoredProcedure)]
    [InlineData("FN", IntelliSenseObjectKind.ScalarFunction)]
    [InlineData("IF", IntelliSenseObjectKind.InlineTableValuedFunction)]
    [InlineData("TF", IntelliSenseObjectKind.TableValuedFunction)]
    [InlineData("SN", IntelliSenseObjectKind.Synonym)]
    [InlineData("S ", IntelliSenseObjectKind.SystemTable)]
    [InlineData("PC", IntelliSenseObjectKind.ClrStoredProcedure)]
    [InlineData("FS", IntelliSenseObjectKind.ClrScalarFunction)]
    [InlineData("FT", IntelliSenseObjectKind.ClrTableValuedFunction)]
    [InlineData("X ", IntelliSenseObjectKind.ExtendedStoredProcedure)]
    public void QE004_ObjectTypeCodesParseIncludingChar2Padding(string code, IntelliSenseObjectKind expected)
    {
        Assert.True(IntelliSenseObjectKinds.TryParse(code, out var actual));
        Assert.Equal(expected, actual);
    }
}
