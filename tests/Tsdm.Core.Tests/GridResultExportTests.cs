using System.Collections;
using System.Globalization;
using System.Text;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class GridResultExportTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    [Fact]
    public void RS002_10_CsvQuotesSeparatorsQuotesAndRetainedLineBreaks()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["A;B \"quoted\"\r\nsecond", null]);
        store.Append(["tab\tvalue", ""]);
        GridResultExport.Save(target, store, ["First;name", "Other"],
            new(GridResultFileType.Csv, true, GridResultEncoding.Utf8), CultureInfo.GetCultureInfo("pt-BR"),
            quoteCsv: true, retainLineBreaks: true, TestContext.Current.CancellationToken);

        Assert.Equal("\"First;name\";Other\r\n\"A;B \"\"quoted\"\"\r\nsecond\";NULL\r\ntab\tvalue;\r\n",
            File.ReadAllText(target, Encoding.UTF8));
    }

    [Fact]
    public void RS002_10_QuoteAndRetainSettingsApplyIndependently()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a,\"b\"\r\nc\td", "z"]);
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.TextInfo.ListSeparator = "::";

        GridResultExport.Save(target, store, ["Name", "Other"],
            new(GridResultFileType.AllFiles, false, GridResultEncoding.Utf8), culture,
            quoteCsv: false, retainLineBreaks: false, TestContext.Current.CancellationToken);
        Assert.Equal("a,\"b\"  c d,z\r\n", File.ReadAllText(target, Encoding.UTF8));
    }

    [Theory]
    [InlineData(GridResultEncoding.Utf8, 65001, false)]
    [InlineData(GridResultEncoding.Utf8Bom, 65001, true)]
    [InlineData(GridResultEncoding.Unicode, 1200, true)]
    [InlineData(GridResultEncoding.Ansi, 1252, false)]
    public void RS002_TextUsesTabsLfAndTheSelectedEncoding(GridResultEncoding encoding, int codePage, bool bom)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["Ação", "b"]);
        var expectedEncoding = new TextFileEncoding(codePage, bom).CreateEncoding();
        GridResultExport.Save(target, store, ["One", "Two"], new(GridResultFileType.Text, true, encoding),
            CultureInfo.GetCultureInfo("pt-BR"), quoteCsv: true, retainLineBreaks: false, TestContext.Current.CancellationToken);

        Assert.Equal(expectedEncoding.GetPreamble().Concat(expectedEncoding.GetBytes("One\tTwo\nAção\tb\n")),
            File.ReadAllBytes(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RS002_CancelDuringWriteDiscardsStagedFileAndPreservesDestination(bool overwrite)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a", "b"]);
        if (overwrite)
            File.WriteAllText(target, "previous contents");

        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => GridResultExport.Save(target, store, new CancelOnReadHeaders(cancel),
            new(GridResultFileType.Csv, true, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            quoteCsv: true, retainLineBreaks: false, cancel.Token));

        Assert.Empty(_directory.GetFiles(".tsdm-*.tmp"));
        if (overwrite)
            Assert.Equal("previous contents", File.ReadAllText(target));
        else
            Assert.False(File.Exists(target));
    }

    private (ResultRowStore Rows, string Target) CreateExport() =>
        (ResultRowStore.Create([_directory.FullName], 2, ResultRowStore.DefaultCacheBytes),
            Path.Combine(_directory.FullName, "Results.csv"));

    public void Dispose() => _directory.Delete(recursive: true);

    private sealed class CancelOnReadHeaders(CancellationTokenSource cancellation) : IReadOnlyList<string>
    {
        public int Count => 2;

        public string this[int index]
        {
            get
            {
                cancellation.Cancel();
                return "Header";
            }
        }

        public IEnumerator<string> GetEnumerator() => throw new NotSupportedException();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
