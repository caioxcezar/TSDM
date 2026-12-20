using System.Globalization;

namespace Tsdm.Core;

/// <summary>One column of an Activity Monitor tabular pane (P2-002 §4, §5; OQ-030).</summary>
public sealed record ActivityMonitorColumn<TRow>(
    string Name,
    string TitleKey,
    double Width,
    Func<TRow, IComparable?> Value,
    bool IsNumeric = false,
    Func<TRow, string>? Format = null)
{
    /// <summary>The cell text; numbers use the invariant culture so grids copy and sort predictably.</summary>
    public string Text(TRow row)
    {
        if (Format is not null)
            return Format(row);
        return Value(row) switch
        {
            null => "",
            bool flag => flag ? "1" : "0",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            var other => other.ToString() ?? ""
        };
    }
}

/// <summary>Filter modes offered in an Activity Monitor column header drop-down (P2-002 §5).</summary>
public enum ActivityMonitorFilterKind
{
    All,
    Blanks,
    NonBlanks,
    Value
}

/// <summary>A single column's active header filter (P2-002 §5).</summary>
public sealed record ActivityMonitorColumnFilter(ActivityMonitorFilterKind Kind, string? Value = null)
{
    public static ActivityMonitorColumnFilter All { get; } = new(ActivityMonitorFilterKind.All);

    public static ActivityMonitorColumnFilter Blanks { get; } = new(ActivityMonitorFilterKind.Blanks);

    public static ActivityMonitorColumnFilter NonBlanks { get; } = new(ActivityMonitorFilterKind.NonBlanks);

    public static ActivityMonitorColumnFilter EqualsValue(string value) =>
        new(ActivityMonitorFilterKind.Value, value ?? throw new ArgumentNullException(nameof(value)));

    public bool IsActive => Kind != ActivityMonitorFilterKind.All;

    public bool Matches(string cellText) => Kind switch
    {
        ActivityMonitorFilterKind.All => true,
        ActivityMonitorFilterKind.Blanks => string.IsNullOrEmpty(cellText),
        ActivityMonitorFilterKind.NonBlanks => !string.IsNullOrEmpty(cellText),
        ActivityMonitorFilterKind.Value => string.Equals(cellText, Value, StringComparison.Ordinal),
        _ => true
    };
}

/// <summary>Owns column display order, sorting, header filtering and copy formatting for an Activity Monitor
/// tabular pane (P2-002 §4, §5, §8).</summary>
public sealed class ActivityMonitorGridState<TRow>
{
    private readonly List<ActivityMonitorColumn<TRow>> _columns;
    private readonly Dictionary<string, ActivityMonitorColumn<TRow>> _byName;
    private readonly Dictionary<string, ActivityMonitorColumnFilter> _filters = new(StringComparer.Ordinal);
    private readonly Func<TRow, IComparable?>? _tieBreaker;

