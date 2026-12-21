namespace Tsdm.Core;

/// <summary>A table or view offered on Select Source Tables and Views (P2-010 §4).</summary>
public sealed record ImportExportTable(string Schema, string Name, bool IsView = false)
{
    /// <summary>The two-part, bracket-quoted name shown in the Source and Destination columns.</summary>
    public string DisplayName => $"{ImportExportSource.Quote(Schema)}.{ImportExportSource.Quote(Name)}";
}

/// <summary>A column of a source query's first result set, or of a destination table, as described by the engine.
/// Identity and computed columns matter to Column Mappings (P2-010 §4).</summary>
public sealed record ImportExportColumn(string Name, string TypeName, bool? Nullable = null, bool IsIdentity = false,
    bool IsComputed = false);

/// <summary>The outcome of Parse on Provide a Source Query (P2-010 §4).</summary>
public sealed record ImportExportParseResult(IReadOnlyList<ImportExportColumn> Columns, string? Error = null)
{
    public bool Succeeded => Error is null;

    /// <summary>True when the statement is valid but returns no rows to copy (for example an UPDATE).</summary>
    public bool HasNoResultSet => Error is { Length: 0 };

    public static ImportExportParseResult NoResultSet { get; } = new([], string.Empty);

    public static ImportExportParseResult Failed(string error) =>
        new([], string.IsNullOrEmpty(error) ? throw new ArgumentException(null, nameof(error)) : error);
}

/// <summary>Up to <see cref="ImportExportSource.PreviewRowLimit"/> rows of a source, as displayed text.</summary>
public sealed record ImportExportPreview(IReadOnlyList<ImportExportColumn> Columns,
    IReadOnlyList<IReadOnlyList<string?>> Rows);

/// <summary>What a database source copies: a table or view, or the user's query (P2-010 §4, §9).</summary>
public sealed record ImportExportSource
{
    /// <summary>The only source row when the data comes from a query (P2-010 §4 Select Source Tables).</summary>
    public const string QueryRowName = "[Query]";

    /// <summary>Preview... shows at most this many rows (P2-010 §4, documented).</summary>
    public const int PreviewRowLimit = 200;

    /// <summary>Parse stops after this many seconds (P2-010 §4, documented).</summary>
    public const int ParseTimeoutSeconds = 30;

    private ImportExportSource(ImportExportTable? table, string? query)
    {
        Table = table;
        Query = query;
    }

    public ImportExportTable? Table { get; }
    public string? Query { get; }
    public bool IsQuery => Query is not null;

    /// <summary>Text shown in the Source column.</summary>
    public string DisplayName => Table?.DisplayName ?? QueryRowName;

    public static ImportExportSource FromTable(ImportExportTable table) =>
        new(table ?? throw new ArgumentNullException(nameof(table)), null);

    public static ImportExportSource FromQuery(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        return new(null, query);
    }

    /// <summary>The statement the copy streams (P2-010 §9 Export): every column of the table or view, or the
    /// query exactly as written so the transfer holds exactly its result.</summary>
    public string SelectStatement => Table is { } table ? $"SELECT * FROM {table.DisplayName};" : Query!;

    internal static string Quote(string identifier) => "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
}

/// <summary>One row of Select Source Tables and Views: the checked state, the source and its destination, and the
/// Column Mappings edited for it (<c>null</c> while the defaults of P2-010 §7 rule 4 apply).</summary>
public sealed record ImportExportMapping(string Source, string Destination, bool Selected,
    ImportExportColumnMappings? Columns = null);

/// <summary>Transactional destination session for writing one or more tables to SQL Server (P2-010 §7 rule 5, §9).</summary>
public interface IImportExportDestinationSession : IAsyncDisposable
{
    /// <summary>Executes DDL or DML preparation (<c>CREATE TABLE</c> or <c>DELETE FROM</c>) inside the transaction.</summary>
    Task ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken);

    /// <summary>Bulk-copies one batch of converted rows into <paramref name="destination"/>.</summary>
    Task WriteBatchAsync(ImportExportTable destination, IReadOnlyList<ImportExportColumnMapping> columns,
        IReadOnlyList<object?[]> rows, bool enableIdentityInsert, CancellationToken cancellationToken);

    /// <summary>Commits the transaction when every transfer step succeeds.</summary>
    Task CommitAsync(CancellationToken cancellationToken);

    /// <summary>Rolls back the transaction on failure or Stop (P2-010 §7 rules 6–7).</summary>
    Task RollbackAsync(CancellationToken cancellationToken);
}

/// <summary>Reads and writes the database side of the Import and Export Wizard for one server and database.</summary>
public interface IImportExportCatalog
{
    /// <summary>User tables and views with their schemas (P2-010 §9 Table lists).</summary>
    Task<IReadOnlyList<ImportExportTable>> ListTablesAndViewsAsync(CancellationToken cancellationToken);

