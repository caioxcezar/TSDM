using System.Buffers;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Tsdm.Core;

/// <summary>Disk-backed, append-only store for the display values of one result set
/// (QE-006 §7 Memory protection). Rows live in a temporary file. Memory holds a sparse
/// page index, the page being written and a byte-bounded cache of decoded pages, so a
/// result of any length can be scrolled without holding it in memory. Rows can be read
/// while appends continue. All members are thread-safe.</summary>
public sealed class ResultRowStore : IDisposable
{
    /// <summary>Most rows written to the file as one page.</summary>
    public const int RowsPerPage = 64;

    /// <summary>A page is written once its encoded size reaches this many bytes, even
    /// before it holds <see cref="RowsPerPage"/> rows.</summary>
    public const int PageBytes = 256 * 1024;

    /// <summary>Default estimated size of the decoded pages kept in memory.</summary>
    public const long DefaultCacheBytes = 8L * 1024 * 1024;

    private const UnixFileMode DirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    // Estimated managed size of one string beyond its characters, and of one array slot.
    private const int StringOverhead = 24;
    private const int SlotSize = 8;

    private readonly Lock _sync = new();
    private readonly FileStream _file;
    private readonly SafeFileHandle _handle;
    private readonly long _cacheBudget;
    private readonly List<int> _pageFirstRows = [];
    private readonly List<long> _pageOffsets = [];
    private readonly Dictionary<int, LinkedListNode<CachedPage>> _cache = [];
    private readonly LinkedList<CachedPage> _recent = new();
    private ArrayBufferWriter<byte> _tail = new(PageBytes);
    private int _tailFirstRow;
    private int _tailRows;
    private long _length;
    private long _cachedBytes;
    private bool _disposed;

    private ResultRowStore(FileStream file, int columnCount, long cacheBytes)
    {
        _file = file;
        _handle = file.SafeFileHandle;
        FilePath = file.Name;
        ColumnCount = columnCount;
        _cacheBudget = cacheBytes;
    }

    public string FilePath { get; }

    public int ColumnCount { get; }

    /// <summary>Rows appended so far.</summary>
    public int Count
    {
        get
        {
            lock (_sync)
                return _tailFirstRow + _tailRows;
        }
    }

    /// <summary>Creates a store under <c>$XDG_CACHE_HOME/tsdm/results</c>, or under
    /// <c>$TMPDIR/tsdm</c> when the cache directory cannot be used (QE-006 §10).</summary>
    public static ResultRowStore Create(AppPaths paths, int columnCount, long cacheBytes = DefaultCacheBytes) =>
        Create(StoreDirectories(paths), columnCount, cacheBytes);

