using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Comparison operator for an XEvent viewer filter clause (P2-014 §5 †).</summary>
public enum XEventFilterOperator
{
    Equals,
    NotEquals,
    LessThan,
    GreaterThan,
    Contains,
    DoesNotContain,
    IsNull,
    IsNotNull
}

/// <summary>Logical combinator joining a filter clause to the preceding clause (P2-014 §5).</summary>
public enum XEventFilterCombinator
{
    And,
    Or
}

/// <summary>One <c>Field | Operator | Value</c> predicate in the XEvent viewer filter (P2-014 §5).</summary>
public sealed record XEventFilterClause(
    string Field,
    XEventFilterOperator Operator,
    string Value = "",
    XEventFilterCombinator Combinator = XEventFilterCombinator.And)
{
    public bool RequiresValue => Operator is not (XEventFilterOperator.IsNull or XEventFilterOperator.IsNotNull);
}

/// <summary>Time range filter mode for the XEvent viewer (P2-014 §5).</summary>
public enum XEventTimeRangeMode
{
    None,
    LastMinutes,
    LastHours,
    Between
}

/// <summary>Time range predicate applied to event timestamps (P2-014 §5).</summary>
public sealed record XEventTimeRange(
    XEventTimeRangeMode Mode = XEventTimeRangeMode.None,
    int LastAmount = 5,
    DateTime? From = null,
    DateTime? To = null)
{
    public static XEventTimeRange None { get; } = new();

    public bool IsActive => Mode != XEventTimeRangeMode.None;

    public bool Matches(DateTime timestamp, DateTime now) => Mode switch
    {
        XEventTimeRangeMode.None => true,
        XEventTimeRangeMode.LastMinutes => timestamp >= now.AddMinutes(-Math.Max(1, LastAmount)),
        XEventTimeRangeMode.LastHours => timestamp >= now.AddHours(-Math.Max(1, LastAmount)),
        XEventTimeRangeMode.Between => (From is null || timestamp >= From.Value) && (To is null || timestamp <= To.Value),
        _ => true
    };
}

/// <summary>Combined time-range and field-clause filter for the XEvent viewer (P2-014 §4, §5).</summary>
public sealed record XEventFilter(
    XEventTimeRange TimeRange,
    IReadOnlyList<XEventFilterClause> Clauses)
{
    public static XEventFilter Empty { get; } = new(XEventTimeRange.None, []);

    public bool IsActive => TimeRange.IsActive || Clauses.Count > 0;

    public XEventFilter WithAddedClause(XEventFilterClause clause)
    {
        ArgumentNullException.ThrowIfNull(clause);
        return new XEventFilter(TimeRange, [.. Clauses, clause]);
    }

    public bool Matches(XEventRecord record, DateTime now, XEventColumnLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!TimeRange.Matches(record.Timestamp, now))
            return false;
        if (Clauses.Count == 0)
            return true;

        // Standard SQL boolean precedence: AND binds tighter than OR.
        var groupMatches = EvaluateClause(record, Clauses[0], layout);
        for (var i = 1; i < Clauses.Count; i++)
        {
            var clause = Clauses[i];
            if (clause.Combinator == XEventFilterCombinator.Or)
            {
                if (groupMatches)
                    return true;
                groupMatches = EvaluateClause(record, clause, layout);
            }
            else if (groupMatches)
            {
                groupMatches = EvaluateClause(record, clause, layout);
            }
        }
        return groupMatches;
    }

    private static bool EvaluateClause(XEventRecord record, XEventFilterClause clause, XEventColumnLayout? layout)
    {
        if (string.IsNullOrWhiteSpace(clause.Field))
            return true;
        var actual = layout != null ? layout.GetDisplayValue(record, clause.Field) : record.GetValue(clause.Field);
        return clause.Operator switch
        {
            XEventFilterOperator.IsNull => string.IsNullOrEmpty(actual),
            XEventFilterOperator.IsNotNull => !string.IsNullOrEmpty(actual),
            XEventFilterOperator.Equals => CompareValues(clause.Field, record, actual, clause.Value) == 0,
            XEventFilterOperator.NotEquals => CompareValues(clause.Field, record, actual, clause.Value) != 0,
            XEventFilterOperator.LessThan => !string.IsNullOrEmpty(actual) && CompareValues(clause.Field, record, actual, clause.Value) < 0,
            XEventFilterOperator.GreaterThan => !string.IsNullOrEmpty(actual) && CompareValues(clause.Field, record, actual, clause.Value) > 0,
            XEventFilterOperator.Contains => actual.Contains(clause.Value, StringComparison.OrdinalIgnoreCase),
            XEventFilterOperator.DoesNotContain => !actual.Contains(clause.Value, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    internal static int CompareValues(string field, XEventRecord? record, string actual, string expected)
    {
        if (string.Equals(field, XEventProfiler.TimestampColumn, StringComparison.Ordinal) &&
            record != null &&
            TryParseTimestamp(expected, out var targetTimestamp))
        {
            return record.Timestamp.CompareTo(targetTimestamp);
        }

        if (double.TryParse(actual, NumberStyles.Float, CultureInfo.InvariantCulture, out var actualNum) &&
            double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var expectedNum))
        {
            return actualNum.CompareTo(expectedNum);
        }

        return StringComparer.OrdinalIgnoreCase.Compare(actual, expected);
    }

    internal static int CompareDisplayValues(string column, string? left, string? right)
    {
        var a = left ?? string.Empty;
        var b = right ?? string.Empty;
        if (string.Equals(a, b, StringComparison.Ordinal))
            return 0;
        if (a.Length == 0)
            return -1;
        if (b.Length == 0)
            return 1;

        if (string.Equals(column, XEventProfiler.TimestampColumn, StringComparison.Ordinal) &&
            TryParseTimestamp(a, out var leftTime) &&
            TryParseTimestamp(b, out var rightTime))
        {
            return leftTime.CompareTo(rightTime);
        }

        if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var leftNum) &&
            double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var rightNum))
        {
            return leftNum.CompareTo(rightNum);
        }

        return StringComparer.OrdinalIgnoreCase.Compare(a, b);
    }

    public static bool TryParseTimestamp(string? text, out DateTime result)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            result = default;
            return false;
        }
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out result) ||
            DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out result);
    }
}

