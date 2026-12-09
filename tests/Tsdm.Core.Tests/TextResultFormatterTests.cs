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
    [InlineData("smallint", 6)]
    [InlineData("tinyint", 3)]
    [InlineData("bit", 5)]
    [InlineData("money", 21)]
    [InlineData("smallmoney", 12)]
    [InlineData("datetime", 23)]
    [InlineData("smalldatetime", 19)]
    [InlineData("date", 10)]
    [InlineData("uniqueidentifier", 36)]
    [InlineData("varchar(8)", 8)]
    [InlineData("nvarchar(100)", 100)]
    [InlineData("char(6)", 6)]
    [InlineData("decimal(9,4)", 11)]
    [InlineData("numeric(18,2)", 20)]
    [InlineData("datetime2(3)", 23)]
    [InlineData("datetimeoffset(7)", 34)]
    [InlineData("time(0)", 8)]
    [InlineData("varchar", TextResultFormatter.DefaultMaxCharsPerColumn)]
    [InlineData("varchar(max)", TextResultFormatter.DefaultMaxCharsPerColumn)]
    public void RS003_TypeWidths(string type, int width) =>
        Assert.Equal(width, TextResultFormatter.TypeWidth(type));

    [Fact]
    public void RS003_2_IntColumnIs11CharsAndVarchar8Is8Chars()
    {
        var formatter = new TextResultFormatter([
            new TextResultColumn("Id", "int", ColumnSize: 4),
            new TextResultColumn("Code", "varchar", ColumnSize: 8)
        ]);
        Assert.Equal([11, 8], formatter.Widths);
        Assert.Equal("Id          Code\n----------- --------\n", formatter.Header);
        Assert.Equal("42          ABCDEFGH\n", formatter.Row(["42", "ABCDEFGH"]));
    }

    [Fact]
    public void RS003_3_VarcharMaxCutsAt256ByDefaultAnd1000WhenRaised()
    {
        var longValue = new string('x', 1200);
        var columns = new[] { new TextResultColumn("Body", "varchar", ColumnSize: null) };

        var defaultFormatter = new TextResultFormatter(columns);
        Assert.Equal([256], defaultFormatter.Widths);
        Assert.Equal(new string('x', 256) + "\n", defaultFormatter.Row([longValue]));

        var raisedFormatter = new TextResultFormatter(columns, maxCharsPerColumn: 1000);
        Assert.Equal([1000], raisedFormatter.Widths);
        Assert.Equal(new string('x', 1000) + "\n", raisedFormatter.Row([longValue]));
    }

    [Fact]
    public void RS003_4_NullPrintsAsLiteralNull()
    {
        var formatter = new TextResultFormatter([
            new TextResultColumn("Id", "int"),
            new TextResultColumn("Code", "varchar", ColumnSize: 8)
        ]);
        Assert.Equal("NULL        NULL\n", formatter.Row([null, null]));
    }

    [Fact]
    public void RS003_10_ScrollFollowStateStopsOnUserScrollUpAndResumesAtBottom()
    {
        var follow = new TextScrollFollowState(enabled: true);
        Assert.True(follow.IsFollowing);

        follow.RecordProgrammaticScroll(800);
        Assert.True(follow.IsFollowing);

        // User scrolls up away from bottom (viewport 200, extent 1000).
        follow.OnUserScroll(300, viewportHeight: 200, extentHeight: 1000);
        Assert.False(follow.IsFollowing);

        // Scrolling partially down while still not at bottom stays unfollowed.
        follow.OnUserScroll(500, viewportHeight: 200, extentHeight: 1000);
        Assert.False(follow.IsFollowing);

        // Scrolling back to bottom resumes following.
        follow.OnUserScroll(800, viewportHeight: 200, extentHeight: 1000);
        Assert.True(follow.IsFollowing);

        // Disabled option never follows.
        follow.Reset(enabled: false);
        Assert.False(follow.IsFollowing);
        follow.OnUserScroll(800, viewportHeight: 200, extentHeight: 1000);
        Assert.False(follow.IsFollowing);
    }

    [Fact]
    public void RS003_6_IncludeHeadersOffOmitsHeaderAndUnderlineInColumnAlignedAndDelimitedFormats()
    {
        var columns = new[]
        {
            new TextResultColumn("Id", "int"),
            new TextResultColumn("Name", "varchar", ColumnSize: 8)
        };

        var aligned = new TextResultFormatter(columns, QueryTextResultOptions.Default with
        {
            OutputFormat = QueryTextOutputFormat.ColumnAligned,
            IncludeHeaders = false
        });
        Assert.Equal(string.Empty, aligned.Header);
        Assert.Equal("1           Alice\n", aligned.Row(["1", "Alice"]));

        var comma = new TextResultFormatter(columns, QueryTextResultOptions.Default with
        {
            OutputFormat = QueryTextOutputFormat.CommaDelimited,
            IncludeHeaders = false
        });
        Assert.Equal(string.Empty, comma.Header);
        Assert.Equal("1,Alice\n", comma.Row(["1", "Alice"]));
    }

    [Fact]
    public void RS003_7_CommaDelimitedPrintsUnpaddedCommaSeparatedRowsWithoutUnderlineOrQuoting()
    {
        var columns = new[]
        {
            new TextResultColumn("a", "int"),
            new TextResultColumn("b", "varchar", ColumnSize: 20),
            new TextResultColumn("c", "tinyint")
        };

        var formatter = new TextResultFormatter(columns, QueryTextResultOptions.Default with
        {
            OutputFormat = QueryTextOutputFormat.CommaDelimited,
            IncludeHeaders = true
        });

        Assert.Equal(QueryTextOutputFormat.CommaDelimited, formatter.OutputFormat);
        Assert.Equal("a,b,c\n", formatter.Header);
        Assert.Equal("1,hello,world,NULL\n", formatter.Row(["1", "hello,world", null]));
        Assert.Equal("2,line1 line2,255\n", formatter.Row(["2", "line1\r\nline2", "255"]));
    }

    [Theory]
    [InlineData(QueryTextOutputFormat.TabDelimited, "", "Id\tName\tNote\n", "7\tAlice\tNULL\n")]
    [InlineData(QueryTextOutputFormat.SpaceDelimited, "", "Id Name Note\n", "7 Alice NULL\n")]
    [InlineData(QueryTextOutputFormat.CustomDelimiter, "|", "Id|Name|Note\n", "7|Alice|NULL\n")]
    [InlineData(QueryTextOutputFormat.CustomDelimiter, ";", "Id;Name;Note\n", "7;Alice;NULL\n")]
    [InlineData(QueryTextOutputFormat.CustomDelimiter, "", "IdNameNote\n", "7AliceNULL\n")]
    [InlineData(QueryTextOutputFormat.CustomDelimiter, "||", "Id|Name|Note\n", "7|Alice|NULL\n")]
    public void RS003_DelimitedFormatsUseSelectedDelimiterWithoutPaddingOrUnderline(
        QueryTextOutputFormat format, string customDelimiter, string expectedHeader, string expectedRow)
    {
        var formatter = new TextResultFormatter(
            [
                new TextResultColumn("Id", "int"),
                new TextResultColumn("Name", "varchar", ColumnSize: 20),
                new TextResultColumn("Note", "tinyint")
            ],
            QueryTextResultOptions.Default with
            {
                OutputFormat = format,
                CustomDelimiter = customDelimiter,
                IncludeHeaders = true
            });

        Assert.Equal(expectedHeader, formatter.Header);
        Assert.Equal(expectedRow, formatter.Row(["7", "Alice", null]));
    }

    [Fact]
    public void RS003_DelimitedFormatsTruncateOnlyAtMaxCharsPerColumn()
    {
        var formatter = new TextResultFormatter(
            [
                new TextResultColumn("Tiny", "tinyint"),
                new TextResultColumn("Payload", "varchar", ColumnSize: null)
            ],
            QueryTextResultOptions.Default with
            {
                OutputFormat = QueryTextOutputFormat.CommaDelimited,
                MaxCharsPerColumn = 10
            });

        Assert.Equal("Tiny,Payload\n", formatter.Header);
        Assert.Equal("NULL,0123456789\n", formatter.Row([null, "0123456789ABCDEF"]));
    }

    [Fact]
    public void RS003_RightAlignNumericAlignsNumericColumnsOnlyInColumnAlignedFormat()
    {
        var columns = new[]
        {
            new TextResultColumn("Id", "int"),
            new TextResultColumn("Name", "varchar", ColumnSize: 8),
            new TextResultColumn("Active", "bit"),
            new TextResultColumn("Rate", "decimal(9,4)")
        };

        var aligned = new TextResultFormatter(columns, QueryTextResultOptions.Default with
        {
            OutputFormat = QueryTextOutputFormat.ColumnAligned,
            RightAlignNumeric = true
        });
        Assert.Equal(
            "Id          Name     Active Rate\n" +
            "----------- -------- ------ -----------\n",
            aligned.Header);
        Assert.Equal(
            "          1 Alice         1      0.1250\n",
            aligned.Row(["1", "Alice", "1", "0.1250"]));
        Assert.Equal(
            "       NULL NULL       NULL        NULL\n",
            aligned.Row([null, null, null, null]));

        var comma = new TextResultFormatter(columns, QueryTextResultOptions.Default with
        {
            OutputFormat = QueryTextOutputFormat.CommaDelimited,
            RightAlignNumeric = true
        });
        Assert.Equal("1,Alice,1,0.1250\n", comma.Row(["1", "Alice", "1", "0.1250"]));
    }

    [Theory]
    [InlineData("int", true)]
    [InlineData("bigint", true)]
    [InlineData("smallint", true)]
    [InlineData("tinyint", true)]
    [InlineData("bit", true)]
    [InlineData("decimal(18,2)", true)]
    [InlineData("numeric(9,4)", true)]
    [InlineData("money", true)]
    [InlineData("smallmoney", true)]
    [InlineData("float", true)]
    [InlineData("real", true)]
    [InlineData("master.sys.int", true)]
    [InlineData("varchar(20)", false)]
    [InlineData("nvarchar(max)", false)]
    [InlineData("date", false)]
    [InlineData("datetime2(7)", false)]
    [InlineData("uniqueidentifier", false)]
    [InlineData("varbinary(16)", false)]
    [InlineData("xml", false)]
    public void RS003_IsNumericTypeRecognizesSqlNumericTypes(string sqlType, bool expected) =>
        Assert.Equal(expected, TextResultFormatter.IsNumericType(sqlType));
}
