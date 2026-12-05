using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class QuerySessionVersionTests
{
    [Theory]
    [InlineData("14.00.3465", 14)]
    [InlineData("15.00.4382", 15)]
    [InlineData("16.00.4175", 16)]
    [InlineData("17.00.1000", 17)]
    [InlineData("16", 16)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("0.1", null)]
    [InlineData("unknown", null)]
    public void ParseEngineMajorVersionExtractsLeadingMajorNumber(string? serverVersion, int? expected) =>
        Assert.Equal(expected, QuerySession.ParseEngineMajorVersion(serverVersion));
}

public class QuerySessionConnectionFactsTests
{
    [Theory]
    [InlineData("TRUE", true)]
    [InlineData("true", true)]
    [InlineData("FALSE", false)]
    [InlineData(" FALSE ", false)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void SH008_ParseEncryptOptionMapsConnectionPropertyValue(string? value, bool? expected) =>
        Assert.Equal(expected, QuerySession.ParseEncryptOption(value));
}