/// <summary>A synthetic display column that merges values from several event fields (P2-014 §5).</summary>
public sealed record XEventMergedColumn(
    string Name,
    IReadOnlyList<string> SourceFields,
    string Separator = " | ")
{
    public string Evaluate(XEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (SourceFields.Count == 0)
            return string.Empty;
        List<string>? values = null;
        foreach (var field in SourceFields)
        {
            var value = record.GetValue(field);
            if (string.IsNullOrEmpty(value))
                continue;
            values ??= [];
            values.Add(value);
        }
        if (values == null || values.Count == 0)
            return string.Empty;
        return values.Count == 1 ? values[0] : string.Join(Separator, values);
    }
}

/// <summary>Selected columns and merged column definitions of an XEvent viewer (P2-014 §5).</summary>
public sealed record XEventColumnLayout(
    IReadOnlyList<string> SelectedColumns,
    IReadOnlyList<XEventMergedColumn> MergedColumns)
{
    /// <summary>Common Extended Events fields offered even before events carrying them arrive.</summary>
    public static IReadOnlyList<string> StandardKnownFields { get; } =
    [
        XEventProfiler.NameColumn,
        XEventProfiler.TimestampColumn,
        "batch_text",
        "statement",
        "database_name",
        "client_app_name",
        "server_principal_name",
        "session_id",
        "duration",
        "cpu_time",
        "logical_reads",
        "physical_reads",
        "writes",
        "row_count",
        "result",
        "object_name",
        "client_hostname",
        "username"
    ];

    public static XEventColumnLayout DefaultFor(XEventProfilerSessionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new XEventColumnLayout([.. definition.DefaultColumns], []);
    }

    public string GetDisplayValue(XEventRecord record, string column)
    {
        ArgumentNullException.ThrowIfNull(record);
        foreach (var merged in MergedColumns)
        {
            if (string.Equals(merged.Name, column, StringComparison.Ordinal))
                return merged.Evaluate(record);
        }
        return record.GetValue(column);
    }

    public IReadOnlyList<string> GetAllKnownColumns(
        XEventProfilerSessionDefinition definition,
        IEnumerable<XEventRecord> events)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(events);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        void Add(string name)
        {
            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                result.Add(name);
        }

        foreach (var column in SelectedColumns)
            Add(column);
        foreach (var merged in MergedColumns)
            Add(merged.Name);
        foreach (var column in definition.DefaultColumns)
            Add(column);
        foreach (var field in StandardKnownFields)
            Add(field);
        foreach (var record in events)
        {
            foreach (var field in record.Fields)
                Add(field.Key);
        }
        return result;
    }

    public IReadOnlyList<string> GetAvailableColumns(
        XEventProfilerSessionDefinition definition,
        IEnumerable<XEventRecord> events)
    {
        var selected = new HashSet<string>(SelectedColumns, StringComparer.Ordinal);
        return [.. GetAllKnownColumns(definition, events).Where(column => !selected.Contains(column))];
    }

    public XEventColumnLayout WithColumnAdded(string column)
    {
        if (string.IsNullOrWhiteSpace(column) || SelectedColumns.Contains(column, StringComparer.Ordinal))
            return this;
        return this with { SelectedColumns = [.. SelectedColumns, column] };
    }

    public XEventColumnLayout WithColumnRemoved(string column)
    {
        if (!SelectedColumns.Contains(column, StringComparer.Ordinal) || SelectedColumns.Count <= 1)
            return this;
        return this with { SelectedColumns = [.. SelectedColumns.Where(c => !string.Equals(c, column, StringComparison.Ordinal))] };
    }
}

