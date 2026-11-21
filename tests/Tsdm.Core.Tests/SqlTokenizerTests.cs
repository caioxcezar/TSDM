using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlTokenizerTests
{
    [Fact]
    public void QE002_1_TokenizesSelectSystemObjectStringCommentAndOperator()
    {
        const string line = "SELECT name FROM sys.objects WHERE name = 'x' -- c";
        var tokens = SqlTokenizer.TokenizeLine(line, SqlLexState.Initial, SqlVocabulary.Latest, out var endState);

        Assert.Equal(SqlLexState.Initial, endState);
        Assert.Equal(
            [
                ("SELECT", SqlTokenKind.Keyword),
                ("name", SqlTokenKind.PlainText),
                ("FROM", SqlTokenKind.Keyword),
                ("sys.objects", SqlTokenKind.SystemObject),
                ("WHERE", SqlTokenKind.Keyword),
                ("name", SqlTokenKind.PlainText),
                ("=", SqlTokenKind.Operator),
                ("'x'", SqlTokenKind.String),
                ("-- c", SqlTokenKind.Comment)
            ],
            tokens.Select(t => (line.Substring(t.Start, t.Length), t.Kind)));
    }

    [Fact]
    public void QE002_2_TokenizesSystemFunctionsGlobalsAndStoredProcedures()
    {
        const string line = "SELECT GETDATE(), COUNT(*), @@ROWCOUNT; EXEC sp_help; EXEC sys.sp_executesql; EXEC xp_cmdshell;";
        var tokens = SqlTokenizer.TokenizeLine(line, SqlLexState.Initial, SqlVocabulary.Latest, out var endState);

        Assert.Equal(SqlLexState.Initial, endState);
        var pairs = tokens.Select(t => (Text: line.Substring(t.Start, t.Length), t.Kind)).ToArray();
        Assert.Contains(("GETDATE", SqlTokenKind.Function), pairs);
        Assert.Contains(("COUNT", SqlTokenKind.Function), pairs);
        Assert.Contains(("@@ROWCOUNT", SqlTokenKind.Function), pairs);
        Assert.Contains(("sp_help", SqlTokenKind.StoredProcedure), pairs);
        Assert.Contains(("sys", SqlTokenKind.SystemObject), pairs);
        Assert.Contains(("sp_executesql", SqlTokenKind.StoredProcedure), pairs);
        Assert.Contains(("xp_cmdshell", SqlTokenKind.StoredProcedure), pairs);
    }

    [Fact]
    public void QE002_3_NestedBlockCommentsAreOneCommentSingleAndMultiline()
    {
        const string single = "/* a /* b */ c */ SELECT 1";
        var tokens = SqlTokenizer.TokenizeLine(single, SqlLexState.Initial, SqlVocabulary.Latest, out var endState);

        Assert.Equal(SqlLexState.Initial, endState);
        Assert.Equal(
            [
                ("/* a /* b */ c */", SqlTokenKind.Comment),
                ("SELECT", SqlTokenKind.Keyword),
                ("1", SqlTokenKind.Number)
            ],
            tokens.Select(t => (single.Substring(t.Start, t.Length), t.Kind)));

        string[] lines =
        [
            "/* outer /* middle",
            "/* inner */ still middle",
            "*/ still outer */ SELECT 2"
        ];
        var state = SqlLexState.Initial;
        var line1 = SqlTokenizer.TokenizeLine(lines[0], state, SqlVocabulary.Latest, out state);
        Assert.Equal(new SqlLexState(SqlLexMode.BlockComment, 2), state);
        Assert.Equal(state, SqlTokenizer.ScanLineState(lines[0], SqlLexState.Initial));
        Assert.Single(line1, t => t.Kind == SqlTokenKind.Comment && t.Length == lines[0].Length);

        var line2 = SqlTokenizer.TokenizeLine(lines[1], state, SqlVocabulary.Latest, out var state2);
        Assert.Equal(new SqlLexState(SqlLexMode.BlockComment, 2), state2);
        Assert.Equal(state2, SqlTokenizer.ScanLineState(lines[1], state));
        Assert.Single(line2, t => t.Kind == SqlTokenKind.Comment && t.Length == lines[1].Length);

        var line3 = SqlTokenizer.TokenizeLine(lines[2], state2, SqlVocabulary.Latest, out var state3);
        Assert.Equal(SqlLexState.Initial, state3);
        Assert.Equal(state3, SqlTokenizer.ScanLineState(lines[2], state2));
        Assert.Equal(
            [
                ("*/ still outer */", SqlTokenKind.Comment),
                ("SELECT", SqlTokenKind.Keyword),
                ("2", SqlTokenKind.Number)
            ],
            line3.Select(t => (lines[2].Substring(t.Start, t.Length), t.Kind)));
    }

    [Fact]
    public void QE002_StringsHandleUnicodePrefixEscapesAndMultiline()
    {
        const string line1 = "SELECT N'a''b', n'open";
        var tokens1 = SqlTokenizer.TokenizeLine(line1, SqlLexState.Initial, SqlVocabulary.Latest, out var state1);
        Assert.Equal(new SqlLexState(SqlLexMode.String, 0), state1);
        Assert.Equal(state1, SqlTokenizer.ScanLineState(line1, SqlLexState.Initial));
        Assert.Equal(
            [
                ("SELECT", SqlTokenKind.Keyword),
                ("N'a''b'", SqlTokenKind.String),
                (",", SqlTokenKind.Operator),
                ("n'open", SqlTokenKind.String)
            ],
            tokens1.Select(t => (line1.Substring(t.Start, t.Length), t.Kind)));

        const string line2 = "still''in' + 'done'";
        var tokens2 = SqlTokenizer.TokenizeLine(line2, state1, SqlVocabulary.Latest, out var state2);
        Assert.Equal(SqlLexState.Initial, state2);
        Assert.Equal(
            [
                ("still''in'", SqlTokenKind.String),
                ("+", SqlTokenKind.Operator),
                ("'done'", SqlTokenKind.String)
            ],
            tokens2.Select(t => (line2.Substring(t.Start, t.Length), t.Kind)));
    }

    [Fact]
    public void QE002_QuotedIdentifiersVariablesAndTempTablesDoNotMatchKeywords()
    {
        const string line = "SELECT [x]]FROM], \"x\"\"WHERE\", @SELECT, @@custom, #FROM, ##WHERE";
        var tokens = SqlTokenizer.TokenizeLine(line, SqlLexState.Initial, SqlVocabulary.Latest, out var endState);

        Assert.Equal(SqlLexState.Initial, endState);
        Assert.Equal(
            [
                ("SELECT", SqlTokenKind.Keyword),
                ("[x]]FROM]", SqlTokenKind.QuotedIdentifier),
                (",", SqlTokenKind.Operator),
                ("\"x\"\"WHERE\"", SqlTokenKind.QuotedIdentifier),
                (",", SqlTokenKind.Operator),
                ("@SELECT", SqlTokenKind.Variable),
                (",", SqlTokenKind.Operator),
                ("@@custom", SqlTokenKind.Variable),
                (",", SqlTokenKind.Operator),
                ("#FROM", SqlTokenKind.PlainText),
                (",", SqlTokenKind.Operator),
                ("##WHERE", SqlTokenKind.PlainText)
            ],
            tokens.Select(t => (line.Substring(t.Start, t.Length), t.Kind)));
    }

    [Fact]
    public void QE002_BatchSeparatorAloneOnLineIsKeywordButInlineIsIdentifier()
    {
        const string solo = "  go  ";
        var soloTokens = SqlTokenizer.TokenizeLine(solo, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        Assert.Equal([("go", SqlTokenKind.Keyword)], soloTokens.Select(t => (solo.Substring(t.Start, t.Length), t.Kind)));

        const string withRepeatAndComment = "GO 3 -- repeat";
        var repeatTokens = SqlTokenizer.TokenizeLine(withRepeatAndComment, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        Assert.Equal(
            [
                ("GO", SqlTokenKind.Keyword),
                ("3", SqlTokenKind.Number),
                ("-- repeat", SqlTokenKind.Comment)
            ],
            repeatTokens.Select(t => (withRepeatAndComment.Substring(t.Start, t.Length), t.Kind)));

        const string inline = "SELECT go FROM t";
        var inlineTokens = SqlTokenizer.TokenizeLine(inline, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        Assert.Contains(inlineTokens, t => inline.Substring(t.Start, t.Length) == "go" && t.Kind == SqlTokenKind.PlainText);

        const string custom = "RUN";
        var customTokens = SqlTokenizer.TokenizeLine(custom, SqlLexState.Initial, SqlVocabulary.Latest, out _, "RUN");
        Assert.Equal([("RUN", SqlTokenKind.Keyword)], customTokens.Select(t => (custom.Substring(t.Start, t.Length), t.Kind)));

        // Inside a multiline comment, GO stays a comment.
        var inComment = SqlTokenizer.TokenizeLine("GO", new SqlLexState(SqlLexMode.BlockComment, 1),
            SqlVocabulary.Latest, out var stillComment);
        Assert.Equal(new SqlLexState(SqlLexMode.BlockComment, 1), stillComment);
        Assert.Equal([("GO", SqlTokenKind.Comment)], inComment.Select(t => ("GO".Substring(t.Start, t.Length), t.Kind)));
    }

    [Fact]
    public void QE002_DualOperatorsWordOperatorsSystemSchemasAndNumbersClassifyAccurately()
    {
        const string line = "SELECT LEFT(a, 2), RIGHT (b, .5), 0x1A2B, 1.5e-3 FROM INFORMATION_SCHEMA.TABLES LEFT JOIN sysobjects ON a = b AND c <> 0";
        var tokens = SqlTokenizer.TokenizeLine(line, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        var pairs = tokens.Select(t => (Text: line.Substring(t.Start, t.Length), t.Kind)).ToArray();

        Assert.Contains(("LEFT", SqlTokenKind.Function), pairs);
        Assert.Contains(("RIGHT", SqlTokenKind.Function), pairs);
        Assert.Contains(("LEFT", SqlTokenKind.Operator), pairs);
        Assert.Contains(("JOIN", SqlTokenKind.Operator), pairs);
        Assert.Contains(("AND", SqlTokenKind.Operator), pairs);
        Assert.Contains(("<>", SqlTokenKind.Operator), pairs);
        Assert.Contains(("INFORMATION_SCHEMA.TABLES", SqlTokenKind.SystemObject), pairs);
        Assert.Contains(("sysobjects", SqlTokenKind.SystemObject), pairs);
        Assert.Contains((".5", SqlTokenKind.Number), pairs);
        Assert.Contains(("0x1A2B", SqlTokenKind.Number), pairs);
        Assert.Contains(("1.5e-3", SqlTokenKind.Number), pairs);
    }

    [Fact]
    public void QE002_TemplateParametersRecognizeThreePartFormWithoutBreakingComparisons()
    {
        const string template = "CREATE TABLE <Table_Name, sysname, dbo.Sample> (c <@type, decimal(18, 2), 0>);";
        var templateTokens = SqlTokenizer.TokenizeLine(template, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        var templateTexts = templateTokens
            .Where(t => t.Kind == SqlTokenKind.TemplateParameter)
            .Select(t => template.Substring(t.Start, t.Length))
            .ToArray();
        Assert.Equal(["<Table_Name, sysname, dbo.Sample>", "<@type, decimal(18, 2), 0>"], templateTexts);

        const string comparison = "SELECT CASE WHEN a < b AND c > d THEN 1 END";
        var comparisonTokens = SqlTokenizer.TokenizeLine(comparison, SqlLexState.Initial, SqlVocabulary.Latest, out _);
        Assert.DoesNotContain(comparisonTokens, t => t.Kind == SqlTokenKind.TemplateParameter);
        Assert.Contains(comparisonTokens, t => comparison.Substring(t.Start, t.Length) == "<" && t.Kind == SqlTokenKind.Operator);
    }

    [Fact]
    public void QE002_EngineVersionSelectsMatchingVocabularyAndUnknownFallsBackToLatest()
    {
        var v14 = SqlVocabulary.ForEngineVersion(14);
        var v15 = SqlVocabulary.ForEngineVersion(15);
        var v16 = SqlVocabulary.ForEngineVersion(16);
        var v17 = SqlVocabulary.ForEngineVersion(17);

        Assert.Equal(14, v14.EngineMajorVersion);
        Assert.Equal(15, v15.EngineMajorVersion);
        Assert.Equal(16, v16.EngineMajorVersion);
        Assert.Equal(17, v17.EngineMajorVersion);
        Assert.Same(v17, SqlVocabulary.Latest);
        Assert.Same(SqlVocabulary.Latest, SqlVocabulary.ForEngineVersion(null));
        Assert.Same(SqlVocabulary.Latest, SqlVocabulary.ForEngineVersion(99));

        Assert.False(v14.IsSystemFunction("APPROX_COUNT_DISTINCT"));
        Assert.True(v15.IsSystemFunction("APPROX_COUNT_DISTINCT"));
        Assert.False(v15.IsSystemFunction("DATETRUNC"));
        Assert.True(v16.IsSystemFunction("DATETRUNC"));
        Assert.False(v16.IsSystemFunction("REGEXP_LIKE"));
        Assert.True(v17.IsSystemFunction("REGEXP_LIKE"));
        Assert.False(v16.IsKeyword("VECTOR"));
        Assert.True(v17.IsKeyword("VECTOR"));

        // Keywords, operators and functions must not conflict.
        foreach (var version in SqlVocabulary.SupportedVersions)
        {
            var vocab = SqlVocabulary.ForEngineVersion(version);
            Assert.Empty(vocab.Keywords.Intersect(vocab.SystemFunctions, StringComparer.OrdinalIgnoreCase));
            Assert.Empty(vocab.Keywords.Intersect(vocab.Operators, StringComparer.OrdinalIgnoreCase));
            Assert.Empty(vocab.Operators.Intersect(vocab.SystemFunctions, StringComparer.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void QE002_14_EditorColorOverridesPersistPerThemeAndNotifyListeners()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
            var store = new SettingsStore(paths, _ => { });
            List<string?> notifications = [];
            store.Changed += (_, key) => notifications.Add(key);

            var lightSetting = SettingsStore.EditorColors("Light");
            Assert.Empty(store.Get(lightSetting));

            store.Set(lightSetting, new Dictionary<string, SyntaxColorOverride>
            {
                ["Keyword"] = new("#800080", Bold: true)
            });
            Assert.Equal([lightSetting.Key], notifications);

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            var saved = reloaded.Get(lightSetting);
            Assert.Equal("#800080", saved["Keyword"].Foreground);
            Assert.True(saved["Keyword"].Bold);
            Assert.Empty(reloaded.Get(SettingsStore.EditorColors("Dark")));

            store.Set(lightSetting, []);
            Assert.Empty(store.Get(lightSetting));
            Assert.Equal(2, notifications.Count);
        }
        finally
        {
            Directory.Delete(temp.FullName, recursive: true);
        }
    }
}
