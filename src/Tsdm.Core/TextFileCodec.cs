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

    public static readonly TextFileEncoding Iso88591 = new(28591, false);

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

/// <summary>Line-ending selection in Advanced Save Options (QE-001 §7 Saving 2).</summary>
public enum LineEndingOption
{
    CurrentSetting,
    CrLf,
    Cr,
    Lf
}

/// <summary>An encoding choice presented in Advanced Save Options (QE-001 §7 Saving 2).</summary>
public sealed record TextEncodingOption(TextFileEncoding Encoding, string DisplayName);

/// <summary>Catalog of encodings offered by Advanced Save Options: UTF-8 (with/without signature),
/// UTF-16 LE/BE, Windows-1252, and all other single-byte code pages provided by the runtime
/// (QE-001 §7 Saving 2).</summary>
public static class TextEncodingCatalog
{
    static TextEncodingCatalog() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static readonly Lazy<IReadOnlyList<TextEncodingOption>> Options = new(BuildOptions);

    public static IReadOnlyList<TextEncodingOption> GetAvailableOptions() => Options.Value;

    public static TextEncodingOption FindOrCreate(TextFileEncoding encoding)
    {
        foreach (var option in Options.Value)
        {
            if (option.Encoding == encoding)
                return option;
        }

        try
        {
            var resolved = encoding.CreateEncoding();
            return new TextEncodingOption(encoding, $"{resolved.EncodingName} - Codepage {encoding.CodePage}");
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return new TextEncodingOption(encoding, $"Codepage {encoding.CodePage}");
        }
    }