/// <summary>Per-group aggregate function (P2-014 §5).</summary>
public enum XEventAggregateFunction
{
    Count,
    Sum,
    Average,
    Min,
    Max
}

/// <summary>One aggregate column computed per group (P2-014 §5).</summary>
public sealed record XEventAggregation(XEventAggregateFunction Function, string? Field = null)
{
    public string ColumnName => Function switch
    {
        XEventAggregateFunction.Count => "Count",
        XEventAggregateFunction.Sum => $"SUM({Field})",
        XEventAggregateFunction.Average => $"AVG({Field})",
        XEventAggregateFunction.Min => $"MIN({Field})",
        XEventAggregateFunction.Max => $"MAX({Field})",
        _ => Function.ToString()
    };
}

/// <summary>Grouping and aggregation specification for the XEvent viewer (P2-014 §5).</summary>
public sealed record XEventGrouping(
    IReadOnlyList<string> GroupByColumns,
    IReadOnlyList<XEventAggregation> Aggregations)
{
    public static XEventGrouping None { get; } = new([], []);

    public bool IsActive => GroupByColumns.Count > 0;
}

/// <summary>Active column sort in the XEvent viewer (P2-014 §5).</summary>
public sealed record XEventSortSpec(string? Column = null, bool Descending = false)
{
    public static XEventSortSpec None { get; } = new();

    public bool IsActive => !string.IsNullOrEmpty(Column);
}

/// <summary>One aggregated row produced when grouping is active (P2-014 §5).</summary>
public sealed record XEventGroupRow(
    IReadOnlyList<string> Values,
    int EventCount,
    IReadOnlyList<KeyValuePair<string, string>> DetailFields);

/// <summary>Projected rows and columns of an XEvent viewer after applying filters, column layout,
/// grouping, aggregation, and sorting (P2-014 §4, §5).</summary>
public sealed class XEventViewProjection
{
    private readonly IReadOnlyList<XEventRecord>? _events;
    private readonly IReadOnlyList<XEventGroupRow>? _groups;
    private readonly XEventColumnLayout _layout;

    private XEventViewProjection(
        IReadOnlyList<string> columns,
        XEventColumnLayout layout,
        int filteredEventCount,
        IReadOnlyList<XEventRecord>? events,
        IReadOnlyList<XEventGroupRow>? groups)
    {
        Columns = columns;
        _layout = layout;
        FilteredEventCount = filteredEventCount;
        _events = events;
        _groups = groups;
    }

    public IReadOnlyList<string> Columns { get; }
    public int FilteredEventCount { get; }
    public bool IsGrouped => _groups != null;
    public int RowCount => _groups?.Count ?? _events?.Count ?? 0;

