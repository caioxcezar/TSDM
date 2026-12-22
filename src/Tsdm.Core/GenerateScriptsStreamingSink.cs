using System.Text;

namespace Tsdm.Core;

/// <summary>Normalizes line endings across streamed chunks while preserving original line breaks
/// inside string literals and quoted/bracketed identifiers.</summary>
internal sealed class StreamingLineEndingNormalizer
{
    private readonly string _targetNewLine;
    private readonly StringBuilder _line = new();
    private SqlLexState _state = SqlLexState.Initial;
    private bool _pendingCr;

    public StreamingLineEndingNormalizer(string targetNewLine)
    {
        _targetNewLine = targetNewLine;
    }

    public void Reset()
    {
        _state = SqlLexState.Initial;
        _line.Clear();
        _pendingCr = false;
    }

    public void Write(ReadOnlySpan<char> chunk, Action<ReadOnlySpan<char>> emit)
    {
        int index = 0;
        if (_pendingCr)
        {
            if (!chunk.IsEmpty && chunk[0] == '\n')
            {
                FlushLine("\r\n", emit);
                index = 1;
            }
            else
            {
                FlushLine("\r", emit);
            }
            _pendingCr = false;
        }

        while (index < chunk.Length)
        {
            var rest = chunk[index..];
            int breakOffset = rest.IndexOfAny('\r', '\n');
            if (breakOffset < 0)
            {
                _line.Append(rest);
                break;
            }

            if (breakOffset > 0)
                _line.Append(rest[..breakOffset]);

            int breakIndex = index + breakOffset;
            if (chunk[breakIndex] == '\r')
            {
                if (breakIndex + 1 >= chunk.Length)
                {
                    _pendingCr = true;
                    break;
                }
                if (chunk[breakIndex + 1] == '\n')
                {
                    FlushLine("\r\n", emit);
                    index = breakIndex + 2;
                }
                else
                {
                    FlushLine("\r", emit);
                    index = breakIndex + 1;
                }
            }
            else
            {
                FlushLine("\n", emit);
                index = breakIndex + 1;
            }
        }
    }

    public void Flush(Action<ReadOnlySpan<char>> emit)
    {
        if (_pendingCr)
        {
            FlushLine("\r", emit);
            _pendingCr = false;
        }
        if (_line.Length > 0)
        {
            string remaining = _line.ToString();
            _line.Clear();
            emit(remaining);
        }
    }

    private void FlushLine(string originalEnd, Action<ReadOnlySpan<char>> emit)
    {
        string lineText = _line.ToString();
        _line.Clear();
        _state = SqlTokenizer.ScanLineState(lineText, _state);
        if (lineText.Length > 0)
            emit(lineText);
        bool preserve = _state.Mode is SqlLexMode.String or SqlLexMode.BracketIdentifier or SqlLexMode.QuotedIdentifier;
        emit(preserve ? originalEnd : _targetNewLine);
    }
}

/// <summary>Streams Generate Scripts output into an in-memory string for Clipboard or New Query
/// Window targets, enforcing the configured UTF-8 byte limit (DLG-009 §7 rule 7).</summary>
public sealed class GenerateScriptsInMemorySink : IGenerateScriptsSink
{
    private readonly long _maxBytes;
    private readonly string _batchSeparator;
    private readonly StringBuilder _text = new();
    private readonly StreamingLineEndingNormalizer _normalizer = new("\n");
    private long _utf8Bytes;
    private bool _hasWrittenBatch;
    private bool _inBatch;
    private bool _batchHasContent;

