using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class ResultGridSelectionTests
{
    [Fact]
    public void RS001_5_SelectColumnAndCorner_SelectEntireColumnAndAllCellsIncludingStreamedRows()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(3, 3);
        Assert.Equal(new GridCell(0, 0), selection.FocusCell);
        Assert.True(selection.IsInitialUnmoved);
        Assert.False(selection.HasSelection);

        selection.SelectColumn(1);
        Assert.False(selection.IsInitialUnmoved);
        Assert.Equal(new GridCell(0, 1), selection.FocusCell);
        Assert.Equal([new GridCellRange(0, 1, 2, 1)], selection.Ranges);
        Assert.True(selection.IsSelected(0, 1));
        Assert.True(selection.IsSelected(2, 1));
        Assert.False(selection.IsSelected(0, 0));

        // Streaming more rows extends a full-column selection automatically.
        selection.SetDimensions(10, 3);
        Assert.Equal([new GridCellRange(0, 1, 9, 1)], selection.Ranges);
        Assert.True(selection.IsSelected(9, 1));
        Assert.False(selection.IsSelected(9, 2));

        // Corner / SelectAll selects every cell and grows with streamed rows.
        selection.SelectAll();
        Assert.Equal(new GridCell(0, 0), selection.FocusCell);
        Assert.Equal([new GridCellRange(0, 0, 9, 2)], selection.Ranges);
        selection.SetDimensions(25, 3);
        Assert.Equal([new GridCellRange(0, 0, 24, 2)], selection.Ranges);
        Assert.True(selection.IsSelected(24, 2));
    }

    [Fact]
    public void RS001_6_ShiftAndCtrlCellSelection_BuildsRangeAndDisjointMultiRange()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(5, 4);

        selection.SelectCell(1, 1);
        Assert.Equal(new GridCell(1, 1), selection.FocusCell);
        Assert.Equal([new GridCellRange(1, 1, 1, 1)], selection.Ranges);

        // Shift+click builds a rectangular range and keeps the anchor as FocusCell.
        selection.SelectCell(3, 2, extend: true);
        Assert.Equal(new GridCell(1, 1), selection.FocusCell);
        Assert.Equal(new GridCell(3, 2), selection.ActiveCell);
        Assert.Equal([new GridCellRange(1, 1, 3, 2)], selection.Ranges);

        // Ctrl+click adds a disjoint range without clearing the first range.
        selection.SelectCell(0, 3, add: true);
        Assert.Equal(new GridCell(0, 3), selection.FocusCell);
        Assert.Equal([new GridCellRange(1, 1, 3, 2), new GridCellRange(0, 3, 0, 3)], selection.Ranges);
        Assert.True(selection.IsSelected(2, 2));
        Assert.True(selection.IsSelected(0, 3));
        Assert.False(selection.IsSelected(0, 0));

        // Dragging after Ctrl+click expands only the newly added range.
        selection.DragToCell(2, 3);
        Assert.Equal(new GridCell(0, 3), selection.FocusCell);
        Assert.Equal([new GridCellRange(1, 1, 3, 2), new GridCellRange(0, 3, 2, 3)], selection.Ranges);
        Assert.True(selection.IsSelected(2, 3));
        Assert.False(selection.IsSelected(3, 3));
    }

    [Fact]
    public void RS001_6_HeaderModifiers_BuildRowAndColumnRangesAndMultiRanges()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(5, 4);

        selection.SelectRow(1);
        selection.SelectRow(3, extend: true);
        Assert.Equal([new GridCellRange(1, 0, 3, 3)], selection.Ranges);
        Assert.Equal(new GridCell(1, 0), selection.FocusCell);

        selection.SelectRow(0, add: true);
        Assert.Equal([new GridCellRange(1, 0, 3, 3), new GridCellRange(0, 0, 0, 3)], selection.Ranges);
        Assert.True(selection.IsSelected(0, 3));
        Assert.False(selection.IsSelected(4, 0));

        selection.SelectColumn(0);
        selection.SelectColumn(2, extend: true);
        Assert.Equal([new GridCellRange(0, 0, 4, 2)], selection.Ranges);
        selection.SelectColumn(3, add: true);
        Assert.Equal([new GridCellRange(0, 0, 4, 2), new GridCellRange(0, 3, 4, 3)], selection.Ranges);
    }

    [Fact]
    public void RS001_KeyboardSelection_ExtendsFromAnchorAndSupportsColumnAndRowShortcuts()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(4, 4);

        selection.MoveTo(1, 1);
        selection.MoveBy(1, 0, extend: true);
        selection.MoveBy(0, 2, extend: true);
        Assert.Equal(new GridCell(1, 1), selection.FocusCell);
        Assert.Equal(new GridCell(2, 3), selection.ActiveCell);
        Assert.Equal([new GridCellRange(1, 1, 2, 3)], selection.Ranges);

        // Plain move collapses back to a single cell from the active end.
        selection.MoveBy(1, 0, extend: false);
        Assert.Equal(new GridCell(3, 3), selection.FocusCell);
        Assert.Equal([new GridCellRange(3, 3, 3, 3)], selection.Ranges);

        // Ctrl+Space / Shift+Space keep the current cell as FocusCell.
        selection.SelectCurrentColumn();
        Assert.Equal(new GridCell(3, 3), selection.FocusCell);
        Assert.Equal([new GridCellRange(0, 3, 3, 3)], selection.Ranges);

        selection.SelectCurrentRow();
        Assert.Equal(new GridCell(3, 3), selection.FocusCell);
        Assert.Equal([new GridCellRange(3, 0, 3, 3)], selection.Ranges);
    }

    [Fact]
    public void RS001_EmptyDimensions_ClearSelectionAndFocus()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(2, 2);
        selection.SelectAll();
        Assert.True(selection.HasSelection);

        selection.SetDimensions(0, 2);
        Assert.False(selection.HasSelection);
        Assert.Null(selection.FocusCell);
        Assert.Null(selection.ActiveCell);
        Assert.Empty(selection.Ranges);
    }
}
