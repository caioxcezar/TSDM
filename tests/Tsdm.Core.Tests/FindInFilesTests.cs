using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class FindInFilesTests : IDisposable
{
    private readonly string _root;

    public FindInFilesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"tsdm-find-in-files-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Ignore temp cleanup races.
        }
    }

    [Fact]
    public void P2006_EnumerateFiles_DefaultsToSqlAndTxt_IncludesSubfolders_SkipsHidden()
    {
        var sub = Path.Combine(_root, "sub");
        var hiddenDir = Path.Combine(_root, ".git");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(hiddenDir);

        var sql = WriteFile(Path.Combine(_root, "orders.sql"), "SELECT 1;");
        var txt = WriteFile(Path.Combine(sub, "notes.txt"), "notes");
        WriteFile(Path.Combine(_root, "ignored.cs"), "class C {}");
        WriteFile(Path.Combine(_root, ".hidden.sql"), "SELECT 2;");
        WriteFile(Path.Combine(hiddenDir, "inside.sql"), "SELECT 3;");

        var files = FindInFilesEngine.EnumerateFiles(_root, cancellationToken: TestContext.Current.CancellationToken).ToArray();

        Assert.Equal([sql, txt], files);
    }

    [Fact]
    public void P2006_EnumerateFiles_SubfoldersDisabled_SearchesTopLevelOnly()
    {
        var sub = Path.Combine(_root, "nested");
        Directory.CreateDirectory(sub);
        var top = WriteFile(Path.Combine(_root, "a.sql"), "SELECT 1;");
        WriteFile(Path.Combine(sub, "b.sql"), "SELECT 2;");

        var files = FindInFilesEngine.EnumerateFiles(_root, "*.sql", includeSubfolders: false, cancellationToken: TestContext.Current.CancellationToken).ToArray();

        Assert.Equal([top], files);
    }

    [Fact]
    public void P2006_EnumerateFiles_SymlinksInsideRootFollowed_OutsideRootSkipped_CyclesAvoided()
    {
        var workspace = Path.Combine(_root, "workspace");
        var sub = Path.Combine(workspace, "sub");
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(sub);
        Directory.CreateDirectory(outside);

        var insideFile = WriteFile(Path.Combine(sub, "inside.sql"), "SELECT 1;");
        var outsideFile = WriteFile(Path.Combine(outside, "secret.sql"), "SELECT 2;");

        // Symlink to directory inside root, symlink cycle back to root, and symlink outside root.
        var inRootDirLink = Path.Combine(workspace, "alias-sub");
        var cycleLink = Path.Combine(sub, "loop-root");
        var outsideFileLink = Path.Combine(workspace, "escape.sql");
        var outsideDirLink = Path.Combine(workspace, "escape-dir");

        Directory.CreateSymbolicLink(inRootDirLink, sub);
        Directory.CreateSymbolicLink(cycleLink, workspace);
        File.CreateSymbolicLink(outsideFileLink, outsideFile);
        Directory.CreateSymbolicLink(outsideDirLink, outside);

        var files = FindInFilesEngine.EnumerateFiles(workspace, "*.sql", includeSubfolders: true, cancellationToken: TestContext.Current.CancellationToken).ToArray();

        // Only the inside file is returned, deduplicated by canonical path, with no cycle hang or outside leak.
        Assert.Single(files);
        Assert.Equal(CanonicalFilePath.Resolve(insideFile), CanonicalFilePath.Resolve(files[0]));
    }

    [Fact]
    public void P2006_EnumerateFiles_MultipleFoldersSeparatedBySemicolon_Deduplicates()
    {
        var dirA = Path.Combine(_root, "a");
        var dirB = Path.Combine(_root, "b");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        var fileA = WriteFile(Path.Combine(dirA, "one.sql"), "SELECT 1;");
        var fileB = WriteFile(Path.Combine(dirB, "two.sql"), "SELECT 2;");

        var files = FindInFilesEngine.EnumerateFiles($"{dirA}; {dirB}; {dirA}", "*.sql", cancellationToken: TestContext.Current.CancellationToken).ToArray();

        Assert.Equal([fileA, fileB], files);
    }

    [Fact]
    public void P2006_SearchText_FormatsPathLineAndText_SupportsPlainRegexWildcardAndWholeWord()
    {
        const string content = "SELECT OrderId\nFROM dbo.Orders\nWHERE OrderId = 42 AND MyOrderId = 7;";

        var plain = FindInFilesEngine.SearchText(
            content, "OrderId", new QuickFindOptions(MatchCase: true, WholeWord: true), "/tmp/q.sql", "/tmp/q.sql");
        Assert.Equal(2, plain.Count);
        Assert.Equal(1, plain[0].LineNumber);
        Assert.Equal(8, plain[0].Column);
        Assert.Equal("/tmp/q.sql(1): SELECT OrderId", plain[0].FormatLine());
        Assert.Equal(3, plain[1].LineNumber);
        Assert.Equal("/tmp/q.sql(3): WHERE OrderId = 42 AND MyOrderId = 7;", plain[1].FormatLine());

        var wildcard = FindInFilesEngine.SearchText(
            content, "Order*##", new QuickFindOptions(Mode: QuickFindMode.Wildcards), "/tmp/q.sql", "/tmp/q.sql");
        Assert.Single(wildcard);
        Assert.Equal(3, wildcard[0].LineNumber);

        var regex = FindInFilesEngine.SearchText(
            content, @"dbo\.(\w+)", new QuickFindOptions(Mode: QuickFindMode.RegularExpressions), "/tmp/q.sql", "/tmp/q.sql");
        Assert.Single(regex);
        Assert.Equal(2, regex[0].LineNumber);
    }

    [Fact]
    public void P2006_SearchText_DisplayFileNamesOnly_EmitsSinglePathEntry()
    {
        const string content = "SELECT a;\nSELECT b;\nSELECT c;";
        var matches = FindInFilesEngine.SearchText(
            content, "SELECT", new QuickFindOptions(), "/tmp/a.sql", "/tmp/a.sql", displayFileNamesOnly: true);

        var single = Assert.Single(matches);
        Assert.True(single.IsFileNameOnly);
        Assert.Equal("/tmp/a.sql", single.FormatLine());
        Assert.Equal(1, single.LineNumber);
    }

    [Fact]
    public async Task P2006_SearchTargetsAsync_StreamsMatches_PrefersOpenBuffer_SupportsStopAndSkip()
    {
        var file1 = WriteFile(Path.Combine(_root, "one.sql"), "SELECT DiskOnly;");
        var file2 = WriteFile(Path.Combine(_root, "two.sql"), "SELECT TargetToken;");
        var file3 = WriteFile(Path.Combine(_root, "three.sql"), "SELECT TargetToken;");

        var targets = new[]
        {
            new FindInFilesTargetDocument(file1, file1, OpenText: "SELECT TargetToken;"),
            new FindInFilesTargetDocument(file2, file2),
            new FindInFilesTargetDocument(file3, file3)
        };

        var collected = new List<FindInFilesMatch>();
        var skipNext = false;
        var summary = await FindInFilesEngine.SearchTargetsAsync(
            targets,
            "TargetToken",
            new QuickFindOptions(),
            displayFileNamesOnly: false,
            match =>
            {
                collected.Add(match);
                // Request skipping the second file right after the first file matches.
                if (collected.Count == 1)
                    skipNext = true;
                return ValueTask.CompletedTask;
            },
            consumeSkipFile: () =>
            {
                if (!skipNext)
                    return false;
                skipNext = false;
                return true;
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(summary.Cancelled);
        Assert.Equal(1, summary.SkippedFiles);
        Assert.Equal(2, summary.MatchingFiles);
        Assert.Equal(2, summary.MatchingLines);
        Assert.Equal([file1, file3], collected.Select(m => m.FilePath!).ToArray());

        // Verify cancellation sets Cancelled = true and stops streaming.
        using var cts = new CancellationTokenSource();
        var cancelledMatches = new List<FindInFilesMatch>();
        var cancelledSummary = await FindInFilesEngine.SearchTargetsAsync(
            targets,
            "TargetToken",
            new QuickFindOptions(),
            displayFileNamesOnly: false,
            match =>
            {
                cancelledMatches.Add(match);
                cts.Cancel();
                return ValueTask.CompletedTask;
            },
            cancellationToken: cts.Token);

        Assert.True(cancelledSummary.Cancelled);
        Assert.Single(cancelledMatches);
    }

    [Fact]
    public async Task P2006_ReplaceFileOnDiskAsync_ReplacesWithRegexGroup_PreservesEncodingAndLineEndings()
    {
        var path = Path.Combine(_root, "crlf-bom.sql");
        var format = new TextFileFormat(TextFileEncoding.Utf8Bom, LineEndingStyle.CrLf);
        await using (var write = File.Create(path))
            await TextFileCodec.WriteAsync(write, "SELECT o.OrderId\r\nFROM dbo.Orders o\r\nWHERE o.CustomerId > 0;\r\n", format, cancellationToken: TestContext.Current.CancellationToken);

        var result = await FindInFilesEngine.ReplaceFileOnDiskAsync(
            path,
            @"o\.(\w+)Id\b",
            "o.[$1Key]",
            new QuickFindOptions(Mode: QuickFindMode.RegularExpressions),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.ReplacedCount);
        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(1, result.Matches[0].LineNumber);
        Assert.Contains("o.[OrderKey]", result.Matches[0].LineText, StringComparison.Ordinal);
        Assert.Equal(3, result.Matches[1].LineNumber);
        Assert.Contains("o.[CustomerKey]", result.Matches[1].LineText, StringComparison.Ordinal);

        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        // UTF-8 BOM preserved
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Equal("SELECT o.[OrderKey]\r\nFROM dbo.Orders o\r\nWHERE o.[CustomerKey] > 0;\r\n", text);
    }

    private static string WriteFile(string path, string content)
    {
        File.WriteAllText(path, content, Encoding.UTF8);
        return path;
    }
}
