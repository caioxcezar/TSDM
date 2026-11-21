using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class BatchSplitterTests
{
    private static string[] Texts(string script, string separator = BatchSplitter.DefaultSeparator) =>
        BatchSplitter.Split(script, separator).Select(batch => batch.Text.TrimEnd('\r', '\n')).ToArray();

    [Fact]
    public void QE003_04_GoLineSplitsTwoBatchesAndIsNotSent()
    {
        var batches = BatchSplitter.Split("SELECT 1\nGO\nSELECT 2");
        Assert.Equal(["SELECT 1", "SELECT 2"], batches.Select(batch => batch.Text.TrimEnd('\n')));
        Assert.DoesNotContain(batches, batch => batch.Text.Contains("GO", StringComparison.Ordinal));
    }

    [Fact]
    public void QE003_05_GoWithCountRepeatsPrecedingBatch()
    {
        var batch = Assert.Single(BatchSplitter.Split("PRINT 'x'\nGO 3"));
        Assert.Equal("PRINT 'x'\n", batch.Text);
        Assert.Equal(3, batch.RepeatCount);
    }

    [Theory]
    [InlineData("go")]
    [InlineData("Go")]
    [InlineData("GO -- comment")]
    [InlineData("  GO\t")]
    [InlineData("GO--comment")]
    [InlineData("go 2 -- twice")]
    public void QE003_06_SeparatorLineVariantsAreRecognized(string line) =>
        Assert.Equal(["SELECT 1", "SELECT 2"], Texts($"SELECT 1\n{line}\nSELECT 2"));

    [Theory]
    [InlineData("SELECT 'a\nGO\nb'")]
    [InlineData("SELECT N'it''s\nGO\nstill'")]
    [InlineData("/* comment\nGO\n*/ SELECT 1")]
    [InlineData("/* outer /* inner */\nGO\n*/ SELECT 1")]
    [InlineData("SELECT 1 AS [a\nGO\nb]")]
    [InlineData("SELECT 1 AS \"a\nGO\nb\"")]
    public void QE003_06_GoInsideLiteralCommentOrNameIsNotRecognized(string script) =>
        Assert.Equal([script], Texts(script));

    [Theory]
    [InlineData("SELECT 1 GO")]
    [InlineData("GOTO label")]
    [InlineData("GO 0")]
    [InlineData("GO -1")]
    [InlineData("GO 3x")]
    [InlineData("GO 99999999999")]
    [InlineData("GO /* c */")]
    public void LinesThatAreNotOnlyTheSeparatorStaySql(string line) =>
        Assert.Equal([$"SELECT 1\n{line}"], Texts($"SELECT 1\n{line}"));

    [Fact]
    public void LineCommentDoesNotOpenStringOrComment() =>
        Assert.Equal(["SELECT 1 -- don't /*", "SELECT 2"], Texts("SELECT 1 -- don't /*\nGO\nSELECT 2"));

    [Fact]
    public void EmptyAndWhitespaceBatchesAreSkipped() =>
        Assert.Equal(["\nSELECT 1", "SELECT 2"], Texts("GO\n\nSELECT 1\nGO\n  \nGO\nGO 5\nSELECT 2\nGO\n"));

    [Fact]
    public void CommentOnlyBatchIsKept() =>
        Assert.Equal(["-- note"], Texts("-- note\nGO"));

    [Fact]
    public void EmptyScriptHasNoBatches() =>
        Assert.Empty(BatchSplitter.Split(""));

    [Fact]
    public void SpansAndStartLinesIndexTheOriginalText()
    {
        const string script = "SELECT 1;\r\nGO\r\n\r\nSELECT 2;\rGO 2\nSELECT\n  3;";
        var batches = BatchSplitter.Split(script);
        Assert.Collection(batches,
            batch => Assert.Equal(new ScriptBatch("SELECT 1;\r\n", 0, 11, 0, 1), batch),
            batch => Assert.Equal(new ScriptBatch("\r\nSELECT 2;\r", 15, 12, 2, 2), batch),
            batch => Assert.Equal(new ScriptBatch("SELECT\n  3;", 32, 11, 5, 1), batch));
        Assert.All(batches, batch => Assert.Equal(batch.Text, script.Substring(batch.Start, batch.Length)));
    }

    [Fact]
    public void QE008_CustomSeparatorSplitsAndGoBecomesSql() =>
        Assert.Equal(["SELECT 1\nGO", "SELECT 2"], Texts("SELECT 1\nGO\nrun -- custom\nSELECT 2", "RUN"));

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(3, 1, 3)]
    [InlineData(2, 10, 11)]
    public void EditorLineAddsBatchStartAndSelectionStart(int serverLine, int firstLine, int expected)
    {
        var first = new ScriptBatch("x", 0, 1, 0, 1);
        Assert.Equal(expected, first.EditorLine(serverLine, firstLine));
        var later = first with { StartLine = 4 };
        Assert.Equal(expected + 4, later.EditorLine(serverLine, firstLine));
        Assert.Equal(0, later.EditorLine(0, firstLine));
    }
}
