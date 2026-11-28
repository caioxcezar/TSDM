using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class GridResultClipboardTests
{
    [Fact]
    public void RS002_1_TwoByTwoRange_FormatsTabAndCrLfWithoutTrailingNewline()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(3, 3);
        selection.SelectCell(0, 0);
        selection.SelectCell(1, 1, extend: true);

        string?[][] rows =
        [
            ["a", "b", "x"],
            ["c", "d", "y"],
            ["e", "f", "z"]
        ];

        var text = GridResultClipboard.Format(selection, ["C1", "C2", "C3"], row => rows[row],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("a\tb\r\nc\td", text);
    }

    [Fact]
    public void RS002_2_CopyWithHeaders_PrependsSelectedColumnNamesOnly()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(3, 3);
        selection.SelectCell(1, 1);
        selection.SelectCell(2, 2, extend: true);

        string?[][] rows =
        [
            ["1", "Ana", "ana@example.test"],
            ["2", "Bruno", null],
            ["3", "Carla", "carla@example.test"]
        ];

        var text = GridResultClipboard.Format(
            selection,
            ["Id", "Name", "Email"],
            row => rows[row],
            includeHeaders: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Name\tEmail\r\nBruno\tNULL\r\nCarla\tcarla@example.test", text);
    }

    [Fact]
    public void RS002_3_ControlCharactersReplacedBySpacesWhenRetainLineBreaksIsOff()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(1, 2);
        selection.SelectAll();

        string?[][] rows = [["Line one\r\nLine two\twith tab", "plain"]];

        var replaced = GridResultClipboard.Format(
            selection,
            ["Notes", "Other"],
            row => rows[row],
            retainLineBreaks: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Line one  Line two with tab\tplain", replaced);

        var retained = GridResultClipboard.Format(
            selection,
            ["Notes", "Other"],
            row => rows[row],
            retainLineBreaks: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Line one\r\nLine two\twith tab\tplain", retained);
    }

    [Fact]
    public void RS002_5_NullCellsCopiedAsLiteralNullAndEmptyStringsStayEmpty()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(1, 3);
        selection.SelectAll();

        string?[][] rows = [[null, "", "ok"]];

        var text = GridResultClipboard.Format(selection, ["A", "B", "C"], row => rows[row],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("NULL\t\tok", text);
    }

    [Fact]
    public void RS002_7_WholeColumnCopy_ProducesOneValuePerLine()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(3, 2);
        selection.SelectColumn(1);

        string?[][] rows =
        [
            ["1", "Ana"],
            ["2", "Bruno"],
            ["3", null]
        ];

        var withoutHeaders = GridResultClipboard.Format(selection, ["Id", "Name"], row => rows[row],
            cancellationToken: TestContext.Current.CancellationToken);
        var withHeaders = GridResultClipboard.Format(selection, ["Id", "Name"], row => rows[row], includeHeaders: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Ana\r\nBruno\r\nNULL", withoutHeaders);
        Assert.Equal("Name\r\nAna\r\nBruno\r\nNULL", withHeaders);
    }

    [Fact]
    public void RS002_NonContiguousSelection_ProjectsSelectedRowsAndColumnsWithUnselectedCellsEmpty()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(4, 3);
        selection.SelectCell(0, 0);
        selection.SelectCell(3, 2, add: true);

        string?[][] rows =
        [
            ["r0c0", "r0c1", "r0c2"],
            ["r1c0", "r1c1", "r1c2"],
            ["r2c0", "r2c1", "r2c2"],
            ["r3c0", "r3c1", "r3c2"]
        ];

        var text = GridResultClipboard.Format(selection, ["A", "B", "C"], row => rows[row], includeHeaders: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("A\tC\r\nr0c0\t\r\n\tr3c2", text);
    }

    [Fact]
    public void RS002_EmptySelection_ReturnsEmptyString()
    {
        var selection = new ResultGridSelection();
        selection.SetDimensions(2, 2);

        var text = GridResultClipboard.Format(selection, ["A", "B"], _ => ["1", "2"], includeHeaders: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(string.Empty, text);
    }
}
