using System.Text.RegularExpressions;

namespace Tsdm.Core;

/// <summary>Default values for Find in Files and Replace in Files (P2-006 §4, §7.6, §10).</summary>
public static class FindInFilesDefaults
{
    /// <summary>Default file-type filter (P2-006 §4, §10).</summary>
    public const string DefaultFileTypes = "*.sql;*.txt";

    /// <summary>Common file-type filter presets offered in the Look at these file types combo.</summary>
    public static readonly IReadOnlyList<string> FileTypePresets =
    [
        "*.sql;*.txt",
        "*.sql",
        "*.txt",
        "*.*"
    ];

    /// <summary>Include sub-folders is checked by default (P2-006 §4).</summary>
    public const bool DefaultIncludeSubfolders = true;

    /// <summary>Keep modified files open after Replace All is checked by default (P2-006 §7.6).</summary>
    public const bool DefaultKeepModifiedFilesOpen = true;

    /// <summary>Hidden (dot) files and directories are skipped by default on Linux (P2-006 §10).</summary>
    public const bool DefaultSkipHiddenFiles = true;

    /// <summary>Display file names only is unchecked by default (P2-006 §4).</summary>
    public const bool DefaultDisplayFileNamesOnly = false;
}

/// <summary>Built-in scope choices in the Find in Files <c>Look in</c> list (P2-006 §5).</summary>
public enum FindInFilesScope
{
    CurrentDocument,
    AllOpenDocuments,
    CurrentProject,
    EntireSolution,
    Folder
}

/// <summary>Which Find Results tool window receives the output (P2-006 §4, §7.6).</summary>
public enum FindResultsTarget
{
    FindResults1,
    FindResults2
}

/// <summary>One document or file to inspect during a Find in Files or Replace in Files run.</summary>
/// <param name="DisplayPath">Path or tab title shown in Find Results.</param>
/// <param name="FilePath">Absolute path on disk, or null for an unsaved open document.</param>
/// <param name="DocumentKey">Canonical key identifying an open document tab, when known.</param>
/// <param name="OpenText">Live buffer text when the file is already open in the editor; null to read from disk.</param>
public sealed record FindInFilesTargetDocument(
    string DisplayPath,
    string? FilePath,
    string? DocumentKey = null,
    string? OpenText = null);

/// <summary>One match line (or file-name-only entry) streamed into Find Results 1 or 2 (P2-006 §7.6).</summary>
public sealed record FindInFilesMatch(
    string DisplayPath,
    string? FilePath,
    string? DocumentKey,
    int LineNumber,
    int Column,
    string LineText,
    int MatchStart,
    int MatchLength,
    bool IsFileNameOnly = false)
{
    /// <summary>Formats the entry as <c>path(line): text</c>, or <c>path</c> when Display file names only is active.</summary>
    public string FormatLine() =>
        IsFileNameOnly ? DisplayPath : $"{DisplayPath}({LineNumber}): {LineText}";
}

/// <summary>Summary totals produced when a Find in Files or Replace in Files run completes or stops.</summary>
public readonly record struct FindInFilesSummary(
    int MatchingLines,
    int MatchingFiles,
    int TotalFilesSearched,
    int TotalReplaced,
    bool Cancelled,
    int SkippedFiles = 0);

/// <summary>Result of replacing occurrences directly in a single file on disk.</summary>
public readonly record struct DiskReplaceResult(
    int ReplacedCount,
    IReadOnlyList<FindInFilesMatch> Matches);

/// <summary>Pure file enumeration, multi-file search, and disk replacement engine for Find in Files
/// and Replace in Files (P2-006 §4, §5, §7.6, §10). Reuses <see cref="QuickFindEngine"/> for pattern
/// matching and <see cref="TextFileCodec"/> for encoding-preserving reads and writes.</summary>
public static class FindInFilesEngine
{
    /// <summary>Splits a semicolon-separated <c>Look in</c> folder list into trimmed, non-empty paths.</summary>
    public static IReadOnlyList<string> ParseFolders(string? lookInFolders)
    {
        if (string.IsNullOrWhiteSpace(lookInFolders))
            return [];
        return
        [
            .. lookInFolders
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(folder => !string.IsNullOrWhiteSpace(folder))
        ];
    }

