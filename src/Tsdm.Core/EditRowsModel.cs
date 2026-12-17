using System.Globalization;

namespace Tsdm.Core;

/// <summary>Column metadata used by the Edit Top Rows grid to determine editability, validation, and SQL typing (OE-007 §5, §7.8, §9).</summary>
public sealed record EditRowsColumn(
    string Name,
    string SqlType,
    bool IsNullable,
    bool IsIdentity = false,
    bool IsComputed = false,
    bool IsGenerated = false,
    int MaxLength = 0,
    byte Precision = 0,
    byte Scale = 0,
    string? Collation = null,
    string? ProjectionName = null,
    bool IsUpdatable = true)
{
    private string NormalizedType => SqlType.ToLowerInvariant();

    public bool IsBinary => NormalizedType is "binary" or "varbinary" or "image";

    public bool IsRowVersion => NormalizedType is "timestamp" or "rowversion";

    /// <summary>Whether SQL Server supports equality comparison (<c>=</c>) for this type in a WHERE predicate.</summary>
    public bool IsComparable => NormalizedType is not
        ("text" or "ntext" or "image" or "xml" or "json" or "geography" or "geometry" or "vector");

    /// <summary>Read-only columns cannot be edited in the grid (OE-007 §5, §7.8, #9).</summary>
    public bool IsReadOnly => !IsUpdatable || IsIdentity || IsComputed || IsGenerated || IsBinary || IsRowVersion;

    public bool IsStringType => NormalizedType is
        "char" or "nchar" or "varchar" or "nvarchar" or "text" or "ntext" or "xml" or "sysname";

    public bool IsComparableString => NormalizedType is
        "char" or "nchar" or "varchar" or "nvarchar" or "sysname";
}

/// <summary>Target object metadata and row-identifying key columns for Edit Top Rows (OE-007 §7.9, §9).</summary>
public sealed record EditRowsTableMetadata(
    string SchemaName,
    string TableName,
    IReadOnlyList<EditRowsColumn> Columns,
    IReadOnlyList<int> KeyColumnIndices)
{
    public bool HasKey => KeyColumnIndices.Count > 0;
}

/// <summary>A decimal snapshot that preserves the server's precision beyond the CLR decimal range.</summary>
public readonly record struct EditRowsDecimalValue(byte Precision, byte Scale, bool IsPositive, int Word0, int Word1, int Word2, int Word3);

/// <summary>The original server representation used to identify a SQL variant value.</summary>
public sealed record EditRowsVariantValue(string Properties, byte[] Bytes);

/// <summary>Snapshot of one loaded or refreshed row: display strings for rendering and typed values for optimistic concurrency.</summary>
public sealed record EditRowSnapshot(
    IReadOnlyList<string?> DisplayValues,
    IReadOnlyList<object?> OriginalValues,
    IReadOnlyList<bool>? UnreadableColumns = null)
{
    public bool IsCellUnreadable(int columnIndex) =>
        UnreadableColumns != null && columnIndex >= 0 && columnIndex < UnreadableColumns.Count && UnreadableColumns[columnIndex];
}

/// <summary>One cell change prepared for a row UPDATE statement.</summary>
public sealed record EditRowCellUpdate(int ColumnIndex, bool IsNull, object? Value, string? RawText);

public enum EditRowCommitOutcome
{
    Committed,
    ValidationError,
    ServerError,
    ConcurrencyConflict,
    MultipleRowsMatched
}

