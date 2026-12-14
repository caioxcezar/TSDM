using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-018 SQL formatter engine (P-63, #65).</summary>
public class SqlFormatterTests
{
    private static string Format(string sql, SqlFormatterOptions? options = null)
    {
        var result = SqlFormatter.Format(sql, options);
        Assert.True(result.Succeeded, result.Error?.Message);
        return result.Text;
    }

    [Fact]
    public void P2018_5_SyntaxErrorLeavesTextUnchangedAndReportsTheError()
    {
        const string broken = "select a,, from t where";
        var result = SqlFormatter.Format(broken);

        Assert.False(result.Succeeded);
        Assert.False(result.Changed);
        Assert.Equal(broken, result.Text);
        var error = Assert.IsType<SqlFormatError>(result.Error);
        Assert.Equal(1, error.Line);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public void P2018_5_ErrorInALaterBatchRejectsTheWholeScript()
    {
        const string script = "select 1\nGO\nselect from\nGO\nselect 2";
        var result = SqlFormatter.Format(script);

        Assert.False(result.Succeeded);
        Assert.Equal(script, result.Text);
        Assert.Equal(3, result.Error!.Line);
    }

    [Fact]
    public void P2018_SelectPutsClausesOnNewLinesAndAlignsLists()
    {
        var text = Format("select o.id, o.total, c.name from dbo.Orders o inner join dbo.Customers c on c.id = o.customer_id "
            + "where o.total > 10 and c.active = 1 group by o.id, c.name having count(*) > 1 order by o.id, c.name;");

        Assert.Equal(
            """
            SELECT o.id,
                   o.total,
                   c.name
            FROM dbo.Orders o
            INNER JOIN dbo.Customers c
                ON c.id = o.customer_id
            WHERE o.total > 10
                  AND c.active = 1
            GROUP BY o.id,
                     c.name
            HAVING count(*) > 1
            ORDER BY o.id,
                     c.name;
            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void P2018_BetweenAndIsNotAPredicateBreak()
    {
        Assert.Equal("SELECT a\nFROM t\nWHERE a BETWEEN 1 AND 2\n      OR b = 3",
            Format("select a from t where a between 1 and 2 or b = 3"));
    }

    [Fact]
    public void P2018_KeywordsUppercaseIdentifiersAndFunctionsKeepTheirSpelling()
    {
        Assert.Equal("SELECT MyCol,\n       getdate() AS Now\nFROM [dbo].[T] AS x",
            Format("select MyCol, getdate() as Now from [dbo].[T] as x"));
    }

    [Theory]
    [InlineData(SqlKeywordCasing.Lowercase, "select a\nfrom t")]
    [InlineData(SqlKeywordCasing.Preserve, "Select a\nFROM t")]
    public void P2018_KeywordCasingOption(SqlKeywordCasing casing, string expected)
    {
        Assert.Equal(expected, Format("Select a FROM t", new SqlFormatterOptions { KeywordCasing = casing }));
    }

    [Fact]
    public void P2018_7_3_CommentsArePreserved()
    {
        const string script = "-- header\nselect a, -- first\n b /* second */\nfrom t -- tail\n/* closing */";
        var text = Format(script);

        Assert.Equal("-- header\nSELECT a, -- first\n       b /* second */\nFROM t -- tail\n/* closing */", text);
    }

    [Fact]
    public void P2018_7_3_BatchSeparatorsStayOnTheirOwnLines()
    {
        var text = Format("select 1\ngo\n\nselect 2\n    GO\nselect 3 go");

        // GO after code on the same line is an alias, not a separator (QE-003).
        Assert.Equal("SELECT 1\ngo\n\nSELECT 2\nGO\nSELECT 3 go", text);
    }

    [Fact]
    public void P2018_BlocksAndControlFlowAreIndented()
    {
        var text = Format("if exists (select 1 from t where x = 1) begin update t set a = 1, b = 2 where id = 3; "
            + "delete from t where id = 4 end else if @x = 1 select 2 else select 3");

        Assert.Equal(
            """
            IF EXISTS (
                SELECT 1
                FROM t
                WHERE x = 1
            )
            BEGIN
                UPDATE t
                SET a = 1,
                    b = 2
                WHERE id = 3;
                DELETE FROM t
                WHERE id = 4
            END
            ELSE IF @x = 1
                SELECT 2
            ELSE
                SELECT 3
            """.ReplaceLineEndings("\n"), text);
    }

    [Fact]
    public void P2018_TryCatchBlocks()
    {
        Assert.Equal("BEGIN TRY\n    SELECT 1/0\nEND TRY\nBEGIN CATCH\n    SELECT error_message()\nEND CATCH",
            Format("begin try select 1/0 end try begin catch select error_message() end catch"));
    }

    [Fact]
    public void P2018_AsKeywordOnOwnLineForModules()
    {
        var text = Format("create procedure dbo.p @a as int, @b int = 0 with execute as caller as begin set nocount on; "
            + "select * from t where id in (select id from u) end");

        Assert.Equal(
            """
            CREATE PROCEDURE dbo.p @a AS int, @b int = 0 WITH EXECUTE AS caller
            AS
            BEGIN
                SET nocount ON;
                SELECT *
                FROM t
                WHERE id IN (
                    SELECT id
                    FROM u
                )
            END
            """.ReplaceLineEndings("\n"), text);

        Assert.Equal("CREATE VIEW dbo.v\nAS\nSELECT a\nFROM t", Format("create view dbo.v as select a from t"));
        Assert.Equal("CREATE VIEW dbo.v AS\nSELECT a\nFROM t",
            Format("create view dbo.v as select a from t", new SqlFormatterOptions { AsKeywordOnOwnLine = false }));
    }

    [Fact]
    public void P2018_WithExecAsKeepsExecuteAsTogetherAndPutsModuleAsOnOwnLine()
    {
        Assert.Equal(
            """
            CREATE PROCEDURE dbo.p @a int WITH EXEC AS owner
            AS
            BEGIN
                SELECT 1
            END
            """.ReplaceLineEndings("\n"),
            Format("create procedure dbo.p @a int with exec as owner as begin select 1 end"));

        Assert.Equal(
            """
            CREATE FUNCTION dbo.f (@a int) returns int WITH EXEC AS caller
            AS
            BEGIN
                RETURN @a
            END
            """.ReplaceLineEndings("\n"),
            Format("create function dbo.f (@a int) returns int with exec as caller as begin return @a end"));

        Assert.Equal(
            """
            CREATE TRIGGER dbo.tr ON dbo.t WITH EXEC AS caller after INSERT
            AS
            BEGIN
                SELECT 1
            END
            """.ReplaceLineEndings("\n"),
            Format("create trigger dbo.tr on dbo.t with exec as caller after insert as begin select 1 end"));
    }

    [Fact]
    public void P2018_CommonTableExpressionsAndUnions()
    {
        Assert.Equal("WITH cte AS (\n    SELECT a\n    FROM t\n)\nSELECT a\nFROM cte\nUNION ALL\nSELECT b\nFROM u",
            Format("with cte as (select a from t) select a from cte union all select b from u"));
    }

    [Fact]
    public void P2018_CommonTableExpressionsBeforeDmlStartMainStatementOnNewLine()
    {
        Assert.Equal(
            "WITH cte AS (\n    SELECT a\n    FROM t\n)\nUPDATE cte\nSET a = 1",
            Format("with cte as (select a from t) update cte set a = 1"));

        Assert.Equal(
            "WITH cte AS (\n    SELECT a\n    FROM t\n)\nDELETE FROM cte\nWHERE a = 1",
            Format("with cte as (select a from t) delete from cte where a = 1"));

        Assert.Equal(
            "WITH cte AS (\n    SELECT a\n    FROM t\n)\nINSERT INTO u (a)\nSELECT a\nFROM cte",
            Format("with cte as (select a from t) insert into u (a) select a from cte"));

        Assert.Equal(
            "WITH cte AS (\n    SELECT a\n    FROM t\n)\nMERGE u using cte ON u.a = cte.a WHEN matched THEN DELETE;",
            Format("with cte as (select a from t) merge u using cte on u.a = cte.a when matched then delete;"));

        Assert.Equal(
            "SELECT 1;\nUPDATE t\nSET a = 1;\nDELETE FROM t;\nINSERT INTO t\nVALUES (1)",
            Format("select 1; update t set a = 1; delete from t; insert into t values (1)"));
    }

    [Fact]
    public void P2018_InsertValuesAndSelect()
    {
        Assert.Equal("INSERT INTO t (a, b)\nVALUES (1, 2),\n       (3, 4);\nINSERT INTO t (a)\nSELECT a\nFROM u",
            Format("insert into t (a, b) values (1, 2), (3, 4); insert into t (a) select a from u"));
    }

    [Fact]
    public void P2018_UnhandledLineBreaksAreKeptAndReindented()
    {
        Assert.Equal("CREATE TABLE dbo.T (\n    id int NOT NULL,\n    name nvarchar (50) NULL\n)",
            Format("create table dbo.T (\n  id int not null,\n        name nvarchar(50) null\n   )"));
    }

    [Fact]
    public void P2018_LeadingCommasBecomeTrailing()
    {
        Assert.Equal("SELECT a,\n       b,\n       c\nFROM t", Format("SELECT a\n, b\n, c FROM t"));
    }

    [Fact]
    public void P2018_FormattingIsIdempotent()
    {
        const string script = "select a, case when b = 1 then 'x'\n else 'y' end as c from t where a in (select a from u) and b = 2";
        var once = Format(script);

        Assert.Equal(once, Format(once));
    }

    [Fact]
    public void P2018_CrLfLineEndingsArePreserved()
    {
        Assert.Equal("SELECT a,\r\n       b\r\nFROM t;\r\nSELECT 1", Format("select a, b from t;\r\nselect 1"));
    }

    [Fact]
    public void P2018_TabIndentationMode()
    {
        var options = new SqlFormatterOptions { IndentationMode = SqlIndentationMode.Tabs };
        Assert.Equal("BEGIN\n\tSELECT 1\nEND", Format("begin select 1 end", options));
    }

    [Fact]
    public void P2018_EmptyAndCommentOnlyTextIsUnchanged()
    {
        Assert.False(SqlFormatter.Format(string.Empty).Changed);
        Assert.False(SqlFormatter.Format("  \n").Changed);
        Assert.Equal("-- note\n/* block */", Format("-- note\n/* block */"));
    }

    [Fact]
    public void P2018_1_RangeFormatsOnlyTheRangeAndKeepsItsLineIndentation()
    {
        const string document = "BEGIN\n    select a, b from t where x=1\nEND";
        var start = document.IndexOf("select", StringComparison.Ordinal);
        var end = document.IndexOf("\nEND", StringComparison.Ordinal);

        var result = SqlFormatter.FormatRange(document, start, end - start);

        Assert.True(result.Succeeded);
        Assert.Equal("SELECT a,\n           b\n    FROM t\n    WHERE x=1", result.Text);
    }

    [Fact]
    public void P2018_1_SingleLineRangeInsideCrLfDocumentEmitsCrLf()
    {
        const string document = "select 1\r\nselect a, b from t\r\nselect 2";
        const string selection = "select a, b from t";
        var start = document.IndexOf(selection, StringComparison.Ordinal);

        var result = SqlFormatter.FormatRange(document, start, selection.Length);

        Assert.True(result.Succeeded);
        Assert.Equal("SELECT a,\r\n       b\r\nFROM t", result.Text);
    }

    [Fact]
    public void P2018_1_PartialStatementRangeIsRejected()
    {
        const string document = "select a, b from t where x = 1";
        var result = SqlFormatter.FormatRange(document, 0, "select a, b from".Length);

        Assert.False(result.Succeeded);
        Assert.Equal("select a, b from", result.Text);
    }

    [Fact]
    public void P2018_MapOffsetKeepsTheCaretOnItsToken()
    {
        const string script = "select a, bcd from t";
        var result = SqlFormatter.Format(script);
        var caret = script.IndexOf("cd", StringComparison.Ordinal);

        var mapped = result.MapOffset(caret);

        Assert.Equal("cd", result.Text.Substring(mapped, 2));
        Assert.Equal(0, result.MapOffset(0));
        Assert.Equal(result.Text.Length, result.MapOffset(script.Length));
    }
}
