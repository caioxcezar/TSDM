using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class FlatFileSourceTests
{
    [Fact]
    public void P2010_2_DelimiterCatalogHasDocumentedEightItemsAndLinuxDefaults()
    {
        Assert.Equal(
            [
                FlatFileDelimiter.CrLf,
                FlatFileDelimiter.Cr,
                FlatFileDelimiter.Lf,
                FlatFileDelimiter.Semicolon,
                FlatFileDelimiter.Colon,
                FlatFileDelimiter.Comma,
                FlatFileDelimiter.Tab,
                FlatFileDelimiter.VerticalBar
            ],
            FlatFileDelimiters.All);

        Assert.Equal(["\r\n", "\r", "\n", ";", ":", ",", "\t", "|"],
            FlatFileDelimiters.All.Select(FlatFileDelimiters.Value));
        Assert.Equal(FlatFileDelimiter.Lf, FlatFileDelimiters.DefaultDestinationRow);
        Assert.Equal(FlatFileDelimiter.Comma, FlatFileDelimiters.DefaultDestinationColumn);
    }

    [Fact]
    public void P2010_4_DetectColumnsAndPreviewRespectHeaderSkipColumnNamesQualifierAndDataSkip()
    {
        using var dir = new TempDir();
        var path = dir.Write("customers.csv",
            "# Exported report\nId;Name;Note\n1;\"Ada; \"\"Lovelace\"\"\";First\n2;Grace;Second\n3;Alan;Third\n");

        var options = new FlatFileSourceOptions(
            Path: path,
            TextQualifier: "\"",
            HeaderRowDelimiter: FlatFileDelimiter.Lf,
            HeaderRowsToSkip: 1,
            ColumnNamesInFirstRow: true,
            RowDelimiter: FlatFileDelimiter.Lf,
            ColumnDelimiter: FlatFileDelimiter.Semicolon,
            DataRowsToSkip: 1);

        var token = TestContext.Current.CancellationToken;
        var columns = FlatFileSourceReader.DetectColumns(options, token);
        Assert.Equal(["Id", "Name", "Note"], columns.Select(c => c.Name));
        Assert.All(columns, c => Assert.Equal("varchar(50)", c.ResolvedSqlType));

        var fullPreview = FlatFileSourceReader.ReadPreview(options, applyDataRowsToSkip: false, cancellationToken: token);
        Assert.Equal(3, fullPreview.Rows.Count);
        Assert.Equal(["1", "Ada; \"Lovelace\"", "First"], fullPreview.Rows[0]);

        var skippedPreview = FlatFileSourceReader.ReadPreview(options, applyDataRowsToSkip: true, cancellationToken: token);
        Assert.Equal(2, skippedPreview.Rows.Count);
        Assert.Equal(["2", "Grace", "Second"], skippedPreview.Rows[0]);

        var noHeader = options with { ColumnNamesInFirstRow = false, DataRowsToSkip = 0 };
        var noHeaderCols = FlatFileSourceReader.DetectColumns(noHeader, token);
        Assert.Equal(["Column 0", "Column 1", "Column 2"], noHeaderCols.Select(c => c.Name));
        Assert.Equal(4, FlatFileSourceReader.ReadPreview(noHeader, applyDataRowsToSkip: false, cancellationToken: token).Rows.Count);
    }

    [Fact]
    public void P2010_4_FixedWidthAndRaggedRightPreviewRespectColumnWidths()
    {
        using var dir = new TempDir();
        var fixedPath = dir.Write("fixed.txt", "001Ada   10\n002Grace 20\n");
        var fixedColumns = new[]
        {
            new FlatFileSourceColumn("Id", ColumnType: FlatFileColumnKind.FixedWidth, InputColumnWidth: 3),
            new FlatFileSourceColumn("Name", ColumnType: FlatFileColumnKind.FixedWidth, InputColumnWidth: 6),
            new FlatFileSourceColumn("Score", ColumnType: FlatFileColumnKind.FixedWidth, InputColumnWidth: 2)
        };
        var token = TestContext.Current.CancellationToken;
        var fixedPreview = FlatFileSourceReader.ReadPreview(new FlatFileSourceOptions(
            Path: fixedPath,
            Format: FlatFileLayout.FixedWidth,
            ColumnNamesInFirstRow: false,
            RowDelimiter: FlatFileDelimiter.Lf,
            Columns: fixedColumns), cancellationToken: token);

        Assert.Equal(2, fixedPreview.Rows.Count);
        Assert.Equal(["001", "Ada", "10"], fixedPreview.Rows[0]);
        Assert.Equal(["002", "Grace", "20"], fixedPreview.Rows[1]);

        var raggedPath = dir.Write("ragged.txt", "001Ada Lovelace\n002Grace Hopper\n");
        var raggedColumns = new[]
        {
            new FlatFileSourceColumn("Id", ColumnType: FlatFileColumnKind.FixedWidth, InputColumnWidth: 3),
            new FlatFileSourceColumn("FullName", ColumnDelimiter: FlatFileDelimiter.Lf, ColumnType: FlatFileColumnKind.Delimited)
        };
        var raggedPreview = FlatFileSourceReader.ReadPreview(new FlatFileSourceOptions(
            Path: raggedPath,
            Format: FlatFileLayout.RaggedRight,
            ColumnNamesInFirstRow: false,
            RowDelimiter: FlatFileDelimiter.Lf,
            Columns: raggedColumns), cancellationToken: token);

        Assert.Equal(["001", "Ada Lovelace"], raggedPreview.Rows[0]);
        Assert.Equal(["002", "Grace Hopper"], raggedPreview.Rows[1]);
    }

    [Fact]
    public void P2010_4_EncodingsHandleUtf8UnicodeAndWindows1252()
    {
        using var dir = new TempDir();
        var win1252Path = Path.Combine(dir.Path, "win1252.csv");
        // "Price\n€10\n" in Windows-1252 (0x80 = Euro sign).
        File.WriteAllBytes(win1252Path, [.. "Price\n"u8, 0x80, .. "10\n"u8]);
        var token = TestContext.Current.CancellationToken;
        var win1252Preview = FlatFileSourceReader.ReadPreview(new FlatFileSourceOptions(
            Path: win1252Path, Unicode: false, CodePage: 1252, RowDelimiter: FlatFileDelimiter.Lf), cancellationToken: token);
        Assert.Equal("€10", win1252Preview.Rows[0][0]);

        var unicodePath = Path.Combine(dir.Path, "utf16.csv");
        File.WriteAllText(unicodePath, "City\nSão Paulo\n", Encoding.Unicode);
        var unicodePreview = FlatFileSourceReader.ReadPreview(new FlatFileSourceOptions(
            Path: unicodePath, Unicode: true, RowDelimiter: FlatFileDelimiter.Lf), cancellationToken: token);
        Assert.Equal("São Paulo", unicodePreview.Rows[0][0]);
    }

    [Fact]
    public void P2010_4_DetectLineDelimiterDetectsCrLfLfAndCr()
    {
        using var dir = new TempDir();
        Assert.Equal(FlatFileDelimiter.CrLf, FlatFileSourceReader.DetectLineDelimiter(dir.Write("crlf.csv", "a,b\r\n1,2\r\n")));
        Assert.Equal(FlatFileDelimiter.Lf, FlatFileSourceReader.DetectLineDelimiter(dir.Write("lf.csv", "a,b\n1,2\n")));
        Assert.Equal(FlatFileDelimiter.Cr, FlatFileSourceReader.DetectLineDelimiter(dir.Write("cr.csv", "a,b\r1,2\r")));
    }

    [Fact]
    public void P2010_7_3_ColumnsDefaultToVarchar50AndSuggestTypesProposesTypesAndWidths()
    {
        using var dir = new TempDir();
        var longText = new string('x', 80);
        var path = dir.Write("typed.csv",
            $"Id,Amount,Created,Notes\n1,12.50,2026-01-15,{longText}\n42,99.95,2026-02-20,short\n");
        var options = new FlatFileSourceOptions(Path: path, RowDelimiter: FlatFileDelimiter.Lf);

        var token = TestContext.Current.CancellationToken;
        var initial = FlatFileSourceReader.DetectColumns(options, token);
        Assert.All(initial, column => Assert.Equal("varchar(50)", column.ResolvedSqlType));

        var suggested = FlatFileSourceReader.SuggestTypes(options, cancellationToken: token);
        Assert.Equal("tinyint", suggested[0].ResolvedSqlType);
        Assert.Equal("decimal(4, 2)", suggested[1].ResolvedSqlType);
        Assert.Equal(4, suggested[1].DataPrecision);
        Assert.Equal(2, suggested[1].DataScale);
        Assert.Equal("date", suggested[2].ResolvedSqlType);
        Assert.Equal("varchar(100)", suggested[3].ResolvedSqlType);
        Assert.Equal(100, suggested[3].OutputColumnWidth);

        // When Unicode is checked on a UTF-16 file, string types become nvarchar.
        var unicodePath = Path.Combine(dir.Path, "typed-utf16.csv");
        File.WriteAllText(unicodePath, $"Id,Notes\n1,{longText}\n2,short\n", Encoding.Unicode);
        var unicodeSuggested = FlatFileSourceReader.SuggestTypes(
            new FlatFileSourceOptions(Path: unicodePath, Unicode: true, RowDelimiter: FlatFileDelimiter.Lf),
            cancellationToken: token);
        Assert.Equal("nvarchar(100)", unicodeSuggested[1].ResolvedSqlType);
    }

    [Fact]
    public void P2010_4_FlatFileColumnMappingsAllowRenameAndIgnore()
    {
        var mappings = ImportExportColumnMappings.CreateForFlatFile(
            "[Sales].[Customer]",
            [new("CustomerID", "int", false), new("Name", "nvarchar(50)", true)],
            "/tmp/out.csv");

        Assert.True(mappings.IsFlatFileDestination);
        Assert.Equal("/tmp/out.csv", mappings.DestinationDisplayName);
        Assert.Empty(mappings.AvailableActions);
        Assert.Null(mappings.CreateTableSql);

        var renamed = mappings.WithDestination(0, "Id").WithDestination(1, null);
        Assert.Null(renamed.Validate());
        Assert.Single(renamed.Copied);
        Assert.Equal("Id", renamed.Copied[0].Destination);
        Assert.Equal([42], renamed.Project([42, "Ada"]));

        var allIgnored = renamed.WithDestination(0, null);
        Assert.Equal(ImportExportMappingProblemKind.NothingMapped, allIgnored.Validate()?.Kind);
    }

    private sealed class TempDir : IDisposable
    {
        private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("tsdm-p51-");

        public string Path => _dir.FullName;

        public string Write(string name, string content)
        {
            var path = System.IO.Path.Combine(_dir.FullName, name);
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return path;
        }

        public void Dispose() => _dir.Delete(recursive: true);
    }
}
