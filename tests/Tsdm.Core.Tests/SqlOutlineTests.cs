using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class SqlOutlineTests
{
    [Theory]
    [InlineData("GO", "\n")]
    [InlineData("RUN", "\r\n")]
    public void QE002_9_OnlyBatchesBlocksAndMultilineStatementsHaveRanges(string separator, string newline)
    {
        var sql = string.Join(newline,
            "SELECT 0;",
            "BEGIN",
            "    SELECT 1",
            "    UNION ALL SELECT 2;",
            "    SELECT 3;",
            "END;",
            separator + " 2 -- next batch",
            "SELECT 4;",
            "SELECT 5;");
        var ranges = SqlOutline.Find(sql, separator);
        Assert.Equal(
            new[] { "SELECT 0;", "BEGIN", "    SELECT 1", separator + " 2 -- next batch" }
                .Select(prefix => sql.IndexOf(prefix, StringComparison.Ordinal) + prefix.Length),
            ranges.Select(range => range.Start));
        Assert.Equal(newline + "    UNION ALL SELECT 2;", sql[ranges[2].Start..ranges[2].End]);
    }

    [Fact]
    public void QE002_9_BatchWithOnlyOneLineBeforeSeparatorHasNoHiddenRange()
    {
        const string sql = "SELECT 0;\nGO\nSELECT 1;";
        var range = Assert.Single(SqlOutline.Find(sql, BatchSplitter.DefaultSeparator));
        Assert.Equal("\nSELECT 1;", sql[range.Start..range.End]);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void QE002_9_BatchRangeIncludesBlankLinesBeforeSeparator(string newline)
    {
        var sql = string.Join(newline, "SELECT 0;", "", "  ", "GO", "SELECT 1;");
        var range = SqlOutline.Find(sql, BatchSplitter.DefaultSeparator)[0];
        Assert.Equal(newline + newline + "  ", sql[range.Start..range.End]);
    }

    [Fact]
    public void QE002_OutliningFindsNestedTryAndCatchAndIgnoresKeywordsInStrings()
    {
        const string sql = """
            SELECT 'BEGIN END';
            BEGIN TRY
                BEGIN TRY
                    SELECT 1;
                END TRY
                BEGIN CATCH
                    SELECT 'END TRY';
                END CATCH;
            END TRY
            BEGIN CATCH
                SELECT 2;
            END CATCH;
            """;
        var ranges = SqlOutline.Find(sql, BatchSplitter.DefaultSeparator);
        Assert.Equal(5, ranges.Count);
        Assert.EndsWith("\nEND TRY", sql[ranges[1].Start..ranges[1].End], StringComparison.Ordinal);
        Assert.EndsWith("\n    END TRY", sql[ranges[2].Start..ranges[2].End], StringComparison.Ordinal);
        Assert.EndsWith("\n    END CATCH;", sql[ranges[3].Start..ranges[3].End], StringComparison.Ordinal);
        Assert.EndsWith("\nEND CATCH;", sql[ranges[4].Start..ranges[4].End], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT 1;\nCREATE PROCEDURE p AS\nBEGIN\nSELECT (")]
    [InlineData("SELECT 'unterminated\nSELECT 1;")]
    [InlineData("/* unclosed comment\nSELECT 1;")]
    public void QE002_OutliningHandlesUnparseableBatchAndPreservesBatchRange(string brokenBatch)
    {
        var range = Assert.Single(SqlOutline.Find(brokenBatch, BatchSplitter.DefaultSeparator));
        var firstNewline = brokenBatch.IndexOf('\n', StringComparison.Ordinal);
        Assert.Equal(brokenBatch[firstNewline..], brokenBatch[range.Start..range.End]);
    }

    [Fact]
    public void QE002_OutliningPreservesSubsequentValidBatchAfterNullFragmentBatch()
    {
        // ScriptDom returns a null fragment for an incomplete CREATE PROCEDURE body,
        // while BatchSplitter still splits the subsequent GO batch cleanly.
        const string sql = """
            SELECT 1;
            CREATE PROCEDURE p AS
            BEGIN
            SELECT (
            GO
            BEGIN
                SELECT 2
                UNION ALL SELECT 3;
            END;
            """;
        var ranges = SqlOutline.Find(sql, BatchSplitter.DefaultSeparator);

        Assert.Equal(4, ranges.Count);
        Assert.Equal("\nCREATE PROCEDURE p AS\nBEGIN\nSELECT (", sql[ranges[0].Start..ranges[0].End]);
        Assert.StartsWith("\nBEGIN\n", sql[ranges[1].Start..ranges[1].End], StringComparison.Ordinal);
        Assert.EndsWith("\nEND;", sql[ranges[1].Start..ranges[1].End], StringComparison.Ordinal);
        Assert.Equal("\n    SELECT 2\n    UNION ALL SELECT 3;\nEND;", sql[ranges[2].Start..ranges[2].End]);
        Assert.Equal("\n    UNION ALL SELECT 3;", sql[ranges[3].Start..ranges[3].End]);
    }
}
