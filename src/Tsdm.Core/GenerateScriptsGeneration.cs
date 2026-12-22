namespace Tsdm.Core;

/// <summary>Kind of script unit produced by Generate Scripts generation. The values are listed in
/// creation order tiers (DLG-009 §7 rule 5).</summary>
public enum GenerateScriptsUnitKind
{
    /// <summary>A <c>USE</c> statement that switches the database context.</summary>
    DatabaseContext,

    /// <summary>The database itself (<c>CREATE DATABASE</c> and its options).</summary>
    Database,

    /// <summary>Users, database roles and application roles.</summary>
    Principal,

    /// <summary>Schemas and full-text catalogs.</summary>
    Container,

    /// <summary>Types, sequences, tables, views, functions, procedures and synonyms, in dependency order.</summary>
    Object,

    /// <summary>Database-level DDL triggers.</summary>
    DatabaseTrigger,

    /// <summary>Foreign keys, scripted after every table so cycles replay.</summary>
    ForeignKey,

    /// <summary>DML triggers on tables and views.</summary>
    Trigger
}

/// <summary>Result of scripting one unit in Generate Scripts (DLG-009 §4 Save Scripts, §7).</summary>
/// <param name="Kind">Ordering tier of the unit.</param>
/// <param name="TypeName">SMO type name (for example <c>Table</c>, <c>ForeignKey</c>), used for
/// per-object file names (DLG-009 §5).</param>
/// <param name="SchemaName">Owning schema, when the object is schema-scoped.</param>
/// <param name="ObjectName">Object name (for foreign keys and triggers, the constraint or trigger name).</param>
/// <param name="Batches">Executable batches without batch separators.</param>
/// <param name="Error">Failure message when the unit failed and scripting continued.</param>
public sealed record GenerateScriptsUnit(
    GenerateScriptsUnitKind Kind,
    string TypeName,
    string? SchemaName,
    string ObjectName,
    IReadOnlyList<string> Batches,
    string? Error = null)
{
    public string DisplayName => string.IsNullOrWhiteSpace(SchemaName)
        ? ObjectName
        : $"{SchemaName}.{ObjectName}";

    public bool Failed => Error is not null;
}

/// <summary>Progress stage reported while Generate Scripts generation runs (DLG-009 §4 Save Scripts).</summary>
public enum GenerateScriptsGenerationStage
{
    /// <summary>Resolving the selected objects and their dependency order.</summary>
    GettingObjectList,

    /// <summary>Scripting one object (<see cref="GenerateScriptsGenerationProgress.Unit"/> is set when done).</summary>
    PreparingObject
}

/// <summary>A progress report from Generate Scripts generation.</summary>
/// <param name="Stage">Current stage.</param>
/// <param name="Index">Zero-based position of the object being prepared.</param>
/// <param name="Total">Number of objects to prepare (0 while getting the list).</param>
/// <param name="DisplayName">Object being prepared, as <c>schema.name</c> when schema-scoped.</param>
/// <param name="Unit">The finished unit, or <see langword="null"/> while the object is still being scripted.</param>
public sealed record GenerateScriptsGenerationProgress(
    GenerateScriptsGenerationStage Stage,
    int Index,
    int Total,
    string? DisplayName,
    GenerateScriptsUnit? Unit);

/// <summary>Ordered result of Generate Scripts generation. Units run top to bottom on an empty
/// database (DLG-009 §7 rule 5).</summary>
public sealed record GenerateScriptsGenerationResult(
    string DatabaseName,
    IReadOnlyList<GenerateScriptsUnit> Units)
{
    public bool HasErrors => Units.Any(unit => unit.Failed);

    /// <summary>Replay units when the script requires a shared batch across object steps.</summary>
    public IReadOnlyList<GenerateScriptsUnit>? ReplayUnits { get; init; }

    internal IReadOnlyList<GenerateScriptsUnit> OutputUnits => ReplayUnits ?? Units;

    /// <summary>Joins every batch in order into one script, with a batch separator line after
    /// each batch (OE-006 §9 "Shape of generated scripts"). Script lines use LF, with embedded
    /// line endings preserved inside literals and quoted names.</summary>
    public string ToScript(string batchSeparator = "GO")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(batchSeparator);
        var text = new System.Text.StringBuilder();
        foreach (var unit in OutputUnits)
        {
            foreach (var batch in unit.Batches)
            {
                string body = NormalizeLineEndings(batch.Trim('\r', '\n'), "\n");
                if (body.Trim().Length == 0)
                    continue;
                if (text.Length > 0)
                    text.Append('\n');
                text.Append(body).Append('\n').Append(batchSeparator).Append('\n');
            }
        }
        return text.ToString();
    }

    internal static string NormalizeLineEndings(string script, string newLine)
    {
        if (newLine == "\n" && !script.Contains('\r', StringComparison.Ordinal))
            return script;

        var state = SqlLexState.Initial;
        var text = new System.Text.StringBuilder(script.Length);
        int start = 0;
        while (start < script.Length)
        {
            var rest = script.AsSpan(start);
            int lineLength = rest.IndexOfAny('\r', '\n');
            if (lineLength == -1)
            {
                text.Append(rest);
                break;
            }

            var line = rest[..lineLength];
            int endLength = rest[lineLength..].StartsWith("\r\n", StringComparison.Ordinal) ? 2 : 1;
            state = SqlTokenizer.ScanLineState(line, state);
            text.Append(line);
            if (state.Mode is SqlLexMode.String or SqlLexMode.BracketIdentifier or SqlLexMode.QuotedIdentifier)
                text.Append(rest.Slice(lineLength, endLength));
            else
                text.Append(newLine);
            start += lineLength + endLength;
        }
        return text.ToString();
    }
}

