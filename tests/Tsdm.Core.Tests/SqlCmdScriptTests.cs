using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class SqlCmdScriptTests
{
    private static string? NoEnvironment(string name) => null;

    private static IReadOnlyList<ScriptBatch> Split(string text, Func<string, string?>? environment = null) =>
        SqlCmdScript.Split(text, BatchSplitter.DefaultSeparator, environment ?? NoEnvironment);

    [Fact]
    public void P2008_02_SetVarThenUse_SubstitutesValueAndDropsCommandLine()
    {
        var batch = Assert.Single(Split(":setvar db Sales\nUSE $(db);"));
        Assert.Equal("\nUSE Sales;", batch.Text);
        Assert.Empty(batch.ScriptIssues);
    }

    [Fact]
    public void P2008_03_UndefinedVariable_IsAttachedToItsBatchAndStopsTheRun()
    {
        var batches = Split("SELECT 1\nGO\nSELECT $(x)");
        Assert.Empty(batches[0].ScriptIssues);
        var issue = Assert.Single(batches[1].ScriptIssues);
        Assert.Equal(new SqlCmdIssue(2, SqlCmdIssueKind.UndefinedVariable, "x"), issue);
        Assert.True(issue.StopsRun);
    }

    [Fact]
    public void P2008_VariableNamesAreCaseSensitive()
    {
        var issue = Assert.Single(Assert.Single(Split(":setvar Db A\nSELECT '$(db)'")).ScriptIssues);
        Assert.Equal("db", issue.Argument);
    }

    [Fact]
    public void P2008_EnvironmentVariablesAreVisible_SetVarOverridesThem()
    {
        string? Environment(string name) => name == "HOMEDB" ? "Env" : null;
        Assert.Equal("SELECT 'Env'", Assert.Single(Split("SELECT '$(HOMEDB)'", Environment)).Text);
        Assert.Equal("\nSELECT 'Set'",
            Assert.Single(Split(":setvar HOMEDB Set\nSELECT '$(HOMEDB)'", Environment)).Text);
    }

    [Fact]
    public void P2008_QuotedValue_KeepsSpacesAndDoubledQuotes()
    {
        Assert.Equal("\nPRINT 'a \"b\" c'", Assert.Single(Split(":SETVAR v \"a \"\"b\"\" c\"\nPRINT '$(v)'")).Text);
    }

    [Fact]
    public void P2008_SetVarValueCanReferenceAnEarlierVariable()
    {
        Assert.Equal("\n\nUSE [Sales2];", Assert.Single(Split(":setvar a Sales\n:setvar b $(a)2\nUSE [$(b)];")).Text);
    }

    [Fact]
    public void P2008_SetVarWithoutValue_RemovesTheVariable()
    {
        var issue = Assert.Single(Assert.Single(Split(":setvar a 1\n:setvar a\nSELECT $(a)")).ScriptIssues);
        Assert.Equal(SqlCmdIssueKind.UndefinedVariable, issue.Kind);
    }

    [Fact]
    public void P2008_ReferenceBeforeItsSetVar_IsUndefined()
    {
        var issue = Assert.Single(Assert.Single(Split("SELECT $(a)\n:setvar a 1")).ScriptIssues);
        Assert.Equal(0, issue.Line);
    }

    [Fact]
    public void P2008_CommandInsideBlockCommentOrString_IsIgnored()
    {
        var batch = Assert.Single(Split("/*\n:setvar a b\n*/\nSELECT 'x\n:setvar c d\n'"));
        Assert.Equal("/*\n:setvar a b\n*/\nSELECT 'x\n:setvar c d\n'", batch.Text);
        Assert.Empty(batch.ScriptIssues);
    }

    [Fact]
    public void P2008_CommandMayFollowWhiteSpaceOrAComment()
    {
        Assert.Equal("\n\nSELECT 1, 2", Assert.Single(Split("  :setvar a 1\n/* c */ :setvar b 2\nSELECT $(a), $(b)")).Text);
    }

    [Fact]
    public void P2008_CommandAfterSqlOnTheSameLine_IsNotACommand()
    {
        Assert.Equal(-1, SqlCmdScript.CommandStart("SELECT 1 :setvar a b"));
        Assert.Equal(-1, SqlCmdScript.CommandStart("/* open :setvar a b"));
        Assert.Equal(2, SqlCmdScript.CommandStart("  !! ls"));
    }

    [Fact]
    public void P2008_SetVarWithoutName_IsASyntaxError()
    {
        var issue = Assert.Single(Assert.Single(Split(":setvar\nSELECT 1")).ScriptIssues);
        Assert.Equal(new SqlCmdIssue(0, SqlCmdIssueKind.SyntaxError, ":setvar"), issue);
        Assert.Equal(SqlCmdIssueKind.SyntaxError,
            Assert.Single(Assert.Single(Split(":setvar a b c\nSELECT 1")).ScriptIssues).Kind);
    }

    [Fact]
    public void P2008_OtherCommands_WarnWithoutStopping()
    {
        var batches = Split("SELECT 1\nGO\n:listvar\nGO\nSELECT 2\n:perftrace x");
        Assert.Equal(2, batches.Count);
        var warning = Assert.Single(batches[1].ScriptIssues, issue => issue.Argument == ":listvar");
        Assert.False(warning.StopsRun);
        Assert.Contains(batches[1].ScriptIssues, issue => issue.Argument == ":perftrace");
    }

    [Fact]
    public void P2008_IssueAfterTheLastBatch_GetsAnEmptyBatch()
    {
        var batches = Split("SELECT 1\nGO\n:help");
        Assert.Equal(2, batches.Count);
        Assert.Equal(string.Empty, batches[1].Text);
        Assert.Equal(":help", Assert.Single(batches[1].ScriptIssues).Argument);
    }

    [Fact]
    public void P2008_CommandLinesKeepLineNumbersAndLineEndings()
    {
        var batches = Split(":setvar a 1\r\nGO\r\nSELECT\r\n$(a)");
        var batch = Assert.Single(batches);
        Assert.Equal(2, batch.StartLine);
        Assert.Equal("SELECT\r\n1", batch.Text);
    }

    [Fact]
    public void P2008_SeparatorWithSubstitutedCount_Repeats()
    {
        Assert.Equal(3, Assert.Single(Split(":setvar n 3\nPRINT 1\nGO $(n)")).RepeatCount);
    }

    [Fact]
    public void P2008_09_ModeOff_LeavesCommandLinesInTheBatch()
    {
        Assert.Equal(":setvar a b", Assert.Single(BatchSplitter.Split(":setvar a b")).Text);
    }

    [Fact]
    public void P2008_01_Tokenizer_ShadesCommandLinesOnlyInSqlCmdMode()
    {
        List<SqlToken> tokens = [];
        var end = SqlTokenizer.TokenizeLine("/* c */ :setvar a 'b", SqlLexState.Initial, SqlVocabulary.Latest, tokens,
            sqlCmdMode: true);
        Assert.Equal(SqlLexState.Initial, end);
        Assert.Equal(SqlTokenKind.Comment, tokens[0].Kind);
        Assert.Equal(new SqlToken(8, 12, SqlTokenKind.SqlCmdCommand), tokens[^1]);
        Assert.Equal(SqlLexState.Initial, SqlTokenizer.ScanLineState("/* c */ :setvar a 'b", SqlLexState.Initial, sqlCmdMode: true));

        SqlTokenizer.TokenizeLine(":setvar a b", SqlLexState.Initial, SqlVocabulary.Latest, tokens);
        Assert.DoesNotContain(tokens, token => token.Kind == SqlTokenKind.SqlCmdCommand);

        SqlTokenizer.TokenizeLine(":setvar a b", new SqlLexState(SqlLexMode.BlockComment, 1), SqlVocabulary.Latest,
            tokens, sqlCmdMode: true);
        Assert.DoesNotContain(tokens, token => token.Kind == SqlTokenKind.SqlCmdCommand);
    }
}