/// <summary>Outcome of committing a single row edit to the server (OE-007 §7.4, §7.8, §7.9).</summary>
public sealed record EditRowCommitResult(
    EditRowCommitOutcome Outcome,
    EditRowSnapshot? RefreshedRow = null,
    bool RowDeletedOnServer = false,
    string? ErrorMessage = null,
    IReadOnlyList<OperationError>? Errors = null)
{
    public static EditRowCommitResult Committed(EditRowSnapshot? refreshedRow) =>
        new(EditRowCommitOutcome.Committed, RefreshedRow: refreshedRow);

    public static EditRowCommitResult ValidationError(string message) =>
        new(EditRowCommitOutcome.ValidationError, ErrorMessage: message);

    public static EditRowCommitResult ServerError(string message, IReadOnlyList<OperationError>? errors = null) =>
        new(EditRowCommitOutcome.ServerError, ErrorMessage: message, Errors: errors ?? []);

    public static EditRowCommitResult ConcurrencyConflict(EditRowSnapshot? currentServerRow, bool rowDeletedOnServer) =>
        new(EditRowCommitOutcome.ConcurrencyConflict, RefreshedRow: currentServerRow, RowDeletedOnServer: rowDeletedOnServer);

    public static EditRowCommitResult MultipleRowsMatched() =>
        new(EditRowCommitOutcome.MultipleRowsMatched);
}

/// <summary>User choice when optimistic concurrency detects another session modified the row (OE-007 §7.9, #13).</summary>
public enum EditRowConflictChoice
{
    KeepEditing,
    Overwrite,
    Refresh
}

/// <summary>Glyph state rendered in the 24 px row header column of the Edit Top Rows grid (OE-007 §5).</summary>
public enum EditRowHeaderState
{
    None,
    Current,
    Editing,
    Error,
    Placeholder
}

/// <summary>Result of pressing Esc in the Edit Top Rows grid (OE-007 §7.3, #5).</summary>
public enum EditCancelOutcome
{
    None,
    CellCancelled,
    RowCancelled
}

/// <summary>Parses and validates cell text entered in Edit Top Rows according to OE-007 §7.7a and §7.8.</summary>
public static class EditRowValueParser
{
    private const NumberStyles DecimalNumberStyle =
        NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    private const NumberStyles MoneyNumberStyle = DecimalNumberStyle | NumberStyles.AllowCurrencySymbol;

    /// <summary>Text threshold above which long strings open in the popup editor (OE-007 §7.8).</summary>
    public const int PopupEditorLengthThreshold = 256;

    /// <summary>Returns whether a value should be edited in the multiline popup editor (OE-007 §7.8).</summary>
    public static bool RequiresPopupEditor(string? value) =>
        value is { Length: > PopupEditorLengthThreshold } ||
        (value != null && (value.Contains('\n', StringComparison.Ordinal) || value.Contains('\r', StringComparison.Ordinal)));

    /// <summary>Returns whether <paramref name="text"/> represents SQL NULL under OE-007 §7.7a (exact uppercase "NULL").</summary>
    public static bool IsNullLiteral(string? text) =>
        text is null || string.Equals(text, "NULL", StringComparison.Ordinal);

    /// <summary>Whether a duration fits the range of SQL Server's time type.</summary>
    public static bool IsValidTimeOfDay(TimeSpan value) =>
        value >= TimeSpan.Zero && value < TimeSpan.FromDays(1);