    /// <summary>Splits a semicolon-separated file-type filter (e.g. <c>*.sql;*.txt</c>) into glob patterns.</summary>
    public static IReadOnlyList<string> ParseFileTypePatterns(string? fileTypes)
    {
        if (string.IsNullOrWhiteSpace(fileTypes))
            return ["*"];
        var patterns = fileTypes
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .ToArray();
        return patterns.Length == 0 ? ["*"] : patterns;
    }

    /// <summary>True when <paramref name="fileName"/> matches any glob pattern in <paramref name="patterns"/>.</summary>
    public static bool MatchesFileType(string fileName, IReadOnlyList<string> patterns)
    {
        if (string.IsNullOrEmpty(fileName))
            return false;
        if (patterns.Count == 0)
            return true;
        foreach (var pattern in patterns)
        {
            if (pattern is "*" or "*.*")
                return true;
            if (MatchesGlob(fileName, pattern))
                return true;
        }
        return false;
    }

    /// <summary>True when <paramref name="canonicalPath"/> is equal to or inside <paramref name="canonicalRoot"/>.</summary>
    public static bool IsWithinRoot(string canonicalPath, string canonicalRoot)
    {
        var root = TrimTrailingSeparator(canonicalRoot);
        var path = TrimTrailingSeparator(canonicalPath);
        if (CanonicalFilePath.Comparer.Equals(path, root))
            return true;
        if (!path.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return false;
        if (root.Length > 0 && (root[^1] == Path.DirectorySeparatorChar || root[^1] == Path.AltDirectorySeparatorChar))
            return true;
        return path.Length > root.Length &&
            (path[root.Length] == Path.DirectorySeparatorChar || path[root.Length] == Path.AltDirectorySeparatorChar);
    }

    /// <summary>Enumerates matching files under one or more semicolon-separated root folders.
    /// Hidden (dot) files and directories under each root are skipped when <paramref name="skipHidden"/> is true,
    /// and symlinks are followed only when their canonical target stays inside the chosen root (P2-006 §10).</summary>
    public static IEnumerable<string> EnumerateFiles(
        string? lookInFolders,
        string? fileTypes = FindInFilesDefaults.DefaultFileTypes,
        bool includeSubfolders = FindInFilesDefaults.DefaultIncludeSubfolders,
        bool skipHidden = FindInFilesDefaults.DefaultSkipHiddenFiles,
        CancellationToken cancellationToken = default)
    {
        var folders = ParseFolders(lookInFolders);
        if (folders.Count == 0)
            yield break;

        var patterns = ParseFileTypePatterns(fileTypes);
        var seenFiles = new HashSet<string>(CanonicalFilePath.Comparer);

        foreach (var folder in folders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(folder))
                continue;

            var rootPath = Path.GetFullPath(folder);
            var canonicalRoot = CanonicalFilePath.Resolve(rootPath);
            var visitedDirs = new HashSet<string>(CanonicalFilePath.Comparer) { canonicalRoot };
            var stack = new Stack<string>();
            stack.Push(rootPath);

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var currentDir = stack.Pop();

                FileSystemInfo[] entries;
                try
                {
                    entries = new DirectoryInfo(currentDir).GetFileSystemInfos();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                Array.Sort(entries, static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

                // Push subdirectories in reverse order so DFS visits them alphabetically.
                var subdirs = new List<string>();
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (skipHidden && entry.Name.StartsWith('.'))
                        continue;

                    var isLink = entry.LinkTarget != null;
                    string canonical;
                    try
                    {
                        canonical = CanonicalFilePath.Resolve(entry.FullName);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    if (isLink && !IsWithinRoot(canonical, canonicalRoot))
                        continue;

                    if (entry is DirectoryInfo || (isLink && Directory.Exists(canonical)))
                    {
                        if (includeSubfolders && visitedDirs.Add(canonical))
                            subdirs.Add(entry.FullName);
                    }
                    else if (entry is FileInfo || (isLink && File.Exists(canonical)))
                    {
                        if (MatchesFileType(entry.Name, patterns) && seenFiles.Add(canonical))
                            yield return entry.FullName;
                    }
                }

                for (var i = subdirs.Count - 1; i >= 0; i--)
                    stack.Push(subdirs[i]);
            }
        }
    }

    /// <summary>Searches <paramref name="text"/> using <see cref="QuickFindEngine"/> and returns
    /// one <see cref="FindInFilesMatch"/> per matching line (or a single file-name-only entry when
    /// <paramref name="displayFileNamesOnly"/> is true).</summary>
    public static IReadOnlyList<FindInFilesMatch> SearchText(
        string text,
        string query,
        QuickFindOptions options,
        string displayPath,
        string? filePath = null,
        string? documentKey = null,
        bool displayFileNamesOnly = false)
    {
        text ??= string.Empty;
        var ranges = QuickFindEngine.FindAll(text, query, options);
        if (ranges.Count == 0)
            return [];

        if (displayFileNamesOnly)
        {
            var first = ranges[0];
            var (firstLine, firstCol, _) = GetLineInfo(text, first.Start);
            return
            [
                new FindInFilesMatch(
                    displayPath, filePath, documentKey,
                    firstLine, firstCol, string.Empty,
                    first.Start, first.Length, IsFileNameOnly: true)
            ];
        }

        var lineStarts = BuildLineStarts(text);
        var results = new List<FindInFilesMatch>();
        var lastLineNumber = -1;

        foreach (var range in ranges)
        {
            var lineIndex = FindLineIndex(lineStarts, range.Start);
            var lineNumber = lineIndex + 1;
            if (lineNumber == lastLineNumber)
                continue;

            lastLineNumber = lineNumber;
            var lineStart = lineStarts[lineIndex];
            var lineEnd = lineIndex + 1 < lineStarts.Count ? lineStarts[lineIndex + 1] : text.Length;
            while (lineEnd > lineStart && (text[lineEnd - 1] == '\r' || text[lineEnd - 1] == '\n'))
                lineEnd--;

            var column = range.Start - lineStart + 1;
            var lineText = text[lineStart..lineEnd];
            results.Add(new FindInFilesMatch(
                displayPath, filePath, documentKey,
                lineNumber, column, lineText,
                range.Start, range.Length, IsFileNameOnly: false));
        }

        return results;
    }

    /// <summary>Streams matches across <paramref name="targets"/> asynchronously, preferring
    /// <see cref="FindInFilesTargetDocument.OpenText"/> when present and reading from disk otherwise.</summary>
    public static async Task<FindInFilesSummary> SearchTargetsAsync(
        IEnumerable<FindInFilesTargetDocument> targets,
        string query,
        QuickFindOptions options,
        bool displayFileNamesOnly,
        Func<FindInFilesMatch, ValueTask> onMatch,
        Func<bool>? consumeSkipFile = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(onMatch);

        var matchingLines = 0;
        var matchingFiles = 0;
        var totalSearched = 0;
        var skippedFiles = 0;
        var cancelled = false;

        try
        {
            foreach (var target in targets)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                if (consumeSkipFile?.Invoke() == true)
                {
                    skippedFiles++;
                    continue;
                }

                string? text = target.OpenText;
                if (text == null)
                {
                    if (string.IsNullOrWhiteSpace(target.FilePath) || !File.Exists(target.FilePath))
                        continue;

                    text = await TryReadTextFileAsync(target.FilePath, cancellationToken).ConfigureAwait(false);
                    if (text == null)
                        continue;
                }

                totalSearched++;
                var matches = SearchText(
                    text, query, options,
                    target.DisplayPath, target.FilePath, target.DocumentKey,
                    displayFileNamesOnly);

                if (matches.Count == 0)
                    continue;

                matchingFiles++;
                foreach (var match in matches)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        cancelled = true;
                        break;
                    }
                    matchingLines++;
                    await onMatch(match).ConfigureAwait(false);
                }

                if (cancelled)
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        return new FindInFilesSummary(matchingLines, matchingFiles, totalSearched, TotalReplaced: 0, cancelled, skippedFiles);
    }