/// <summary>Metadata identifying one scripted unit without buffering its batches.</summary>
/// <param name="Kind">Ordering tier of the unit.</param>
/// <param name="TypeName">SMO type name (for example <c>Table</c>, <c>ForeignKey</c>), used for
/// per-object file names (DLG-009 §5).</param>
/// <param name="SchemaName">Owning schema, when the object is schema-scoped.</param>
/// <param name="ObjectName">Object name (for foreign keys and triggers, the constraint or trigger name).</param>
public sealed record GenerateScriptsUnitHeader(
    GenerateScriptsUnitKind Kind,
    string TypeName,
    string? SchemaName,
    string ObjectName)
{
    public string DisplayName => string.IsNullOrWhiteSpace(SchemaName)
        ? ObjectName
        : $"{SchemaName}.{ObjectName}";
}

/// <summary>Receives streamed Generate Scripts output batch-by-batch or chunk-by-chunk without
/// materializing the full script in memory (DLG-009 §7 rule 7).</summary>
public interface IGenerateScriptsSink : IDisposable
{
    /// <summary>Called before scripting starts with all planned non-context units so file targets
    /// can validate existing files up front.</summary>
    void BeginPlan(IReadOnlyList<GenerateScriptsUnitHeader> plannedUnits);

    /// <summary>Sets the active database context (<c>USE [db]</c>) for subsequent units.</summary>
    void SetDatabaseContext(string databaseName, string useStatement);

    /// <summary>Starts streaming a new batch for <paramref name="unit"/>.</summary>
    void BeginBatch(GenerateScriptsUnitHeader unit);

    /// <summary>Writes a chunk of SQL text to the current batch.</summary>
    void WriteBatchChunk(ReadOnlySpan<char> text);

    /// <summary>Finishes the current batch and writes its batch separator.</summary>
    void EndBatch();

    /// <summary>Called when all batches for <paramref name="unit"/> have been written.</summary>
    void CompleteUnit(GenerateScriptsUnitHeader unit);

    /// <summary>Called when <paramref name="unit"/> fails while continuing on error so any partial
    /// output for that unit is discarded.</summary>
    void AbortUnit(GenerateScriptsUnitHeader unit);

    /// <summary>Commits all streamed output to the target.</summary>
    Task CompleteAsync(CancellationToken cancellationToken = default);

    /// <summary>Commits any already-completed output on cancellation so partial files remain
    /// (DLG-009 §7 rule 9).</summary>
    Task CommitPartialAsync();

    /// <summary>Discards any staged output on fatal error when Continue scripting on Error is False
    /// (DLG-009 §7 rule 8).</summary>
    void Abort();
}

/// <summary>Convenience helpers for writing batches and materialized results to an
/// <see cref="IGenerateScriptsSink"/>.</summary>
public static class GenerateScriptsSinkExtensions
{
    /// <summary>Writes one trimmed batch to <paramref name="sink"/>, skipping empty batches.</summary>
    public static void WriteBatch(this IGenerateScriptsSink sink, GenerateScriptsUnitHeader unit, string batch)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(batch);

        string trimmed = batch.Trim('\r', '\n');
        if (trimmed.Trim().Length == 0)
            return;

