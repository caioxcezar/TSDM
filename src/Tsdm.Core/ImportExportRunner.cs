using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Status of one step on Performing Operation (P2-010 §4, §7 rules 6–8).</summary>
public enum ImportExportStepStatus
{
    InProgress,
    Success,
    Warning,
    Error,
    Stopped
}

/// <summary>One live progress update for Performing Operation: Action, Status, Message and optional error details.</summary>
public sealed record ImportExportStepProgress(
    int Percent,
    string ActionId,
    string Action,
    ImportExportStepStatus Status,
    string Message,
    IReadOnlyList<OperationError>? Errors = null);

/// <summary>Final record of one step for the Performing Operation report.</summary>
public sealed record ImportExportStepReport(
    string Action,
    ImportExportStepStatus Status,
    string Message,
    IReadOnlyList<OperationError> Errors);

/// <summary>Outcome of one Import and Export Wizard run.</summary>
public sealed record ImportExportRunResult(
    bool Succeeded,
    bool Cancelled,
    long TotalRowsTransferred,
    long TotalRowsSkipped,
    IReadOnlyList<ImportExportStepReport> Steps);

/// <summary>One source-to-destination transfer inside an <see cref="ImportExportRunPlan"/>.</summary>
public sealed record ImportExportTransferItem(
    ImportExportSource? SqlSource,
    ImportExportColumnMappings Mappings,
    ImportExportTableConversion Conversion);

/// <summary>Complete, validated execution plan passed to <see cref="ImportExportRunner"/>.</summary>
public sealed record ImportExportRunPlan(
    ImportExportProvider SourceProvider,
    ImportExportProvider DestinationProvider,
    IImportExportCatalog? SourceCatalog,
    IImportExportCatalog? DestinationCatalog,
    FlatFileSourceOptions? FlatFileSource,
    FlatFileDestinationOptions? FlatFileDestination,
    FlatFileDestinationSettings? FlatFileDestinationSettings,
    IReadOnlyList<ImportExportTransferItem> Items,
    ImportExportErrorAction GlobalOnError = ImportExportErrorAction.Fail,
    ImportExportErrorAction GlobalOnTruncation = ImportExportErrorAction.Fail);

/// <summary>Executes an Import and Export Wizard transfer (P2-010 §7 rules 5–8, §9):
/// streaming reader -> converter -> bulk-copy writer (one transaction) or flat-file writer.</summary>
public static class ImportExportRunner
{
    private const int BatchSize = 5_000;

    private delegate void ReportStep(int percent, string actionId, string action, ImportExportStepStatus status,
        string message, IReadOnlyList<OperationError>? errors = null);

    private delegate ImportExportRunResult BuildRunResult(bool succeeded, bool cancelled);

