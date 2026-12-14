using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ResultsFileTests
{
    [Fact]
    public void RS003_DefaultOptionsUseUtf8WithBomAndPlatformLineEndings()
    {
        var defaults = ResultsFileOptions.Default;

        Assert.Equal(TextFileEncoding.Utf8Bom, defaults.Encoding);
        var expectedLineEnding = OperatingSystem.IsWindows() ? LineEndingStyle.CrLf : LineEndingStyle.Lf;
        Assert.Equal(expectedLineEnding, defaults.LineEnding);
        Assert.Equal(expectedLineEnding == LineEndingStyle.CrLf ? "\r\n" : "\n", defaults.NewLine);
    }

    [Fact]
    public void RS003_WriterEmitsUtf8BomAndNormalizesLineEndings()
    {
        using var stream = new MemoryStream();
        using (var writer = new ResultsFileWriter(stream, new ResultsFileOptions(TextFileEncoding.Utf8Bom, LineEndingStyle.Lf), leaveOpen: true))
        {
            writer.Write("Id\r\n-----------\r1\n");
        }

        var bytes = stream.ToArray();
        Assert.True(bytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        var decoded = Encoding.UTF8.GetString(bytes.AsSpan(3));
        Assert.Equal("Id\n-----------\n1\n", decoded);
    }

    [Theory]
    [InlineData(65001, false, LineEndingStyle.CrLf, "\r\n")]
    [InlineData(1200, true, LineEndingStyle.CrLf, "\r\n")]
    [InlineData(1201, true, LineEndingStyle.Cr, "\r")]
    [InlineData(1252, false, LineEndingStyle.Lf, "\n")]
    public void RS003_WriterRespectsEncodingAndLineEndingSelection(
        int codePage,
        bool hasBom,
        LineEndingStyle lineEnding,
        string expectedNewLine)
    {
        var encoding = new TextFileEncoding(codePage, hasBom);
        var options = new ResultsFileOptions(encoding, lineEnding);
        using var stream = new MemoryStream();
        using (var writer = new ResultsFileWriter(stream, options, leaveOpen: true))
        {
            writer.Write("Name\n----\nCafé\n");
        }

        var bytes = stream.ToArray();
        var runtimeEncoding = encoding.CreateEncoding();
        var preamble = runtimeEncoding.GetPreamble();
        if (hasBom)
        {
            Assert.NotEmpty(preamble);
            Assert.True(bytes.AsSpan().StartsWith(preamble));
        }
        else
        {
            Assert.Empty(preamble);
        }

        var decoded = runtimeEncoding.GetString(bytes.AsSpan(preamble.Length));
        Assert.Equal($"Name{expectedNewLine}----{expectedNewLine}Café{expectedNewLine}", decoded);
    }

    [Fact]
    public void RS003_WriterTruncatesLongerExistingStream()
    {
        using var stream = new MemoryStream();
        stream.Write(Encoding.UTF8.GetBytes("existing report contents that are much longer than the new report"));
        stream.Position = 0;

        using (var writer = new ResultsFileWriter(stream, new ResultsFileOptions(TextFileEncoding.Utf8, LineEndingStyle.Lf), leaveOpen: true))
        {
            writer.Write("ok\n");
        }

        Assert.Equal("ok\n", Encoding.UTF8.GetString(stream.ToArray()));
    }
}
