using System.Text;

namespace Tsdm.Core;

/// <summary>Line-ending convention of a text document (QE-001 §7, §10).</summary>
public enum LineEndingStyle
{
    Lf,
    CrLf,
    Cr
}

/// <summary>Character encoding and BOM presence of a text document (QE-001 §7).</summary>
public readonly record struct TextFileEncoding(int CodePage, bool HasBom)
{
    static TextFileEncoding() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Default encoding for new files (QE-001 §7 Saving 3 †, §10).</summary>
    public static readonly TextFileEncoding Utf8Bom = new(65001, true);

    public static readonly TextFileEncoding Utf8 = new(65001, false);
    public static readonly TextFileEncoding Utf16Le = new(1200, true);
    public static readonly TextFileEncoding Utf16Be = new(1201, true);

    /// <summary>Default fallback encoding when a file has no BOM and is not valid UTF-8 (QE-001 §7 Opening files 3 †).</summary>
    public static readonly TextFileEncoding Windows1252 = new(1252, false);

    public Encoding CreateEncoding() => CodePage switch
    {
        65001 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: HasBom, throwOnInvalidBytes: false),
        1200 => new UnicodeEncoding(bigEndian: false, byteOrderMark: HasBom, throwOnInvalidBytes: false),
        1201 => new UnicodeEncoding(bigEndian: true, byteOrderMark: HasBom, throwOnInvalidBytes: false),
        _ => Encoding.GetEncoding(CodePage)
    };
}

/// <summary>Detected or chosen encoding and line-ending format of a text file (QE-001 §7, §10).</summary>
public sealed record TextFileFormat(
    TextFileEncoding Encoding,
    LineEndingStyle LineEnding,
    bool HasMixedLineEndings = false)
{
    /// <summary>Default format for newly created files on Linux (QE-001 §7 Saving 3 †, §10).</summary>
    public static readonly TextFileFormat Default = new(TextFileEncoding.Utf8Bom, LineEndingStyle.Lf);

    public string NewLine => LineEnding switch
    {
        LineEndingStyle.CrLf => "\r\n",
        LineEndingStyle.Cr => "\r",
        _ => "\n"
    };
}

/// <summary>Result of decoding raw file bytes into text and its detected format.</summary>
public sealed record DecodedTextFile(string Text, TextFileFormat Format);

/// <summary>Detects encoding and line endings when opening files and preserves them on save
/// (QE-001 §7 Opening files 3, Saving 3, §10).</summary>
public static class TextFileCodec
{
    /// <summary>Files larger than this show a warning that IntelliSense and outlining are off
    /// (QE-001 §7 Opening files 5 †).</summary>
    public const long LargeFileWarningBytes = 10L * 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly UTF8Encoding LenientUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
    private static readonly UnicodeEncoding Utf16LeNoBom = new(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: false);
    private static readonly UnicodeEncoding Utf16BeNoBom = new(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: false);

    static TextFileCodec() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Decodes <paramref name="bytes"/> using QE-001 §7 detection order:
    /// BOM (UTF-8, UTF-16 LE/BE) → valid UTF-8 → <paramref name="fallbackEncoding"/> (default Windows-1252).</summary>
    public static DecodedTextFile Decode(
        ReadOnlySpan<byte> bytes,
        TextFileEncoding? fallbackEncoding = null,
        LineEndingStyle defaultLineEnding = LineEndingStyle.Lf)
    {
        TextFileEncoding encoding;
        string text;

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            encoding = TextFileEncoding.Utf8Bom;
            text = LenientUtf8.GetString(bytes[3..]);
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = TextFileEncoding.Utf16Le;
            text = Utf16LeNoBom.GetString(bytes[2..]);
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = TextFileEncoding.Utf16Be;
            text = Utf16BeNoBom.GetString(bytes[2..]);
        }
        else if (TryDecodeStrictUtf8(bytes, out var utf8Text))
        {
            encoding = TextFileEncoding.Utf8;
            text = utf8Text;
        }
        else
        {
            encoding = fallbackEncoding ?? TextFileEncoding.Windows1252;
            text = encoding.CreateEncoding().GetString(bytes);
        }

        var (lineEnding, mixed) = DetectLineEnding(text, defaultLineEnding);
        return new DecodedTextFile(text, new TextFileFormat(encoding, lineEnding, mixed));
    }

    /// <summary>Encodes <paramref name="text"/> using <paramref name="format"/>, emitting the BOM
    /// when <see cref="TextFileEncoding.HasBom"/> is true.</summary>
    public static byte[] Encode(string text, TextFileFormat format, bool preserveExistingLineEndings = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(format);

        var output = preserveExistingLineEndings ? text : text.ReplaceLineEndings(format.NewLine);
        var encoding = format.Encoding.CreateEncoding();
        var preamble = encoding.GetPreamble();
        var bodyCount = encoding.GetByteCount(output);
        var result = new byte[preamble.Length + bodyCount];
        preamble.CopyTo(result, 0);
        encoding.GetBytes(output, 0, output.Length, result, preamble.Length);
        return result;
    }

    public static async Task<DecodedTextFile> ReadAsync(
        Stream stream,
        TextFileEncoding? fallbackEncoding = null,
        LineEndingStyle defaultLineEnding = LineEndingStyle.Lf,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Decode(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), fallbackEncoding, defaultLineEnding);
    }

    public static async Task WriteAsync(
        Stream stream,
        string text,
        TextFileFormat format,
        bool preserveExistingLineEndings = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var bytes = Encode(text, format, preserveExistingLineEndings);
        if (stream.CanSeek)
            stream.SetLength(0);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public static (LineEndingStyle Style, bool HasMixed) DetectLineEnding(
        string text,
        LineEndingStyle defaultLineEnding = LineEndingStyle.Lf)
    {
        ArgumentNullException.ThrowIfNull(text);
        LineEndingStyle? first = null;
        var mixed = false;

        for (var i = 0; i < text.Length; i++)
        {
            LineEndingStyle found;
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    found = LineEndingStyle.CrLf;
                    i++;
                }
                else
                {
                    found = LineEndingStyle.Cr;
                }
            }
            else if (text[i] == '\n')
            {
                found = LineEndingStyle.Lf;
            }
            else
            {
                continue;
            }

            if (first is null)
            {
                first = found;
            }
            else if (first.Value != found)
            {
                mixed = true;
                break;
            }
        }

        return (first ?? defaultLineEnding, mixed);
    }

    private static bool TryDecodeStrictUtf8(ReadOnlySpan<byte> bytes, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }
}