    public static async Task<ImportExportRunResult> RunAsync(
        ImportExportRunPlan plan,
        IProgress<ImportExportStepProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var steps = new List<ImportExportStepReport>();
        var stepOrder = new List<string>();
        var stepMap = new Dictionary<string, ImportExportStepReport>(StringComparer.Ordinal);
        long totalTransferred = 0;
        long totalSkipped = 0;

        void Report(int percent, string actionId, string action, ImportExportStepStatus status, string message,
            IReadOnlyList<OperationError>? errors = null)
        {
            if (!stepMap.ContainsKey(actionId))
                stepOrder.Add(actionId);
            var errorList = errors ?? [];
            stepMap[actionId] = new ImportExportStepReport(action, status, message, errorList);
            progress?.Report(new ImportExportStepProgress(percent, actionId, action, status, message, errorList));
        }

        ImportExportRunResult BuildResult(bool succeeded, bool cancelled)
        {
            steps.Clear();
            foreach (var id in stepOrder)
                steps.Add(stepMap[id]);
            return new ImportExportRunResult(succeeded, cancelled, totalTransferred, totalSkipped, steps);
        }

        // Step 1: Validating
        const string validateId = "validate";
        Report(0, validateId, "Validating", ImportExportStepStatus.InProgress, "Validating transfer configuration...");
        if (plan.Items.Count == 0)
        {
            Report(100, validateId, "Validating", ImportExportStepStatus.Error, "No source tables or queries selected.",
                [new OperationError("No source tables or queries selected.")]);
            return BuildResult(succeeded: false, cancelled: false);
        }
        foreach (var item in plan.Items)
        {
            if (item.Mappings.Validate() is { } problem)
            {
                var msg = $"Invalid column mapping for {item.Mappings.DestinationDisplayName}: {problem.Kind}.";
                Report(100, validateId, "Validating", ImportExportStepStatus.Error, msg, [new OperationError(msg)]);
                return BuildResult(succeeded: false, cancelled: false);
            }
        }
        Report(5, validateId, "Validating", ImportExportStepStatus.Success, "Validation succeeded.");

        var review = new ImportExportTypeMappingReview(
            plan.Items.Select(item => item.Conversion).ToArray(),
            plan.GlobalOnError,
            plan.GlobalOnTruncation);

        if (plan.DestinationProvider == ImportExportProvider.FlatFile)
        {
            return await RunToFlatFileAsync(plan, review, Report,
                (transferred, skipped) => { totalTransferred += transferred; totalSkipped += skipped; },
                BuildResult, cancellationToken).ConfigureAwait(false);
        }

        return await RunToSqlServerAsync(plan, review, Report,
            (transferred, skipped) => { totalTransferred += transferred; totalSkipped += skipped; },
            BuildResult, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<ImportExportRunResult> RunToFlatFileAsync(
        ImportExportRunPlan plan,
        ImportExportTypeMappingReview review,
        ReportStep report,
        Action<long, long> addTotals,
        BuildRunResult buildResult,
        CancellationToken cancellationToken)
    {
        var item = plan.Items[0];
        var copyId = "copy-0";
        var copyAction = plan.FlatFileDestination is { } destInfo
            ? $"Copying to {destInfo.Path}"
            : "Copying to flat file";
        report(10, copyId, copyAction, ImportExportStepStatus.InProgress, "Starting export...");

        long transferred = 0;
        long skipped = 0;
        var fileCreated = false;
        string? outputPath = null;

        try
        {
            var dest = plan.FlatFileDestination ?? throw new InvalidOperationException("Flat file destination options missing.");
            var settings = plan.FlatFileDestinationSettings ?? throw new InvalidOperationException("Flat file destination settings missing.");
            var sourceCatalog = plan.SourceCatalog ?? throw new InvalidOperationException("Source catalog missing.");
            var sqlSource = item.SqlSource ?? throw new InvalidOperationException("SQL source missing.");
            outputPath = dest.Path;

            var encoding = FlatFileSourceReader.ResolveEncoding(dest.Unicode, dest.CodePage);
            var culture = ResolveCulture(dest.Locale);
            var rowDelimiter = FlatFileDelimiters.Value(settings.RowDelimiter);
            var colDelimiter = FlatFileDelimiters.Value(settings.ColumnDelimiter);
            var qualifier = dest.TextQualifier ?? string.Empty;
            var copied = item.Mappings.Copied;
            var fixedWidths = dest.Format == FlatFileLayout.Delimited
                ? null
                : ComputeFixedWidths(copied);

            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = new FileStream(dest.Path, FileMode.Create, FileAccess.Write, FileShare.None);
            fileCreated = true;
            await using var writer = new StreamWriter(stream, encoding);

            if (dest.ColumnNamesInFirstRow)
            {
                var headers = copied.Select(column => column.Destination!).ToArray();
                await writer.WriteAsync(FormatFlatFileLine(headers, dest.Format, colDelimiter, qualifier, fixedWidths))
                    .ConfigureAwait(false);
                await writer.WriteAsync(rowDelimiter).ConfigureAwait(false);
            }

            long rowNumber = 0;
            var pendingLines = new List<string>(256);

            await sourceCatalog.ReadAsync(sqlSource, maxRows: null,
                onColumns: _ => { },
                onRow: sourceRow =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    rowNumber++;
                    var projected = item.Mappings.Project(sourceRow);
                    var formatted = new string[projected.Length];
                    for (var i = 0; i < projected.Length; i++)
                    {
                        var colConv = item.Conversion.Columns[i];
                        var raw = projected[i];
                        if (raw is null or DBNull)
                        {
                            formatted[i] = string.Empty;
                        }
                        else if (raw is byte[] bytes)
                        {
                            formatted[i] = "0x" + Convert.ToHexString(bytes);
                        }
                        else if (raw is IFormattable formattable)
                        {
                            formatted[i] = formattable.ToString(null, culture);
                        }
                        else
                        {
                            formatted[i] = raw.ToString() ?? string.Empty;
                        }

                        if (!colConv.Convert && raw is not null and not DBNull and not string)
                        {
                            if (review.EffectiveOnError(colConv) == ImportExportErrorAction.Fail)
                                throw new RowConversionException(rowNumber, colConv.DestinationColumn,
                                    $"Conversion disabled for column '{colConv.DestinationColumn}'.");
                            skipped++;
                            return;
                        }
                    }

                    pendingLines.Add(FormatFlatFileLine(formatted, dest.Format, colDelimiter, qualifier, fixedWidths) + rowDelimiter);
                    transferred++;
                    if (pendingLines.Count >= 256)
                    {
                        foreach (var line in pendingLines)
                            writer.Write(line);
                        pendingLines.Clear();
                        if (transferred % 1000 == 0)
                            report(50, copyId, copyAction, ImportExportStepStatus.InProgress,
                                FormattableString.Invariant($"{transferred} rows transferred..."));
                    }
                }, cancellationToken).ConfigureAwait(false);

            foreach (var line in pendingLines)
                await writer.WriteAsync(line).ConfigureAwait(false);
            pendingLines.Clear();
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

            addTotals(transferred, skipped);
            report(100, copyId, copyAction, ImportExportStepStatus.Success, FormatRowCountMessage(transferred, skipped));
            return buildResult(succeeded: true, cancelled: false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteFile(fileCreated ? outputPath : null);
            var stopMessage = fileCreated
                ? "Stopped by user. Partial output file deleted."
                : "Stopped by user.";
            report(100, copyId, copyAction, ImportExportStepStatus.Stopped, stopMessage, null);
            return buildResult(succeeded: false, cancelled: true);
        }
        catch (RowConversionException error)
        {
            TryDeleteFile(fileCreated ? outputPath : null);
            var msg = FormattableString.Invariant($"Row {error.RowNumber}, column '{error.ColumnName}': {error.Message}");
            report(100, copyId, copyAction, ImportExportStepStatus.Error, msg, [new OperationError(msg)]);
            return buildResult(succeeded: false, cancelled: false);
        }
        catch (Exception error)
        {
            TryDeleteFile(fileCreated ? outputPath : null);
            report(100, copyId, copyAction, ImportExportStepStatus.Error, error.Message, [new OperationError(error.Message)]);
            return buildResult(succeeded: false, cancelled: false);
        }
    }

    private static async Task<ImportExportRunResult> RunToSqlServerAsync(
        ImportExportRunPlan plan,
        ImportExportTypeMappingReview review,
        ReportStep report,
        Action<long, long> addTotals,
        BuildRunResult buildResult,
        CancellationToken cancellationToken)
    {
        IImportExportDestinationSession? session = null;
        string activeId = "connect";
        string activeAction = "Connecting to destination";

        try
        {
            var destCatalog = plan.DestinationCatalog ?? throw new InvalidOperationException("Destination catalog missing.");
            var culture = plan.SourceProvider == ImportExportProvider.FlatFile && plan.FlatFileSource is { } flatSource
                ? ResolveCulture(flatSource.Locale)
                : CultureInfo.InvariantCulture;
            var fromFlatFile = plan.SourceProvider == ImportExportProvider.FlatFile;

            report(8, activeId, activeAction, ImportExportStepStatus.InProgress, "Opening destination connection...");
            cancellationToken.ThrowIfCancellationRequested();
            session = await destCatalog.OpenDestinationAsync(cancellationToken).ConfigureAwait(false);
            report(10, activeId, activeAction, ImportExportStepStatus.Success, "Connected to destination.");
            var totalItems = plan.Items.Count;

            // Preparation phase: CREATE TABLE or DELETE FROM inside the single transaction (P2-010 §7 rule 5, §9).
            for (var index = 0; index < totalItems; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = plan.Items[index];
                var mappings = item.Mappings;
                if (mappings.Action == ImportExportTableAction.Create && mappings.CreateTableSql is { } createSql)
                {
                    activeId = FormattableString.Invariant($"prep-{index}");
                    activeAction = $"Create table {mappings.Destination.DisplayName}";
                    report(10, activeId, activeAction, ImportExportStepStatus.InProgress, "Creating destination table...");
                    await session.ExecuteNonQueryAsync(createSql, cancellationToken).ConfigureAwait(false);
                    report(15, activeId, activeAction, ImportExportStepStatus.Success, "Table created.");
                }
                else if (mappings.Action == ImportExportTableAction.DeleteRows)
                {
                    activeId = FormattableString.Invariant($"prep-{index}");
                    activeAction = $"Delete rows in {mappings.Destination.DisplayName}";
                    report(10, activeId, activeAction, ImportExportStepStatus.InProgress, "Deleting existing rows...");
                    await session.ExecuteNonQueryAsync($"DELETE FROM {mappings.Destination.DisplayName};", cancellationToken)
                        .ConfigureAwait(false);
                    report(15, activeId, activeAction, ImportExportStepStatus.Success, "Existing rows deleted.");
                }
            }

            // Copy phase
            for (var index = 0; index < totalItems; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = plan.Items[index];
                var mappings = item.Mappings;
                var copied = mappings.Copied;
                var colConversions = item.Conversion.Columns;
                activeId = FormattableString.Invariant($"copy-{index}");
                activeAction = $"Copying to {mappings.Destination.DisplayName}";
                var basePercent = 15 + (int)(75.0 * index / totalItems);
                var endPercent = 15 + (int)(75.0 * (index + 1) / totalItems);
                report(basePercent, activeId, activeAction, ImportExportStepStatus.InProgress, "Starting transfer...");

                long rowNumber = 0;
                long transferred = 0;
                long skipped = 0;
                var batch = new List<object?[]>(Math.Min(BatchSize, 1024));

                bool TryConvertRow(IReadOnlyList<object?> sourceRow, out object?[] convertedRow)
                {
                    rowNumber++;
                    var projected = mappings.Project(sourceRow);
                    convertedRow = new object?[projected.Length];
                    for (var c = 0; c < projected.Length; c++)
                    {
                        var colConv = colConversions[c];
                        var result = ImportExportValueConverter.Convert(projected[c], colConv, culture, fromFlatFile);
                        if (result.Succeeded)
                        {
                            convertedRow[c] = result.Value;
                            continue;
                        }

                        if (result.IsTruncation)
                        {
                            if (review.EffectiveOnTruncation(colConv) == ImportExportErrorAction.Ignore)
                            {
                                convertedRow[c] = result.TruncatedValue;
                                continue;
                            }
                            throw new RowConversionException(rowNumber, colConv.DestinationColumn, result.Error!);
                        }

                        if (review.EffectiveOnError(colConv) == ImportExportErrorAction.Ignore)
                        {
                            skipped++;
                            return false;
                        }
                        throw new RowConversionException(rowNumber, colConv.DestinationColumn, result.Error!);
                    }
                    return true;
                }

                if (fromFlatFile)
                {
                    var flatOptions = plan.FlatFileSource ?? throw new InvalidOperationException("Flat file source options missing.");
                    foreach (var sourceRow in FlatFileSourceReader.StreamRows(flatOptions, cancellationToken: cancellationToken))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (TryConvertRow(sourceRow, out var converted))
                        {
                            batch.Add(converted);
                            if (batch.Count >= BatchSize)
                            {
                                await session.WriteBatchAsync(mappings.Destination, copied, batch,
                                    mappings.EnableIdentityInsert, cancellationToken).ConfigureAwait(false);
                                transferred += batch.Count;
                                batch.Clear();
                                report((basePercent + endPercent) / 2, activeId, activeAction,
                                    ImportExportStepStatus.InProgress,
                                    FormattableString.Invariant($"{transferred} rows transferred..."));
                            }
                        }
                    }
                }
                else
                {
                    var sourceCatalog = plan.SourceCatalog ?? throw new InvalidOperationException("Source catalog missing.");
                    var sqlSource = item.SqlSource ?? throw new InvalidOperationException("SQL source missing.");
                    // Buffer batches asynchronously while reading from the source stream.
                    var pendingBatches = new List<List<object?[]>>();
                    await sourceCatalog.ReadAsync(sqlSource, maxRows: null,
                        onColumns: _ => { },
                        onRow: sourceRow =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (TryConvertRow(sourceRow, out var converted))
                            {
                                batch.Add(converted);
                                if (batch.Count >= BatchSize)
                                {
                                    pendingBatches.Add(batch);
                                    batch = new List<object?[]>(Math.Min(BatchSize, 1024));
                                }
                            }
                        }, cancellationToken).ConfigureAwait(false);

                    foreach (var readyBatch in pendingBatches)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await session.WriteBatchAsync(mappings.Destination, copied, readyBatch,
                            mappings.EnableIdentityInsert, cancellationToken).ConfigureAwait(false);
                        transferred += readyBatch.Count;
                        report((basePercent + endPercent) / 2, activeId, activeAction,
                            ImportExportStepStatus.InProgress,
                            FormattableString.Invariant($"{transferred} rows transferred..."));
                    }
                }

                if (batch.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await session.WriteBatchAsync(mappings.Destination, copied, batch,
                        mappings.EnableIdentityInsert, cancellationToken).ConfigureAwait(false);
                    transferred += batch.Count;
                    batch.Clear();
                }

                addTotals(transferred, skipped);
                report(endPercent, activeId, activeAction, ImportExportStepStatus.Success,
                    FormatRowCountMessage(transferred, skipped));
            }

            // Commit transaction
            activeId = "commit";
            activeAction = "Committing transaction";
            report(95, activeId, activeAction, ImportExportStepStatus.InProgress, "Committing changes...");
            await session.CommitAsync(cancellationToken).ConfigureAwait(false);
            report(100, activeId, activeAction, ImportExportStepStatus.Success, "Transaction committed.");
            return buildResult(succeeded: true, cancelled: false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            if (session is not null)
                await SafeRollbackAsync(session).ConfigureAwait(false);
            var stopMessage = session is not null
                ? "Stopped by user. Changes rolled back."
                : "Stopped by user.";
            report(100, activeId, activeAction, ImportExportStepStatus.Stopped, stopMessage, null);
            return buildResult(succeeded: false, cancelled: true);
        }
        catch (RowConversionException error)
        {
            if (session is not null)
                await SafeRollbackAsync(session).ConfigureAwait(false);
            var msg = FormattableString.Invariant($"Row {error.RowNumber}, column '{error.ColumnName}': {error.Message}");
            report(100, activeId, activeAction, ImportExportStepStatus.Error, msg, [new OperationError(msg)]);
            return buildResult(succeeded: false, cancelled: false);
        }
        catch (Exception error)
        {
            if (session is not null)
                await SafeRollbackAsync(session).ConfigureAwait(false);
            report(100, activeId, activeAction, ImportExportStepStatus.Error, error.Message, [new OperationError(error.Message)]);
            return buildResult(succeeded: false, cancelled: false);
        }
        finally
        {
            if (session is not null)
                await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static async Task SafeRollbackAsync(IImportExportDestinationSession session)
    {
        try { await session.RollbackAsync(CancellationToken.None).ConfigureAwait(false); }
        catch { /* Best-effort rollback on failure or Stop; DisposeAsync cleans up the connection. */ }
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static CultureInfo ResolveCulture(string locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
            return CultureInfo.InvariantCulture;
        try { return CultureInfo.GetCultureInfo(locale); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    private static string FormatRowCountMessage(long transferred, long skipped) => skipped > 0
        ? FormattableString.Invariant($"{transferred} rows transferred ({skipped} rows skipped due to errors).")
        : FormattableString.Invariant($"{transferred} rows transferred.");

    private static int[] ComputeFixedWidths(IReadOnlyList<ImportExportColumnMapping> columns)
    {
        var widths = new int[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            var headerLen = columns[i].Destination?.Length ?? 0;
            var typeWidth = 20;
            if (TableDesignerDataTypeCatalog.TryParse(columns[i].SourceType, out var spec))
            {
                if (spec.Length is { } len and > 0)
                    typeWidth = Math.Min(len, 255);
                else if (spec.BaseType is "int" or "smallint" or "tinyint")
                    typeWidth = 12;
                else if (spec.BaseType == "bigint")
                    typeWidth = 20;
                else if (spec.BaseType == "bit")
                    typeWidth = 5;
                else if (spec.BaseType == "uniqueidentifier")
                    typeWidth = 36;
                else if (spec.BaseType is "date")
                    typeWidth = 10;
                else if (spec.BaseType is "datetime" or "datetime2" or "datetimeoffset")
                    typeWidth = 30;
            }
            widths[i] = Math.Max(headerLen, typeWidth);
        }
        return widths;
    }

    private static string FormatFlatFileLine(IReadOnlyList<string> values, FlatFileLayout format,
        string colDelimiter, string qualifier, int[]? fixedWidths)
    {
        var builder = new StringBuilder();
        if (format == FlatFileLayout.Delimited)
        {
            for (var i = 0; i < values.Count; i++)
            {
                if (i > 0)
                    builder.Append(colDelimiter);
                var val = values[i];
                if (!string.IsNullOrEmpty(qualifier))
                {
                    builder.Append(qualifier)
                        .Append(val.Replace(qualifier, qualifier + qualifier, StringComparison.Ordinal))
                        .Append(qualifier);
                }
                else
                {
                    builder.Append(val);
                }
            }
            return builder.ToString();
        }

        for (var i = 0; i < values.Count; i++)
        {
            var val = values[i];
            var width = fixedWidths![i];
            if (format == FlatFileLayout.RaggedRight && i == values.Count - 1)
                builder.Append(val);
            else if (val.Length >= width)
                builder.Append(val, 0, width);
            else
                builder.Append(val).Append(' ', width - val.Length);
        }
        return builder.ToString();
    }

    private sealed class RowConversionException(long rowNumber, string columnName, string message) : Exception(message)
    {
        public long RowNumber { get; } = rowNumber;
        public string ColumnName { get; } = columnName;
    }
}
