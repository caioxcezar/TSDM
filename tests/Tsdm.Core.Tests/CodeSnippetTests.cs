using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-007 §7.3 snippet file format, shipped folders and the picker model (P-21, #64).</summary>
public sealed class CodeSnippetTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("tsdm-p21-");

    public void Dispose() => _root.Delete(recursive: true);

    private const string ValidFile = """
        <?xml version="1.0" encoding="utf-8"?>
        <CodeSnippets xmlns="http://schemas.microsoft.com/VisualStudio/2005/CodeSnippet">
          <CodeSnippet Format="1.0.0">
            <Header>
              <Title>Select Rows</Title>
              <Shortcut>sel</Shortcut>
              <Description>Selects rows.</Description>
              <Author>Someone</Author>
              <SnippetTypes>
                <SnippetType>Expansion</SnippetType>
                <SnippetType>SurroundsWith</SnippetType>
              </SnippetTypes>
            </Header>
            <Snippet>
              <Declarations>
                <Literal><ID>Table</ID><ToolTip>Table name</ToolTip><Default>dbo.T</Default></Literal>
                <Literal Editable="false"><ID>Fixed</ID><Default>42</Default></Literal>
              </Declarations>
              <Code Language="sql"><![CDATA[SELECT $Fixed$, '$$' FROM $Table$; -- $Table$ $unknown$
        $selected$$end$]]></Code>
            </Snippet>
          </CodeSnippet>
        </CodeSnippets>
        """;

    [Fact]
    public void P2007_7_3_ReadsHeaderDeclarationsAndCode()
    {
        var result = CodeSnippetFile.Parse(ValidFile, "select.snippet");

        Assert.True(result.IsValid);
        var snippet = Assert.Single(result.Snippets);
        Assert.Equal("Select Rows", snippet.Title);
        Assert.Equal("sel", snippet.Shortcut);
        Assert.Equal("Selects rows.", snippet.Description);
        Assert.Equal("Someone", snippet.Author);
        Assert.True(snippet.IsExpansion);
        Assert.True(snippet.IsSurroundsWith);
        Assert.Equal(["Table", "Fixed"], snippet.Literals.Select(literal => literal.Id));
        Assert.Equal("Table name", snippet.Literals[0].ToolTip);
        Assert.False(snippet.Literals[1].Editable);
    }

    [Fact]
    public void P2007_7_3_BodyResolvesLinkedFieldsMarkersAndEscapes()
    {
        var snippet = Assert.Single(CodeSnippetFile.Parse(ValidFile, "select.snippet").Snippets);

        var parts = snippet.ParseBody();

        Assert.Equal(
        [
            new CodeSnippetPart.Text("SELECT 42, '$' FROM "),
            new CodeSnippetPart.Field(snippet.Literals[0]),
            new CodeSnippetPart.Text("; -- "),
            new CodeSnippetPart.Field(snippet.Literals[0]),
            new CodeSnippetPart.Text(" $unknown$\n"),
            new CodeSnippetPart.Selected(),
            new CodeSnippetPart.End()
        ], parts);
        Assert.Equal("SELECT 42, '$' FROM dbo.T; -- dbo.T $unknown$\n", snippet.ExpandDefaults());
    }

    [Theory]
    [InlineData("<CodeSnippets><CodeSnippet>", CodeSnippetFileError.NotXml)]
    [InlineData("<Other/>", CodeSnippetFileError.NoSnippet)]
    [InlineData("<CodeSnippets/>", CodeSnippetFileError.NoSnippet)]
    [InlineData("<CodeSnippet><Header/><Snippet><Code Language=\"SQL\">x</Code></Snippet></CodeSnippet>", CodeSnippetFileError.MissingTitle)]
    [InlineData("<CodeSnippet><Header><Title>T</Title></Header><Snippet/></CodeSnippet>", CodeSnippetFileError.MissingCode)]
    [InlineData("<CodeSnippet><Header><Title>T</Title></Header><Snippet><Code Language=\"CSharp\">x</Code></Snippet></CodeSnippet>", CodeSnippetFileError.UnsupportedLanguage)]
    [InlineData("<CodeSnippet><Header><Title>T</Title><SnippetTypes><SnippetType>Refactoring</SnippetType></SnippetTypes></Header><Snippet><Code Language=\"SQL\">x</Code></Snippet></CodeSnippet>", CodeSnippetFileError.MissingSnippetType)]
    [InlineData("<CodeSnippet><Header><Title>T</Title></Header><Snippet><Declarations><Literal><Default>a</Default></Literal></Declarations><Code Language=\"SQL\">x</Code></Snippet></CodeSnippet>", CodeSnippetFileError.MissingLiteralId)]
    public void P2007_7_4_InvalidFilesNameTheReason(string xml, CodeSnippetFileError expected)
    {
        var result = CodeSnippetFile.Parse(xml, "bad.snippet");

        Assert.False(result.IsValid);
        Assert.Equal(expected, result.Error);
        Assert.Equal("bad.snippet", result.FileName);
        Assert.Empty(result.Snippets);
    }

    [Fact]
    public void P2007_7_3_HeaderWithoutSnippetTypesIsAnExpansion()
    {
        var result = CodeSnippetFile.Parse(
            "<CodeSnippet><Header><Title>T</Title></Header><Snippet><Code Language=\"SQL\">x</Code></Snippet></CodeSnippet>", "t.snippet");

        Assert.True(Assert.Single(result.Snippets).IsExpansion);
    }

    [Fact]
    public void P2007_4_ShipsEveryDocumentedFolderInOrderWithOriginalExpansionSnippets()
    {
        var library = CodeSnippetLibrary.Load(userRoot: null);

        Assert.Equal([.. CodeSnippetLibrary.ShippedFolderNames, CodeSnippetLibrary.MyCodeSnippets],
            library.Folders.Select(folder => folder.Name));
        Assert.All(library.Folders.Where(folder => folder.IsShipped), folder =>
        {
            Assert.NotEmpty(folder.Snippets);
            var surround = folder.Name == CodeSnippetLibrary.SurroundWithFolder;
            Assert.All(folder.Snippets, snippet => Assert.Equal(!surround, snippet.IsExpansion));
            Assert.All(folder.Snippets, snippet => Assert.Equal(surround, snippet.IsSurroundsWith));
        });
        var table = library.Folders.Single(folder => folder.Name == "Table");
        Assert.Contains("Create Table", table.Snippets.Select(snippet => snippet.Title));
        Assert.Contains("Drop Table", table.Snippets.Select(snippet => snippet.Title));
        Assert.Contains("Add a Column", table.Snippets.Select(snippet => snippet.Title));
        Assert.StartsWith("CREATE TABLE dbo.TableName", table.Snippets.Single(snippet => snippet.Title == "Create Table").ExpandDefaults(), StringComparison.Ordinal);
    }

    [Fact]
    public void P2007_10_UserFolderReadsSnippetFilesCaseSensitivelyAndSkipsInvalidOnes()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.FullName, CodeSnippetLibrary.MyCodeSnippets));
        File.WriteAllText(Path.Combine(folder.FullName, "mine.snippet"), ValidFile);
        File.WriteAllText(Path.Combine(folder.FullName, "upper.SNIPPET"), ValidFile);
        File.WriteAllText(Path.Combine(folder.FullName, "broken.snippet"), "<nope");

        var library = CodeSnippetLibrary.Load(_root.FullName);

        var mine = library.Folders.Single(item => item.Name == CodeSnippetLibrary.MyCodeSnippets);
        Assert.False(mine.IsShipped);
        Assert.Equal(["Select Rows"], mine.Snippets.Select(snippet => snippet.Title));
        var rejected = Assert.Single(library.Rejected);
        Assert.Equal("broken.snippet", rejected.FileName);
        Assert.Equal(CodeSnippetFileError.NotXml, rejected.Error);
    }

    [Fact]
    public void P2007_5_PickerListsFoldersDrillsInFiltersAndBackspacesUp()
    {
        var picker = new CodeSnippetPicker(CodeSnippetLibrary.Load(userRoot: null));

        Assert.Null(picker.Folder);
        Assert.Equal("", picker.Breadcrumb);
        Assert.Equal([.. CodeSnippetLibrary.ShippedFolderNames.Where(name => name != CodeSnippetLibrary.SurroundWithFolder),
                CodeSnippetLibrary.MyCodeSnippets],
            picker.Items.Select(item => item.Label));
        Assert.All(picker.Items, item => Assert.True(item.IsFolder));

        picker.TypeText("ta");
        Assert.Equal(["Table", "User Defined Data Type", "User Defined Table Type"], picker.Items.Select(item => item.Label));
        Assert.Equal("Table", picker.SelectedItem!.Label);

        Assert.Null(picker.Commit());
        Assert.Equal("Table > ", picker.Breadcrumb);
        Assert.Equal("", picker.Filter);
        Assert.All(picker.Items, item => Assert.False(item.IsFolder));

        picker.TypeText("cr");
        Assert.Equal("Create Table", picker.SelectedItem!.Label);
        picker.Backspace();
        picker.Backspace();
        Assert.Equal("Table > ", picker.Breadcrumb);
        picker.Backspace();
        Assert.Null(picker.Folder);

        picker.MoveSelection(7);
        Assert.Equal("Table", picker.SelectedItem!.Label);
        picker.Commit();
        picker.MoveSelection(1);
        var chosen = picker.SelectedItem!.Snippet;
        Assert.Same(chosen, picker.Commit());
    }

    [Fact]
    public void P2007_5_PickerHidesEmptyShippedFoldersButKeepsTheUserFolder()
    {
        var picker = new CodeSnippetPicker(CodeSnippetLibrary.Load(userRoot: null), snippet => snippet.IsSurroundsWith);

        // Only the shipped Surround With folder holds surround-with snippets; the user folder is always listed.
        Assert.Equal([CodeSnippetLibrary.SurroundWithFolder, CodeSnippetLibrary.MyCodeSnippets], picker.Items.Select(item => item.Label));
    }
}
