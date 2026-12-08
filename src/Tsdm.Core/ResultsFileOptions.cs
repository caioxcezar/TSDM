using System.Text;

namespace Tsdm.Core;

/// <summary>Encoding and line-ending choices for Results to File (RS-003 §4, §7.4 †, §10 †).</summary>
public sealed record ResultsFileOptions(TextFileEncoding Encoding, LineEndingStyle LineEnding)
{
    /// <summary>Platform default line ending for <c>.rpt</c> files (RS-003 §10 †: LF on Linux).</summary>
    public static LineEndingStyle PlatformDefaultLineEnding =>
        OperatingSystem.IsWindows() ? LineEndingStyle.CrLf : LineEndingStyle.Lf;

    /// <summary>Default Results to File format: UTF-8 with signature and platform default line endings
    /// (RS-003 §7.4 †, §10 †).</summary>
    public static ResultsFileOptions Default => new(TextFileEncoding.Utf8Bom, PlatformDefaultLineEnding);

    /// <summary>Supported line-ending choices in display order.</summary>
    public static IReadOnlyList<LineEndingStyle> LineEndings { get; } =
    [
        LineEndingStyle.Lf,
        LineEndingStyle.CrLf,
        LineEndingStyle.Cr
    ];

    public string NewLine => LineEnding switch
    {
        LineEndingStyle.CrLf => "\r\n",
        LineEndingStyle.Cr => "\r",
        _ => "\n"
    };

    public TextFileFormat ToTextFileFormat() => new(Encoding, LineEnding);
}

/// <summary>Streams formatted Results to File output using the chosen encoding and line-ending style
/// (RS-003 §7.4 †, §10 †).</summary>
public sealed class ResultsFileWriter : IDisposable
{
    private readonly StreamWriter _writer;
    private readonly string _newLine;
    private bool _disposed;

    public ResultsFileWriter(Stream stream, ResultsFileOptions? options = null, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var resolved = options ?? ResultsFileOptions.Default;
        if (stream.CanSeek)
            stream.SetLength(0);
        _newLine = resolved.NewLine;
        _writer = new StreamWriter(stream, resolved.Encoding.CreateEncoding(), bufferSize: -1, leaveOpen: leaveOpen)
        {
            NewLine = _newLine
        };
    }

    /// <summary>Writes <paramref name="text"/> with every line break normalized to the selected line-ending style.</summary>
    public void Write(string text)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrEmpty(text))
            return;
        _writer.Write(text.ReplaceLineEndings(_newLine));
    }

    public void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _writer.Flush();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _writer.Dispose();
    }
}
