using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-007 Surround With and the Code Snippets Manager (P-22, #94).</summary>
public partial class SnippetTests
{
    private const string ImportedSnippet = """
        <?xml version="1.0" encoding="utf-8"?>
        <CodeSnippets xmlns="http://schemas.microsoft.com/VisualStudio/2005/CodeSnippet">
          <CodeSnippet Format="1.0.0">
            <Header><Title>Top Rows</Title><Description>Selects the first rows.</Description><Author>Team</Author>
              <SnippetTypes><SnippetType>Expansion</SnippetType></SnippetTypes></Header>
            <Snippet><Code Language="SQL"><![CDATA[SELECT TOP (10) * FROM $end$]]></Code></Snippet>
          </CodeSnippet>
        </CodeSnippets>
        """;

    [AvaloniaFact]
    public void P2007_3_CtrlKCtrlSOffersBeginIfWhileAndWrapsTheSelectedLines()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "USE Sales;\n    SELECT 1;\n    SELECT 2;\nGO");
            // Select from the middle of line 2 to the start of line 4: lines 2 and 3 are wrapped.
            editor.Select(editor.Text.IndexOf("SELECT 1", StringComparison.Ordinal) + 3,
                editor.Text.IndexOf("GO", StringComparison.Ordinal) - editor.Text.IndexOf("SELECT 1", StringComparison.Ordinal) - 3);

            SendChord(window, Key.K, Key.S);

            var picker = Assert.IsType<CodeSnippetPicker>(editor.SnippetPicker);
            Assert.True(picker.IsSurroundWith);
            Assert.Equal(["Begin", "If", "While"], picker.Items.Take(3).Select(item => item.Label));
            Assert.Equal("Surround With:", Assert.Single(editor.SnippetPopup.Popup.Child!.GetLogicalDescendants().OfType<TextBlock>(),
                text => text.Name == "SnippetPickerPromptText").Text);

            window.KeyTextInput("If");
            Press(window, Key.Enter);

            Assert.False(editor.SnippetPopup.IsOpen);
            Assert.Equal("USE Sales;\n    IF (1 = 1)\n    BEGIN\n    \tSELECT 1;\n    \tSELECT 2;\n    END\nGO", editor.Text);
            Assert.True(editor.IsSnippetPlaceholderModeActive);
            Assert.Equal("1 = 1", editor.SelectedText);

            // One Ctrl+Z restores the original lines.
            Press(window, Key.Escape);
            Press(window, Key.Z, RawInputModifiers.Control);
            Assert.Equal("USE Sales;\n    SELECT 1;\n    SELECT 2;\nGO", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_3_BeginWrapsTheCaretLineWithoutSelection()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "SELECT 1;");
            editor.CaretOffset = 3;
            SendChord(window, Key.K, Key.S);
            Press(window, Key.Enter);
            Assert.Equal("BEGIN\n\tSELECT 1;\nEND", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2007_4_5_ManagerImportsValidFilesIntoMyCodeSnippetsAndRejectsInvalidOnes(bool dark)
    {
        var root = Directory.CreateTempSubdirectory("tsdm-p22-ui-");
        var window = CreateWindow();
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var userRoot = Path.Combine(root.FullName, "snippets");
            window.SnippetUserRoot = userRoot;
            var top = Path.Combine(root.FullName, "top.snippet");
            var broken = Path.Combine(root.FullName, "broken.snippet");
            File.WriteAllText(top, ImportedSnippet);
            File.WriteAllText(broken, "not a snippet");
            CodeSnippetsManagerDialog? manager = null;
            var messages = new List<string>();
            window.SnippetsManagerOpening += dialog =>
            {
                manager = dialog;
                dialog.PickFiles = () => Task.FromResult<IReadOnlyList<string>>([top, broken]);
                dialog.ShowMessage = message =>
                {
                    messages.Add(message);
                    return Task.CompletedTask;
                };
            };

            SendChord(window, Key.K, Key.B);
            Assert.NotNull(manager);
            Assert.Equal("Code Snippets Manager", manager.Title);
            Assert.Equal([.. CodeSnippetLibrary.ShippedFolderNames, CodeSnippetLibrary.MyCodeSnippets],
                manager.Tree.Items.OfType<TreeViewItem>().Select(item => (string)item.Header!));
            Assert.True(manager.Select("Table", "Create Table"));
            Flush(window);
            Assert.Equal("(built into TSDM)", manager.Location.Text);
            Assert.Contains("SnippetTypes: Expansion", manager.Details.Text, StringComparison.Ordinal);
            Assert.False(manager.RemoveButton.IsEnabled);

            manager.ImportButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            for (var i = 0; i < 50 && messages.Count == 0; i++)
            {
                await Task.Delay(10);
                Flush(window);
            }

            // The valid file lands under My Code Snippets; the invalid one is named with its reason.
            var message = Assert.Single(messages);
            Assert.Contains("broken.snippet: The file is not valid XML.", message, StringComparison.Ordinal);
            Assert.DoesNotContain("top.snippet", message, StringComparison.Ordinal);
            Assert.True(manager.Select(CodeSnippetLibrary.MyCodeSnippets, "Top Rows"));
            Flush(window);
            Assert.Equal(Path.Combine(userRoot, CodeSnippetLibrary.MyCodeSnippets), manager.Location.Text);
            Assert.Contains("Description: Selects the first rows.", manager.Details.Text, StringComparison.Ordinal);
            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P22_DIR") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                manager.RequestedThemeVariant = window.RequestedThemeVariant;
                Flush(window);
                Save(manager, Path.Combine(directory, dark ? "P-22-manager-dark.png" : "P-22-manager-light.png"));
            }

            // ...and in the Insert Snippet picker.
            var library = CodeSnippetLibrary.Load(userRoot);
            var picker = new CodeSnippetPicker(library);
            picker.TypeText("My Code");
            Assert.Null(picker.Commit());
            Assert.Equal(["Top Rows"], picker.Items.Select(item => item.Label));

            // Add... registers a folder and Remove unregisters it.
            var team = Directory.CreateDirectory(Path.Combine(root.FullName, "Team"));
            File.Copy(top, Path.Combine(team.FullName, "team.snippet"));
            manager.AddFolder(team.FullName);
            Flush(window);
            Assert.Equal("Team", (string)((TreeViewItem)manager.Tree.SelectedItem!).Header!);
            Assert.True(manager.RemoveButton.IsEnabled);
            manager.RemoveButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            Assert.DoesNotContain(manager.Tree.Items.OfType<TreeViewItem>(), item => (string)item.Header! == "Team");
            manager.Close();
        }
        finally
        {
            window.Close();
            root.Delete(recursive: true);
        }
    }
}