    /// <summary>Parses a pending cell edit into a typed CLR value for parameterized SQL execution.</summary>
    public static bool TryParse(
        EditRowsColumn column,
        bool isNull,
        string? rawText,
        out object? value,
        out string? errorMessage,
        CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(column);
        culture ??= CultureInfo.CurrentCulture;

        if (isNull)
        {
            value = null;
            errorMessage = null;
            return true;
        }

        string text = rawText ?? string.Empty;
        string sqlType = column.SqlType.ToLowerInvariant();
        switch (sqlType)
        {
            case "char":
            case "nchar":
            case "varchar":
            case "nvarchar":
            case "text":
            case "ntext":
            case "xml":
            case "sysname":
                value = text;
                errorMessage = null;
                return true;

            case "bit":
                if (TryParseBit(text, out bool bitValue))
                {
                    value = bitValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "tinyint":
                if (TryParseInteger(text, culture, out byte tinyValue, byte.TryParse))
                {
                    value = tinyValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "smallint":
                if (TryParseInteger(text, culture, out short smallValue, short.TryParse))
                {
                    value = smallValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "int":
                if (TryParseInteger(text, culture, out int intValue, int.TryParse))
                {
                    value = intValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "bigint":
                if (TryParseInteger(text, culture, out long bigValue, long.TryParse))
                {
                    value = bigValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "decimal":
            case "numeric":
                if (decimal.TryParse(text, DecimalNumberStyle, CultureInfo.InvariantCulture, out decimal decValue) ||
                    decimal.TryParse(text, DecimalNumberStyle, culture, out decValue))
                {
                    value = decValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "money":
            case "smallmoney":
                if (decimal.TryParse(text, MoneyNumberStyle, culture, out decimal moneyValue) ||
                    decimal.TryParse(text, MoneyNumberStyle, CultureInfo.InvariantCulture, out moneyValue))
                {
                    value = moneyValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "float":
                if ((double.TryParse(text, NumberStyles.Float, culture, out double doubleValue) ||
                     double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out doubleValue)) &&
                    double.IsFinite(doubleValue))
                {
                    value = doubleValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "real":
                if ((float.TryParse(text, NumberStyles.Float, culture, out float floatValue) ||
                     float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out floatValue)) &&
                    float.IsFinite(floatValue))
                {
                    value = floatValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "date":
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateValue) ||
                    DateTime.TryParse(text, culture, DateTimeStyles.None, out dateValue))
                {
                    value = dateValue.Date;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "datetime":
            case "smalldatetime":
            case "datetime2":
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateTimeValue) ||
                    DateTime.TryParse(text, culture, DateTimeStyles.None, out dateTimeValue))
                {
                    value = dateTimeValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "datetimeoffset":
                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset dtoValue) ||
                    DateTimeOffset.TryParse(text, culture, DateTimeStyles.None, out dtoValue))
                {
                    value = dtoValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "time":
                if ((TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan timeValue) ||
                     TimeSpan.TryParse(text, culture, out timeValue)) &&
                    IsValidTimeOfDay(timeValue))
                {
                    value = timeValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            case "uniqueidentifier":
                if (Guid.TryParse(text.Trim(), out Guid guidValue))
                {
                    value = guidValue;
                    errorMessage = null;
                    return true;
                }
                return Fail(column, text, out value, out errorMessage);

            default:
                value = text;
                errorMessage = null;
                return true;
        }
    }

    private delegate bool TryParseIntDelegate<T>(string? s, NumberStyles style, IFormatProvider? provider, out T result);

    private static bool TryParseInteger<T>(string text, CultureInfo culture, out T result, TryParseIntDelegate<T> parser) =>
        parser(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ||
        parser(text, NumberStyles.Integer, culture, out result);

    private static bool TryParseBit(string text, out bool value)
    {
        var trimmed = text.Trim();
        if (trimmed == "0" || trimmed.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            value = false;
            return true;
        }
        if (trimmed == "1" || trimmed.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            value = true;
            return true;
        }
        value = false;
        return false;
    }

    private static bool Fail(EditRowsColumn column, string text, out object? value, out string? errorMessage)
    {
        value = null;
        errorMessage = Localizer.CoreText("EditRowsInvalidValue", text, column.Name, column.SqlType);
        return false;
    }
}

/// <summary>Manages loaded row snapshots, pending cell edits, Esc cancellation, and commit state for Edit Top Rows (OE-007 §7).</summary>
public sealed class EditRowsState : IDisposable
{
    private readonly record struct PendingCell(bool IsNull, string? DisplayText);

    private readonly List<EditRowSnapshot>? _rows;
    private readonly EditRowSnapshotStore? _store;
    private readonly Dictionary<int, PendingCell> _pendingCells = [];
    private readonly string?[] _blankRow;

    public EditRowsState(EditRowsTableMetadata metadata)
    {
        Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _blankRow = new string?[metadata.Columns.Count];
        _rows = [];
    }

    public EditRowsState(EditRowsTableMetadata metadata, AppPaths paths, ResultRowStore displayStore)
    {
        Metadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _blankRow = new string?[metadata.Columns.Count];
        _store = new EditRowSnapshotStore(paths, displayStore);
    }

    public void Dispose() => _store?.Dispose();

    public EditRowsTableMetadata Metadata { get; }

    public int RowCount => _store?.Count ?? _rows!.Count;

    public bool CanInsert => Metadata.Columns.Any(column => column.IsUpdatable);

    public int? EditingRowIndex { get; private set; }

    public bool HasCommitError { get; private set; }

    public bool HasPendingRowEdit => EditingRowIndex.HasValue && _pendingCells.Count > 0;

    public void AppendRow(EditRowSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.DisplayValues.Count != Metadata.Columns.Count)
            throw new ArgumentException($"Expected {Metadata.Columns.Count} cells, got {snapshot.DisplayValues.Count}.", nameof(snapshot));
        if (_store != null)
            _store.Append(snapshot);
        else
            _rows!.Add(snapshot);
    }

    public EditRowSnapshot GetRow(int rowIndex) => _store?.Read(rowIndex) ?? _rows![rowIndex];

    public int? FindMatchingRow(EditRowsTableMetadata previousMetadata, EditRowSnapshot previousRow)
    {
        if (!Metadata.Columns.SequenceEqual(previousMetadata.Columns) ||
            !Metadata.KeyColumnIndices.SequenceEqual(previousMetadata.KeyColumnIndices))
            return null;

        var columns = Metadata.HasKey ? Metadata.KeyColumnIndices : Enumerable.Range(0, Metadata.Columns.Count).ToArray();
        int? match = null;
        for (int rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            var candidate = GetRow(rowIndex);
            if (!columns.All(column => SameValue(previousRow.OriginalValues[column], candidate.OriginalValues[column])))
                continue;
            if (match.HasValue)
                return null;
            match = rowIndex;
        }
        return match;

        static bool SameValue(object? original, object? current) => (original, current) switch
        {
            (byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b),
            (EditRowsVariantValue a, EditRowsVariantValue b) =>
                a.Properties == b.Properties && a.Bytes.AsSpan().SequenceEqual(b.Bytes),
            (DateTimeOffset a, DateTimeOffset b) => a.EqualsExact(b),
            _ => Equals(original, current)
        };
    }

    private IReadOnlyList<string?> ReadDisplay(int rowIndex) =>
        rowIndex == RowCount ? _blankRow : _store?.ReadDisplay(rowIndex) ?? _rows![rowIndex].DisplayValues;

    public IReadOnlyList<string?> GetDisplayRow(int rowIndex)
    {
        var display = ReadDisplay(rowIndex);
        if (EditingRowIndex != rowIndex || _pendingCells.Count == 0)
            return display;

        var copy = new string?[display.Count];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = _pendingCells.TryGetValue(i, out var pending) ? pending.DisplayText : display[i];
        return copy;
    }

    public string? GetCellDisplayText(int rowIndex, int columnIndex)
    {
        if (EditingRowIndex == rowIndex && _pendingCells.TryGetValue(columnIndex, out var pending))
            return pending.DisplayText;
        return ReadDisplay(rowIndex)[columnIndex];
    }

    public bool IsCellReadOnly(int rowIndex, int columnIndex)
    {
        if (columnIndex < 0 || columnIndex >= Metadata.Columns.Count)
            return true;
        if (Metadata.Columns[columnIndex].IsReadOnly)
            return true;
        if (rowIndex == RowCount)
            return false;
        if (rowIndex < 0 || rowIndex > RowCount)
            return true;
        return _store?.IsCellUnreadable(rowIndex, columnIndex) ?? _rows![rowIndex].IsCellUnreadable(columnIndex);
    }

    public bool CanSetCellNull(int rowIndex, int columnIndex) =>
        !IsCellReadOnly(rowIndex, columnIndex) && Metadata.Columns[columnIndex].IsNullable;

    public bool IsCellModified(int rowIndex, int columnIndex) =>
        EditingRowIndex == rowIndex && _pendingCells.ContainsKey(columnIndex);

    public bool IsPendingCellNull(int rowIndex, int columnIndex) =>
        EditingRowIndex == rowIndex && _pendingCells.TryGetValue(columnIndex, out var pending) && pending.IsNull;

    /// <summary>Restores one cell to its original snapshot value without discarding other pending cells in the row.</summary>
    public void RestoreSingleCell(int rowIndex, int columnIndex)
    {
        if (EditingRowIndex != rowIndex || !_pendingCells.Remove(columnIndex))
            return;
        if (_pendingCells.Count == 0)
        {
            EditingRowIndex = null;
            HasCommitError = false;
        }
    }

    public EditRowHeaderState GetRowHeaderState(int rowIndex, int? currentRow, int? placeholderRow)
    {
        if (EditingRowIndex == rowIndex && HasCommitError)
            return EditRowHeaderState.Error;
        if (EditingRowIndex == rowIndex && _pendingCells.Count > 0)
            return EditRowHeaderState.Editing;
        if (rowIndex == placeholderRow)
            return EditRowHeaderState.Placeholder;
        if (currentRow.HasValue && rowIndex == currentRow.Value)
            return EditRowHeaderState.Current;
        return EditRowHeaderState.None;
    }

    /// <summary>Applies user-entered text to a cell; exact uppercase "NULL" sets SQL NULL (OE-007 §7.7a, #10).</summary>
    public bool SetCellText(int rowIndex, int columnIndex, string text)
    {
        if (IsCellReadOnly(rowIndex, columnIndex))
            return false;
        if (EditingRowIndex.HasValue && EditingRowIndex.Value != rowIndex)
            throw new InvalidOperationException("Commit or cancel the current row before editing another row.");

        bool isNull = EditRowValueParser.IsNullLiteral(text);
        string? displayText = isNull ? null : text;
        ApplyPendingValue(rowIndex, columnIndex, isNull, displayText);
        return true;
    }

    /// <summary>Sets a nullable editable cell to SQL NULL (OE-007 §7.7a, Ctrl+0).</summary>
    public bool SetCellNull(int rowIndex, int columnIndex)
    {
        if (!CanSetCellNull(rowIndex, columnIndex))
            return false;
        if (EditingRowIndex.HasValue && EditingRowIndex.Value != rowIndex)
            throw new InvalidOperationException("Commit or cancel the current row before editing another row.");

        ApplyPendingValue(rowIndex, columnIndex, isNull: true, displayText: null);
        return true;
    }

    /// <summary>Cancels the current cell's change if modified, or the entire row's changes otherwise (OE-007 §7.3, #5).</summary>
    public EditCancelOutcome CancelCellOrRowEdit(int rowIndex, int columnIndex)
    {
        if (EditingRowIndex != rowIndex || _pendingCells.Count == 0)
            return EditCancelOutcome.None;

        if (_pendingCells.Remove(columnIndex))
        {
            if (_pendingCells.Count == 0)
            {
                EditingRowIndex = null;
                HasCommitError = false;
                return EditCancelOutcome.RowCancelled;
            }
            return EditCancelOutcome.CellCancelled;
        }

        DiscardPendingRowEdit();
        return EditCancelOutcome.RowCancelled;
    }

    public void DiscardPendingRowEdit()
    {
        _pendingCells.Clear();
        EditingRowIndex = null;
        HasCommitError = false;
    }

    public bool TryBuildPendingUpdates(
        out IReadOnlyList<EditRowCellUpdate> updates,
        out string? validationError,
        CultureInfo? culture = null)
    {
        if (!HasPendingRowEdit)
        {
            updates = [];
            validationError = null;
            return true;
        }

        var list = new List<EditRowCellUpdate>(_pendingCells.Count);
        foreach (var (columnIndex, pending) in _pendingCells.OrderBy(entry => entry.Key))
        {
            var column = Metadata.Columns[columnIndex];
            if (!EditRowValueParser.TryParse(column, pending.IsNull, pending.DisplayText, out object? parsed, out string? error, culture))
            {
                HasCommitError = true;
                updates = [];
                validationError = error;
                return false;
            }
            list.Add(new EditRowCellUpdate(columnIndex, pending.IsNull, parsed, pending.DisplayText));
        }

        updates = list;
        validationError = null;
        return true;
    }

    public bool TryBuildPastedUpdates(int row, int firstColumn, IReadOnlyList<string> cells,
        bool wholeRow, out IReadOnlyList<EditRowCellUpdate> updates, out string? error)
    {
        updates = [];
        if (firstColumn + cells.Count > Metadata.Columns.Count || (wholeRow && cells.Count != Metadata.Columns.Count))
        {
            error = Localizer.CoreText("EditRowsPasteColumnCount");
            return false;
        }

        var changes = new List<EditRowCellUpdate>();
        for (int i = 0; i < cells.Count; i++)
        {
            int index = firstColumn + i;
            string text = cells[i];
            var column = Metadata.Columns[index];
            var original = GetCellDisplayText(row, index);
            bool isNull = EditRowValueParser.IsNullLiteral(text);
            if (IsCellReadOnly(row, index))
            {
                if (wholeRow && (text.Length == 0 || (isNull && original == null) ||
                    string.Equals(text, original, StringComparison.Ordinal)))
                    continue;
                error = Localizer.CoreText("EditRowsPasteReadOnly", column.Name);
                return false;
            }
            if (row < RowCount && string.Equals(isNull ? null : text, original, StringComparison.Ordinal))
                continue;
            if (!EditRowValueParser.TryParse(column, isNull, text, out var value, out error))
                return false;
            changes.Add(new EditRowCellUpdate(index, isNull, value, text));
        }

        updates = changes;
        error = null;
        return true;
    }

    public void ApplyCommittedRow(int rowIndex, EditRowSnapshot refreshedRow)
    {
        ArgumentNullException.ThrowIfNull(refreshedRow);
        if (rowIndex == RowCount)
            AppendRow(refreshedRow);
        else if (_store != null)
            _store.Replace(rowIndex, refreshedRow);
        else
            _rows![rowIndex] = refreshedRow;
        if (EditingRowIndex == rowIndex)
            DiscardPendingRowEdit();
    }

    public void ApplyRefreshedRow(int rowIndex, EditRowSnapshot serverRow) =>
        ApplyCommittedRow(rowIndex, serverRow);

    public void RemoveRow(int rowIndex)
    {
        if (_store != null)
            _store.RemoveAt(rowIndex);
        else
            _rows!.RemoveAt(rowIndex);
        if (EditingRowIndex == rowIndex)
            DiscardPendingRowEdit();
        else if (EditingRowIndex > rowIndex)
            EditingRowIndex--;
    }

    public void MarkCommitError()
    {
        if (HasPendingRowEdit)
            HasCommitError = true;
    }

    private void ApplyPendingValue(int rowIndex, int columnIndex, bool isNull, string? displayText)
    {
        var originalDisplay = ReadDisplay(rowIndex)[columnIndex];
        bool matchesOriginal = isNull
            ? originalDisplay is null
            : originalDisplay is not null && string.Equals(originalDisplay, displayText, StringComparison.Ordinal);

        // An explicit NULL in a new row is different from omitting the column to use its default.
        if (rowIndex != RowCount && matchesOriginal)
        {
            _pendingCells.Remove(columnIndex);
            if (_pendingCells.Count == 0)
            {
                EditingRowIndex = null;
                HasCommitError = false;
            }
            return;
        }

        EditingRowIndex = rowIndex;
        _pendingCells[columnIndex] = new PendingCell(isNull, displayText);
        HasCommitError = false;
    }
}
