using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-007 Surround With, Add/Remove and Import (P-22, #94).</summary>
public sealed class CodeSnippetSurroundTests : IDisposable
{
    private const string Valid = """
        <?xml version="1.0" encoding="utf-8"?>
        <CodeSnippets xmlns="http://schemas.microsoft.com/VisualStudio/2005/CodeSnippet">
          <CodeSnippet Format="1.0.0">
            <Header><Title>Top Rows</Title><SnippetTypes><SnippetType>Expansion</SnippetType></SnippetTypes></Header>
            <Snippet><Code Language="SQL"><![CDATA[SELECT TOP (10) * FROM $end$]]></Code></Snippet>
          </CodeSnippet>
        </CodeSnippets>
        """;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tsdm-p22-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public void P2007_3_SurroundPickerOffersBeginIfWhile()
    {
        var picker = CodeSnippetPicker.ForSurroundWith(CodeSnippetLibrary.Load(userRoot: null));
        Assert.True(picker.IsSurroundWith);
        Assert.Equal(["Begin", "If", "While", CodeSnippetLibrary.MyCodeSnippets], picker.Items.Select(item => item.Label));
        Assert.All(picker.Items.Take(3), item => Assert.True(item.Snippet!.IsSurroundsWith));

        picker.TypeText("wh");
        Assert.Equal("While", Assert.Single(picker.Items).Label);
        Assert.Equal("While", picker.Commit()!.Title);
    }

    [Fact]
    public void P2007_3_ReindentMovesTheLinesOneLevelIn()
    {
        Assert.Equal("\tSELECT 1;\n\t\tSELECT 2;\n\n\tSELECT 3;",
            CodeSnippetSurround.Reindent("    SELECT 1;\r\n    \tSELECT 2;\n   \n    SELECT 3;", "\t"));
        Assert.Equal("    x", CodeSnippetSurround.Reindent("x", "    "));
        var begin = CodeSnippetLibrary.Load(userRoot: null).Folders.Single(folder => folder.Name == CodeSnippetLibrary.SurroundWithFolder)
            .Snippets.Single(snippet => snippet.Title == "Begin");
        Assert.Equal(["BEGIN\n", "selected", "end", "\nEND"], begin.ParseBody().Select(part => part switch
        {
            CodeSnippetPart.Text text => text.Value,
            CodeSnippetPart.Selected => "selected",
            CodeSnippetPart.End => "end",
            _ => "?"
        }));
    }

    [Fact]
    public void P2007_4_5_ImportCopiesValidFilesAndRejectsInvalidOnes()
    {
        var source = Directory.CreateDirectory(Path.Combine(_root.FullName, "source"));
        File.WriteAllText(Path.Combine(source.FullName, "top.snippet"), Valid);
        File.WriteAllText(Path.Combine(source.FullName, "broken.snippet"), "<CodeSnippets>");
        File.WriteAllText(Path.Combine(source.FullName, "csharp.snippet"), Valid.Replace("Language=\"SQL\"", "Language=\"CSharp\"", StringComparison.Ordinal));
        var userRoot = Path.Combine(_root.FullName, "snippets");
        var mine = Path.Combine(userRoot, CodeSnippetLibrary.MyCodeSnippets);

        var results = CodeSnippetLibrary.Import(
            new[] { "top.snippet", "broken.snippet", "csharp.snippet" }.Select(name => Path.Combine(source.FullName, name)), mine);

        Assert.Equal([true, false, false], results.Select(result => result.IsImported));
        Assert.Equal(CodeSnippetFileError.NotXml, results[1].File.Error);
        Assert.Equal((CodeSnippetFileError.UnsupportedLanguage, "CSharp"), (results[2].File.Error, results[2].File.Detail));
        Assert.Equal(["top.snippet"], Directory.GetFiles(mine).Select(Path.GetFileName));
        var folder = CodeSnippetLibrary.Load(userRoot).Folders.Single(item => item.Name == CodeSnippetLibrary.MyCodeSnippets);
        Assert.Equal(["Top Rows"], folder.Snippets.Select(snippet => snippet.Title));
    }

    [Fact]
    public void P2007_AddRegistersAFolderAndRemoveUnregistersIt()
    {
        var userRoot = Path.Combine(_root.FullName, "snippets");
        var team = Directory.CreateDirectory(Path.Combine(_root.FullName, "Team Snippets"));
        File.WriteAllText(Path.Combine(team.FullName, "top.snippet"), Valid);

        Assert.True(CodeSnippetLibrary.Register(userRoot, team.FullName));
        Assert.False(CodeSnippetLibrary.Register(userRoot, team.FullName));
        Assert.False(CodeSnippetLibrary.Register(userRoot, Path.Combine(userRoot, CodeSnippetLibrary.MyCodeSnippets)));

        var added = CodeSnippetLibrary.Load(userRoot).Folders.Last();
        Assert.Equal(("Team Snippets", false, true), (added.Name, added.IsShipped, added.IsRemovable));
        Assert.Equal(["Top Rows"], added.Snippets.Select(snippet => snippet.Title));
        Assert.Contains(new CodeSnippetPicker(CodeSnippetLibrary.Load(userRoot)).Items, item => item.Label == "Team Snippets");

        Assert.True(CodeSnippetLibrary.Unregister(userRoot, team.FullName));
        Assert.DoesNotContain(CodeSnippetLibrary.Load(userRoot).Folders, folder => folder.Name == "Team Snippets");
        Assert.True(File.Exists(Path.Combine(team.FullName, "top.snippet")));
    }
}