    public static XEventViewProjection Build(
        IReadOnlyList<XEventRecord> allEvents,
        XEventFilter filter,
        XEventColumnLayout layout,
        XEventGrouping grouping,
        XEventSortSpec sort,
        DateTime now)
    {
        ArgumentNullException.ThrowIfNull(allEvents);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(grouping);
        ArgumentNullException.ThrowIfNull(sort);

        var filtered = filter.IsActive
            ? allEvents.Where(record => filter.Matches(record, now, layout)).ToList()
            : [.. allEvents];

        if (grouping.IsActive)
            return BuildGrouped(filtered, layout, grouping, sort);

        if (sort.IsActive && sort.Column is { } sortColumn)
        {
            filtered.Sort((left, right) =>
            {
                var cmp = XEventFilter.CompareDisplayValues(
                    sortColumn,
                    layout.GetDisplayValue(left, sortColumn),
                    layout.GetDisplayValue(right, sortColumn));
                if (cmp == 0)
                    cmp = left.Sequence.CompareTo(right.Sequence);
                return sort.Descending ? -cmp : cmp;
            });
        }

        return new XEventViewProjection(layout.SelectedColumns, layout, filtered.Count, filtered, groups: null);
    }

    private static XEventViewProjection BuildGrouped(
        List<XEventRecord> filtered,
        XEventColumnLayout layout,
        XEventGrouping grouping,
        XEventSortSpec sort)
    {
        var extraAggregations = grouping.Aggregations
            .Where(agg => agg.Function != XEventAggregateFunction.Count && !string.IsNullOrWhiteSpace(agg.Field))
            .ToArray();
        var columns = new List<string>(grouping.GroupByColumns.Count + 1 + extraAggregations.Length);
        columns.AddRange(grouping.GroupByColumns);
        columns.Add("Count");
        foreach (var agg in extraAggregations)
            columns.Add(agg.ColumnName);

        var buckets = new Dictionary<string, (string[] Keys, List<XEventRecord> Records)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        foreach (var record in filtered)
        {
            var keys = new string[grouping.GroupByColumns.Count];
            for (var i = 0; i < keys.Length; i++)
                keys[i] = layout.GetDisplayValue(record, grouping.GroupByColumns[i]);
            var compositeKey = string.Join("\u001F", keys);
            if (!buckets.TryGetValue(compositeKey, out var bucket))
            {
                bucket = (keys, []);
                buckets[compositeKey] = bucket;
                order.Add(compositeKey);
            }
            bucket.Records.Add(record);
        }

        var rows = new List<XEventGroupRow>(order.Count);
        foreach (var key in order)
        {
            var (keys, records) = buckets[key];
            var values = new List<string>(columns.Count);
            var details = new List<KeyValuePair<string, string>>(columns.Count);

            for (var i = 0; i < grouping.GroupByColumns.Count; i++)
            {
                values.Add(keys[i]);
                details.Add(new(grouping.GroupByColumns[i], keys[i]));
            }

            var countText = records.Count.ToString(CultureInfo.InvariantCulture);
            values.Add(countText);
            details.Add(new("Count", countText));

            foreach (var agg in extraAggregations)
            {
                var aggText = ComputeAggregate(agg, records, layout);
                values.Add(aggText);
                details.Add(new(agg.ColumnName, aggText));
            }

            rows.Add(new XEventGroupRow(values, records.Count, details));
        }

        if (sort.IsActive && sort.Column is { } sortColumn)
        {
            var sortIndex = columns.FindIndex(c => string.Equals(c, sortColumn, StringComparison.Ordinal));
            if (sortIndex >= 0)
            {
                rows.Sort((left, right) =>
                {
                    var cmp = XEventFilter.CompareDisplayValues(sortColumn, left.Values[sortIndex], right.Values[sortIndex]);
                    return sort.Descending ? -cmp : cmp;
                });
            }
        }

        return new XEventViewProjection(columns, layout, filtered.Count, events: null, groups: rows);
    }

