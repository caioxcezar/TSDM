using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryTabNamePolicyTests
{
    [Theory]
    [InlineData("AW_Top5_Customers", "AW_Top5_Customers")]
    [InlineData("  Monthly Sales  ", "Monthly Sales")]
    [InlineData("SQLQuery1.sql", "SQLQuery1.sql")]
    [InlineData("Report (2026) - v1.2", "Report (2026) - v1.2")]
    [InlineData("Vendas_SãoPaulo", "Vendas_SãoPaulo")]
    public void QE001_07_ValidTabNames_AreAcceptedAndTrimmed(string input, string expected)
    {
        Assert.True(QueryTabNamePolicy.IsValid(input));
        Assert.True(QueryTabNamePolicy.TryNormalize(input, out var normalized, out var error));
        Assert.Equal(expected, normalized);
        Assert.Equal(QueryTabNameValidationError.None, error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void QE001_07_EmptyOrWhitespaceTabNames_AreRejected(string? input)
    {
        Assert.False(QueryTabNamePolicy.IsValid(input));
        Assert.False(QueryTabNamePolicy.TryNormalize(input, out var normalized, out var error));
        Assert.Equal(string.Empty, normalized);
        Assert.Equal(QueryTabNameValidationError.Empty, error);
    }

    [Theory]
    [InlineData("Sales?Report")]
    [InlineData("Sales\\Report")]
    [InlineData("Sales/Report")]
    [InlineData("Sales:Report")]
    [InlineData("Sales*Report")]
    [InlineData("Sales\"Report")]
    [InlineData("Sales<Report")]
    [InlineData("Sales>Report")]
    [InlineData("?")]
    [InlineData("Line1\nLine2")]
    [InlineData("Null\0Char")]
    public void QE001_07_ForbiddenCharacters_AreRejected(string input)
    {
        Assert.False(QueryTabNamePolicy.IsValid(input));
        Assert.False(QueryTabNamePolicy.TryNormalize(input, out var normalized, out var error));
        Assert.Equal(string.Empty, normalized);
        Assert.Equal(QueryTabNameValidationError.InvalidCharacters, error);
    }
}