    public ActivityMonitorGridState(
        IReadOnlyList<ActivityMonitorColumn<TRow>> columns,
        ActivityMonitorColumn<TRow>? defaultSort = null,
        bool defaultSortDescending = false,
        Func<TRow, IComparable?>? tieBreaker = null)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Count == 0)
            throw new ArgumentException("At least one column is required.", nameof(columns));
        _columns = [.. columns];
        _byName = _columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
        SortColumn = defaultSort ?? _columns[0];
        if (!_byName.ContainsKey(SortColumn.Name))
            throw new ArgumentException("Default sort column must be part of the grid.", nameof(defaultSort));
        SortDescending = defaultSortDescending;
        _tieBreaker = tieBreaker;
    }

    /// <summary>Columns in their current display order.</summary>
    public IReadOnlyList<ActivityMonitorColumn<TRow>> Columns => _columns;

    public ActivityMonitorColumn<TRow> SortColumn { get; private set; }

    public bool SortDescending { get; private set; }

    public IReadOnlyDictionary<string, ActivityMonitorColumnFilter> Filters => _filters;

    public bool HasAnyFilter => _filters.Count > 0;

    public ActivityMonitorColumnFilter GetFilter(string columnName) =>
        _filters.TryGetValue(columnName, out var filter) ? filter : ActivityMonitorColumnFilter.All;

    public bool HasFilter(string columnName) => _filters.ContainsKey(columnName);

    /// <summary>Sorts by <paramref name="column"/>, toggling direction if it is already the sort column.</summary>
    public void SortBy(ActivityMonitorColumn<TRow> column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (!_byName.ContainsKey(column.Name))
            throw new ArgumentException("Unknown column.", nameof(column));
        SortDescending = column.Name == SortColumn.Name && !SortDescending;
        SortColumn = column;
    }

    /// <summary>Moves a column from <paramref name="fromIndex"/> to <paramref name="toIndex"/>.</summary>
    public bool MoveColumn(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _columns.Count || toIndex < 0 || toIndex >= _columns.Count || fromIndex == toIndex)
            return false;
        var column = _columns[fromIndex];
        _columns.RemoveAt(fromIndex);
        _columns.Insert(toIndex, column);
        return true;
    }

    /// <summary>Moves the named column to <paramref name="toIndex"/>.</summary>
    public bool MoveColumn(string columnName, int toIndex)
    {
        var fromIndex = _columns.FindIndex(column => column.Name == columnName);
        return fromIndex >= 0 && MoveColumn(fromIndex, toIndex);
    }

    /// <summary>Sets or clears a column's header filter.</summary>
    public void SetFilter(string columnName, ActivityMonitorColumnFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (!_byName.ContainsKey(columnName))
            throw new ArgumentException("Unknown column.", nameof(columnName));
        if (!filter.IsActive)
            _filters.Remove(columnName);
        else
            _filters[columnName] = filter;
    }

    public void ClearFilters() => _filters.Clear();

    /// <summary>Distinct non-blank cell texts for <paramref name="column"/> after applying all other active
    /// column filters, sorted case-insensitively.</summary>
    public IReadOnlyList<string> DistinctValues(IEnumerable<TRow> rows, ActivityMonitorColumn<TRow> column)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(column);
        var filtered = ApplyFilters(rows, excludeColumnName: column.Name);
        return filtered
            .Select(column.Text)
            .Where(text => !string.IsNullOrEmpty(text))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(text => text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Filters and sorts <paramref name="rows"/> according to the current state.</summary>
    public IReadOnlyList<TRow> Apply(IEnumerable<TRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var filtered = ApplyFilters(rows, excludeColumnName: null);
        var comparer = Comparer<IComparable?>.Create(Compare);
        var ordered = SortDescending
            ? filtered.OrderByDescending(SortColumn.Value, comparer)
            : filtered.OrderBy(SortColumn.Value, comparer);
        return _tieBreaker is null
            ? ordered.ToList()
            : ordered.ThenBy(_tieBreaker, comparer).ToList();
    }

    /// <summary>Formats a row as tab-separated values in the current column display order (Ctrl+C).</summary>
    public string FormatRow(TRow row) => string.Join("\t", _columns.Select(column => column.Text(row)));

    /// <summary>Formats one cell at the current display column index (Ctrl+Shift+C).</summary>
    public string FormatCell(TRow row, int columnIndex) =>
        _columns[Math.Clamp(columnIndex, 0, _columns.Count - 1)].Text(row);

    private IEnumerable<TRow> ApplyFilters(IEnumerable<TRow> rows, string? excludeColumnName)
    {
        if (_filters.Count == 0)
            return rows;
        return rows.Where(row =>
        {
            foreach (var (name, filter) in _filters)
            {
                if (name == excludeColumnName)
                    continue;
                if (!filter.Matches(_byName[name].Text(row)))
                    return false;
            }
            return true;
        });
    }

    private static int Compare(IComparable? left, IComparable? right) => (left, right) switch
    {
        (null, null) => 0,
        (null, _) => -1,
        (_, null) => 1,
        (string a, string b) => StringComparer.CurrentCultureIgnoreCase.Compare(a, b),
        _ => left.CompareTo(right)
    };
}