    private static string ComputeAggregate(
        XEventAggregation aggregation,
        List<XEventRecord> records,
        XEventColumnLayout layout)
    {
        if (string.IsNullOrWhiteSpace(aggregation.Field))
            return string.Empty;

        var count = 0;
        double sum = 0;
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;

        foreach (var record in records)
        {
            var raw = layout.GetDisplayValue(record, aggregation.Field);
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
                continue;
            count++;
            sum += numeric;
            if (numeric < min) min = numeric;
            if (numeric > max) max = numeric;
        }

        if (count == 0)
            return string.Empty;

        var result = aggregation.Function switch
        {
            XEventAggregateFunction.Sum => sum,
            XEventAggregateFunction.Average => sum / count,
            XEventAggregateFunction.Min => min,
            XEventAggregateFunction.Max => max,
            _ => count
        };

        return Math.Abs(result - Math.Round(result)) < 1e-9
            ? Math.Round(result).ToString("0", CultureInfo.InvariantCulture)
            : result.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<string?> GetRowValues(int row)
    {
        if (row < 0 || row >= RowCount)
            return new string?[Columns.Count];
        if (_groups != null)
            return _groups[row].Values;
        var record = _events![row];
        var values = new string?[Columns.Count];
        for (var i = 0; i < Columns.Count; i++)
            values[i] = _layout.GetDisplayValue(record, Columns[i]);
        return values;
    }

    public XEventRecord? GetEvent(int row) =>
        _events != null && row >= 0 && row < _events.Count ? _events[row] : null;

    public IReadOnlyList<KeyValuePair<string, string>> GetDetailFields(int row)
    {
        if (row < 0 || row >= RowCount)
            return [];
        if (_groups != null)
            return _groups[row].DetailFields;
        var record = _events![row];
        return
        [
            new(XEventProfiler.NameColumn, record.Name),
            new(XEventProfiler.TimestampColumn, record.GetValue(XEventProfiler.TimestampColumn)),
            .. record.Fields
        ];
    }

    /// <summary>Finds the next row matching <paramref name="query"/> (case-insensitive substring),
    /// wrapping around the visible rows. Returns -1 when no row matches.</summary>
    public int FindNext(string query, int startRow, bool backwards = false, string? column = null)
    {
        if (string.IsNullOrEmpty(query) || RowCount == 0)
            return -1;

        var columnIndex = -1;
        if (!string.IsNullOrEmpty(column))
        {
            for (var i = 0; i < Columns.Count; i++)
            {
                if (string.Equals(Columns[i], column, StringComparison.Ordinal))
                {
                    columnIndex = i;
                    break;
                }
            }
            if (columnIndex < 0)
                return -1;
        }

        var step = backwards ? -1 : 1;
        for (var offset = 0; offset < RowCount; offset++)
        {
            var row = ((startRow + (offset * step)) % RowCount + RowCount) % RowCount;
            var values = GetRowValues(row);
            if (columnIndex >= 0)
            {
                if (values[columnIndex]?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
                    return row;
            }
            else
            {
                foreach (var value in values)
                {
                    if (value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
                        return row;
                }
            }
        }
        return -1;
    }
}

/// <summary>Exports projected XEvent viewer rows to CSV (P2-014 §5).</summary>
public static class XEventViewerExport
{
    public static void WriteCsv(
        TextWriter writer,
        IReadOnlyList<string> columns,
        IEnumerable<IReadOnlyList<string?>> rows,
        char separator = ',')
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        WriteRow(writer, columns, separator);
        foreach (var row in rows)
            WriteRow(writer, row, separator);
    }

    public static void SaveCsv(
        string path,
        IReadOnlyList<string> columns,
        IEnumerable<IReadOnlyList<string?>> rows,
        CultureInfo? culture = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);

        var separator = GridResultExport.CsvSeparator(culture ?? CultureInfo.CurrentCulture);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporary = Path.Combine(directory ?? ".", $".tsdm-xevent-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var writer = new StreamWriter(temporary, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
            {
                writer.NewLine = "\r\n";
                WriteCsv(writer, columns, rows, separator);
            }
            File.Move(temporary, fullPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); } catch { /* best effort */ }
            throw;
        }
    }

    private static void WriteRow(TextWriter writer, IReadOnlyList<string?> cells, char separator)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
                writer.Write(separator);
            WriteField(writer, cells[i] ?? string.Empty, separator);
        }
        writer.WriteLine();
    }

    private static void WriteField(TextWriter writer, string value, char separator)
    {
        if (value.IndexOfAny([separator, '"', '\r', '\n']) < 0)
        {
            writer.Write(value);
            return;
        }
        writer.Write('"');
        writer.Write(value.Replace("\"", "\"\"", StringComparison.Ordinal));
        writer.Write('"');
    }
}
