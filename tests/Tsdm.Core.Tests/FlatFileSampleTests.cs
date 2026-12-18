using System.Text;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class FlatFileSampleTests
{
    [Theory]
    [InlineData(',', "\r\n")]
    [InlineData(';', "\r")]
    [InlineData('\t', "\n")]
    [InlineData('|', "\r\n")]
    public void P25_DetectsDelimiterAndPreservesQuotedRecords(char separator, string newline)
    {
        var content = $"Id{separator}Name{separator}Note{newline}" +
            $"42{separator}\"Paris{separator} France\"{separator}\"First{newline}second\"{newline}" +
            $"43{separator}\"A \"\"quoted\"\" name\"{separator}{newline}";
        var sample = Read(content);

        Assert.Equal(separator, sample.Format.Delimiter);
        Assert.True(sample.Format.HasHeader);
        Assert.Equal(["Id", "Name", "Note"], sample.Columns.Select(column => column.Name));
        Assert.Equal(["42", $"Paris{separator} France", $"First{newline}second"], sample.PreviewRows[0]);
        Assert.Equal(["43", "A \"quoted\" name", ""], sample.PreviewRows[1]);
        Assert.True(sample.Columns[2].AllowNulls);
    }

    [Fact]
    public void P25_PreviewAndTypeInferenceUseSeparateRowLimits()
    {
        var content = new StringBuilder("Id,Name\n");
        for (int row = 1; row <= 9_999; row++)
            content.Append(FormattableString.Invariant($"{row},Name {row}\n"));
        content.Append("2147483648,\nnot-a-number,Late row\n");

        var sample = Read(content.ToString());

        Assert.Equal(50, sample.PreviewRows.Count);
        Assert.Equal(["1", "Name 1"], sample.PreviewRows[0]);
        Assert.Equal(["50", "Name 50"], sample.PreviewRows[^1]);
        Assert.Equal("bigint", sample.Columns[0].SqlType);
        Assert.True(sample.Columns[1].AllowNulls);
    }

    [Fact]
    public void P25_DetectsFixedWidthAndKeepsShortRows()
    {
        var sample = Read("Id    Full Name   City\r24    Jane Roe    Oslo\r30    John Doe\r");

        Assert.Null(sample.Format.Delimiter);
        Assert.Equal([0, 6, 18], sample.Format.ColumnStarts);
        Assert.Equal(["Id", "Full Name", "City"], sample.Columns.Select(column => column.Name));
        Assert.Equal(["24", "Jane Roe", "Oslo"], sample.PreviewRows[0]);
        Assert.Equal(["30", "John Doe", ""], sample.PreviewRows[1]);
    }

    [Fact]
    public void P25_NumericFirstRecordRemainsDataAndMissingHeadersReceiveNames()
    {
        var sample = Read("18;Eighteen\n20;Twenty");

        Assert.False(sample.Format.HasHeader);
        Assert.Equal(["Column1", "Column2"], sample.Columns.Select(column => column.Name));
        Assert.Equal(["18", "Eighteen"], sample.PreviewRows[0]);
    }

    [Fact]
    public void P25_QuotedRecordCrossingFormatDetectionLimitRemainsWhole()
    {
        var rows = new StringBuilder("Id;Text\n");
        for (int row = 0; row < 198; row++)
            rows.AppendLine("42;Item");
        rows.Append("43;\"Long\nmultiline\"\n44;Last");

        var sample = Read(rows.ToString());
        Assert.Equal(';', sample.Format.Delimiter);
        Assert.Equal("tinyint", sample.Columns[0].SqlType);
    }

    [Theory]
    [InlineData(65001, false)]
    [InlineData(65001, true)]
    [InlineData(1200, true)]
    [InlineData(1201, true)]
    [InlineData(12000, true)]
    [InlineData(12001, true)]
    [InlineData(28591, false)]
    public void P25_RecognizesUnicodeBomUtf8AndLatin1Fallback(int codePage, bool useBom)
    {
        var encoding = Encoding.GetEncoding(codePage);
        var sample = Read("Id;Café\n10;João\n11;Noël", encoding, useBom);

        Assert.Equal(codePage, sample.Format.Encoding.CodePage);
        Assert.Equal("Café", sample.Columns[1].Name);
        Assert.Equal("João", sample.PreviewRows[0][1]);
    }

    [Theory]
    [InlineData("true", "0", "bit")]
    [InlineData("2", "255", "tinyint")]
    [InlineData("-1", "256", "smallint")]
    [InlineData("-32769", "32767", "int")]
    [InlineData("2147483648", "-5", "bigint")]
    [InlineData("-143.0", "0.0001", "decimal(7,4)")]
    [InlineData("999999999999999999999999999999999999.99", ".1", "decimal(38,2)")]
    [InlineData(".10", ".99", "decimal(2,2)")]
    [InlineData("3e9", "-1.2e6", "float")]
    [InlineData("2026-12-18", "1/31/2026", "date")]
    [InlineData("7:08", "10:09:08.1234567", "time")]
    [InlineData("2026-12-18T14:15:16.1234567", "2026-11-22 07:08:09", "datetime2")]
    [InlineData("c8aa91c4-8169-4448-8359-81f7ac517d8c", "b4b20e88-039f-46c8-982d-0e758aa31d7e", "uniqueidentifier")]
    public void P25_InfersSqlTypesFromTheWholeSample(string first, string second, string expected)
    {
        var sample = Read($"Id;Value\n42;{first}\n43;{second}");
        Assert.Equal(expected, sample.Columns[1].SqlType);
    }

    [Theory]
    [InlineData(50, "nvarchar(50)")]
    [InlineData(51, "nvarchar(100)")]
    [InlineData(101, "nvarchar(255)")]
    [InlineData(256, "nvarchar(4000)")]
    [InlineData(4001, "nvarchar(MAX)")]
    public void P25_RoundsTextLengthsUp(int length, string expected)
    {
        var sample = Read($"Id,Name\n42,{new string('a', length)}");
        Assert.Equal(expected, sample.Columns[1].SqlType);
    }

    private static FlatFileSample Read(string text, Encoding? encoding = null, bool useBom = false)
    {
        encoding ??= Encoding.UTF8;
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. useBom ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)]);
            return FlatFileSample.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
