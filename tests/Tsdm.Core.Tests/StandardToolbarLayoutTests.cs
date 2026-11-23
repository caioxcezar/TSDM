using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class StandardToolbarLayoutTests
{
    [Fact]
    public void SH003_01_ButtonsFollowTableOrderAndWireframeGroups()
    {
        Assert.Equal(
        [
            "NavigateBackward", "NavigateForward", "OpenFile", "SaveDocument", "SaveAll",
            "NewQuery", "DatabaseEngineQuery", "Undo", "Redo"
        ], StandardToolbarLayout.Buttons.Select(button => button.Command));
        var shown = StandardToolbarLayout.Shown(null);
        var separatorsBefore = Enumerable.Range(0, shown.Count)
            .Where(index => StandardToolbarLayout.StartsGroup(shown, index))
            .Select(index => shown[index].Command);
        Assert.Equal(["OpenFile", "NewQuery", "Undo"], separatorsBefore);
    }

    [Fact]
    public void SH003_02_NewQueryIsTheOnlyTextButton()
    {
        var text = Assert.Single(StandardToolbarLayout.Buttons, button => button.Kind == ToolbarButtonKind.TextButton);
        Assert.Equal("NewQuery", text.Command);
    }

    [Fact]
    public void SH003_03_NoClipboardOrFindButtons()
    {
        Assert.DoesNotContain(StandardToolbarLayout.Buttons,
            button => button.Command is "Cut" or "Copy" or "Paste" or "QuickFind" or "FindInFiles");
    }

    [Fact]
    public void SH003_05_ShortcutsMatchTheReferenceTooltips()
    {
        var shortcuts = StandardToolbarLayout.Buttons.ToDictionary(button => button.Command, button => button.Shortcut);
        Assert.Equal("Ctrl+-", shortcuts["NavigateBackward"]);
        Assert.Equal("Ctrl+Shift+-", shortcuts["NavigateForward"]);
        Assert.Equal("Ctrl+O", shortcuts["OpenFile"]);
        Assert.Equal("Ctrl+S", shortcuts["SaveDocument"]);
        Assert.Equal("Ctrl+Shift+S", shortcuts["SaveAll"]);
        Assert.Equal("Ctrl+N", shortcuts["NewQuery"]);
        Assert.Null(shortcuts["DatabaseEngineQuery"]);
        Assert.Equal("Ctrl+Z", shortcuts["Undo"]);
        Assert.Equal("Ctrl+Y", shortcuts["Redo"]);
    }

    [Fact]
    public void SH003_12_ToggleRemovesAndRestoresButtonsInToolbarOrder()
    {
        var removed = StandardToolbarLayout.Toggle([], "Redo");
        removed = StandardToolbarLayout.Toggle(removed, "OpenFile");
        Assert.Equal(["OpenFile", "Redo"], removed);
        Assert.DoesNotContain(StandardToolbarLayout.Shown(removed), button => button.Command is "OpenFile" or "Redo");

        removed = StandardToolbarLayout.Toggle(removed, "OpenFile");
        Assert.Equal(["Redo"], removed);
        Assert.Equal(StandardToolbarLayout.Buttons.Count - 1, StandardToolbarLayout.Shown(removed).Count);
    }

    [Fact]
    public void SH003_12_UnknownRemovedNamesAreIgnored()
    {
        Assert.Equal(StandardToolbarLayout.Buttons, StandardToolbarLayout.Shown(["Start Window", "Cut"]));
        Assert.Equal(["Undo"], StandardToolbarLayout.Toggle(["Bogus"], "Undo"));
    }

    [Fact]
    public void SH003_12_SeparatorsFollowTheShownButtonsOnly()
    {
        // With the whole file group removed, one separator remains between navigation and New Query.
        var shown = StandardToolbarLayout.Shown(["OpenFile", "SaveDocument", "SaveAll"]);
        var separatorsBefore = Enumerable.Range(0, shown.Count)
            .Where(index => StandardToolbarLayout.StartsGroup(shown, index))
            .Select(index => shown[index].Command);
        Assert.Equal(["NewQuery", "Undo"], separatorsBefore);
    }
}