    /// <summary>Replaces all matches in <paramref name="filePath"/> on disk, preserving its encoding
    /// and line-ending format via <see cref="TextFileCodec"/>.</summary>
    public static async Task<DiskReplaceResult> ReplaceFileOnDiskAsync(
        string filePath,
        string query,
        string replacement,
        QuickFindOptions options,
        bool displayFileNamesOnly = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        DecodedTextFile decoded;
        await using (var readStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            decoded = await TextFileCodec.ReadAsync(readStream, settings: null, cancellationToken).ConfigureAwait(false);
        }

        var edits = QuickFindEngine.PlanReplaceAll(decoded.Text, query, replacement, options);
        if (edits.Count == 0)
            return new DiskReplaceResult(0, []);

        var updated = QuickFindEngine.Apply(decoded.Text, edits);
        var matches = BuildReplacedMatches(decoded.Text, updated, edits, filePath, displayFileNamesOnly);

        await using (var writeStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await TextFileCodec.WriteAsync(writeStream, updated, decoded.Format, preserveExistingLineEndings: true, cancellationToken).ConfigureAwait(false);
        }

        return new DiskReplaceResult(edits.Count, matches);
    }

    /// <summary>Builds Find Results entries for lines touched by a Replace All operation, showing
    /// the post-replacement line text and line numbers.</summary>
    public static IReadOnlyList<FindInFilesMatch> BuildReplacedMatches(
        string originalText,
        string updatedText,
        IReadOnlyList<QuickReplaceEdit> edits,
        string displayPath,
        bool displayFileNamesOnly,
        string? filePath = null,
        string? documentKey = null)
    {
        filePath ??= displayPath;
        if (edits.Count == 0)
            return [];

        var lineStarts = BuildLineStarts(updatedText);
        if (displayFileNamesOnly)
        {
            var firstStart = edits[0].Start;
            var lineIdx = FindLineIndex(lineStarts, Math.Clamp(firstStart, 0, updatedText.Length));
            var col = Math.Max(1, firstStart - lineStarts[lineIdx] + 1);
            return
            [
                new FindInFilesMatch(
                    displayPath, filePath, documentKey,
                    lineIdx + 1, col, string.Empty,
                    firstStart, edits[0].Replacement.Length, IsFileNameOnly: true)
            ];
        }

        var results = new List<FindInFilesMatch>();
        var lastLineNumber = -1;
        var delta = 0;

        foreach (var edit in edits)
        {
            var newStart = Math.Clamp(edit.Start + delta, 0, updatedText.Length);
            delta += edit.Replacement.Length - edit.Length;

            var lineIndex = FindLineIndex(lineStarts, newStart);
            var lineNumber = lineIndex + 1;
            if (lineNumber == lastLineNumber)
                continue;

            lastLineNumber = lineNumber;
            var lineStart = lineStarts[lineIndex];
            var lineEnd = lineIndex + 1 < lineStarts.Count ? lineStarts[lineIndex + 1] : updatedText.Length;
            while (lineEnd > lineStart && (updatedText[lineEnd - 1] == '\r' || updatedText[lineEnd - 1] == '\n'))
                lineEnd--;

            var column = newStart - lineStart + 1;
            results.Add(new FindInFilesMatch(
                displayPath, filePath, documentKey,
                lineNumber, column, updatedText[lineStart..lineEnd],
                newStart, edit.Replacement.Length, IsFileNameOnly: false));
        }

        return results;
    }

