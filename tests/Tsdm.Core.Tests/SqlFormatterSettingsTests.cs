using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-018 SQL formatter settings, <c>.editorconfig</c> overrides and format on save (P-64, #146).</summary>
public sealed class SqlFormatterSettingsTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tsdm-formatter-");

    private SettingsStore CreateStore()
    {
        var config = Path.Combine(_home.FullName, "config");
        var store = new SettingsStore(new AppPaths(config, config, config, config), _ => { });
        store.Reload();
        return store;
    }

    private static string Format(string sql, SqlFormatterOptions options)
    {
        var result = SqlFormatter.Format(sql, options);
        Assert.True(result.Succeeded, result.Error?.Message);
        return result.Text;
    }

    private string WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(_home.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void P2018_2_CommaPlacementLeadingPutsCommasAtStartOfSelectListLines()
    {
        var options = new SqlFormatterOptions { CommaPlacement = SqlCommaPlacement.Leading };

        Assert.Equal("SELECT a\n     , b\n     , c\nFROM t", Format("select a, b, c from t", options));
    }

    [Fact]
    public void P2018_2_LeadingCommaOnOwnLineDoesNotInsertSpuriousBlankLine()
    {
        var options = new SqlFormatterOptions { CommaPlacement = SqlCommaPlacement.Leading };

        Assert.Equal("SELECT a\n     , b\nFROM t", Format("SELECT a\n,\nb FROM t", options));
        Assert.Equal("SELECT a\n\n     , b\nFROM t", Format("SELECT a,\n\nb FROM t", options));
        Assert.Equal("SELECT a\n\n     , b\nFROM t", Format("SELECT a\n\n, b FROM t", options));
        Assert.Equal("SELECT a\n\n     , b\nFROM t", Format("SELECT a,\n\n\nb FROM t", options));
    }

    [Fact]
    public void P2018_2_LeadingCommasApplyToEveryMultilineList()
    {
        var options = new SqlFormatterOptions { CommaPlacement = SqlCommaPlacement.Leading };

        Assert.Equal(
            "UPDATE t\nSET a = 1\n  , b = 2\nWHERE x = 1",
            Format("update t set a = 1, b = 2 where x = 1", options));
        Assert.Equal(
            "SELECT a\nFROM t\nORDER BY a\n       , b",
            Format("select a from t order by a, b", options));
    }

    [Fact]
    public void P2018_2_LeadingCommaSpaceCountZeroPutsItemRightAfterComma()
    {
        var options = new SqlFormatterOptions { CommaPlacement = SqlCommaPlacement.Leading, LeadingCommaSpaceCount = 0 };

        Assert.Equal("SELECT a\n      ,b\nFROM t", Format("select a, b from t", options));
    }

    [Fact]
    public void P2018_2_LeadingCommasUseSpacesWhenIndentingWithTabs()
    {
        var options = new SqlFormatterOptions
        {
            CommaPlacement = SqlCommaPlacement.Leading,
            IndentationMode = SqlIndentationMode.Tabs
        };

        Assert.Equal("SELECT a\n     , b\nFROM t", Format("select a, b from t", options));
    }

    [Fact]
    public void P2018_2_CommaFollowedByCommentStaysTrailingSoCommentsKeepTheirPlace()
    {
        var options = new SqlFormatterOptions { CommaPlacement = SqlCommaPlacement.Leading };

        Assert.Equal(
            "SELECT a, -- first\n       b\n     , c\nFROM t",
            Format("select a, -- first\n b, c from t", options));
    }

    [Fact]
    public void P2018_2_LeadingCommasDoNotTouchSingleLineLists()
    {
        var options = new SqlFormatterOptions
        {
            CommaPlacement = SqlCommaPlacement.Leading,
            MultilineSelectElementsList = false
        };

        Assert.Equal("SELECT a, b\nFROM t", Format("select a, b from t", options));
    }

    [Fact]
    public void P2018_5_KeywordCasingPascalCase()
    {
        Assert.Equal("Select a\nFrom t",
            Format("SELECT a FROM t", new SqlFormatterOptions { KeywordCasing = SqlKeywordCasing.PascalCase }));
    }

    [Theory]
    [InlineData(true, true, "DECLARE @d AS decimal (10, 2);")]
    [InlineData(false, true, "DECLARE @d AS decimal(10, 2);")]
    [InlineData(true, false, "DECLARE @d AS decimal (10,2);")]
    public void P2018_5_SpacingInDataTypes(bool typeAndParameters, bool betweenParameters, string expected)
    {
        var options = new SqlFormatterOptions
        {
            SpaceBetweenDataTypeAndParameters = typeAndParameters,
            SpaceBetweenParametersInDataType = betweenParameters
        };

        Assert.Equal(expected, Format("declare @d as decimal(10,2);", options));
    }

    [Fact]
    public void P2018_5_SqlVersionChoosesTheParserGrammar()
    {
        const string sql = "drop table if exists t";

        Assert.True(SqlFormatter.Format(sql, new SqlFormatterOptions { SqlVersion = SqlFormatterVersion.Sql170 }).Succeeded);
        Assert.False(SqlFormatter.Format(sql, new SqlFormatterOptions { SqlVersion = SqlFormatterVersion.Sql120 }).Succeeded);
    }

    [Fact]
    public void P2018_5_DefaultsMatchCapturedDefaults()
    {
        var options = SqlFormatterSettings.FromSettings(CreateStore());

        Assert.Equal(SqlFormatterOptions.Default, options);
        Assert.False(options.FormatOnSave);
        Assert.Equal(SqlCommaPlacement.Trailing, options.CommaPlacement);
        Assert.Equal(1, options.LeadingCommaSpaceCount);
        Assert.Equal(SqlFormatterVersion.Sql170, options.SqlVersion);
    }

    [Fact]
    public void P2018_2_CommaPlacementSettingReachesTheFormatter()
    {
        var store = CreateStore();
        store.Set(SqlFormatterSettings.CommaPlacement, SqlCommaPlacement.Leading);
        store.Set(SqlFormatterSettings.KeywordCasing, SqlKeywordCasing.Lowercase);
        store.Set(SqlFormatterSettings.FormatOnSave, true);

        var options = SqlFormatterSettings.FromSettings(store);

        Assert.True(options.FormatOnSave);
        Assert.Equal("select a\n     , b\nfrom t", Format("SELECT a, b FROM t", options));
    }

    [Fact]
    public void P2018_3_EditorConfigCommaPlacementLeadingOverridesTheSetting()
    {
        var store = CreateStore();
        store.Set(SqlFormatterSettings.CommaPlacement, SqlCommaPlacement.Trailing);
        WriteFile("project/.editorconfig", "root = true\n\n[*.sql]\ncomma_placement = leading\n");
        var inFolder = WriteFile("project/query.sql", "");
        var nested = WriteFile("project/sub/query.sql", "");
        var outside = WriteFile("other/query.sql", "");

        Assert.Equal(SqlCommaPlacement.Leading, SqlFormatterSettings.Resolve(store, inFolder).CommaPlacement);
        Assert.Equal(SqlCommaPlacement.Leading, SqlFormatterSettings.Resolve(store, nested).CommaPlacement);
        Assert.Equal(SqlCommaPlacement.Trailing, SqlFormatterSettings.Resolve(store, outside).CommaPlacement);
        Assert.Equal(SqlCommaPlacement.Trailing, SqlFormatterSettings.Resolve(store, null).CommaPlacement);
    }

    [Fact]
    public void P2018_3_EditorConfigAppliesOnlyToSqlSectionsAndNearerFilesWin()
    {
        WriteFile("a/.editorconfig", "root = true\n[*]\nkeyword_casing = lowercase\n[*.sql]\nindentation_size = 2\nformat_on_save = true\n");
        WriteFile("a/b/.editorconfig", "[*.sql]\nindentation_size = 8\n[*.txt]\nformat_on_save = false\n");
        var path = WriteFile("a/b/q.sql", "");

        var options = SqlFormatterSettings.Resolve(null, path);

        Assert.Equal(SqlKeywordCasing.Lowercase, options.KeywordCasing);
        Assert.Equal(8, options.IndentationSize);
        Assert.True(options.FormatOnSave);
    }

    [Fact]
    public void P2018_3_EditorConfigIgnoresUnknownKeysAndInvalidValues()
    {
        var options = SqlFormatterSettings.ApplyEditorConfig(SqlFormatterOptions.Default, new Dictionary<string, string>
        {
            ["comma_placement"] = "sideways",
            ["indentation_size"] = "99",
            ["leading_comma_space_count"] = "1",
            ["keyword_casing"] = "2",
            ["new_line_before_from_clause"] = "maybe",
            ["indent_style"] = "tab",
            ["SQL_VERSION"] = "Sql150",
            ["Multiline_Select_Elements_List"] = "FALSE"
        });

        Assert.Equal(SqlFormatterOptions.Default with
        {
            SqlVersion = SqlFormatterVersion.Sql150,
            MultilineSelectElementsList = false
        }, options);
    }

    [Fact]
    public void P2018_3_EditorConfigIgnoresUndocumentedAndCommaSeparatedEnumValues()
    {
        var options = SqlFormatterSettings.ApplyEditorConfig(SqlFormatterOptions.Default, new Dictionary<string, string>
        {
            ["keyword_casing"] = "preserve",
            ["comma_placement"] = "Trailing, Leading",
            ["indentation_mode"] = "Spaces, Tabs",
            ["sql_version"] = "Sql140, Sql150"
        });

        Assert.Equal(SqlFormatterOptions.Default, options);

        var combinedCasing = SqlFormatterSettings.ApplyEditorConfig(SqlFormatterOptions.Default, new Dictionary<string, string>
        {
            ["keyword_casing"] = "Uppercase, Lowercase"
        });
        Assert.Equal(SqlKeywordCasing.Uppercase, combinedCasing.KeywordCasing);

        var combinedToPascal = SqlFormatterSettings.ApplyEditorConfig(SqlFormatterOptions.Default, new Dictionary<string, string>
        {
            ["keyword_casing"] = "Lowercase, Preserve"
        });
        Assert.Equal(SqlKeywordCasing.Uppercase, combinedToPascal.KeywordCasing);

        var store = CreateStore();
        store.Set(SqlFormatterSettings.KeywordCasing, SqlKeywordCasing.Preserve);
        Assert.Equal(SqlKeywordCasing.Uppercase, SqlFormatterSettings.FromSettings(store).KeywordCasing);
    }

    [Fact]
    public void P2018_3_EveryDocumentedKeyTsdmAppliesIsListed()
    {
        Assert.Contains("comma_placement", SqlFormatterSettings.EditorConfigKeys);
        Assert.Contains("format_on_save", SqlFormatterSettings.EditorConfigKeys);
        Assert.Contains("keyword_casing", SqlFormatterSettings.EditorConfigKeys);
        Assert.Contains("space_between_data_type_and_parameters", SqlFormatterSettings.EditorConfigKeys);
        Assert.Equal(25, SqlFormatterSettings.EditorConfigKeys.Count);
    }

    [Theory]
    [InlineData("/home/u/q.sql", true)]
    [InlineData("/home/u/Q.SQL", true)]
    [InlineData("/home/u/notes.txt", false)]
    [InlineData(null, false)]
    public void P2018_4_FormatOnSaveAppliesToSqlFiles(string? path, bool expected)
    {
        Assert.Equal(expected, SqlFormatterSettings.IsFormatOnSaveTarget(path));
    }

    [Fact]
    public void DLG010_SqlFormatterPagesListTheSettingsTheFormatterApplies()
    {
        var root = OptionsCatalog.BuildDefault();
        var formatter = OptionsCatalog.FindCategory(root, OptionsCatalog.SqlFormatterId)!;

        Assert.Equal(
            ["Alignment", "Formatting", "General", "Indentation", "Multiline", "NewLine", "Spacing"],
            formatter.Children.Select(c => c.TitleKey["OptionsPage".Length..]).ToArray());
        Assert.All(formatter.Children, page => Assert.NotEmpty(page.Settings));
        var formatting = OptionsCatalog.FindCategory(root, "sqlFormatter.formatting")!;
        Assert.Equal(
        [
            SqlFormatterSettings.FormatOnSave.Key,
            SqlFormatterSettings.AsKeywordOnOwnLine.Key,
            SqlFormatterSettings.KeywordCasing.Key,
            SqlFormatterSettings.CommaPlacement.Key,
            SqlFormatterSettings.LeadingCommaSpaceCount.Key
        ], formatting.Settings.Select(s => s.Key).ToArray());
        var comma = formatting.Settings.Single(s => s.Key == SqlFormatterSettings.CommaPlacement.Key);
        Assert.Equal(["Trailing", "Leading"], comma.Choices.Select(c => c.Value).ToArray());
        var version = OptionsCatalog.FindCategory(root, "sqlFormatter.general")!.Settings.Single();
        Assert.Equal("Sql170", version.Choices[0].Value);
    }

    [Fact]
    public void DLG010_CommaPlacementWrittenThroughOptionsIsValidatedAndSaved()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();
        var formatting = OptionsCatalog.FindCategory(root, "sqlFormatter.formatting")!;
        var comma = formatting.Settings.Single(s => s.Key == SqlFormatterSettings.CommaPlacement.Key);
        var spaces = formatting.Settings.Single(s => s.Key == SqlFormatterSettings.LeadingCommaSpaceCount.Key);

        Assert.Null(comma.WriteValue(store, "Leading"));
        Assert.Equal("OptionsIntegerOutOfRange", spaces.WriteValue(store, 2));

        Assert.Equal(SqlCommaPlacement.Leading, SqlFormatterSettings.FromSettings(store).CommaPlacement);
        Assert.True(comma.IsModified(store));
    }

    public void Dispose() => _home.Delete(recursive: true);
}