    public GenerateScriptsInMemorySink(
        long maxBytes = GenerateScriptsScriptSizeLimitException.DefaultLimitBytes,
        string batchSeparator = "GO")
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(batchSeparator);
        _maxBytes = maxBytes;
        _batchSeparator = batchSeparator;
    }

    /// <summary>Configured maximum script size in UTF-8 bytes.</summary>
    public long MaxBytes => _maxBytes;

    /// <summary>Current accumulated script size in UTF-8 bytes.</summary>
    public long ByteCount => _utf8Bytes;

    public string GetText() => _text.ToString();

    public void BeginPlan(IReadOnlyList<GenerateScriptsUnitHeader> plannedUnits)
    {
        ArgumentNullException.ThrowIfNull(plannedUnits);
    }

    public void SetDatabaseContext(string databaseName, string useStatement)
    {
        var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.DatabaseContext, "Database", null, databaseName);
        this.WriteBatch(header, useStatement);
    }

    public void BeginBatch(GenerateScriptsUnitHeader unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        _normalizer.Reset();
        _inBatch = true;
        _batchHasContent = false;
    }

    public void WriteBatchChunk(ReadOnlySpan<char> text)
    {
        if (!_inBatch || text.IsEmpty)
            return;
        _normalizer.Write(text, AppendBatchPiece);
    }

    public void EndBatch()
    {
        if (!_inBatch)
            return;
        _normalizer.Flush(AppendBatchPiece);
        if (_batchHasContent)
        {
            AppendChecked("\n");
            AppendChecked(_batchSeparator);
            AppendChecked("\n");
            _hasWrittenBatch = true;
        }
        _inBatch = false;
        _batchHasContent = false;
    }

    public void CompleteUnit(GenerateScriptsUnitHeader unit) { }

    public void AbortUnit(GenerateScriptsUnitHeader unit)
    {
        _inBatch = false;
        _batchHasContent = false;
        _normalizer.Reset();
    }

    public Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task CommitPartialAsync() => Task.CompletedTask;

    public void Abort()
    {
        _text.Clear();
        _utf8Bytes = 0;
        _hasWrittenBatch = false;
        _inBatch = false;
        _batchHasContent = false;
        _normalizer.Reset();
    }

    public void Dispose() { }

    private void AppendBatchPiece(ReadOnlySpan<char> piece)
    {
        if (piece.IsEmpty)
            return;
        if (!_batchHasContent)
        {
            _batchHasContent = true;
            if (_hasWrittenBatch)
                AppendChecked("\n");
        }
        AppendChecked(piece);
    }

    private void AppendChecked(ReadOnlySpan<char> piece)
    {
        long bytes = Encoding.UTF8.GetByteCount(piece);
        if (_utf8Bytes + bytes > _maxBytes)
            throw new GenerateScriptsScriptSizeLimitException(_maxBytes);
        _text.Append(piece);
        _utf8Bytes += bytes;
    }
}

/// <summary>Streams Generate Scripts output directly to single-file or one-file-per-object targets
/// with constant memory usage, preserving encoding, BOM-less append, line endings, overwrite checks,
/// error rollback, and cancellation partial-file behavior (DLG-009 §5, §7 rules 7–10, §10).</summary>
public sealed class GenerateScriptsFileSink : IGenerateScriptsSink
{
    private const int StreamBufferSize = 65_536;

    private readonly GenerateScriptsOptionsSnapshot _options;
    private readonly TextFileFormat _format;
    private readonly string _batchSeparator;
    private readonly bool _append;
    private readonly bool _overwrite;
    private readonly bool _stageUntilComplete;
    private readonly StreamingLineEndingNormalizer _normalizer;

    private readonly Dictionary<string, TargetFileState> _files = new(StringComparer.Ordinal);
    private string? _stagingDirectory;
    private string? _currentContextStatement;

    private TargetFileState? _activeFile;
    private StreamWriter? _activeWriter;
    private bool _inBatch;
    private bool _batchHasContent;
    private bool _aborted;
    private bool _committed;
    private bool _disposed;

    public GenerateScriptsFileSink(
        GenerateScriptsOptionsSnapshot options,
        LineEndingStyle lineEnding = GenerateScriptsFileTarget.DefaultLineEnding,
        string batchSeparator = "GO")
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.OutputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(batchSeparator);

