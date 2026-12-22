using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class HierarchyIdTextTests
{
    [Theory]
    // [MS-SSCLRT] §3.2, Example 1 and Example 2.
    [InlineData("58", "/1/")]
    [InlineData("59FB0540", "/1/-2.18/")]
    [InlineData("", "/")]
    public void RS001_DecodesSpecificationExamples(string hex, string expected) =>
        Assert.Equal(expected, HierarchyIdText.Decode(Convert.FromHexString(hex)));

    [Theory]
    // Bytes SQL Server 2022 produced for the first and last label of every range.
    [InlineData("1000000000000110", "/-281479271682120/")]
    [InlineData("13FFF7FFFFDFBBF0", "/-4294971465/")]
    [InlineData("140000000220", "/-4294971464/")]
    [InlineData("17FFFFBF77E0", "/-4169/")]
    [InlineData("180044", "/-4168/")]
    [InlineData("1BEEFC", "/-73/")]
    [InlineData("2088", "/-72/")]
    [InlineData("2DF8", "/-9/")]
    [InlineData("3880", "/-8/")]
    [InlineData("3F80", "/-1/")]
    [InlineData("48", "/0/")]
    [InlineData("78", "/3/")]
    [InlineData("84", "/4/")]
    [InlineData("9C", "/7/")]
    [InlineData("A2", "/8/")]
    [InlineData("BE", "/15/")]
    [InlineData("C110", "/16/")]
    [InlineData("DBF0", "/79/")]
    [InlineData("E00440", "/80/")]
    [InlineData("EEEFC0", "/1103/")]
    [InlineData("F00088", "/1104/")]
    [InlineData("F7DDF8", "/5199/")]
    [InlineData("F80000000220", "/5200/")]
    [InlineData("FBFFFFBF77E0", "/4294972495/")]
    [InlineData("FC00000000000110", "/4294972496/")]
    [InlineData("FFFFF7FFFFDFBBF0", "/281479271683151/")]
    public void RS001_DecodesEveryRangeBoundaryAsTheServerEncodesIt(string hex, string expected) =>
        Assert.Equal(expected, HierarchyIdText.Decode(Convert.FromHexString(hex)));

    [Fact]
    public void RS001_LabelRangesAreContiguousAndSizedByTheirValueBits()
    {
        var ranges = HierarchyIdText.Ranges;
        for (var i = 0; i < ranges.Count; i++)
        {
            var range = ranges[i];
            Assert.Equal(range.Maximum - range.Minimum + 1, 1L << range.ValueBits);
            if (i > 0)
                Assert.Equal(ranges[i - 1].Maximum + 1, range.Minimum);
        }
    }

    [Fact]
    public void RS001_LabelPrefixesArePrefixFree()
    {
        foreach (var a in HierarchyIdText.Ranges)
        {
            foreach (var b in HierarchyIdText.Ranges)
            {
                if (!ReferenceEquals(a, b))
                    Assert.False(b.Prefix.StartsWith(a.Prefix, StringComparison.Ordinal), $"{a.Prefix} prefixes {b.Prefix}");
            }
        }
    }

    [Theory]
    // L1=01, O1=01, F1=0, then only padding: the level never ends.
    [InlineData("50")]
    // L=111111 needs a 48-bit O field, but the value ends after 2 bits.
    [InlineData("FF")]
    // L=000010 matches no range.
    [InlineData("08")]
    // L=110 (16..79), O=00, then the fixed 0 anti-ambiguity bit is 1.
    [InlineData("C51000")]
    public void RS001_MalformedValuesAreRejected(string hex) =>
        Assert.Throws<FormatException>(() => HierarchyIdText.Decode(Convert.FromHexString(hex)));
}
