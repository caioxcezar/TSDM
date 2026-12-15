using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>D-37: Generate Scripts "Save as script file" target (DLG-009 §5, §7 rules 8–10, §10).</summary>
public sealed class GenerateScriptsFileTargetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"tsdm-d37-{Guid.NewGuid():N}");

    public GenerateScriptsFileTargetTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static readonly GenerateScriptsGenerationResult Result = new("Shop",
    [
        new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "master", ["USE [master]"]),
        new(GenerateScriptsUnitKind.Database, "Database", null, "Shop", ["CREATE DATABASE [Shop]"]),
        new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "Shop", ["USE [Shop]"]),
        new(GenerateScriptsUnitKind.Container, "Schema", null, "sales", ["CREATE SCHEMA [sales]"]),
        new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["CREATE TABLE [dbo].[Customers] ([Id] int)"]),
        new(GenerateScriptsUnitKind.Object, "StoredProcedure", "dbo", "uspSecret", [], "The text is encrypted."),
        new(GenerateScriptsUnitKind.Object, "View", "sales", "vOrders", ["CREATE VIEW [sales].[vOrders] AS SELECT 1 AS x"]),
        new(GenerateScriptsUnitKind.ForeignKey, "ForeignKey", "dbo", "FK_Orders", ["ALTER TABLE [dbo].[Orders] ADD CONSTRAINT [FK_Orders] FOREIGN KEY ([Id]) REFERENCES [dbo].[Customers] ([Id])"])
    ]);

    private GenerateScriptsOptionsSnapshot Options(
        GenerateScriptsFileMode mode,
        GenerateScriptsFileEncoding encoding = GenerateScriptsFileEncoding.Utf8,
        bool overwrite = true,
        bool append = false,
        string? path = null) =>
        new(
            GenerateScriptsTargetKind.ScriptFile,
            mode,
            path ?? (mode == GenerateScriptsFileMode.SingleFile ? Path.Combine(_dir, "script.sql") : Path.Combine(_dir, "out")),
            overwrite,
            encoding,
            new GenerateScriptsAdvancedOptions { AppendToFile = append },
            GenerateScriptsSourceTargetInfo.Default);

    [Fact]
    public void DLG009_11_OneFilePerObjectNamesFilesSchemaObjectType()
    {
        var files = GenerateScriptsFileTarget.BuildFiles(Result, Options(GenerateScriptsFileMode.OneFilePerObject));

        Assert.Equal(
            ["Shop.Database.sql", "sales.Schema.sql", "dbo.Customers.Table.sql", "sales.vOrders.View.sql", "dbo.FK_Orders.ForeignKey.sql"],
            files.Select(f => Path.GetFileName(f.Path)).ToArray());
        Assert.All(files, f => Assert.Equal(Path.Combine(_dir, "out"), Path.GetDirectoryName(f.Path)));
    }

    [Fact]
    public void DLG009_11_EachPerObjectFileStartsWithItsUseStatement()
    {
        var files = GenerateScriptsFileTarget.BuildFiles(Result, Options(GenerateScriptsFileMode.OneFilePerObject));

        Assert.Equal("USE [master]\nGO\n\nCREATE DATABASE [Shop]\nGO\n", files[0].Text);
        Assert.Equal("USE [Shop]\nGO\n\nCREATE TABLE [dbo].[Customers] ([Id] int)\nGO\n", files[2].Text);
    }

    [Fact]
    public void DLG009_11_DropAndCreatePassesOfOneObjectShareItsFile()
    {
        var result = new GenerateScriptsGenerationResult("Shop",
        [
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["DROP TABLE [dbo].[Customers]"]),
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["CREATE TABLE [dbo].[Customers] ([Id] int)"])
        ]);

        var file = Assert.Single(GenerateScriptsFileTarget.BuildFiles(result, Options(GenerateScriptsFileMode.OneFilePerObject)));

        Assert.Equal("DROP TABLE [dbo].[Customers]\nGO\n\nCREATE TABLE [dbo].[Customers] ([Id] int)\nGO\n", file.Text);
    }

    [Fact]
    public void DLG009_12_FailedObjectsAreLeftOutOfTheFiles()
    {
        var perObject = GenerateScriptsFileTarget.BuildFiles(Result, Options(GenerateScriptsFileMode.OneFilePerObject));
        var single = Assert.Single(GenerateScriptsFileTarget.BuildFiles(Result, Options(GenerateScriptsFileMode.SingleFile)));

        Assert.DoesNotContain(perObject, f => f.Path.Contains("uspSecret", StringComparison.Ordinal));
        Assert.Contains("CREATE VIEW [sales].[vOrders]", single.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("uspSecret", single.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void D37_FileNamesReplaceCharactersThatCannotAppearInAPath()
    {
        var unit = new GenerateScriptsUnit(GenerateScriptsUnitKind.Object, "Table", "a/b", "c\\d:e", ["SELECT 1"]);

        Assert.Equal("a_b.c_d_e.Table.sql", GenerateScriptsFileTarget.GetFileName(unit));
    }

    [Fact]
    public async Task DLG009_11_WriteCreatesOneSqlFilePerObjectInTheDirectory()
    {
        var options = Options(GenerateScriptsFileMode.OneFilePerObject);
        var files = GenerateScriptsFileTarget.BuildFiles(Result, options);

        await GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Shop.Database.sql", "dbo.Customers.Table.sql", "dbo.FK_Orders.ForeignKey.sql", "sales.Schema.sql", "sales.vOrders.View.sql"],
            Directory.GetFiles(options.OutputPath).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(
            "USE [Shop]\r\nGO\r\n\r\nCREATE TABLE [dbo].[Customers] ([Id] int)\r\nGO\r\n",
            await File.ReadAllTextAsync(Path.Combine(options.OutputPath, "dbo.Customers.Table.sql"), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(GenerateScriptsFileEncoding.Utf8, new byte[] { (byte)'U', (byte)'S' })]
    [InlineData(GenerateScriptsFileEncoding.Unicode, new byte[] { 0xFF, 0xFE, (byte)'U', 0 })]
    [InlineData(GenerateScriptsFileEncoding.Ansi, new byte[] { (byte)'U', (byte)'S' })]
    public async Task D37_SingleFileUsesTheChosenEncoding(GenerateScriptsFileEncoding encoding, byte[] prefix)
    {
        var options = Options(GenerateScriptsFileMode.SingleFile, encoding);
        var result = new GenerateScriptsGenerationResult("Shop",
            [new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Café", ["USE x -- é"])]);

        await GenerateScriptsFileTarget.WriteAsync(
            GenerateScriptsFileTarget.BuildFiles(result, options), options, cancellationToken: TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(options.OutputPath, TestContext.Current.CancellationToken);
        Assert.Equal(prefix, bytes[..prefix.Length]);
        var decoded = TextFileCodec.Decode(bytes);
        Assert.Equal("USE x -- é\r\nGO\r\n", decoded.Text);
        Assert.Equal(options.GetTextFileEncoding(), decoded.Format.Encoding);
    }

    [Theory]
    [InlineData(GenerateScriptsFileMode.SingleFile)]
    [InlineData(GenerateScriptsFileMode.OneFilePerObject)]
    public async Task D38_FileLineEndingsPreserveLineBreaksInValues(GenerateScriptsFileMode mode)
    {
        const string insert = "INSERT dbo.Customers VALUES (N'O''Brien\r\nGO\nnext line')";
        var options = Options(mode);
        var result = new GenerateScriptsGenerationResult("Shop",
            [new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["SET NOCOUNT ON\r\n" + insert])]);
        var files = GenerateScriptsFileTarget.BuildFiles(result, options);
        var file = Assert.Single(files);
        Assert.Equal("SET NOCOUNT ON\n" + insert + "\nGO\n", file.Text);

        await GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: TestContext.Current.CancellationToken);

        string written = await File.ReadAllTextAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal("SET NOCOUNT ON\r\n" + insert + "\r\nGO\r\n", written);
        Assert.Single(BatchSplitter.Split(written));
    }

    [Fact]
    public async Task D37_ExistingFileWithOverwriteOffIsReportedAndKept()
    {
        var options = Options(GenerateScriptsFileMode.SingleFile, overwrite: false);
        await File.WriteAllTextAsync(options.OutputPath, "keep", TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<GenerateScriptsFileExistsException>(() =>
            GenerateScriptsFileTarget.WriteAsync(GenerateScriptsFileTarget.BuildFiles(Result, options), options,
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(options.OutputPath, exception.Path);
        Assert.Contains(options.OutputPath, exception.Message, StringComparison.Ordinal);
        Assert.Equal("keep", await File.ReadAllTextAsync(options.OutputPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task D37_ExistingFileWithOverwriteOnIsReplaced()
    {
        var options = Options(GenerateScriptsFileMode.SingleFile);
        await File.WriteAllTextAsync(options.OutputPath, new string('x', 10_000), TestContext.Current.CancellationToken);

        await GenerateScriptsFileTarget.WriteAsync(GenerateScriptsFileTarget.BuildFiles(Result, options), options,
            cancellationToken: TestContext.Current.CancellationToken);

        string text = await File.ReadAllTextAsync(options.OutputPath, TestContext.Current.CancellationToken);
        Assert.StartsWith("USE [master]\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("xxx", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D37_AppendToFileAddsAfterExistingTextWithoutASecondByteOrderMark()
    {
        var options = Options(GenerateScriptsFileMode.SingleFile, GenerateScriptsFileEncoding.Unicode, overwrite: false, append: true);
        var result = new GenerateScriptsGenerationResult("Shop",
            [new(GenerateScriptsUnitKind.Object, "Table", "dbo", "T", ["SELECT 1"])]);
        var files = GenerateScriptsFileTarget.BuildFiles(result, options);

        await GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: TestContext.Current.CancellationToken);
        await GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: TestContext.Current.CancellationToken);

        byte[] bytes = await File.ReadAllBytesAsync(options.OutputPath, TestContext.Current.CancellationToken);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        Assert.Equal("SELECT 1\r\nGO\r\nSELECT 1\r\nGO\r\n", Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
    }

    [Fact]
    public async Task D37_CancellationIsCheckedBeforeEachFile()
    {
        var options = Options(GenerateScriptsFileMode.OneFilePerObject);
        var files = GenerateScriptsFileTarget.BuildFiles(Result, options);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            GenerateScriptsFileTarget.WriteAsync(files, options, cancellationToken: cancellation.Token));

        Assert.True(Directory.Exists(options.OutputPath));
        Assert.Empty(Directory.GetFiles(options.OutputPath));
    }
}
