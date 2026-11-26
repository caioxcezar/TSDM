using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SqlEditorToolbarLayoutTests
{
    [Fact]
    public void SH004_01_LayoutContains20ControlsInDocumentedOrderWithExpectedGroups()
    {
        Assert.Equal(20, SqlEditorToolbarLayout.Items.Count);
        Assert.Equal(
        [
            "ConnectQuery", "ChangeConnection",
            "AvailableDatabases",
            "ExecuteQuery", "CancelQuery", "ParseQuery", "EstimatedPlan", "QueryOptions", "IntelliSenseEnabled",
            "ActualPlan", "LiveStatistics", "ClientStatistics",
            "ResultsText", "ResultsGrid", "ResultsFile",
            "CommentSelection", "UncommentSelection",
            "DecreaseIndent", "IncreaseIndent",
            "TemplateParameters"
        ], SqlEditorToolbarLayout.Items.Select(item => item.Command));

        var separatorIndices = Enumerable.Range(0, SqlEditorToolbarLayout.Items.Count)
            .Where(i => SqlEditorToolbarLayout.StartsGroup(SqlEditorToolbarLayout.Items, i))
            .ToArray();
        Assert.Equal([2, 3, 9, 12, 15, 17, 19], separatorIndices);
    }

    [Fact]
    public void ToggleRemovesAndRestoresControlsInToolbarOrder()
    {
        var removed = SqlEditorToolbarLayout.Toggle([], "ParseQuery");
        Assert.Equal(["ParseQuery"], removed);
        Assert.Equal(19, SqlEditorToolbarLayout.Shown(removed).Count);

        removed = SqlEditorToolbarLayout.Toggle(removed, "ConnectQuery");
        Assert.Equal(["ConnectQuery", "ParseQuery"], removed);

        removed = SqlEditorToolbarLayout.Toggle(removed, "ParseQuery");
        Assert.Equal(["ConnectQuery"], removed);
    }

    [Fact]
    public void VisibilityFollowsAutoShowNonQueryRetentionAndManualOverride()
    {
        var visibility = new SqlEditorToolbarVisibility();
        Assert.False(visibility.IsVisible);

        // Activating a query editor shows the toolbar automatically.
        Assert.True(visibility.SetActiveDocument(hasActiveDocument: true, isQueryEditor: true));

        // Switching to a non-query document keeps it visible (SH-004 §7.6).
        Assert.True(visibility.SetActiveDocument(hasActiveDocument: true, isQueryEditor: false));

        // Closing all documents hides it again when in automatic mode.
        Assert.False(visibility.SetActiveDocument(hasActiveDocument: false, isQueryEditor: false));

        // Manual toggle with no document open shows the toolbar (SH-004 #2).
        Assert.True(visibility.ToggleManual());
        Assert.True(visibility.SetActiveDocument(hasActiveDocument: false, isQueryEditor: false));

        // Manual toggle while visible hides it even when a query editor is active.
        Assert.False(visibility.ToggleManual());
        Assert.False(visibility.SetActiveDocument(hasActiveDocument: true, isQueryEditor: true));

        // Reset restores automatic behavior.
        Assert.True(visibility.Reset());
    }
}