    /// <summary>Creates the store's file in the first directory that accepts it. The
    /// directory is created with mode 0700 and the file with mode 0600.</summary>
    internal static ResultRowStore Create(IReadOnlyList<string> directories, int columnCount, long cacheBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnCount);
        ArgumentOutOfRangeException.ThrowIfNegative(cacheBytes);
        return new ResultRowStore(CreateTemporaryFile(directories, bufferSize: 0), columnCount, cacheBytes);
    }

    internal static string[] StoreDirectories(AppPaths paths) =>
        [Path.Combine(paths.Cache, "results"), Path.Combine(Path.GetTempPath(), "tsdm")];

    internal static FileStream CreateTemporaryFile(IReadOnlyList<string> directories, int bufferSize)
    {
        Exception? failure = null;
        foreach (var directory in directories)
        {
            try
            {
                var options = new FileStreamOptions
                {
                    Mode = System.IO.FileMode.CreateNew,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.None,
                    Options = FileOptions.DeleteOnClose | FileOptions.RandomAccess,
                    BufferSize = bufferSize
                };
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(directory);
                }
                else
                {
                    Directory.CreateDirectory(directory, DirectoryMode);
                    options.UnixCreateMode = FileMode;
                }
                return new FileStream(Path.Combine(directory, $"{Guid.NewGuid():N}.rows"), options);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failure = ex;
            }
        }
        throw failure ?? new IOException("No directory was given for the result store.");
    }

    public void Append(IReadOnlyList<string?> cells)
    {
        if (cells.Count != ColumnCount)
            throw new ArgumentException($"Expected {ColumnCount} cells, got {cells.Count}.", nameof(cells));
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            foreach (var cell in cells)
                Encode(_tail, cell);
            _tailRows++;
            if (_tailRows == RowsPerPage || _tail.WrittenCount >= PageBytes)
                WriteTail();
        }
    }

    /// <summary>Returns the cells of a row. The list is shared with the cache and must not
    /// be changed.</summary>
    public IReadOnlyList<string?> Read(int row)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _tailFirstRow + _tailRows);
            if (row >= _tailFirstRow)
                return Decode(_tail.WrittenSpan, row - _tailFirstRow + 1)[^1];
            int page = _pageFirstRows.BinarySearch(row);
            if (page < 0)
                page = ~page - 1;
            return Load(page).Rows[row - _pageFirstRows[page]];
        }
    }

    /// <summary>Closes and deletes the file and drops the cached pages.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            _cache.Clear();
            _recent.Clear();
            _cachedBytes = 0;
            _file.Dispose();
            try
            {
                File.Delete(FilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // DeleteOnClose already removed it; nothing else holds the name.
            }
        }
    }

    private void WriteTail()
    {
        RandomAccess.Write(_handle, _tail.WrittenSpan, _length);
        _pageFirstRows.Add(_tailFirstRow);
        _pageOffsets.Add(_length);
        _length += _tail.WrittenCount;
        _tailFirstRow += _tailRows;
        _tailRows = 0;
        // Do not keep a buffer that grew for one very large row.
        if (_tail.Capacity > 2 * PageBytes)
            _tail = new ArrayBufferWriter<byte>(PageBytes);
        else
            _tail.ResetWrittenCount();
    }

    private CachedPage Load(int page)
    {
        if (_cache.TryGetValue(page, out var node))
        {
            _recent.Remove(node);
            _recent.AddFirst(node);
            return node.Value;
        }
        long start = _pageOffsets[page];
        int size = checked((int)((page + 1 < _pageOffsets.Count ? _pageOffsets[page + 1] : _length) - start));
        int rows = (page + 1 < _pageFirstRows.Count ? _pageFirstRows[page + 1] : _tailFirstRow) - _pageFirstRows[page];
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        string?[][] decoded;
        try
        {
            var bytes = buffer.AsSpan(0, size);
            for (int read = 0; read < size;)
            {
                int count = RandomAccess.Read(_handle, bytes[read..], start + read);
                if (count == 0)
                    throw new EndOfStreamException($"Result store {FilePath} ended inside page {page}.");
                read += count;
            }
            decoded = Decode(bytes, rows);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        var cached = new CachedPage(page, decoded, Estimate(decoded));
        _cache[page] = _recent.AddFirst(cached);
        _cachedBytes += cached.Bytes;
        // Keep the page just loaded even when it alone exceeds the budget.
        while (_cachedBytes > _cacheBudget && _recent.Last is { } oldest && oldest != _recent.First)
        {
            _recent.RemoveLast();
            _cache.Remove(oldest.Value.Page);
            _cachedBytes -= oldest.Value.Bytes;
        }
        return cached;
    }

    private string?[][] Decode(ReadOnlySpan<byte> bytes, int rows)
    {
        var result = new string?[rows][];
        int position = 0;
        for (int row = 0; row < rows; row++)
        {
            var cells = new string?[ColumnCount];
            for (int column = 0; column < cells.Length; column++)
            {
                uint marker = ReadVarint(bytes, ref position);
                if (marker == 0)
                    continue;
                int length = checked((int)(marker - 1));
                cells[column] = Encoding.UTF8.GetString(bytes.Slice(position, length));
                position += length;
            }
            result[row] = cells;
        }
        return result;
    }

    // NULL is marker 0; a value of n UTF-8 bytes is marker n + 1 followed by the bytes.
    private static void Encode(ArrayBufferWriter<byte> output, string? cell)
    {
        if (cell is null)
        {
            WriteVarint(output, 0);
            return;
        }
        int length = Encoding.UTF8.GetByteCount(cell);
        WriteVarint(output, (uint)length + 1);
        Encoding.UTF8.GetBytes(cell, output.GetSpan(length));
        output.Advance(length);
    }

    private static void WriteVarint(ArrayBufferWriter<byte> output, uint value)
    {
        var span = output.GetSpan(5);
        int count = 0;
        while (value >= 0x80)
        {
            span[count++] = (byte)(value | 0x80);
            value >>= 7;
        }
        span[count++] = (byte)value;
        output.Advance(count);
    }

    private static uint ReadVarint(ReadOnlySpan<byte> bytes, ref int position)
    {
        uint value = 0;
        for (int shift = 0; ; shift += 7)
        {
            byte next = bytes[position++];
            value |= (uint)(next & 0x7F) << shift;
            if (next < 0x80)
                return value;
        }
    }

    private static long Estimate(string?[][] rows)
    {
        long bytes = 0;
        foreach (var cells in rows)
        {
            bytes += StringOverhead + (long)SlotSize * cells.Length;
            foreach (var cell in cells)
                if (cell is not null)
                    bytes += StringOverhead + 2L * cell.Length;
        }
        return bytes;
    }

    private sealed record CachedPage(int Page, string?[][] Rows, long Bytes);
}
