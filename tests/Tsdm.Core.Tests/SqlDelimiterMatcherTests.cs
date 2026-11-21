using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlDelimiterMatcherTests
{
    [Theory]
    [InlineData("SELECT ((1))", 8, 10)]
    [InlineData("SELECT ((1))", 10, 8)]
    [InlineData("SELECT ()", 8, 7)]
    [InlineData("begin\r\nSELECT CASE WHEN 1=1 THEN 1 END;\r\nend", 1, 41)]
    [InlineData("BEGIN TRY\nBEGIN END\nEND TRY", 7, 20)]
    [InlineData("BEGIN CATCH\rEND /* comment */ CATCH", 31, 0)]
    [InlineData("BEGIN\nBEGIN TRANSACTION;\nEND", 2, 25)]
    [InlineData("SELECT ('(' /* ) */ + [)] + \"(\")", 7, 31)]
    public void QE002_MatchesNestedPairsAndSkipsNonDelimiters(string text, int offset, int partner)
    {
        var pair = SqlDelimiterMatcher.Find(text, offset);
        Assert.NotNull(pair);
        Assert.Equal(partner, pair.Value.PartnerAt(offset).Start);
    }

    [Theory]
    [InlineData("BEGIN\nGO 2 -- repeat\nEND", 2)]
    [InlineData("BEGIN\nEND TRY", 2)]
    [InlineData("SELECT 'BEGIN\nEND'", 9)]
    [InlineData("SELECT [BEGIN], \"END\"", 10)]
    [InlineData("/* BEGIN /* END */ END */", 6)]
    [InlineData("SELECT @BEGIN, #END", 11)]
    public void QE002_DoesNotMatchAcrossBatchesOrInsideNonCode(string text, int offset) =>
        Assert.Null(SqlDelimiterMatcher.Find(text, offset));
}
