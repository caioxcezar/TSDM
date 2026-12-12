using System.Buffers.Binary;
using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class GridResultExportTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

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
