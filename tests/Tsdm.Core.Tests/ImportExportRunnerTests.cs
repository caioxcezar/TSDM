using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ImportExportRunnerTests
{
    [Fact]
    public void P2010_7_AssessColumn_StringToIntIsWarning_IncompatibleIsError_SafeIsSuccess()
    {
        var (strToInt, strReason) = ImportExportTypeMappingReview.AssessColumn("varchar(50)", "int");
        Assert.Equal(ImportExportConversionSeverity.Warning, strToInt);
        Assert.Equal(ImportExportConversionReason.StringToTyped, strReason);

        var (narrowStr, truncReason) = ImportExportTypeMappingReview.AssessColumn("varchar(100)", "varchar(20)");
        Assert.Equal(ImportExportConversionSeverity.Warning, narrowStr);
        Assert.Equal(ImportExportConversionReason.PossibleTruncation, truncReason);

        var (narrowInt, narrowReason) = ImportExportTypeMappingReview.AssessColumn("bigint", "int");
        Assert.Equal(ImportExportConversionSeverity.Warning, narrowInt);
        Assert.Equal(ImportExportConversionReason.NarrowingNumeric, narrowReason);

        var (incompat, incompatReason) = ImportExportTypeMappingReview.AssessColumn("uniqueidentifier", "int");
        Assert.Equal(ImportExportConversionSeverity.Error, incompat);
        Assert.Equal(ImportExportConversionReason.IncompatibleTypes, incompatReason);

        var (safeInt, _) = ImportExportTypeMappingReview.AssessColumn("int", "bigint");
        Assert.Equal(ImportExportConversionSeverity.Success, safeInt);

        var (safeStr, _) = ImportExportTypeMappingReview.AssessColumn("varchar(20)", "nvarchar(50)");
        Assert.Equal(ImportExportConversionSeverity.Success, safeStr);
    }

    [Fact]
    public void P2010_7_ValueConverter_HandlesValidInvalidAndTruncation()
    {
        var intCol = new ImportExportColumnConversion(0, "Age", "varchar(50)", "Age", "int", false,
            ImportExportConversionSeverity.Warning, ImportExportConversionReason.StringToTyped);

        var ok = ImportExportValueConverter.Convert("42", intCol, CultureInfo.InvariantCulture, fromFlatFile: true);
        Assert.True(ok.Succeeded);
        Assert.Equal(42, ok.Value);

        var bad = ImportExportValueConverter.Convert("abc", intCol, CultureInfo.InvariantCulture, fromFlatFile: true);
        Assert.False(bad.Succeeded);
        Assert.False(bad.IsTruncation);
        Assert.Contains("int", bad.Error, StringComparison.Ordinal);

        var nullBad = ImportExportValueConverter.Convert("", intCol, CultureInfo.InvariantCulture, fromFlatFile: true);
        Assert.False(nullBad.Succeeded);

        var strCol = new ImportExportColumnConversion(1, "Name", "varchar(50)", "Name", "varchar(5)", true,
            ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation);
        var trunc = ImportExportValueConverter.Convert("Alexander", strCol, CultureInfo.InvariantCulture, fromFlatFile: true);
        Assert.False(trunc.Succeeded);
        Assert.True(trunc.IsTruncation);
        Assert.Equal("Alexa", trunc.TruncatedValue);
    }

    [Fact]
    public async Task P2010_3_ExportTableToFlatFile_WritesHeaderAndDelimitedRows()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-export-");
        var outPath = Path.Combine(dir.FullName, "out.csv");
        try
        {
            var sourceColumns = new[]
            {
                new ImportExportColumn("Id", "int", false),
                new ImportExportColumn("Name", "nvarchar(50)", false),
                new ImportExportColumn("Skip", "nvarchar(50)", true)
            };
            var sourceCatalog = new StubCatalog(sourceColumns,
            [
                [1, "Ada", "x"],
                [2, "Grace", "y"]
            ]);
            var mappings = ImportExportColumnMappings
                .CreateForFlatFile("[Sales].[Customer]", sourceColumns, outPath)
                .WithDestination(2, null); // Ignore Skip
            var review = ImportExportTypeMappingReview.Assess([mappings]);
            Assert.False(review.NeedsReview);

            var source = ImportExportSource.FromTable(new("Sales", "Customer"));
            var plan = new ImportExportRunPlan(
                ImportExportProvider.SqlServer,
                ImportExportProvider.FlatFile,
                sourceCatalog,
                DestinationCatalog: null,
                FlatFileSource: null,
                FlatFileDestination: new FlatFileDestinationOptions(outPath, "en-US", Unicode: false, 65001,
                    FlatFileLayout.Delimited, TextQualifier: "", ColumnNamesInFirstRow: true),
                FlatFileDestinationSettings: new FlatFileDestinationSettings(source, FlatFileDelimiter.Lf,
                    FlatFileDelimiter.Semicolon, mappings),
                Items: [new ImportExportTransferItem(source, mappings, review.Tables[0])]);

            var updates = new List<ImportExportStepProgress>();
            var result = await ImportExportRunner.RunAsync(plan, new SyncProgress(updates), TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded);
            Assert.False(result.Cancelled);
            Assert.Equal(2, result.TotalRowsTransferred);
            Assert.Equal("Id;Name\n1;Ada\n2;Grace\n", await File.ReadAllTextAsync(outPath, TestContext.Current.CancellationToken));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2010_5_ImportCsvIntoNewTable_CreatesTableAndLoadsAllRows()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-import-");
        var csvPath = Path.Combine(dir.FullName, "people.csv");
        await File.WriteAllTextAsync(csvPath, "Id,Name\n1,Ada\n2,Grace\n", TestContext.Current.CancellationToken);
        try
        {
            var flatOptions = new FlatFileSourceOptions(csvPath, RowDelimiter: FlatFileDelimiter.Lf,
                HeaderRowDelimiter: FlatFileDelimiter.Lf, ColumnDelimiter: FlatFileDelimiter.Comma,
                ColumnNamesInFirstRow: true);
            var cols = FlatFileSourceReader.DescribeColumns(flatOptions, TestContext.Current.CancellationToken);
            var mappings = ImportExportColumnMappings.Create(csvPath, cols, new("dbo", "People"), null)
                .WithType(0, "int");
            var review = ImportExportTypeMappingReview.Assess([mappings]);
            Assert.True(review.NeedsReview);

            var destCatalog = new StubCatalog([], []);
            var plan = new ImportExportRunPlan(
                ImportExportProvider.FlatFile,
                ImportExportProvider.SqlServer,
                SourceCatalog: null,
                DestinationCatalog: destCatalog,
                FlatFileSource: flatOptions,
                FlatFileDestination: null,
                FlatFileDestinationSettings: null,
                Items: [new ImportExportTransferItem(null, mappings, review.Tables[0])]);

            var result = await ImportExportRunner.RunAsync(plan, progress: null, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded);
            Assert.Equal(2, result.TotalRowsTransferred);
            var session = Assert.Single(destCatalog.Sessions);
            Assert.True(session.Committed);
            Assert.False(session.RolledBack);
            Assert.Contains("CREATE TABLE [dbo].[People]", Assert.Single(session.ExecutedSql), StringComparison.Ordinal);
            var batch = Assert.Single(session.WrittenBatches);
            Assert.Equal(2, batch.Rows.Count);
            Assert.Equal(1, batch.Rows[0][0]);
            Assert.Equal("Ada", batch.Rows[0][1]);
            Assert.Equal(2, batch.Rows[1][0]);
            Assert.Equal("Grace", batch.Rows[1][1]);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2010_7_StringToIntInvalidValue_OnErrorFailRollsBack_OnErrorIgnoreSkips()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-err-");
        var csvPath = Path.Combine(dir.FullName, "bad.csv");
        await File.WriteAllTextAsync(csvPath, "Id,Name\n1,Ada\noops,Bad\n3,Grace\n", TestContext.Current.CancellationToken);
        try
        {
            var flatOptions = new FlatFileSourceOptions(csvPath, RowDelimiter: FlatFileDelimiter.Lf,
                HeaderRowDelimiter: FlatFileDelimiter.Lf, ColumnDelimiter: FlatFileDelimiter.Comma,
                ColumnNamesInFirstRow: true);
            var cols = FlatFileSourceReader.DescribeColumns(flatOptions, TestContext.Current.CancellationToken);
            var mappings = ImportExportColumnMappings.Create(csvPath, cols, new("dbo", "People"), null)
                .WithType(0, "int");
            var review = ImportExportTypeMappingReview.Assess([mappings]);

            // On Error = Fail stops at row 2 and rolls back.
            var failCatalog = new StubCatalog([], []);
            var failPlan = new ImportExportRunPlan(
                ImportExportProvider.FlatFile, ImportExportProvider.SqlServer,
                null, failCatalog, flatOptions, null, null,
                [new ImportExportTransferItem(null, mappings, review.Tables[0])],
                GlobalOnError: ImportExportErrorAction.Fail);
            var failResult = await ImportExportRunner.RunAsync(failPlan, null, TestContext.Current.CancellationToken);

            Assert.False(failResult.Succeeded);
            Assert.False(failResult.Cancelled);
            var failSession = Assert.Single(failCatalog.Sessions);
            Assert.True(failSession.RolledBack);
            Assert.False(failSession.Committed);
            var errorStep = Assert.Single(failResult.Steps, step => step.Status == ImportExportStepStatus.Error);
            Assert.Contains("Row 2", errorStep.Message, StringComparison.Ordinal);

            // On Error = Ignore skips row 2 and loads rows 1 and 3.
            var ignoreCatalog = new StubCatalog([], []);
            var ignorePlan = failPlan with
            {
                DestinationCatalog = ignoreCatalog,
                GlobalOnError = ImportExportErrorAction.Ignore
            };
            var ignoreResult = await ImportExportRunner.RunAsync(ignorePlan, null, TestContext.Current.CancellationToken);

            Assert.True(ignoreResult.Succeeded);
            Assert.Equal(2, ignoreResult.TotalRowsTransferred);
            Assert.Equal(1, ignoreResult.TotalRowsSkipped);
            var ignoreSession = Assert.Single(ignoreCatalog.Sessions);
            Assert.True(ignoreSession.Committed);
            Assert.Equal(2, Assert.Single(ignoreSession.WrittenBatches).Rows.Count);
            Assert.Contains(ignoreResult.Steps, s => s.Message.Contains("1 rows skipped", StringComparison.Ordinal));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2010_8_StopInterruptsRun_DeletesPartialFileAndRollsBackSql()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-stop-");
        var outPath = Path.Combine(dir.FullName, "partial.csv");
        try
        {
            using var cts = new CancellationTokenSource();
            var cols = new[] { new ImportExportColumn("Id", "int", false) };
            var sourceCatalog = new StubCatalog(cols, [[1], [2], [3]], onRow: rowIndex =>
            {
                if (rowIndex == 1)
                    cts.Cancel();
            });
            var mappings = ImportExportColumnMappings.CreateForFlatFile("[dbo].[T]", cols, outPath);
            var review = ImportExportTypeMappingReview.Assess([mappings]);
            var source = ImportExportSource.FromTable(new("dbo", "T"));
            var plan = new ImportExportRunPlan(
                ImportExportProvider.SqlServer, ImportExportProvider.FlatFile,
                sourceCatalog, null, null,
                new FlatFileDestinationOptions(outPath, "en-US", false, 65001, FlatFileLayout.Delimited, "", true),
                new FlatFileDestinationSettings(source, FlatFileDelimiter.Lf, FlatFileDelimiter.Comma, mappings),
                [new ImportExportTransferItem(source, mappings, review.Tables[0])]);

            var result = await ImportExportRunner.RunAsync(plan, null, cts.Token);
            Assert.False(result.Succeeded);
            Assert.True(result.Cancelled);
            Assert.False(File.Exists(outPath));
            Assert.Contains(result.Steps, s => s.Status == ImportExportStepStatus.Stopped);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2010_8_OpenDestinationFailureAndCancellation_ReportStepAndReturnResult()
    {
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-open-fail-");
        var csvPath = Path.Combine(dir.FullName, "people.csv");
        await File.WriteAllTextAsync(csvPath, "Id,Name\n1,Ada\n", TestContext.Current.CancellationToken);
        try
        {
            var flatOptions = new FlatFileSourceOptions(csvPath, RowDelimiter: FlatFileDelimiter.Lf,
                HeaderRowDelimiter: FlatFileDelimiter.Lf, ColumnDelimiter: FlatFileDelimiter.Comma,
                ColumnNamesInFirstRow: true);
            var cols = FlatFileSourceReader.DescribeColumns(flatOptions, TestContext.Current.CancellationToken);
            var mappings = ImportExportColumnMappings.Create(csvPath, cols, new("dbo", "People"), null);
            var review = ImportExportTypeMappingReview.Assess([mappings]);

            var failingCatalog = new StubCatalog([], [],
                onOpenDestination: _ => Task.FromException<IImportExportDestinationSession>(
                    new InvalidOperationException("Login failed for user 'sa'.")));
            var failPlan = new ImportExportRunPlan(
                ImportExportProvider.FlatFile, ImportExportProvider.SqlServer,
                null, failingCatalog, flatOptions, null, null,
                [new ImportExportTransferItem(null, mappings, review.Tables[0])]);

            var failResult = await ImportExportRunner.RunAsync(failPlan, null, TestContext.Current.CancellationToken);
            Assert.False(failResult.Succeeded);
            Assert.False(failResult.Cancelled);
            Assert.Contains(failResult.Steps, s => s.Action == "Validating" && s.Status == ImportExportStepStatus.Success);
            var errorStep = Assert.Single(failResult.Steps, s => s.Status == ImportExportStepStatus.Error);
            Assert.Equal("Connecting to destination", errorStep.Action);
            Assert.Contains("Login failed for user 'sa'.", errorStep.Message, StringComparison.Ordinal);
            Assert.Single(errorStep.Errors);

            using var cts = new CancellationTokenSource();
            var cancelledCatalog = new StubCatalog([], [],
                onOpenDestination: token =>
                {
                    cts.Cancel();
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("Unreachable");
                });
            var cancelPlan = failPlan with { DestinationCatalog = cancelledCatalog };

            var cancelResult = await ImportExportRunner.RunAsync(cancelPlan, null, cts.Token);
            Assert.False(cancelResult.Succeeded);
            Assert.True(cancelResult.Cancelled);
            Assert.Contains(cancelResult.Steps, s => s.Action == "Validating" && s.Status == ImportExportStepStatus.Success);
            var stoppedStep = Assert.Single(cancelResult.Steps, s => s.Status == ImportExportStepStatus.Stopped);
            Assert.Equal("Connecting to destination", stoppedStep.Action);
            Assert.Equal("Stopped by user.", stoppedStep.Message);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    private sealed class SyncProgress(List<ImportExportStepProgress> list) : IProgress<ImportExportStepProgress>
    {
        public void Report(ImportExportStepProgress value) => list.Add(value);
    }

    private sealed class StubCatalog(
        IReadOnlyList<ImportExportColumn> columns,
        IReadOnlyList<object?[]> rows,
        Action<int>? onRow = null,
        Func<CancellationToken, Task<IImportExportDestinationSession>>? onOpenDestination = null) : IImportExportCatalog
    {
        public List<StubSession> Sessions { get; } = [];

        public Task<IReadOnlyList<ImportExportTable>> ListTablesAndViewsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImportExportTable>>([]);

        public Task<ImportExportParseResult> ParseQueryAsync(string query, CancellationToken cancellationToken) =>
            Task.FromResult(new ImportExportParseResult(columns));

        public Task<IReadOnlyList<ImportExportColumn>> DescribeAsync(ImportExportSource source, CancellationToken cancellationToken) =>
            Task.FromResult(columns);

        public Task<long> ReadAsync(ImportExportSource source, int? maxRows,
            Action<IReadOnlyList<ImportExportColumn>> onColumns, Action<object?[]> onRowCallback,
            CancellationToken cancellationToken)
        {
            onColumns(columns);
            long count = 0;
            for (var i = 0; i < rows.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                onRow?.Invoke(i);
                onRowCallback(rows[i]);
                count++;
                if (maxRows is not null && count >= maxRows)
                    break;
            }
            return Task.FromResult(count);
        }

        public Task<IImportExportDestinationSession> OpenDestinationAsync(CancellationToken cancellationToken)
        {
            if (onOpenDestination is not null)
                return onOpenDestination(cancellationToken);
            var session = new StubSession();
            Sessions.Add(session);
            return Task.FromResult<IImportExportDestinationSession>(session);
        }
    }

    private sealed class StubSession : IImportExportDestinationSession
    {
        public List<string> ExecutedSql { get; } = [];
        public List<(ImportExportTable Destination, IReadOnlyList<ImportExportColumnMapping> Columns, IReadOnlyList<object?[]> Rows, bool IdentityInsert)> WrittenBatches { get; } = [];
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }

        public Task ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken)
        {
            ExecutedSql.Add(sql);
            return Task.CompletedTask;
        }

        public Task WriteBatchAsync(ImportExportTable destination, IReadOnlyList<ImportExportColumnMapping> columns,
            IReadOnlyList<object?[]> rows, bool enableIdentityInsert, CancellationToken cancellationToken)
        {
            WrittenBatches.Add((destination, columns.ToArray(), rows.ToArray(), enableIdentityInsert));
            return Task.CompletedTask;
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            RolledBack = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