    private static async Task<string?> TryReadTextFileAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoded = await TextFileCodec.ReadAsync(stream, settings: null, cancellationToken).ConfigureAwait(false);
            return decoded.Text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<int> BuildLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                starts.Add(i + 1);
            }
            else if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }
        return starts;
    }

    private static int FindLineIndex(List<int> lineStarts, int offset)
    {
        var index = lineStarts.BinarySearch(offset);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    private static (int LineNumber, int Column, string LineText) GetLineInfo(string text, int offset)
    {
        var starts = BuildLineStarts(text);
        var lineIndex = FindLineIndex(starts, Math.Clamp(offset, 0, text.Length));
        var lineStart = starts[lineIndex];
        var lineEnd = lineIndex + 1 < starts.Count ? starts[lineIndex + 1] : text.Length;
        while (lineEnd > lineStart && (text[lineEnd - 1] == '\r' || text[lineEnd - 1] == '\n'))
            lineEnd--;
        return (lineIndex + 1, offset - lineStart + 1, text[lineStart..lineEnd]);
    }

    private static bool MatchesGlob(string fileName, string pattern)
    {
        var regexPattern = "^" + Regex.Escape(pattern)
            .Replace("\\*", ".*", StringComparison.Ordinal)
            .Replace("\\?", ".", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(fileName, regexPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string TrimTrailingSeparator(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.Equals(path, root, StringComparison.Ordinal))
            return path;
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
