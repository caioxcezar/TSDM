using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TextFileCodecTests
{
    [Fact]
    public void Decode_Utf8WithBomAndLf_RoundTripsByteIdentically()
    {
        var original = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)
            .GetPreamble()
            .Concat(Encoding.UTF8.GetBytes("SELECT N'café';\nSELECT 2;\n"))
            .ToArray();

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Utf8Bom, decoded.Format.Encoding);
        Assert.Equal(LineEndingStyle.Lf, decoded.Format.LineEnding);
        Assert.False(decoded.Format.HasMixedLineEndings);
        Assert.Equal("SELECT N'café';\nSELECT 2;\n", decoded.Text);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format));
    }

    [Theory]
    [InlineData("\r\n", LineEndingStyle.CrLf)]
    [InlineData("\n", LineEndingStyle.Lf)]
    [InlineData("\r", LineEndingStyle.Cr)]
    public void QE001_08_Decode_Utf16LeWithBom_RoundTripsByteIdentically(string nl, LineEndingStyle expectedStyle)
    {
        var encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        var text = $"SELECT N'café — 日本語';{nl}SELECT 42;{nl}";
        var original = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Utf16Le, decoded.Format.Encoding);
        Assert.Equal(expectedStyle, decoded.Format.LineEnding);
        Assert.Equal(text, decoded.Text);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format));
    }

    [Fact]
    public void Decode_Utf16BeWithBom_RoundTripsByteIdentically()
    {
        var encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        var text = "SELECT N'olá';\r\nGO\r\n";
        var original = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Utf16Be, decoded.Format.Encoding);
        Assert.Equal(LineEndingStyle.CrLf, decoded.Format.LineEnding);
        Assert.Equal(text, decoded.Text);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format));
    }

    [Fact]
    public void Decode_ValidUtf8WithoutBom_RoundTripsByteIdentically()
    {
        var original = Encoding.UTF8.GetBytes("SELECT N'ação';\n");

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Utf8, decoded.Format.Encoding);
        Assert.Equal(LineEndingStyle.Lf, decoded.Format.LineEnding);
        Assert.Equal("SELECT N'ação';\n", decoded.Text);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format));
    }

    [Fact]
    public void Decode_InvalidUtf8WithoutBom_FallsBackToWindows1252AndRoundTrips()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var win1252 = Encoding.GetEncoding(1252);
        var original = win1252.GetBytes("SELECT 'café €';\r\nSELECT 1;\r\n");

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Windows1252, decoded.Format.Encoding);
        Assert.Equal(LineEndingStyle.CrLf, decoded.Format.LineEnding);
        Assert.Equal("SELECT 'café €';\r\nSELECT 1;\r\n", decoded.Text);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format));
    }

    [Fact]
    public void Decode_SingleLineWithoutNewLine_DefaultsToLf()
    {
        var original = Encoding.UTF8.GetBytes("SELECT 1;");

        var decoded = TextFileCodec.Decode(original);

        Assert.Equal(TextFileEncoding.Utf8, decoded.Format.Encoding);
        Assert.Equal(LineEndingStyle.Lf, decoded.Format.LineEnding);
        Assert.False(decoded.Format.HasMixedLineEndings);
    }

    [Fact]
    public void Encode_NormalizesNewLinesToDetectedLineEndingStyle()
    {
        var format = new TextFileFormat(TextFileEncoding.Utf8, LineEndingStyle.CrLf);
        var bytes = TextFileCodec.Encode("SELECT 1;\nSELECT 2;\r\n", format);
        Assert.Equal("SELECT 1;\r\nSELECT 2;\r\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Decode_DetectsMixedLineEndingsAndPreservesWhenRequested()
    {
        var original = Encoding.UTF8.GetBytes("SELECT 1;\r\nSELECT 2;\n");

        var decoded = TextFileCodec.Decode(original);

        Assert.True(decoded.Format.HasMixedLineEndings);
        Assert.Equal(LineEndingStyle.CrLf, decoded.Format.LineEnding);
        Assert.Equal(original, TextFileCodec.Encode(decoded.Text, decoded.Format, preserveExistingLineEndings: true));
    }

    [Fact]
    public void DefaultFormat_IsUtf8WithBomAndLf()
    {
        Assert.Equal(TextFileEncoding.Utf8Bom, TextFileFormat.Default.Encoding);
        Assert.Equal(LineEndingStyle.Lf, TextFileFormat.Default.LineEnding);
        var bytes = TextFileCodec.Encode("SELECT 1;\r\n", TextFileFormat.Default);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("SELECT 1;\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public void TextEncodingCatalog_ListsStandardEncodingsAndSingleByteCodePages()
    {
        var options = TextEncodingCatalog.GetAvailableOptions();

        Assert.True(options.Count > 5);
        Assert.Equal(TextFileEncoding.Utf8Bom, options[0].Encoding);
        Assert.Equal(TextFileEncoding.Utf8, options[1].Encoding);
        Assert.Equal(TextFileEncoding.Utf16Le, options[2].Encoding);
        Assert.Equal(TextFileEncoding.Utf16Be, options[3].Encoding);
        Assert.Equal(TextFileEncoding.Windows1252, options[4].Encoding);
        Assert.Contains(options, o => o.Encoding.CodePage == 28591);
    }

    [Fact]
    public void TextEncodingCatalog_Apply_PreservesOrReplacesLineEndingStyle()
    {
        var initial = new TextFileFormat(TextFileEncoding.Utf8Bom, LineEndingStyle.CrLf, HasMixedLineEndings: true);

        var keepCurrent = TextEncodingCatalog.Apply(initial, TextFileEncoding.Utf8, LineEndingOption.CurrentSetting);
        Assert.Equal(TextFileEncoding.Utf8, keepCurrent.Encoding);
        Assert.Equal(LineEndingStyle.CrLf, keepCurrent.LineEnding);
        Assert.True(keepCurrent.HasMixedLineEndings);

        var unixLf = TextEncodingCatalog.Apply(initial, TextFileEncoding.Utf8, LineEndingOption.Lf);
        Assert.Equal(TextFileEncoding.Utf8, unixLf.Encoding);
        Assert.Equal(LineEndingStyle.Lf, unixLf.LineEnding);
        Assert.False(unixLf.HasMixedLineEndings);

        var encoded = TextFileCodec.Encode("SELECT 1;\r\nSELECT 2;\r\n", unixLf);
        Assert.Equal("SELECT 1;\nSELECT 2;\n", Encoding.UTF8.GetString(encoded));
        Assert.DoesNotContain((byte)0x0D, encoded);
    }
}
