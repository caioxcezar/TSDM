using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>Issue #575: Streamed Generate Scripts sinks and 50 MB in-memory cap (DLG-009 §7 rule 7).</summary>
public sealed class GenerateScriptsStreamingSinkTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tsdm-575-{Guid.NewGuid():N}");

    public GenerateScriptsStreamingSinkTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private GenerateScriptsOptionsSnapshot FileOptions(
        GenerateScriptsFileMode mode,
        GenerateScriptsFileEncoding encoding = GenerateScriptsFileEncoding.Utf8,
        bool overwrite = true,
        bool append = false,
        bool continueOnError = false,
        string? path = null) =>
        new(
            GenerateScriptsTargetKind.ScriptFile,
            mode,
            path ?? (mode == GenerateScriptsFileMode.SingleFile ? Path.Combine(_dir, "script.sql") : Path.Combine(_dir, "out")),
            overwrite,
            encoding,
            new GenerateScriptsAdvancedOptions
            {
                AppendToFile = append,
                ContinueScriptingOnError = continueOnError
            },
            GenerateScriptsSourceTargetInfo.Default);

    [Fact]
    public void DLG009_7_InMemorySinkAllowsExact50MbBoundaryAndRefusesOneByteOver()
    {
        const long limit = GenerateScriptsScriptSizeLimitException.DefaultLimitBytes;
        Assert.Equal(50L * 1024 * 1024, limit);

        var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "BigTable");
        const int batchPayloadBytes = 65_536;
        string chunk = new('A', batchPayloadBytes);

        // Stream chunks up to exact 50 MB (accounting for "\nGO\n" = 4 bytes on the single batch).
        using (var atLimit = new GenerateScriptsInMemorySink(limit))
        {
            atLimit.BeginPlan([header]);
            atLimit.BeginBatch(header);
            long targetBodyBytes = limit - 4; // "\nGO\n"
            long written = 0;
            while (written + batchPayloadBytes <= targetBodyBytes)
            {
                atLimit.WriteBatchChunk(chunk);
                written += batchPayloadBytes;
            }
            if (written < targetBodyBytes)
                atLimit.WriteBatchChunk(new string('B', (int)(targetBodyBytes - written)));
            atLimit.EndBatch();
            atLimit.CompleteUnit(header);

            Assert.Equal(limit, atLimit.ByteCount);
            Assert.Equal(limit, Encoding.UTF8.GetByteCount(atLimit.GetText()));
        }

        // One single byte over 50 MB is refused with the localized message directing to a file target.
        using (var overLimit = new GenerateScriptsInMemorySink(limit))
        {
            overLimit.BeginPlan([header]);
            overLimit.BeginBatch(header);
            long targetBodyBytes = limit - 4 + 1;
            long written = 0;
            while (written + batchPayloadBytes <= targetBodyBytes)
            {
                overLimit.WriteBatchChunk(chunk);
                written += batchPayloadBytes;
            }
            if (written < targetBodyBytes)
                overLimit.WriteBatchChunk(new string('B', (int)(targetBodyBytes - written)));

            var ex = Assert.Throws<GenerateScriptsScriptSizeLimitException>(() => overLimit.EndBatch());
            Assert.Equal(limit, ex.LimitBytes);
            Assert.Contains("50", ex.Message, StringComparison.Ordinal);
            Assert.Contains("Save as script file", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DLG009_7_InMemorySinkCountsUtf8BytesForMultiByteCharacters()
    {
        var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "Unicode");
        // "SELECT N'東'" = 10 ASCII bytes + 3 UTF-8 bytes for '東' + 1 ASCII byte = 14 bytes; + "\nGO\n" (4) = 18 bytes.
        const string sql = "SELECT N'東'";
        long exactBytes = Encoding.UTF8.GetByteCount(sql) + 4;

        using var exactSink = new GenerateScriptsInMemorySink(exactBytes);
        exactSink.WriteBatch(header, sql);
        Assert.Equal(exactBytes, exactSink.ByteCount);
        Assert.Equal(sql + "\nGO\n", exactSink.GetText());

        using var tooSmallSink = new GenerateScriptsInMemorySink(exactBytes - 1);
        Assert.Throws<GenerateScriptsScriptSizeLimitException>(() => tooSmallSink.WriteBatch(header, sql));
    }

    [Theory]
    [InlineData(GenerateScriptsFileEncoding.Utf8, new byte[] { (byte)'U', (byte)'S' })]
    [InlineData(GenerateScriptsFileEncoding.Unicode, new byte[] { 0xFF, 0xFE, (byte)'U', 0 })]
    [InlineData(GenerateScriptsFileEncoding.Ansi, new byte[] { (byte)'U', (byte)'S' })]
    public async Task DLG009_7_FileSinkStreamsSingleFileWithChosenEncodingAndPreservesLiteralLineBreaks(
        GenerateScriptsFileEncoding encoding,
        byte[] prefix)
    {
        var options = FileOptions(GenerateScriptsFileMode.SingleFile, encoding);
        var table = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers");
        const string batchPart1 = "SET NOCOUNT ON\r";
        const string batchPart2 = "\nINSERT dbo.Customers VALUES (N'O''Brien\r";
        const string batchPart3 = "\nGO\nnext -- é')";

        using (var sink = new GenerateScriptsFileSink(options))
        {
            sink.BeginPlan([table]);
            sink.SetDatabaseContext("Shop", "USE [Shop]");
            sink.BeginBatch(table);
            sink.WriteBatchChunk(batchPart1);
            sink.WriteBatchChunk(batchPart2);
            sink.WriteBatchChunk(batchPart3);
            sink.EndBatch();
            sink.CompleteUnit(table);
            await sink.CompleteAsync(TestContext.Current.CancellationToken);
        }

        byte[] bytes = await File.ReadAllBytesAsync(options.OutputPath, TestContext.Current.CancellationToken);
        Assert.Equal(prefix, bytes[..prefix.Length]);
        var decoded = TextFileCodec.Decode(bytes);
        Assert.Equal(options.GetTextFileEncoding(), decoded.Format.Encoding);
        Assert.Equal(
            "USE [Shop]\r\nGO\r\n\r\nSET NOCOUNT ON\r\nINSERT dbo.Customers VALUES (N'O''Brien\r\nGO\nnext -- é')\r\nGO\r\n",
            decoded.Text);
    }

    [Fact]
    public async Task DLG009_7_FileSinkPerObjectPrependsUseAndSharesFileAcrossDropAndCreate()
    {
        var options = FileOptions(GenerateScriptsFileMode.OneFilePerObject);
        var table = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers");
        var view = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "View", "sales", "vCustomers");

        using (var sink = new GenerateScriptsFileSink(options))
        {
            sink.BeginPlan([view, table, table, view]);
            sink.SetDatabaseContext("Shop", "USE [Shop]");

            sink.WriteBatch(view, "DROP VIEW [sales].[vCustomers]");
            sink.CompleteUnit(view);
            sink.WriteBatch(table, "DROP TABLE [dbo].[Customers]");
            sink.CompleteUnit(table);
            sink.WriteBatch(table, "CREATE TABLE [dbo].[Customers] ([Id] int)");
            sink.CompleteUnit(table);
            sink.WriteBatch(view, "CREATE VIEW [sales].[vCustomers] AS SELECT 1 AS x");
            sink.CompleteUnit(view);

            await sink.CompleteAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(
            ["dbo.Customers.Table.sql", "sales.vCustomers.View.sql"],
            Directory.GetFiles(options.OutputPath).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(
            "USE [Shop]\r\nGO\r\n\r\nDROP TABLE [dbo].[Customers]\r\nGO\r\n\r\nCREATE TABLE [dbo].[Customers] ([Id] int)\r\nGO\r\n",
            await File.ReadAllTextAsync(Path.Combine(options.OutputPath, "dbo.Customers.Table.sql"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DLG009_7_FileSinkAppendToFileDoesNotRepeatByteOrderMark()
    {
        var options = FileOptions(GenerateScriptsFileMode.SingleFile, GenerateScriptsFileEncoding.Unicode, overwrite: false, append: true);
        var table = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "T");

        for (int run = 0; run < 2; run++)
        {
            using var sink = new GenerateScriptsFileSink(options);
            sink.BeginPlan([table]);
            sink.WriteBatch(table, "SELECT 1");
            sink.CompleteUnit(table);
            await sink.CompleteAsync(TestContext.Current.CancellationToken);
        }

        byte[] bytes = await File.ReadAllBytesAsync(options.OutputPath, TestContext.Current.CancellationToken);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        Assert.Equal("SELECT 1\r\nGO\r\nSELECT 1\r\nGO\r\n", Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
    }

    [Fact]
    public async Task DLG009_7_FileSinkAbortDeletesStagedFilesAndLeavesExistingUntouched()
    {
        var options = FileOptions(GenerateScriptsFileMode.SingleFile, overwrite: true, continueOnError: false);
        await File.WriteAllTextAsync(options.OutputPath, "original", TestContext.Current.CancellationToken);
        var table = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "T");

        using (var sink = new GenerateScriptsFileSink(options))
        {
            sink.BeginPlan([table]);
            sink.WriteBatch(table, "CREATE TABLE [dbo].[T] ([Id] int)");
            sink.CompleteUnit(table);
            sink.Abort();
        }

        Assert.Equal("original", await File.ReadAllTextAsync(options.OutputPath, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task DLG009_7_FileSinkCommitPartialPreservesCompletedFilesOnCancel()
    {
        var options = FileOptions(GenerateScriptsFileMode.OneFilePerObject, continueOnError: false);
        var first = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "First");
        var second = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "Second");

        using (var sink = new GenerateScriptsFileSink(options))
        {
            sink.BeginPlan([first, second]);
            sink.SetDatabaseContext("Shop", "USE [Shop]");
            sink.WriteBatch(first, "CREATE TABLE [dbo].[First] ([Id] int)");
            sink.CompleteUnit(first);
            await sink.CommitPartialAsync();
        }

        Assert.Equal(
            ["dbo.First.Table.sql"],
            Directory.GetFiles(options.OutputPath).Select(p => Path.GetFileName(p)!).ToArray());
    }

    [Theory]
    [InlineData(GenerateScriptsFileMode.SingleFile)]
    [InlineData(GenerateScriptsFileMode.OneFilePerObject)]
    public async Task DLG009_7_FileSinkRefusesExistingFileUpFrontWhenOverwriteAndAppendAreOff(GenerateScriptsFileMode mode)
    {
        var options = FileOptions(mode, overwrite: false, append: false);
        var table = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers");
        string existingPath = mode == GenerateScriptsFileMode.SingleFile
            ? options.OutputPath
            : Path.Combine(options.OutputPath, "dbo.Customers.Table.sql");
        Directory.CreateDirectory(Path.GetDirectoryName(existingPath)!);
        await File.WriteAllTextAsync(existingPath, "keep", TestContext.Current.CancellationToken);

        using var sink = new GenerateScriptsFileSink(options);
        var ex = Assert.Throws<GenerateScriptsFileExistsException>(() => sink.BeginPlan([table]));
        Assert.Equal(existingPath, ex.Path);
        Assert.Equal("keep", await File.ReadAllTextAsync(existingPath, TestContext.Current.CancellationToken));
    }
}
