using System.Buffers.Binary;
using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class GridResultExportTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    [Theory]
    [InlineData(true, true, "_x000D_\n\t")]
    [InlineData(false, false, "   ")]
    public void R15_WorkbookHasOneSheetWithTypedCellsAndOptionalBoldHeaders(
        bool headers, bool retainLineBreaks, string breaks)
    {
        string[] types = ["int", "money", "float", "decimal", "bit", "date", "datetime2", "time",
            "datetimeoffset", "nvarchar", "nvarchar", "nvarchar"];
        using var rows = ResultRowStore.Create([_directory.FullName], types.Length, 0);
        rows.Append(["42", "12,34", "1,5E+02", "9999999999999999.01", "1", "1900-01-01", "1900-03-01 12:00:00.000",
            "06:00:00.0000", "2026-11-16 01:02:03 +01:00", "=A1", $" a\r\n\t_x0001_\u0001\uFFFE😀 ", null]);
        rows.Append(["1", "-0,01", "0", "0.0000123456789012345", "0", "1899-12-31", "2026-01-01 00:00:00.0000001",
            "00:00:00.0000001", null, "001", "NULL", ""]);
        var target = Path.Combine(_directory.FullName, "Results.xlsx");

        GridResultExport.Save(target, rows, types, new(GridResultFileType.Excel, headers, GridResultEncoding.Ansi),
            CultureInfo.GetCultureInfo("pt-BR"), false, retainLineBreaks, TestContext.Current.CancellationToken, types);

        using var archive = ZipFile.OpenRead(target);
        XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Single(ReadPart("xl/workbook.xml").Descendants(spreadsheet + "sheet"));
        var exported = ReadPart("xl/worksheets/sheet1.xml").Descendants(spreadsheet + "row").ToArray();
        Assert.Equal(headers ? 3 : 2, exported.Length);
        if (headers)
        {
            var styles = ReadPart("xl/styles.xml");
            var formats = styles.Element(spreadsheet + "cellXfs")!.Elements().ToArray();
            var fonts = styles.Element(spreadsheet + "fonts")!.Elements().ToArray();
            var headerCells = exported[0].Elements().ToArray();
            Assert.Equal(types, headerCells.Select(cell => cell.Value));
            Assert.All(headerCells, cell =>
            {
                var format = formats[(int)cell.Attribute("s")!];
                Assert.NotNull(fonts[(int)format.Attribute("fontId")!].Element(spreadsheet + "b"));
            });
        }

        var first = exported[^2].Elements().ToArray();
        Assert.Equal(["n", "n", "n", "inlineStr", "b", "n", "n", "n", "inlineStr", "inlineStr", "inlineStr", null],
            first.Select(cell => (string?)cell.Attribute("t")));
        Assert.Equal(["42", "12.34", "150", "9999999999999999.01", "1", "1", "61.5", "0.25",
            "2026-11-16 01:02:03 +01:00", "=A1", $" a{breaks}_x005F_x0001__x0001__xFFFE_😀 ", ""],
            first.Select(cell => cell.Value));
        Assert.Equal(["2", "3", "4"], first[5..8].Select(cell => (string?)cell.Attribute("s")));
        Assert.Empty(exported.SelectMany(row => row.Descendants(spreadsheet + "f")));

        var second = exported[^1].Elements().ToArray();
        Assert.Equal("n", (string?)second[3].Attribute("t"));
        Assert.Equal("0", second[4].Value);
        Assert.All(second[5..8], cell => Assert.Equal("inlineStr", (string?)cell.Attribute("t")));
        Assert.Equal("001", second[9].Value);
        Assert.Equal("NULL", second[10].Value);
        Assert.Null(second[8].Attribute("t"));
        Assert.Equal("inlineStr", (string?)second[11].Attribute("t"));

        XElement ReadPart(string name)
        {
            using var part = archive.GetEntry(name)!.Open();
            return XElement.Load(part, LoadOptions.PreserveWhitespace);
        }
    }

    [Theory]
    [InlineData("_x0041_x000D_")]
    [InlineData("_x0041\r")]
    [InlineData("_x0041_x000D\u0001")]
    public void R15_WorkbookRoundTripsLiteralEscapeSequences(string text)
    {
        using var rows = ResultRowStore.Create([_directory.FullName], 1, 0);
        rows.Append([text]);
        var target = Path.Combine(_directory.FullName, "Results.xlsx");

        GridResultExport.Save(target, rows, [text], new(GridResultFileType.Excel, true, GridResultEncoding.Utf8),
            CultureInfo.InvariantCulture, false, true, TestContext.Current.CancellationToken, ["nvarchar"]);

        using var archive = ZipFile.OpenRead(target);
        using var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var strings = XElement.Load(sheet, LoadOptions.PreserveWhitespace).Descendants(spreadsheet + "t");
        // Decode serialized ST_Xstring tokens once, from left to right.
        Assert.Equal([text, text], strings.Select(cell => Regex.Replace(cell.Value, @"_x([0-9A-Fa-f]{4})_",
            match => ((char)int.Parse(match.Groups[1].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString())));
    }

    [Theory]
    [InlineData(1_048_576, 1, true)]
    [InlineData(1, 16_385, false)]
    public void R15_OversizeWorksheetFailsBeforeWriting(int rowCount, int columnCount, bool headers)
    {
        using var stream = new MemoryStream();
        var columns = Enumerable.Repeat("Header", columnCount).ToArray();

        Assert.Throws<IOException>(() => GridResultWorkbook.Write(stream, rowCount, columns, null, [],
            headers, CultureInfo.InvariantCulture, value => value));
        Assert.Equal(0, stream.Length);
    }

    [Theory]
    [InlineData(32768, 'a')]
    [InlineData(254, '\n')]
    public void R15_OversizeCellLeavesExistingFileIntact(int length, char character)
    {
        var (store, target) = CreateExport();
        using var rows = store;
        File.WriteAllText(target, "existing workbook");
        rows.Append(["fits", new string(character, length)]);

        Assert.Throws<IOException>(() => GridResultExport.Save(target, rows, ["A", "B"],
            new(GridResultFileType.Excel, false, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, true, TestContext.Current.CancellationToken));
        Assert.Equal("existing workbook", File.ReadAllText(target));
        Assert.Empty(_directory.GetFiles(".tsdm-*.tmp"));
    }

    [Fact]
    public void R08_JsonPreservesNullAndAvoidsCollisionsWithExistingSuffixes()
    {
        using var store = ResultRowStore.Create([_directory.FullName], 4, ResultRowStore.DefaultCacheBytes);
        var target = Path.Combine(_directory.FullName, "Results.json");
        store.Append(["a\r\nb\tc", null, "NULL", "\""]);
        GridResultExport.Save(target, store, ["id", "id", "id_2", "id"],
            new(GridResultFileType.Json, false, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, false, TestContext.Current.CancellationToken);

        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(target));
        var row = document.RootElement[0];
        Assert.Equal("a  b c", row.GetProperty("id").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, row.GetProperty("id_3").ValueKind);
        Assert.Equal("NULL", row.GetProperty("id_2").GetString());
        Assert.Equal("\"", row.GetProperty("id_4").GetString());
    }

    [Fact]
    public void R08_XmlRoundTripsSpecialCharactersAndRetainedBreaks()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["<&>\r\n\t", null]);
        GridResultExport.Save(target, store, ["A&\"", "A&\""],
            new(GridResultFileType.Xml, false, GridResultEncoding.Unicode), CultureInfo.InvariantCulture,
            false, true, TestContext.Current.CancellationToken);

        var root = System.Xml.Linq.XElement.Load(target);
        Assert.Equal("rows", root.Name.LocalName);
        var cells = Assert.Single(root.Elements("row")).Elements("col").ToArray();
        Assert.All(cells, cell => Assert.Equal("A&\"", cell.Attribute("name")?.Value));
        Assert.Equal(["<&>\r\n\t", "NULL"], cells.Select(cell => cell.Value));
    }

    [Theory]
    [InlineData(false, "  ")]
    [InlineData(true, "\r\n")]
    public void R08_XmlPreservesRowsWithCharactersForbiddenByXml10(bool retainLineBreaks, string lineBreak)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["before", "_x0001_"]);
        store.Append(["a\u0001\r\n_x0001_\uFFFE😀", "same row"]);
        store.Append(["after", null]);

        GridResultExport.Save(target, store, ["Value", "Other"],
            new(GridResultFileType.Xml, false, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, retainLineBreaks, TestContext.Current.CancellationToken);

        var exported = System.Xml.Linq.XElement.Load(target).Elements("row")
            .Select(row => row.Elements("col").ToArray()).ToArray();
        Assert.Equal(3, exported.Length);
        Assert.Equal("before", exported[0][0].Value);
        Assert.Equal("_x0001_", exported[0][1].Value);
        Assert.Null(exported[0][1].Attribute("valueEncoding"));
        Assert.Null(exported[1][0].Attribute("nameEncoding"));
        Assert.Equal("xml-name", exported[1][0].Attribute("valueEncoding")?.Value);
        Assert.Equal($"a\u0001{lineBreak}_x0001_\uFFFE😀", System.Xml.XmlConvert.DecodeName(exported[1][0].Value));
        Assert.Equal("same row", exported[1][1].Value);
        Assert.Equal("after", exported[2][0].Value);
        Assert.Equal("NULL", exported[2][1].Value);
    }

    [Fact]
    public void R08_XmlPreservesColumnNamesWithCharactersForbiddenByXml10()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        const string column = "Invalid\u0000 name";
        store.Append(["value", "other"]);

        GridResultExport.Save(target, store, [column, "_x0000_"],
            new(GridResultFileType.Xml, false, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, false, TestContext.Current.CancellationToken);

        var cells = Assert.Single(System.Xml.Linq.XElement.Load(target).Elements("row")).Elements("col").ToArray();
        Assert.Equal("xml-name", cells[0].Attribute("nameEncoding")?.Value);
        Assert.Equal(column, System.Xml.XmlConvert.DecodeName(cells[0].Attribute("name")?.Value));
        Assert.Equal("value", cells[0].Value);
        Assert.Equal("_x0000_", cells[1].Attribute("name")?.Value);
        Assert.Null(cells[1].Attribute("nameEncoding"));
    }

    [Fact]
    public void R08_AnsiXmlDoesNotBestFitCharactersToMarkup()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["A＜B＆C｜D", "café <&>"]);

        GridResultExport.Save(target, store, ["Name＜＆", "Other"],
            new(GridResultFileType.Xml, false, GridResultEncoding.Ansi), CultureInfo.GetCultureInfo("en-US"),
            false, false, TestContext.Current.CancellationToken);

        var cells = Assert.Single(System.Xml.Linq.XElement.Load(target).Elements("row")).Elements("col").ToArray();
        Assert.Equal("Name??", cells[0].Attribute("name")?.Value);
        Assert.Equal(["A?B?C?D", "café <&>"], cells.Select(cell => cell.Value));
    }

    [Fact]
    public void R08_AnsiMarkdownDoesNotBestFitCharactersToDelimiters()
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["A＜B＆C｜D", "café"]);

        GridResultExport.Save(target, store, ["Name｜", "Other"],
            new(GridResultFileType.Markdown, true, GridResultEncoding.Ansi), CultureInfo.GetCultureInfo("en-US"),
            false, false, TestContext.Current.CancellationToken);

        Assert.Equal(["| Name? | Other |", "| --- | --- |", "| A?B?C?D | café |"],
            File.ReadAllLines(target, TextFileEncoding.Windows1252.CreateEncoding()));
    }

    [Theory]
    [InlineData(true, "| A\\|B | C |", "<br>")]
    [InlineData(false, "|  |  |", "  ")]
    public void R08_MarkdownEscapesPipesAndKeepsOneLinePerRow(bool enabled, string header, string separator)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a|b\r\nc", null]);
        GridResultExport.Save(target, store, ["A|B", "C"],
            new(GridResultFileType.Markdown, enabled, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, enabled, TestContext.Current.CancellationToken);

        Assert.Equal([header, "| --- | --- |", $"| a\\|b{separator}c | NULL |"], File.ReadAllLines(target));
    }

    [Theory]
    [InlineData(true, "<br>")]
    [InlineData(false, " ")]
    public void R08_MarkdownPreservesLiteralMarkupInHeadersAndValues(bool retainLineBreaks, string lineBreak)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a<br>b", "a\nb"]);
        store.Append(["**total** _net_ ~~old~~", @"[link](url) `code` \| &lt; $x$"]);

        GridResultExport.Save(target, store, ["**Name**", "a<br>b\nc"],
            new(GridResultFileType.Markdown, true, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, retainLineBreaks, TestContext.Current.CancellationToken);

        Assert.Equal(
            [$@"| \*\*Name\*\* | a&lt;br&gt;b{lineBreak}c |", "| --- | --- |",
             $"| a&lt;br&gt;b | a{lineBreak}b |",
             @"| \*\*total\*\* \_net\_ \~\~old\~\~ | \[link\](url) \`code\` \\\| &amp;lt; \$x\$ |"],
            File.ReadAllLines(target));
    }

    [Theory]
    [InlineData(false, "  ", " ", " ")]
    [InlineData(true, "<br>", "<br>", "\t")]
    public void R08_MarkdownOnlyTreatsCrAndLfAsLineBreaks(
        bool retainLineBreaks, string crlf, string singleBreak, string tab)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        const string otherSeparators = "a\u2028b\u000Cc\u0085d\u2029e";
        store.Append([otherSeparators, "a\r\nb\rc\nd\te"]);

        GridResultExport.Save(target, store, ["Value", otherSeparators],
            new(GridResultFileType.Markdown, true, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            false, retainLineBreaks, TestContext.Current.CancellationToken);

        Assert.Equal(
            [$"| Value | {otherSeparators} |", "| --- | --- |",
             $"| {otherSeparators} | a{crlf}b{singleBreak}c{singleBreak}d{tab}e |"],
            File.ReadAllLines(target));
    }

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
    [InlineData(true, GridResultFileType.Csv)]
    [InlineData(false, GridResultFileType.Csv)]
    [InlineData(true, GridResultFileType.Excel)]
    [InlineData(false, GridResultFileType.Excel)]
    public void RS002_CancelDuringWriteDiscardsStagedFileAndPreservesDestination(bool overwrite, GridResultFileType type)
    {
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a", "b"]);
        if (overwrite)
            File.WriteAllText(target, "previous contents");

        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => GridResultExport.Save(target, store, new CancelOnReadHeaders(cancel),
            new(type, true, GridResultEncoding.Utf8), CultureInfo.InvariantCulture,
            quoteCsv: true, retainLineBreaks: false, cancel.Token));

        Assert.Empty(_directory.GetFiles(".tsdm-*.tmp"));
        if (overwrite)
            Assert.Equal("previous contents", File.ReadAllText(target));
        else
            Assert.False(File.Exists(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RS002_LinuxOverwritePreservesDestinationAcl(bool hasAccessAcl)
    {
        if (!OperatingSystem.IsLinux())
            return;

        const string accessAcl = "system.posix_acl_access";
        // Linux POSIX ACL xattr v2. The mask allows read access for the named user
        // while the owning group entry grants no permissions.
        byte[] acl =
        [
            2, 0, 0, 0,
            1, 0, 6, 0, 255, 255, 255, 255, // owner: rw-
            2, 0, 4, 0, 0, 0, 0, 0,         // named user: r--
            4, 0, 0, 0, 255, 255, 255, 255, // owning group: ---
            16, 0, 4, 0, 255, 255, 255, 255, // mask: r--
            32, 0, 0, 0, 255, 255, 255, 255  // others: ---
        ];
        // Use a mapped user ID even when the test runs in a user namespace.
        BinaryPrimitives.WriteUInt32LittleEndian(acl.AsSpan(16, 4), GetEffectiveUserId());
        var (rows, target) = CreateExport();
        using var store = rows;
        store.Append(["a", "b"]);
        File.WriteAllText(target, "previous contents");
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
        File.SetUnixFileMode(target, mode);
        // A directory default ACL must not replace the destination's own permissions.
        string aclPath = hasAccessAcl ? target : _directory.FullName;
        string aclName = hasAccessAcl ? accessAcl : "system.posix_acl_default";
        Assert.True(SetXattr(aclPath, aclName, acl, (nuint)acl.Length, 0) == 0,
            Marshal.GetLastPInvokeErrorMessage());
        AssertAcl();

        GridResultExport.Save(target, store, ["One", "Two"], new(GridResultFileType.Csv, false, GridResultEncoding.Utf8),
            CultureInfo.InvariantCulture, quoteCsv: true, retainLineBreaks: false, TestContext.Current.CancellationToken);

        Assert.Equal("a,b\r\n", File.ReadAllText(target));
        Assert.Equal(mode, File.GetUnixFileMode(target));
        AssertAcl();

        void AssertAcl()
        {
            var actual = new byte[acl.Length];
            nint size = GetXattr(target, accessAcl, actual, (nuint)actual.Length);
            if (hasAccessAcl)
            {
                Assert.Equal((nint)acl.Length, size);
                Assert.Equal(acl, actual);
            }
            else
            {
                int error = Marshal.GetLastPInvokeError();
                Assert.Equal((nint)(-1), size);
                Assert.Equal(61, error); // ENODATA
            }
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "getxattr", SetLastError = true)]
    private static extern nint GetXattr([MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [Out] byte[] value, nuint size);

    [DllImport("libc", EntryPoint = "setxattr", SetLastError = true)]
    private static extern int SetXattr([MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, byte[] value, nuint size, int flags);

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
