using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TextResultFormatterTests
{
    [Fact]
    public void QE006_TextFormat_HeaderDashedUnderlineAndAlignedRows()
    {
        var formatter = new TextResultFormatter([
            new TextResultColumn("CustomerId", "int"),
            new TextResultColumn("Day", "date"),
            new TextResultColumn("IsActive", "bit")
        ]);
        Assert.Equal([11, 10, 8], formatter.Widths);
        Assert.Equal("CustomerId  Day        IsActive\n----------- ---------- --------\n", formatter.Header);
        Assert.Equal("1           2026-11-15 1\n", formatter.Row(["1", "2026-11-15", "1"]));
    }

    [Fact]
    public void RS003_NullPrintsNullAndLongValuesAreCutWithoutMarker()
    {
        var formatter = new TextResultFormatter([new TextResultColumn("n", "tinyint"), new TextResultColumn("t", "nvarchar")],
            maxCharsPerColumn: 4);
        Assert.Equal("n   t\n--- ----\n", formatter.Header);
        Assert.Equal("NUL abcd\n", formatter.Row([null, "abcdefgh"]));
    }

    [Fact]
    public void RS003_LineBreaksInsideValuesPrintAsSpaces()
    {
        var formatter = new TextResultFormatter([new TextResultColumn("t", "varchar")]);
        Assert.Equal("a b c\n", formatter.Row(["a\r\nb\nc"]));
    }

    [Theory]
    [InlineData("int", 11)]
    [InlineData("bigint", 20)]
    [InlineData("uniqueidentifier", 36)]
    [InlineData("varchar", TextResultFormatter.DefaultMaxCharsPerColumn)]
    public void RS003_TypeWidths(string type, int width) =>
        Assert.Equal(width, TextResultFormatter.TypeWidth(type));
}