    /// <summary>Settings value of an encoding: the code page, with <c>-bom</c> when a UTF-8 signature is written
    /// (DLG-010 Environment ▸ Documents "Save encoding").</summary>
    public static string ToSettingValue(TextFileEncoding encoding) =>
        encoding.CodePage == 65001 && encoding.HasBom
            ? "65001-bom"
            : encoding.CodePage.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Parses a value written by <see cref="ToSettingValue"/>; null when it names no offered encoding.</summary>
    public static TextFileEncoding? FromSettingValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        foreach (var option in Options.Value)
        {
            if (string.Equals(ToSettingValue(option.Encoding), value.Trim(), StringComparison.OrdinalIgnoreCase))
                return option.Encoding;
        }
        return null;
    }

    /// <summary>True when every character of <paramref name="text"/> round-trips through <paramref name="encoding"/>.</summary>
    public static bool CanEncode(string text, TextFileEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (encoding.CodePage is 65001 or 1200 or 1201)
            return true;
        try
        {
            var strict = Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            strict.GetByteCount(text);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>Applies an Advanced Save Options selection to an existing file format.</summary>
    public static TextFileFormat Apply(TextFileFormat current, TextFileEncoding encoding, LineEndingOption lineEnding)
    {
        ArgumentNullException.ThrowIfNull(current);
        return lineEnding switch
        {
            LineEndingOption.CurrentSetting => current with { Encoding = encoding },
            LineEndingOption.CrLf => new TextFileFormat(encoding, LineEndingStyle.CrLf, HasMixedLineEndings: false),
            LineEndingOption.Cr => new TextFileFormat(encoding, LineEndingStyle.Cr, HasMixedLineEndings: false),
            LineEndingOption.Lf => new TextFileFormat(encoding, LineEndingStyle.Lf, HasMixedLineEndings: false),
            _ => current with { Encoding = encoding }
        };
    }

    private static IReadOnlyList<TextEncodingOption> BuildOptions()
    {
        var list = new List<TextEncodingOption>
        {
            new(TextFileEncoding.Utf8Bom, "Unicode (UTF-8 with signature) - Codepage 65001"),
            new(TextFileEncoding.Utf8, "Unicode (UTF-8 without signature) - Codepage 65001"),
            new(TextFileEncoding.Utf16Le, "Unicode (UTF-16 LE) - Codepage 1200"),
            new(TextFileEncoding.Utf16Be, "Unicode (UTF-16 BE) - Codepage 1201"),
            new(TextFileEncoding.Windows1252, "Western European (Windows) - Codepage 1252")
        };

        var seen = new HashSet<int> { 65001, 1200, 1201, 1252 };
        var extras = new List<TextEncodingOption>();
        foreach (var info in Encoding.GetEncodings())
        {
            if (!seen.Add(info.CodePage))
                continue;
            try
            {
                var enc = info.GetEncoding();
                if (!enc.IsSingleByte)
                    continue;
                extras.Add(new TextEncodingOption(
                    new TextFileEncoding(info.CodePage, HasBom: false),
                    $"{info.DisplayName} - Codepage {info.CodePage}"));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // Skip encodings unavailable on this runtime.
            }
        }

        extras.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
        list.AddRange(extras);
        return list;
    }
}

/// <summary>Result of decoding raw file bytes into text and its detected format.</summary>
public sealed record DecodedTextFile(string Text, TextFileFormat Format);

/// <summary>Resolves DLG-010 Text Editor ▸ File Defaults and UTF-8 auto-detection from <see cref="SettingsStore"/>.</summary>
public static class TextFileDefaults
{
    public static TextFileEncoding ToEncoding(DefaultFileEncodingOption option) => option switch
    {
        DefaultFileEncodingOption.Utf8 => TextFileEncoding.Utf8,
        DefaultFileEncodingOption.Utf16Le => TextFileEncoding.Utf16Le,
        DefaultFileEncodingOption.Utf16Be => TextFileEncoding.Utf16Be,
        DefaultFileEncodingOption.Windows1252 => TextFileEncoding.Windows1252,
        _ => TextFileEncoding.Utf8Bom
    };

    public static TextFileEncoding ToEncoding(FallbackFileEncodingOption option) => option switch
    {
        FallbackFileEncodingOption.Utf8 => TextFileEncoding.Utf8,
        FallbackFileEncodingOption.Iso88591 => TextFileEncoding.Iso88591,
        FallbackFileEncodingOption.Utf16Le => TextFileEncoding.Utf16Le,
        FallbackFileEncodingOption.Utf16Be => TextFileEncoding.Utf16Be,
        _ => TextFileEncoding.Windows1252
    };

    public static LineEndingStyle ToLineEnding(DefaultLineEndingOption option) => option switch
    {
        DefaultLineEndingOption.CrLf => LineEndingStyle.CrLf,
        _ => LineEndingStyle.Lf
    };

    public static TextFileFormat GetDefaultFormat(SettingsStore? settings)
    {
        if (settings == null)
            return TextFileFormat.Default;
        var encoding = ToEncoding(settings.Get(SettingsStore.EditorDefaultFileEncoding));
        var lineEnding = ToLineEnding(settings.Get(SettingsStore.EditorDefaultLineEndings));
        return encoding == TextFileFormat.Default.Encoding && lineEnding == TextFileFormat.Default.LineEnding
            ? TextFileFormat.Default
            : new TextFileFormat(encoding, lineEnding);
    }

    public static TextFileEncoding GetFallbackEncoding(SettingsStore? settings) =>
        settings == null
            ? TextFileEncoding.Windows1252
            : ToEncoding(settings.Get(SettingsStore.EditorFallbackFileEncoding));

    public static bool GetAutoDetectUtf8WithoutSignature(SettingsStore? settings) =>
        settings?.Get(SettingsStore.EditorAutoDetectUtf8WithoutSignature) ?? true;
}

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
    /// BOM (UTF-8, UTF-16 LE/BE) → valid UTF-8 (when <paramref name="autoDetectUtf8WithoutSignature"/> is true)
    /// → <paramref name="fallbackEncoding"/> (default Windows-1252).</summary>
    public static DecodedTextFile Decode(
        ReadOnlySpan<byte> bytes,
        TextFileEncoding? fallbackEncoding = null,
        LineEndingStyle defaultLineEnding = LineEndingStyle.Lf,
        bool autoDetectUtf8WithoutSignature = true)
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
        else if (autoDetectUtf8WithoutSignature && TryDecodeStrictUtf8(bytes, out var utf8Text))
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
        bool autoDetectUtf8WithoutSignature = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Decode(
            buffer.GetBuffer().AsSpan(0, (int)buffer.Length),
            fallbackEncoding,
            defaultLineEnding,
            autoDetectUtf8WithoutSignature);
    }

    public static Task<DecodedTextFile> ReadAsync(
        Stream stream,
        SettingsStore? settings,
        CancellationToken cancellationToken = default)
    {
        var defaults = TextFileDefaults.GetDefaultFormat(settings);
        return ReadAsync(
            stream,
            TextFileDefaults.GetFallbackEncoding(settings),
            defaults.LineEnding,
            TextFileDefaults.GetAutoDetectUtf8WithoutSignature(settings),
            cancellationToken);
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

    /// <summary>Converts every CR LF, CR and LF in <paramref name="text"/> to <paramref name="style"/>,
    /// leaving other separators untouched (DLG-010 "Check for consistent line endings on load").</summary>
    public static string NormalizeLineEndings(string text, LineEndingStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        var newLine = new TextFileFormat(TextFileEncoding.Utf8, style).NewLine;
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                builder.Append(newLine);
            }
            else if (c == '\n')
            {
                builder.Append(newLine);
            }
            else
            {
                builder.Append(c);
            }
        }
        return builder.ToString();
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