        _options = options;
        _format = new TextFileFormat(options.GetTextFileEncoding(), lineEnding);
        _batchSeparator = batchSeparator;
        _append = options.Advanced.AppendToFile;
        _overwrite = options.OverwriteExistingFile;
        _stageUntilComplete = !options.Advanced.ContinueScriptingOnError;
        _normalizer = new StreamingLineEndingNormalizer(_format.NewLine);
    }

    public void BeginPlan(IReadOnlyList<GenerateScriptsUnitHeader> plannedUnits)
    {
        ArgumentNullException.ThrowIfNull(plannedUnits);
        if (_append || _overwrite)
            return;

        if (_options.FileMode == GenerateScriptsFileMode.SingleFile)
        {
            if (File.Exists(_options.OutputPath))
                throw new GenerateScriptsFileExistsException(_options.OutputPath);
            return;
        }

        foreach (var unit in plannedUnits)
        {
            string path = Path.Combine(_options.OutputPath, GenerateScriptsFileTarget.GetFileName(unit));
            if (File.Exists(path))
                throw new GenerateScriptsFileExistsException(path);
        }
    }

    public void SetDatabaseContext(string databaseName, string useStatement)
    {
        _currentContextStatement = useStatement;
        if (_options.FileMode == GenerateScriptsFileMode.SingleFile)
        {
            var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.DatabaseContext, "Database", null, databaseName);
            this.WriteBatch(header, useStatement);
        }
    }

    public void BeginBatch(GenerateScriptsUnitHeader unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        EnsureTargetWriter(unit);
        _normalizer.Reset();
        _inBatch = true;
        _batchHasContent = false;
    }

    public void WriteBatchChunk(ReadOnlySpan<char> text)
    {
        if (!_inBatch || text.IsEmpty)
            return;
        _normalizer.Write(text, WritePiece);
    }

    public void EndBatch()
    {
        if (!_inBatch)
            return;
        _normalizer.Flush(WritePiece);
        if (_batchHasContent && _activeWriter is not null && _activeFile is not null)
        {
            _activeWriter.Write(_format.NewLine);
            _activeWriter.Write(_batchSeparator);
            _activeWriter.Write(_format.NewLine);
            _activeFile.HasWrittenBatch = true;
        }
        _inBatch = false;
        _batchHasContent = false;
    }

    public void CompleteUnit(GenerateScriptsUnitHeader unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (_options.FileMode == GenerateScriptsFileMode.OneFilePerObject)
        {
            CloseActiveWriter();
        }
        else if (_activeWriter is not null)
        {
            _activeWriter.Flush();
        }
    }

    public void AbortUnit(GenerateScriptsUnitHeader unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        _inBatch = false;
        _batchHasContent = false;
        _normalizer.Reset();

        if (_options.FileMode == GenerateScriptsFileMode.OneFilePerObject && _activeFile is not null)
        {
            var file = _activeFile;
            CloseActiveWriter();
            if (!file.HasWrittenBatch && !file.CommittedPreviously)
            {
                TryDeleteFile(file.WorkingPath);
                _files.Remove(file.FinalPath);
            }
        }
    }

    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_aborted || _committed)
            return;

        CloseActiveWriter();

        if (_options.FileMode == GenerateScriptsFileMode.SingleFile && _files.Count == 0)
        {
            // Preserve creating an empty file when zero batches were emitted in SingleFile mode.
            if (!_append && !_overwrite && File.Exists(_options.OutputPath))
                throw new GenerateScriptsFileExistsException(_options.OutputPath);

            bool appendingToNonEmpty = _append && File.Exists(_options.OutputPath) && new FileInfo(_options.OutputPath).Length > 0;
            if (!appendingToNonEmpty)
            {
                await using var empty = new FileStream(_options.OutputPath, FileMode.Create, FileAccess.Write, FileShare.None);
                byte[] preamble = _format.Encoding.CreateEncoding().GetPreamble();
                if (preamble.Length > 0)
                    await empty.WriteAsync(preamble, cancellationToken).ConfigureAwait(false);
            }
            _committed = true;
            return;
        }

        if (_options.FileMode == GenerateScriptsFileMode.OneFilePerObject)
            Directory.CreateDirectory(_options.OutputPath);

        await CommitStagedFilesAsync(cancellationToken).ConfigureAwait(false);
        _committed = true;
    }

    public async Task CommitPartialAsync()
    {
        if (_aborted || _committed)
            return;

        CloseActiveWriter();
        if (_files.Count == 0)
        {
            CleanupStagingDirectory();
            return;
        }

        if (_options.FileMode == GenerateScriptsFileMode.OneFilePerObject)
            Directory.CreateDirectory(_options.OutputPath);

        await CommitStagedFilesAsync(CancellationToken.None).ConfigureAwait(false);
        _committed = true;
    }

    public void Abort()
    {
        if (_aborted)
            return;
        _aborted = true;
        _inBatch = false;
        _batchHasContent = false;
        _normalizer.Reset();
        CloseActiveWriter();

        if (_stageUntilComplete)
        {
            foreach (var file in _files.Values)
                TryDeleteFile(file.WorkingPath);
            CleanupStagingDirectory();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CloseActiveWriter();
        if (!_committed)
            Abort();
        else
            CleanupStagingDirectory();
    }

    private void EnsureTargetWriter(GenerateScriptsUnitHeader unit)
    {
        string finalPath = _options.FileMode == GenerateScriptsFileMode.SingleFile
            ? _options.OutputPath
            : Path.Combine(_options.OutputPath, GenerateScriptsFileTarget.GetFileName(unit));

        if (_activeFile is not null && string.Equals(_activeFile.FinalPath, finalPath, StringComparison.Ordinal) && _activeWriter is not null)
            return;

        CloseActiveWriter();

        bool isNewInRun = !_files.TryGetValue(finalPath, out var state);
        if (isNewInRun)
        {
            if (!_append && !_overwrite && File.Exists(finalPath))
                throw new GenerateScriptsFileExistsException(finalPath);

            bool targetHasContent = _append && File.Exists(finalPath) && new FileInfo(finalPath).Length > 0;
            string workingPath;
            if (_stageUntilComplete)
            {
                workingPath = AllocateStagingPath(finalPath);
            }
            else
            {
                if (_options.FileMode == GenerateScriptsFileMode.OneFilePerObject)
                    Directory.CreateDirectory(_options.OutputPath);
                workingPath = finalPath;
            }

            state = new TargetFileState(finalPath, workingPath, targetHasContent);
            _files[finalPath] = state;
        }

        bool appendStream;
        Encoding encoding;
        if (isNewInRun)
        {
            appendStream = !_stageUntilComplete && state!.AppendToExistingNonEmpty;
            encoding = state!.AppendToExistingNonEmpty
                ? CreateNoBomEncoding(_format.Encoding)
                : _format.Encoding.CreateEncoding();
        }
        else
        {
            appendStream = true;
            encoding = CreateNoBomEncoding(_format.Encoding);
        }

        var stream = new FileStream(
            state!.WorkingPath,
            appendStream ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            StreamBufferSize);
        _activeWriter = new StreamWriter(stream, encoding, StreamBufferSize, leaveOpen: false);
        _activeFile = state;

        // In one-file-per-object mode, prepend the current USE statement the first time a file is opened.
        if (isNewInRun &&
            _options.FileMode == GenerateScriptsFileMode.OneFilePerObject &&
            unit.Kind != GenerateScriptsUnitKind.DatabaseContext &&
            !string.IsNullOrWhiteSpace(_currentContextStatement))
        {
            WriteLiteralBatch(_currentContextStatement);
        }
    }

    private void WriteLiteralBatch(string batch)
    {
        string trimmed = batch.Trim('\r', '\n');
        if (trimmed.Trim().Length == 0 || _activeWriter is null || _activeFile is null)
            return;

        if (_activeFile.HasWrittenBatch)
            _activeWriter.Write(_format.NewLine);
        _activeWriter.Write(GenerateScriptsGenerationResult.NormalizeLineEndings(trimmed, _format.NewLine));
        _activeWriter.Write(_format.NewLine);
        _activeWriter.Write(_batchSeparator);
        _activeWriter.Write(_format.NewLine);
        _activeFile.HasWrittenBatch = true;
    }

    private void WritePiece(ReadOnlySpan<char> piece)
    {
        if (piece.IsEmpty || _activeWriter is null || _activeFile is null)
            return;

        if (!_batchHasContent)
        {
            _batchHasContent = true;
            if (_activeFile.HasWrittenBatch)
                _activeWriter.Write(_format.NewLine);
        }
        _activeWriter.Write(piece);
    }

    private async Task CommitStagedFilesAsync(CancellationToken cancellationToken)
    {
        if (!_stageUntilComplete)
            return;

        foreach (var file in _files.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(file.WorkingPath))
                continue;

            bool appendNow = _append && File.Exists(file.FinalPath) && new FileInfo(file.FinalPath).Length > 0;
            if (appendNow)
            {
                await using var source = new FileStream(file.WorkingPath, FileMode.Open, FileAccess.Read, FileShare.Read, StreamBufferSize);
                await using var destination = new FileStream(file.FinalPath, FileMode.Append, FileAccess.Write, FileShare.None, StreamBufferSize);
                await source.CopyToAsync(destination, StreamBufferSize, cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
                TryDeleteFile(file.WorkingPath);
            }
            else
            {
                File.Move(file.WorkingPath, file.FinalPath, overwrite: true);
            }
            file.CommittedPreviously = true;
        }
        CleanupStagingDirectory();
    }

    private string AllocateStagingPath(string finalPath)
    {
        if (_options.FileMode == GenerateScriptsFileMode.SingleFile)
        {
            string? dir = Path.GetDirectoryName(finalPath);
            string baseDir = !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : Path.GetTempPath();
            return Path.Combine(baseDir, $".{Path.GetFileName(finalPath)}.{Guid.NewGuid():N}.tsdm-tmp");
        }

        if (_stagingDirectory is null)
        {
            string? parent = Path.GetDirectoryName(_options.OutputPath);
            string baseDir = !string.IsNullOrEmpty(parent) && Directory.Exists(parent) ? parent : Path.GetTempPath();
            _stagingDirectory = Path.Combine(baseDir, $".tsdm-gs-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_stagingDirectory);
        }
        return Path.Combine(_stagingDirectory, Path.GetFileName(finalPath));
    }

    private void CloseActiveWriter()
    {
        if (_activeWriter is not null)
        {
            _activeWriter.Flush();
            _activeWriter.Dispose();
            _activeWriter = null;
        }
        _activeFile = null;
    }

    private void CleanupStagingDirectory()
    {
        if (_stagingDirectory is null)
            return;
        try
        {
            if (Directory.Exists(_stagingDirectory))
                Directory.Delete(_stagingDirectory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _stagingDirectory = null;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static Encoding CreateNoBomEncoding(TextFileEncoding encoding) => encoding.CodePage switch
    {
        65001 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false),
        1200 => new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false),
        1201 => new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false),
        _ => encoding.CreateEncoding()
    };

    private sealed class TargetFileState(string finalPath, string workingPath, bool appendToExistingNonEmpty)
    {
        public string FinalPath { get; } = finalPath;
        public string WorkingPath { get; } = workingPath;
        public bool AppendToExistingNonEmpty { get; } = appendToExistingNonEmpty;
        public bool HasWrittenBatch { get; set; }
        public bool CommittedPreviously { get; set; }
    }
}