        sink.BeginBatch(unit);
        sink.WriteBatchChunk(trimmed);
        sink.EndBatch();
    }

    /// <summary>Streams an existing <see cref="GenerateScriptsGenerationResult"/> into
    /// <paramref name="sink"/>.</summary>
    public static void WriteResult(
        this IGenerateScriptsSink sink,
        GenerateScriptsGenerationResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(result);

        var planned = result.OutputUnits
            .Where(u => u.Kind != GenerateScriptsUnitKind.DatabaseContext && !u.Failed && u.Batches.Count > 0)
            .Select(u => new GenerateScriptsUnitHeader(u.Kind, u.TypeName, u.SchemaName, u.ObjectName))
            .ToArray();
        sink.BeginPlan(planned);

        foreach (var unit in result.OutputUnits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (unit.Kind == GenerateScriptsUnitKind.DatabaseContext)
            {
                if (unit.Batches.Count > 0)
                    sink.SetDatabaseContext(unit.ObjectName, unit.Batches[0]);
                continue;
            }
            if (unit.Failed || unit.Batches.Count == 0)
                continue;

            var header = new GenerateScriptsUnitHeader(unit.Kind, unit.TypeName, unit.SchemaName, unit.ObjectName);
            foreach (var batch in unit.Batches)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sink.WriteBatch(header, batch);
            }
            sink.CompleteUnit(header);
        }
    }
}

/// <summary>Runs Generate Scripts generation for a selection and option set (DLG-009 §7 rules 4–9).</summary>
public interface IGenerateScriptsGenerator
{
    /// <summary>Scripts <paramref name="selection"/> in dependency order. Cancellation is checked
    /// between objects (DLG-009 §7 rule 9). When Continue scripting on Error is False, the first
    /// failure throws <see cref="GenerateScriptsException"/>; otherwise failed units carry
    /// <see cref="GenerateScriptsUnit.Error"/>.</summary>
    Task<GenerateScriptsGenerationResult> GenerateAsync(
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Scripts <paramref name="selection"/> in dependency order, streaming output directly
    /// to <paramref name="sink"/> without materializing the full script in memory
    /// (DLG-009 §7 rule 7).</summary>
    async Task GenerateToSinkAsync(
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        IGenerateScriptsSink sink,
        IProgress<GenerateScriptsGenerationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var result = await GenerateAsync(selection, options, progress, cancellationToken).ConfigureAwait(false);
        sink.WriteResult(result, cancellationToken);
    }
}

/// <summary>Raised when clipboard or new-query-window Generate Scripts output exceeds the in-memory
/// size limit (DLG-009 §7 rule 7).</summary>
public sealed class GenerateScriptsScriptSizeLimitException : InvalidOperationException
{
    /// <summary>Maximum UTF-8 byte length allowed for clipboard and new-query-window output:
    /// 50 MB † (DLG-009 §7 rule 7).</summary>
    public const long DefaultLimitBytes = 50L * 1024 * 1024;

    public GenerateScriptsScriptSizeLimitException(long limitBytes)
        : base(FormatMessage(limitBytes))
    {
        LimitBytes = limitBytes;
    }

    public GenerateScriptsScriptSizeLimitException()
        : this(DefaultLimitBytes)
    {
    }

    public GenerateScriptsScriptSizeLimitException(string message)
        : base(message)
    {
        LimitBytes = DefaultLimitBytes;
    }

    public GenerateScriptsScriptSizeLimitException(string message, Exception innerException)
        : base(message, innerException)
    {
        LimitBytes = DefaultLimitBytes;
    }

    /// <summary>Configured limit in bytes.</summary>
    public long LimitBytes { get; }

    private static string FormatMessage(long limitBytes)
    {
        double megabytes = limitBytes / (1024.0 * 1024.0);
        string formatted = megabytes == Math.Truncate(megabytes)
            ? ((long)megabytes).ToString(System.Globalization.CultureInfo.CurrentCulture)
            : megabytes.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        return Localizer.CoreText("GenerateScriptsInMemorySizeLimitExceeded", formatted);
    }
}

/// <summary>Raised when an object fails to script and Continue scripting on Error is False
/// (DLG-009 §7 rule 8).</summary>
public sealed class GenerateScriptsException : Exception
{
    public GenerateScriptsException(string objectName, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ObjectName = objectName;
    }

    public GenerateScriptsException()
    {
        ObjectName = string.Empty;
    }

    public GenerateScriptsException(string message)
        : base(message)
    {
        ObjectName = string.Empty;
    }

    public GenerateScriptsException(string message, Exception innerException)
        : base(message, innerException)
    {
        ObjectName = string.Empty;
    }

    /// <summary>Display name of the object that failed.</summary>
    public string ObjectName { get; }
}
