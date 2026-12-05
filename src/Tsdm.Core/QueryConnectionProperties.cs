using System.Globalization;

namespace Tsdm.Core;

/// <summary>Connection and last-run state of a query editor, as shown by the Properties window (SH-008 §4).</summary>
public sealed record QueryConnectionSnapshot(string Server, string Login)
{
    public bool IsOpen { get; init; }
    public int? Spid { get; init; }
    public string? ServerVersion { get; init; }
    public bool? IsEncrypted { get; init; }
    public int? TdsProtocolVersion { get; init; }
    public string? SessionTracingId { get; init; }
    public DateTimeOffset? StartTime { get; init; }
    public DateTimeOffset? FinishTime { get; init; }
    public TimeSpan? Elapsed { get; init; }
    public long RowsReturned { get; init; }
    public int ConnectionFailures { get; init; }
}

/// <summary>Builds the Properties window rows for a query connection (SH-008 §4, OQ-043).</summary>
public static class QueryConnectionProperties
{
    public const string AggregateStatusCategory = "AggregateStatus";
    public const string ConnectionCategory = "Connection";
    public const string ConnectionDetailsCategory = "ConnectionDetails";

    /// <summary>Row ids in SH-008 §4 order, paired with their category id.</summary>
    public static IReadOnlyList<(string Category, string Id)> Rows { get; } =
    [
        (AggregateStatusCategory, "ConnectionFailures"),
        (AggregateStatusCategory, "ElapsedTime"),
        (AggregateStatusCategory, "FinishTime"),
        (AggregateStatusCategory, "Name"),
        (AggregateStatusCategory, "RowsReturned"),
        (AggregateStatusCategory, "StartTime"),
        (AggregateStatusCategory, "State"),
        (ConnectionCategory, "ConnectionName"),
        (ConnectionDetailsCategory, "ConnectionElapsedTime"),
        (ConnectionDetailsCategory, "ConnectionEncryption"),
        (ConnectionDetailsCategory, "ConnectionFinishTime"),
        (ConnectionDetailsCategory, "ConnectionRowsReturned"),
        (ConnectionDetailsCategory, "ConnectionStartTime"),
        (ConnectionDetailsCategory, "ConnectionState"),
        (ConnectionDetailsCategory, "DisplayName"),
        (ConnectionDetailsCategory, "LoginName"),
        (ConnectionDetailsCategory, "ServerName"),
        (ConnectionDetailsCategory, "ServerVersion"),
        (ConnectionDetailsCategory, "SessionTracingId"),
        (ConnectionDetailsCategory, "Spid"),
        (ConnectionDetailsCategory, "TdsProtocolVersion")
    ];

    /// <summary>Returns the rows for <paramref name="snapshot"/>, or no rows when there is no connection.
    /// Labels come from <c>QueryProperty&lt;Id&gt;</c> and descriptions from
    /// <c>QueryProperty&lt;Id&gt;Description</c>; categories from <c>QueryPropertyCategory&lt;Id&gt;</c>.</summary>
    public static IReadOnlyList<PropertyGridEntry> Build(QueryConnectionSnapshot? snapshot,
        Func<string, string> localize, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(culture);
        if (snapshot is null)
            return [];

        var categories = new Dictionary<string, PropertyCategory>(StringComparer.Ordinal);
        var values = Values(snapshot, localize, culture);
        return Rows.Select(row =>
        {
            if (!categories.TryGetValue(row.Category, out var category))
                categories[row.Category] = category = new PropertyCategory(row.Category, localize("QueryPropertyCategory" + row.Category));
            return new PropertyGridEntry(row.Id, localize("QueryProperty" + row.Id), category,
                localize("QueryProperty" + row.Id + "Description"), values[row.Id]);
        }).ToArray();
    }

    /// <summary>Formats an elapsed time as <c>hh:mm:ss.fff</c> (SH-008 §4).</summary>
    public static string FormatElapsed(TimeSpan? elapsed) =>
        elapsed is { } value ? value.ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Formats a TDS protocol version as eight hexadecimal digits, for example <c>0x74000004</c>.</summary>
    public static string FormatTdsVersion(int? version) =>
        version is { } value ? "0x" + value.ToString("X8", CultureInfo.InvariantCulture) : string.Empty;

    private static Dictionary<string, string> Values(QueryConnectionSnapshot s, Func<string, string> localize,
        CultureInfo culture)
    {
        var elapsed = FormatElapsed(s.Elapsed);
        var start = FormatTime(s.StartTime, culture);
        var finish = FormatTime(s.FinishTime, culture);
        var rows = s.RowsReturned.ToString(culture);
        var state = localize(s.IsOpen ? "QueryPropertyStateOpen" : "QueryPropertyStateClosed");
        var encryption = s.IsEncrypted switch
        {
            true => localize("QueryPropertyEncrypted"),
            false => localize("QueryPropertyNotEncrypted"),
            null => string.Empty
        };
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ConnectionFailures"] = s.ConnectionFailures > 0 ? s.ConnectionFailures.ToString(culture) : string.Empty,
            ["ElapsedTime"] = elapsed,
            ["FinishTime"] = finish,
            ["Name"] = s.Server,
            ["RowsReturned"] = rows,
            ["StartTime"] = start,
            ["State"] = state,
            ["ConnectionName"] = string.Format(culture, localize("QueryPropertyConnectionNameFormat"), s.Server, s.Login),
            ["ConnectionElapsedTime"] = elapsed,
            ["ConnectionEncryption"] = encryption,
            ["ConnectionFinishTime"] = finish,
            ["ConnectionRowsReturned"] = rows,
            ["ConnectionStartTime"] = start,
            ["ConnectionState"] = state,
            ["DisplayName"] = s.Server,
            ["LoginName"] = s.Login,
            ["ServerName"] = s.Server,
            ["ServerVersion"] = s.ServerVersion ?? string.Empty,
            ["SessionTracingId"] = s.SessionTracingId ?? string.Empty,
            ["Spid"] = s.Spid?.ToString(culture) ?? string.Empty,
            ["TdsProtocolVersion"] = FormatTdsVersion(s.TdsProtocolVersion)
        };
    }

    private static string FormatTime(DateTimeOffset? time, CultureInfo culture) =>
        time is { } value ? value.LocalDateTime.ToString("T", culture) : string.Empty;
}
