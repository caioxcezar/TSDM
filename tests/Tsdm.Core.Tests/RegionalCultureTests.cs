using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>R-02: money and float results follow the numeric locale (RS-001 §5, §10).</summary>
public class RegionalCultureTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static Func<string, string?> Environment(params (string Name, string Value)[] variables) =>
        name => variables.FirstOrDefault(variable => variable.Name == name).Value;

    [Fact]
    public void RS001_EnglishUiWithBrazilianNumbers_UsesDecimalComma()
    {
        var culture = RegionalCulture.Apply(English,
            Environment(("LANG", "en_US.UTF-8"), ("LC_NUMERIC", "pt_BR.UTF-8")));
        Assert.Equal("1234,56", 1234.56m.ToString("0.00##", culture));
        Assert.Equal("1,5", 1.5.ToString("R", culture));
        // Only numbers change: dates and the culture name stay with the starting culture.
        Assert.Equal("en-US", culture.Name);
        Assert.Equal(English.DateTimeFormat.ShortDatePattern, culture.DateTimeFormat.ShortDatePattern);
    }

    [Fact]
    public void RS001_LcAllOverridesLcNumericAndLang()
    {
        var culture = RegionalCulture.Apply(English,
            Environment(("LANG", "pt_BR.UTF-8"), ("LC_NUMERIC", "pt_BR.UTF-8"), ("LC_ALL", "en_GB.UTF-8")));
        Assert.Equal(".", culture.NumberFormat.NumberDecimalSeparator);
    }

    [Fact]
    public void RS001_LangAloneDecidesWhenNoCategoryIsSet()
    {
        var culture = RegionalCulture.Apply(English, Environment(("LANG", "de_DE.UTF-8"), ("LC_ALL", "")));
        Assert.Equal(",", culture.NumberFormat.NumberDecimalSeparator);
    }

    [Theory]
    [InlineData("C")]
    [InlineData("C.UTF-8")]
    [InlineData("POSIX")]
    public void RS001_PosixLocale_UsesInvariantNumbers(string name)
    {
        var brazilian = CultureInfo.GetCultureInfo("pt-BR");
        var culture = RegionalCulture.Apply(brazilian, Environment(("LC_NUMERIC", name)));
        Assert.Equal(".", culture.NumberFormat.NumberDecimalSeparator);
        Assert.Equal("pt-BR", culture.Name);
    }

    [Theory]
    [InlineData("pt_BR.UTF-8@euro", "pt-BR")]
    [InlineData("de_DE@euro", "de-DE")]
    [InlineData("fr_FR", "fr-FR")]
    public void FromPosixName_DropsEncodingAndModifier(string name, string expected) =>
        Assert.Equal(expected, RegionalCulture.FromPosixName(name)?.Name);

    [Fact]
    public void UnknownOrMissingLocale_KeepsTheStartingCulture()
    {
        Assert.Same(English, RegionalCulture.Apply(English, Environment()));
        Assert.Same(English, RegionalCulture.Apply(English, Environment(("LC_NUMERIC", "xx_QQ.UTF-8"))));
    }
}
