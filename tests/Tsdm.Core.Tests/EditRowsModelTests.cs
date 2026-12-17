using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class EditRowsModelTests
{
    private static EditRowsTableMetadata CreateMetadata() => new(
        "dbo",
        "Customers",
        [
            new EditRowsColumn("CustomerId", "int", IsNullable: false, IsIdentity: true),
            new EditRowsColumn("Name", "nvarchar", IsNullable: false, MaxLength: 100),
            new EditRowsColumn("Location", "nvarchar", IsNullable: true, MaxLength: 100),
            new EditRowsColumn("Score", "float", IsNullable: true),
            new EditRowsColumn("FullLabel", "nvarchar", IsNullable: true, IsComputed: true),
            new EditRowsColumn("Payload", "varbinary", IsNullable: true),
            new EditRowsColumn("RowVer", "rowversion", IsNullable: false),
            new EditRowsColumn("BigAmount", "decimal", IsNullable: true, Precision: 38, Scale: 2)
        ],
        [0]);

    private static EditRowsState CreateState()
    {
        var state = new EditRowsState(CreateMetadata());
        state.AppendRow(new EditRowSnapshot(
            ["1", "Orlando", "Australia", "12.5", "Orlando (Australia)", "<Binary data>", "<Binary data>", "<Unable to read data>"],
            [1, "Orlando", "Australia", 12.5d, "Orlando (Australia)", new byte[] { 1, 2 }, new byte[] { 0, 0, 0, 1 }, 0m],
            [false, false, false, false, false, false, false, true]));
        state.AppendRow(new EditRowSnapshot(
            ["2", "Keith", null, null, "Keith", null, "<Binary data>", "100.00"],
            [2, "Keith", null, null, "Keith", null, new byte[] { 0, 0, 0, 2 }, 100.00m]));
        return state;
    }

    [Fact]
    public void OE007_11_ClipboardPreservesEmptyAndQuotedCellsAndRecoversAfterMalformedRow()
    {
        var rows = EditRowsClipboard.ReadRows("\t\t\r\n\"value\twith\nnewline\"\t\"one\"\"two\"\t\n\"invalid\"extra\nlast").ToArray();
        Assert.Collection(rows,
            row => Assert.Equal(new[] { "", "", "" }, row),
            row => Assert.Equal(new[] { "value\twith\nnewline", "one\"two", "" }, row),
            row => Assert.Null(row),
            row => Assert.Equal(new[] { "last" }, row));
    }

    [Fact]
    public void OE007_06_NewRowSendsOnlyTouchedColumnsIncludingExplicitNull()
    {
        using var state = CreateState();
        int row = state.RowCount;
        Assert.All(state.GetDisplayRow(row), Assert.Null);
        Assert.False(state.SetCellText(row, 0, "123"));
        Assert.True(state.SetCellText(row, 1, "New row"));
        Assert.True(state.SetCellNull(row, 2));
        Assert.True(state.TryBuildPendingUpdates(out var changes, out _));
        Assert.Collection(changes,
            name => Assert.Equal("New row", name.Value),
            location =>
            {
                Assert.Equal(2, location.ColumnIndex);
                Assert.True(location.IsNull);
            });

        state.ApplyCommittedRow(row, new EditRowSnapshot(
            ["123", "New row", null, null, null, null, null, null],
            [123, "New row", null, null, null, null, null, null]));
        Assert.Equal("123", state.GetCellDisplayText(row, 0));
        Assert.False(state.HasPendingRowEdit);
        Assert.All(state.GetDisplayRow(row + 1), Assert.Null);
    }

    [Fact]
    public void OE007_09_ReadOnlyColumnsRejectEdits()
    {
        var state = CreateState();

        Assert.True(state.IsCellReadOnly(0, 0)); // identity
        Assert.True(state.IsCellReadOnly(0, 4)); // computed
        Assert.True(state.IsCellReadOnly(0, 5)); // varbinary
        Assert.True(state.IsCellReadOnly(0, 6)); // rowversion
        Assert.True(state.IsCellReadOnly(0, 7)); // unreadable >27-digit decimal
        Assert.False(state.IsCellReadOnly(1, 7)); // readable decimal on row 1
        Assert.False(state.IsCellReadOnly(0, 1)); // writable Name

        Assert.False(state.SetCellText(0, 0, "99"));
        Assert.False(state.SetCellText(0, 4, "Changed"));
        Assert.False(state.SetCellText(0, 5, "0x01"));
        Assert.False(state.SetCellText(0, 6, "0x02"));
        Assert.False(state.SetCellText(0, 7, "123"));
        Assert.False(state.SetCellNull(0, 4));
        Assert.False(state.HasPendingRowEdit);
    }

    [Fact]
    public void OE007_10_NullLiteralVsMixedCaseNullAndEmptyString()
    {
        var state = CreateState();

        // Typing uppercase NULL sets SQL NULL.
        Assert.True(state.SetCellText(0, 2, "NULL"));
        Assert.Null(state.GetDisplayRow(0)[2]);
        Assert.True(state.TryBuildPendingUpdates(out var nullUpdates, out var err, CultureInfo.InvariantCulture));
        Assert.Null(err);
        var nullUpdate = Assert.Single(nullUpdates);
        Assert.True(nullUpdate.IsNull);
        Assert.Null(nullUpdate.Value);

        // Typing mixed-case Null stores the literal string "Null".
        Assert.True(state.SetCellText(0, 2, "Null"));
        Assert.Equal("Null", state.GetDisplayRow(0)[2]);
        Assert.True(state.TryBuildPendingUpdates(out var stringUpdates, out err, CultureInfo.InvariantCulture));
        Assert.Null(err);
        var stringUpdate = Assert.Single(stringUpdates);
        Assert.False(stringUpdate.IsNull);
        Assert.Equal("Null", stringUpdate.Value);

        // Clearing text stores empty string "".
        Assert.True(state.SetCellText(0, 2, ""));
        Assert.Equal("", state.GetDisplayRow(0)[2]);
        Assert.True(state.TryBuildPendingUpdates(out var emptyUpdates, out err, CultureInfo.InvariantCulture));
        Assert.Null(err);
        var emptyUpdate = Assert.Single(emptyUpdates);
        Assert.False(emptyUpdate.IsNull);
        Assert.Equal("", emptyUpdate.Value);

        // Ctrl+0 sets nullable cell to NULL, but is ignored on non-nullable columns.
        Assert.False(state.CanSetCellNull(0, 1)); // Name is NOT NULL
        Assert.False(state.SetCellNull(0, 1));
        Assert.True(state.CanSetCellNull(0, 2)); // Location is NULL
        Assert.True(state.SetCellNull(0, 2));
        Assert.Null(state.GetDisplayRow(0)[2]);
    }

    [Fact]
    public void OE007_05_EscCancelsModifiedCellFirstThenEntireRow()
    {
        var state = CreateState();

        Assert.True(state.SetCellText(0, 1, "Orlando II"));
        Assert.True(state.SetCellText(0, 2, "New Zealand"));
        Assert.True(state.HasPendingRowEdit);
        Assert.Equal(0, state.EditingRowIndex);

        // Esc in a modified cell cancels only that cell.
        Assert.Equal(EditCancelOutcome.CellCancelled, state.CancelCellOrRowEdit(0, 2));
        Assert.Equal("Australia", state.GetDisplayRow(0)[2]);
        Assert.Equal("Orlando II", state.GetDisplayRow(0)[1]);
        Assert.True(state.HasPendingRowEdit);

        // Esc in an unmodified cell cancels the whole row.
        Assert.Equal(EditCancelOutcome.RowCancelled, state.CancelCellOrRowEdit(0, 2));
        Assert.Equal("Orlando", state.GetDisplayRow(0)[1]);
        Assert.Equal("Australia", state.GetDisplayRow(0)[2]);
        Assert.False(state.HasPendingRowEdit);
        Assert.Null(state.EditingRowIndex);
    }

    [Fact]
    public void OE007_08_InvalidTypedValueFailsValidationAndSetsCommitError()
    {
        var state = CreateState();

        Assert.True(state.SetCellText(0, 3, "abc")); // Score is float
        Assert.False(state.TryBuildPendingUpdates(out var updates, out var error, CultureInfo.InvariantCulture));
        Assert.Empty(updates);
        Assert.NotNull(error);
        Assert.Contains("Score", error, StringComparison.Ordinal);
        Assert.True(state.HasCommitError);
        Assert.True(state.HasPendingRowEdit);
        Assert.Equal(EditRowHeaderState.Error, state.GetRowHeaderState(0, currentRow: 0, placeholderRow: 2));
    }

    [Fact]
    public void OE007_04_ApplyCommittedAndRefreshedRowUpdatesSnapshotAndClearsPendingState()
    {
        var state = CreateState();
        Assert.True(state.SetCellText(0, 1, "Orlando Updated"));
        Assert.Equal(EditRowHeaderState.Editing, state.GetRowHeaderState(0, currentRow: 0, placeholderRow: 2));

        var refreshed = new EditRowSnapshot(
            ["1", "Orlando Updated", "Australia", "12.5", "Orlando Updated (Australia)", "<Binary data>", "<Binary data>", "<Unable to read data>"],
            [1, "Orlando Updated", "Australia", 12.5d, "Orlando Updated (Australia)", new byte[] { 1, 2 }, new byte[] { 0, 0, 0, 2 }, 0m],
            [false, false, false, false, false, false, false, true]);
        state.ApplyCommittedRow(0, refreshed);

        Assert.False(state.HasPendingRowEdit);
        Assert.Null(state.EditingRowIndex);
        Assert.Equal("Orlando Updated (Australia)", state.GetDisplayRow(0)[4]);
        Assert.Equal(EditRowHeaderState.Current, state.GetRowHeaderState(0, currentRow: 0, placeholderRow: 2));
        Assert.Equal(EditRowHeaderState.Placeholder, state.GetRowHeaderState(2, currentRow: 0, placeholderRow: 2));
    }

    [Theory]
    [InlineData("bit", "1", true)]
    [InlineData("bit", "false", false)]
    [InlineData("tinyint", "255", (byte)255)]
    [InlineData("smallint", "-12", (short)-12)]
    [InlineData("int", "42", 42)]
    [InlineData("bigint", "9000000000", 9000000000L)]
    [InlineData("float", "3.5", 3.5d)]
    [InlineData("real", "2.25", 2.25f)]
    [InlineData("nvarchar", "Null", "Null")]
    public void OE007_08_ValueParserParsesValidValues(string sqlType, string input, object expected)
    {
        var column = new EditRowsColumn("Col", sqlType, IsNullable: true);
        Assert.True(EditRowValueParser.TryParse(column, isNull: false, input, out var parsed, out var error, CultureInfo.InvariantCulture));
        Assert.Null(error);
        Assert.Equal(expected, parsed);
    }

    [Fact]
    public void OE007_08_PopupEditorThresholdDetectsLongAndMultilineStrings()
    {
        Assert.False(EditRowValueParser.RequiresPopupEditor(null));
        Assert.False(EditRowValueParser.RequiresPopupEditor("short text"));
        Assert.True(EditRowValueParser.RequiresPopupEditor(new string('a', EditRowValueParser.PopupEditorLengthThreshold + 1)));
        Assert.True(EditRowValueParser.RequiresPopupEditor("line1\nline2"));
        Assert.True(EditRowValueParser.RequiresPopupEditor("line1\r\nline2"));
    }

    [Fact]
    public void OE007_08_NumericParserRespectsDisplayCultureWithoutGroupingCorruption()
    {
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var enUs = CultureInfo.GetCultureInfo("en-US");

        var floatCol = new EditRowsColumn("Score", "float", IsNullable: true);
        Assert.True(EditRowValueParser.TryParse(floatCol, isNull: false, "12,5", out var ptFloat, out _, ptBr));
        Assert.Equal(12.5d, ptFloat);
        Assert.True(EditRowValueParser.TryParse(floatCol, isNull: false, "12.5", out var ptInvariantFloat, out _, ptBr));
        Assert.Equal(12.5d, ptInvariantFloat);
        Assert.False(EditRowValueParser.TryParse(floatCol, isNull: false, "12,5", out _, out _, enUs));

        var realCol = new EditRowsColumn("Ratio", "real", IsNullable: true);
        Assert.True(EditRowValueParser.TryParse(realCol, isNull: false, "12,5", out var ptReal, out _, ptBr));
        Assert.Equal(12.5f, ptReal);

        var decimalCol = new EditRowsColumn("Amount", "decimal", IsNullable: true, Precision: 18, Scale: 2);
        Assert.True(EditRowValueParser.TryParse(decimalCol, isNull: false, "12,5", out var ptDecimal, out _, ptBr));
        Assert.Equal(12.5m, ptDecimal);
        Assert.False(EditRowValueParser.TryParse(decimalCol, isNull: false, "12,5", out _, out _, enUs));

        var moneyCol = new EditRowsColumn("Price", "money", IsNullable: true);
        Assert.True(EditRowValueParser.TryParse(moneyCol, isNull: false, "12,50", out var ptMoney, out _, ptBr));
        Assert.Equal(12.50m, ptMoney);
        Assert.True(EditRowValueParser.TryParse(moneyCol, isNull: false, "12.50", out var ptInvariantMoney, out _, ptBr));
        Assert.Equal(12.50m, ptInvariantMoney);
    }

    [Fact]
    public void OE007_13_RemoveRowReconcilesDeletedRowAndClearsPendingEdit()
    {
        var state = CreateState();
        Assert.True(state.SetCellText(0, 1, "Pending"));
        Assert.True(state.HasPendingRowEdit);

        state.RemoveRow(0);

        Assert.Equal(1, state.RowCount);
        Assert.False(state.HasPendingRowEdit);
        Assert.Null(state.EditingRowIndex);
        Assert.Equal("Keith", state.GetDisplayRow(0)[1]);
    }

    [Fact]
    public void OE007_08_ValidationAndDataMessagesUseCoreResX()
    {
        var column = new EditRowsColumn("Score", "float", IsNullable: true);
        Assert.False(EditRowValueParser.TryParse(column, isNull: false, "abc", out _, out var error, CultureInfo.InvariantCulture));
        Assert.Equal(Localizer.CoreText("EditRowsInvalidValue", "abc", "Score", "float"), error);
        Assert.False(string.IsNullOrWhiteSpace(Localizer.CoreStrings.GetString("EditRowsRowNotUniquelyIdentified", CultureInfo.InvariantCulture)));
        Assert.False(string.IsNullOrWhiteSpace(Localizer.CoreStrings.GetString("EditRowsObjectNotReadable", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void OE007_04_SqlVariantAndHierarchyIdAreComparableWhileLobTypesAreNot()
    {
        Assert.True(new EditRowsColumn("Id", "sql_variant", IsNullable: false).IsComparable);
        Assert.True(new EditRowsColumn("Node", "hierarchyid", IsNullable: false).IsComparable);
        Assert.True(new EditRowsColumn("When", "datetimeoffset", IsNullable: false).IsComparable);
        Assert.False(new EditRowsColumn("Payload", "xml", IsNullable: true).IsComparable);
        Assert.False(new EditRowsColumn("Doc", "json", IsNullable: true).IsComparable);
        Assert.False(new EditRowsColumn("Geo", "geography", IsNullable: true).IsComparable);
        Assert.False(new EditRowsColumn("Geom", "geometry", IsNullable: true).IsComparable);
        Assert.False(new EditRowsColumn("Embedding", "vector", IsNullable: true).IsComparable);

        var state = CreateState();
        Assert.True(state.SetCellText(0, 1, "Orlando II"));
        Assert.True(state.SetCellText(0, 2, "Temp"));
        state.RestoreSingleCell(0, 2);
        Assert.Equal("Australia", state.GetDisplayRow(0)[2]);
        Assert.Equal("Orlando II", state.GetDisplayRow(0)[1]);
        Assert.True(state.HasPendingRowEdit);
    }
}