    /// <summary>Describes the query's first result set without running it (P2-010 §9 Query parse). Engine
    /// errors, such as a syntax error, come back in <see cref="ImportExportParseResult.Error"/>.</summary>
    Task<ImportExportParseResult> ParseQueryAsync(string query, CancellationToken cancellationToken);

    /// <summary>The columns of a table, view or query without reading rows, for Column Mappings (P2-010 §4). An
    /// engine error, such as a missing table, is thrown.</summary>
    Task<IReadOnlyList<ImportExportColumn>> DescribeAsync(ImportExportSource source, CancellationToken cancellationToken);

    /// <summary>Streams the first result set of <paramref name="source"/>: the columns once, then every row in
    /// order, stopping after <paramref name="maxRows"/> rows when given. Returns the number of rows read.</summary>
    Task<long> ReadAsync(ImportExportSource source, int? maxRows, Action<IReadOnlyList<ImportExportColumn>> onColumns,
        Action<object?[]> onRow, CancellationToken cancellationToken);

    /// <summary>Opens a transactional destination session for writing rows into this database.</summary>
    Task<IImportExportDestinationSession> OpenDestinationAsync(CancellationToken cancellationToken);
}

/// <summary>Rules of Specify Table Copy or Query, Provide a Source Query and Select Source Tables and Views.</summary>
public static class ImportExportSourceSelection
{
    /// <summary>Default destination for a database source: the existing table of the same name in the
    /// destination (compared without case), otherwise the source name as a new table. A query maps to
    /// <c>[dbo].[Query]</c> (P2-010 §7 rule 4).</summary>
    public static string DefaultDestination(ImportExportSource source, IEnumerable<ImportExportTable> destinationTables)
    {
        ArgumentNullException.ThrowIfNull(source);
        var wanted = source.Table is { } table ? table with { IsView = false } : new ImportExportTable("dbo", "Query");
        return Match(wanted, destinationTables);
    }

    /// <summary>Default destination for a flat-file source: <c>[dbo].[file name without extension]</c>, or the
    /// existing table of that name.</summary>
    public static string DefaultDestinationForFile(string path, IEnumerable<ImportExportTable> destinationTables)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Match(new ImportExportTable("dbo", FileTableName(path)), destinationTables);
    }

    private static string Match(ImportExportTable wanted, IEnumerable<ImportExportTable> destinationTables) =>
        destinationTables.FirstOrDefault(table => !table.IsView &&
                string.Equals(table.Schema, wanted.Schema, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(table.Name, wanted.Name, StringComparison.OrdinalIgnoreCase))?.DisplayName
            ?? wanted.DisplayName;

    /// <summary>Next is available when at least one source is checked and every checked source names a
    /// destination as <c>[schema].[table]</c>; a query copies to exactly one destination (P2-010 §4).</summary>
    public static bool IsValid(IReadOnlyCollection<ImportExportMapping> mappings, bool query)
    {
        var selected = mappings.Where(mapping => mapping.Selected).ToArray();
        return selected.Length > 0 && (!query || selected.Length == 1) &&
               selected.All(mapping => TryParseTwoPart(mapping.Destination) is not null);
    }

    /// <summary>Provide a Source Query needs a statement before Next.</summary>
    public static bool IsQueryEntered(string? query) => !string.IsNullOrWhiteSpace(query);

    /// <summary>Text shown for one value in Preview.</summary>
    public static string? FormatPreviewValue(object? value) => value switch
    {
        null or DBNull => null,
        byte[] bytes => "0x" + Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.CurrentCulture),
        _ => value.ToString()
    };

    /// <summary>Parses <c>[schema].[name]</c> (brackets optional, <c>]]</c> escapes); null otherwise.</summary>
    public static ImportExportTable? TryParseTwoPart(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var parts = new List<string>();
        var span = text.Trim();
        var index = 0;
        while (index <= span.Length)
        {
            while (index < span.Length && char.IsWhiteSpace(span[index]))
                index++;
            if (index < span.Length && span[index] == '[')
            {
                var builder = new System.Text.StringBuilder();
                index++;
                while (true)
                {
                    if (index >= span.Length)
                        return null;
                    if (span[index] == ']')
                    {
                        if (index + 1 < span.Length && span[index + 1] == ']')
                        {
                            builder.Append(']');
                            index += 2;
                            continue;
                        }
                        index++;
                        break;
                    }
                    builder.Append(span[index++]);
                }
                parts.Add(builder.ToString());
                while (index < span.Length && char.IsWhiteSpace(span[index]))
                    index++;
            }
            else
            {
                var end = span.IndexOf('.', index);
                if (end < 0)
                    end = span.Length;
                parts.Add(span[index..end].Trim());
                index = end;
            }

            if (index == span.Length)
                break;
            if (span[index] != '.')
                return null;
            index++;
        }

        return parts.Count == 2 && parts.All(part => part.Length > 0) ? new ImportExportTable(parts[0], parts[1]) : null;
    }

    private static string FileTableName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path.Replace('\\', '/').Split('/')[^1]);
        return string.IsNullOrWhiteSpace(name) ? "Table" : name;
    }
}
