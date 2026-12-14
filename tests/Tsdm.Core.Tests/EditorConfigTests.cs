using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>The <c>.editorconfig</c> reader behind P2-018 §7.5 (P-64, #146).</summary>
public sealed class EditorConfigTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tsdm-editorconfig-");

    [Fact]
    public void ParseReadsRootSectionsAndLowercaseKeys()
    {
        var document = EditorConfig.Parse(
            "# comment\nroot = TRUE\n\n[*.sql]\nComma_Placement = Leading ; not a comment\n; comment\n[{a,b}.sql]\nkey=value\n");

        Assert.True(document.IsRoot);
        Assert.Equal(["*.sql", "{a,b}.sql"], document.Sections.Select(s => s.Glob).ToArray());
        var property = Assert.Single(document.Sections[0].Properties);
        Assert.Equal("comma_placement", property.Key);
        Assert.Equal("Leading ; not a comment", property.Value);
    }

    [Fact]
    public void ParseStripsBomBeforeTrimmingSpaces()
    {
        var document = EditorConfig.Parse("\uFEFF  [*.sql]\ncomma_placement = leading");

        var section = Assert.Single(document.Sections);
        Assert.Equal("*.sql", section.Glob);
        var property = Assert.Single(section.Properties);
        Assert.Equal("comma_placement", property.Key);
        Assert.Equal("leading", property.Value);
    }

    [Theory]
    [InlineData("*.sql", "q.sql", true)]
    [InlineData("*.sql", "deep/dir/q.sql", true)]
    [InlineData("*.sql", "q.sqlx", false)]
    [InlineData("*", "dir/q.sql", true)]
    [InlineData("/*.sql", "dir/q.sql", false)]
    [InlineData("dir/*.sql", "dir/q.sql", true)]
    [InlineData("dir/*.sql", "dir/sub/q.sql", false)]
    [InlineData("dir/**.sql", "dir/sub/q.sql", true)]
    [InlineData("**/sub/*.sql", "sub/q.sql", true)]
    [InlineData("{a,b}.sql", "b.sql", true)]
    [InlineData("{a,b}.sql", "c.sql", false)]
    [InlineData("*.{sql,txt}", "q.txt", true)]
    [InlineData("q?.sql", "q1.sql", true)]
    [InlineData("q[0-9].sql", "q5.sql", true)]
    [InlineData("q[!0-9].sql", "q5.sql", false)]
    [InlineData("q{1..3}.sql", "q2.sql", true)]
    [InlineData("q{1..3}.sql", "q4.sql", false)]
    [InlineData("{a{1..2},b}", "a1", true)]
    [InlineData("{a{1..2},b}", "a2", true)]
    [InlineData("{a{1..2},b}", "b", true)]
    [InlineData("{a{1..2},b}", "a3", false)]
    [InlineData("{a{1..2},b}.sql", "a2.sql", true)]
    [InlineData("{a{1..2},b}.sql", "b.sql", true)]
    [InlineData("{a,{b},c}.sql", "{b}.sql", true)]
    [InlineData("{a,{b},c}.sql", "c.sql", true)]
    [InlineData("a[x\\]y].sql", "ax.sql", true)]
    [InlineData("a[x\\]y].sql", "a].sql", true)]
    [InlineData("a[x\\]y].sql", "ay.sql", true)]
    [InlineData("a[x\\]y].sql", "a\\.sql", false)]
    [InlineData("a[!\\]].sql", "a].sql", false)]
    [InlineData("a[!\\]].sql", "ax.sql", true)]
    [InlineData("a[\\\\].sql", "a\\.sql", true)]
    [InlineData("a[\\\\].sql", "a].sql", false)]
    public void GlobMatchesFollowEditorConfigRules(string glob, string path, bool expected)
    {
        Assert.Equal(expected, EditorConfig.GlobMatches(glob, path));
    }

    [Fact]
    public void PropertiesStopAtRootAndLaterSectionsWin()
    {
        File.WriteAllText(Path.Combine(_home.FullName, ".editorconfig"), "[*.sql]\nouter = yes\n");
        var project = Directory.CreateDirectory(Path.Combine(_home.FullName, "project"));
        File.WriteAllText(Path.Combine(project.FullName, ".editorconfig"),
            "root = true\n[*.sql]\nkeyword_casing = lowercase\n[q.sql]\nkeyword_casing = uppercase\n");

        var properties = EditorConfig.GetProperties(Path.Combine(project.FullName, "q.sql"));

        Assert.False(properties.ContainsKey("outer"));
        Assert.Equal("uppercase", properties["KEYWORD_CASING"]);
    }

    public void Dispose() => _home.Delete(recursive: true);
}
