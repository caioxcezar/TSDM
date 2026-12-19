using System.Globalization;
using System.Reflection;

namespace Tsdm.Core;

/// <summary>Node context a report runs in (P2-016 §7 Behavior 2).</summary>
public sealed record ReportContext(string Server, string? Database = null);

/// <summary>Rows returned by one report query. Values are CLR values; SQL NULL is <see langword="null"/>.</summary>
public sealed class ReportTable
{
    private readonly Dictionary<string, int> _ordinals;

    public ReportTable(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        Columns = columns;
        Rows = rows;
        _ordinals = new(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < columns.Count; i++)
            _ordinals.TryAdd(columns[i], i);
    }

    public IReadOnlyList<string> Columns { get; }
    public IReadOnlyList<IReadOnlyList<object?>> Rows { get; }

    public object? Value(int row, string column) =>
        _ordinals.TryGetValue(column, out var ordinal) && ordinal < Rows[row].Count ? Rows[row][ordinal] : null;
}

/// <summary>Outcome of one report run.</summary>
public enum ReportOutcome
{
    Completed,
    PermissionDenied
}

/// <summary>The data of one report run (P2-016 §7). <see cref="Message"/> holds the server's error text
/// when the login lacks the needed permission.</summary>
public sealed record ReportData(
    DateTime Timestamp,
    IReadOnlyDictionary<string, ReportTable> Tables,
    ReportOutcome Outcome = ReportOutcome.Completed,
    string? Message = null)
{
    public static ReportData Denied(DateTime timestamp, string message) =>
        new(timestamp, new Dictionary<string, ReportTable>(), ReportOutcome.PermissionDenied, message);

    public ReportTable? Table(string? query) =>
        query != null && Tables.TryGetValue(query, out var table) ? table : null;
}

/// <summary>Formats report values with the client locale (P2-016 §7 Behavior 5).</summary>
public static class ReportValueFormatter
{
    public static string Format(object? value, ReportValueFormat format, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (value is null or DBNull)
            return string.Empty;

        switch (format)
        {
            case ReportValueFormat.Integer when TryNumber(value, out var number):
                return Math.Round(number).ToString("N0", culture);
            case ReportValueFormat.Decimal when TryNumber(value, out var number):
                return number.ToString("N2", culture);
            case ReportValueFormat.Megabytes when TryNumber(value, out var number):
                return string.Format(culture, "{0:N2} MB", number);
            case ReportValueFormat.Percent when TryNumber(value, out var number):
                return (number / 100m).ToString("P2", culture);
            case ReportValueFormat.DateTime when value is DateTime date:
                return date.ToString("G", culture);
            case ReportValueFormat.DateTime when value is DateTimeOffset offset:
                return offset.ToString("G", culture);
        }

        return value switch
        {
            string text => text,
            DateTime date => date.ToString("G", culture),
            IFormattable formattable => formattable.ToString(null, culture),
            _ => value.ToString() ?? string.Empty
        };
    }

    public static bool TryNumber(object? value, out decimal number)
    {
        switch (value)
        {
            case byte or sbyte or short or ushort or int or uint or long or ulong or decimal:
                number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                return true;
            case float or double:
                var real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsFinite(real) && Math.Abs(real) < 7.9e28)
                {
                    number = (decimal)real;
                    return true;
                }
                break;
        }
        number = 0;
        return false;
    }

    /// <summary>Orders report cells: numbers and dates by value, text by the current culture, nulls first.</summary>
    public static int Compare(object? left, object? right, CultureInfo culture)
    {
        if (left is null or DBNull)
            return right is null or DBNull ? 0 : -1;
        if (right is null or DBNull)
            return 1;
        if (TryNumber(left, out var a) && TryNumber(right, out var b))
            return a.CompareTo(b);
        if (left is DateTime leftDate && right is DateTime rightDate)
            return leftDate.CompareTo(rightDate);
        return culture.CompareInfo.Compare(Format(left, ReportValueFormat.Text, culture),
            Format(right, ReportValueFormat.Text, culture), CompareOptions.None);
    }
}

/// <summary>The standard reports built into TSDM, read from embedded JSON definitions (P2-016 §4, §7).
/// Each node lists its reports in the reference order given by <see cref="ServerOrder"/> and
/// <see cref="DatabaseOrder"/>.</summary>
public static class StandardReportCatalog
{
    private const string ResourcePrefix = "Tsdm.Core.StandardReports.";

    /// <summary>TSDM's server report order (P2-016 §4 table).</summary>
    public static IReadOnlyList<string> ServerOrder { get; } =
    [
        "ServerDashboard", "ConfigurationChangesHistory", "ServerSchemaChangesHistory", "SchedulerHealth",
        "MemoryConsumption", "ActivityAllBlockingTransactions", "ActivityAllSessions", "ActivityTopSessions",
        "ActivityTopConnections", "ServerTopTransactionsByAge", "PerformanceBatchExecutionStatistics",
        "PerformanceObjectExecutionStatistics", "PerformanceTopQueriesByAverageCpuTime",
        "PerformanceTopQueriesByAverageIo", "PerformanceTopQueriesByTotalCpuTime", "PerformanceTopQueriesByTotalIo"
    ];

    /// <summary>TSDM's database report order (P2-016 §4 table).</summary>
    public static IReadOnlyList<string> DatabaseOrder { get; } =
    [
        "DiskUsage", "DiskUsageByTopTables", "DiskUsageByTable", "DiskUsageByPartition", "BackupAndRestoreEvents",
        "AllTransactions", "AllBlockingTransactions", "DatabaseTopTransactionsByAge", "ObjectExecutionStatistics",
        "DatabaseConsistencyHistory", "IndexUsageStatistics", "IndexPhysicalStatistics",
        "DatabaseSchemaChangesHistory", "UserStatistics"
    ];

    private static readonly Lazy<IReadOnlyList<ReportDefinition>> Definitions = new(Load);

    public static IReadOnlyList<ReportDefinition> All => Definitions.Value;

    public static IReadOnlyList<ReportDefinition> For(ReportScope scope)
    {
        var order = scope == ReportScope.Server ? ServerOrder : DatabaseOrder;
        return All.Where(definition => definition.Scope == scope)
            .OrderBy(definition => order.IndexOf(definition.Id))
            .ToArray();
    }

    public static ReportDefinition? Find(string id) =>
        All.FirstOrDefault(definition => string.Equals(definition.Id, id, StringComparison.Ordinal));

    private static IReadOnlyList<ReportDefinition> Load()
    {
        var assembly = typeof(StandardReportCatalog).Assembly;
        var definitions = new List<ReportDefinition>();
        foreach (var name in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) ||
                !name.EndsWith(".json", StringComparison.Ordinal))
                continue;
            definitions.Add(Read(assembly, name));
        }

        foreach (var definition in definitions)
        {
            var order = definition.Scope == ReportScope.Server ? ServerOrder : DatabaseOrder;
            if (!order.Contains(definition.Id))
                throw new InvalidOperationException($"Standard report '{definition.Id}' is not in the {definition.Scope} report order.");
        }
        return definitions;
    }

    private static ReportDefinition Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return ReportDefinitionParser.Parse(reader.ReadToEnd());
    }

    private static int IndexOf(this IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.Ordinal))
                return i;
        }
        return int.MaxValue;
    }
}
