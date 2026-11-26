using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ServerPropertiesModelTests
{
    [Fact]
    public void DLG003_2_BuildGeneralEntriesIncludesAllTwelveReadOnlyFields()
    {
        var general = new ServerGeneralProperties(
            Name: "srv01",
            Product: "Microsoft SQL Server Developer Edition (64-bit)",
            OperatingSystem: "Ubuntu 22.04.4 LTS",
            Platform: "Linux (x64)",
            Version: "16.0.4135.4",
            Language: "English (United States)",
            MemoryMb: 32768,
            Processors: 16,
            RootDirectory: "/var/opt/mssql",
            ServerCollation: "SQL_Latin1_General_CP1_CI_AS",
            IsClustered: false,
            IsHadrEnabled: true);

        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ServerPropertiesCategoryGeneral"] = "General",
            ["TaskDetailUnavailable"] = "Unavailable",
            ["ServerPropertiesGeneralName"] = "Name",
            ["ServerPropertiesGeneralNameDescription"] = "Name of the server and instance.",
            ["ServerPropertiesGeneralProduct"] = "Product",
            ["ServerPropertiesGeneralProductDescription"] = "Product description",
            ["ServerPropertiesGeneralOperatingSystem"] = "Operating System",
            ["ServerPropertiesGeneralOperatingSystemDescription"] = "OS description",
            ["ServerPropertiesGeneralPlatform"] = "Platform",
            ["ServerPropertiesGeneralPlatformDescription"] = "Platform description",
            ["ServerPropertiesGeneralVersion"] = "Version",
            ["ServerPropertiesGeneralVersionDescription"] = "Version description",
            ["ServerPropertiesGeneralLanguage"] = "Language",
            ["ServerPropertiesGeneralLanguageDescription"] = "Language description",
            ["ServerPropertiesGeneralMemory"] = "Memory",
            ["ServerPropertiesGeneralMemoryDescription"] = "Memory description",
            ["ServerPropertiesGeneralProcessors"] = "Processors",
            ["ServerPropertiesGeneralProcessorsDescription"] = "Processors description",
            ["ServerPropertiesGeneralRootDirectory"] = "Root Directory",
            ["ServerPropertiesGeneralRootDirectoryDescription"] = "Root Directory description",
            ["ServerPropertiesGeneralServerCollation"] = "Server Collation",
            ["ServerPropertiesGeneralServerCollationDescription"] = "Server Collation description",
            ["ServerPropertiesGeneralIsClustered"] = "Is Clustered",
            ["ServerPropertiesGeneralIsClusteredDescription"] = "Is Clustered description",
            ["ServerPropertiesGeneralIsHadrEnabled"] = "Is HADR Enabled",
            ["ServerPropertiesGeneralIsHadrEnabledDescription"] = "Is HADR Enabled description"
        };

        var entries = ServerPropertiesModel.BuildGeneralEntries(general, key => labels[key]);

        Assert.Equal(12, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor);
            Assert.False(entry.CanReset);
            Assert.Equal("General", entry.Category.Label);
            Assert.False(string.IsNullOrWhiteSpace(entry.Description));
        });

        var byLabel = entries.ToDictionary(entry => entry.Label, entry => entry.Value, StringComparer.Ordinal);
        Assert.Equal("srv01", byLabel["Name"]);
        Assert.Equal("Microsoft SQL Server Developer Edition (64-bit)", byLabel["Product"]);
        Assert.Equal("Ubuntu 22.04.4 LTS", byLabel["Operating System"]);
        Assert.Equal("Linux (x64)", byLabel["Platform"]);
        Assert.Equal("16.0.4135.4", byLabel["Version"]);
        Assert.Equal("English (United States)", byLabel["Language"]);
        Assert.Equal("32768 MB", byLabel["Memory"]);
        Assert.Equal("16", byLabel["Processors"]);
        Assert.Equal("/var/opt/mssql", byLabel["Root Directory"]);
        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", byLabel["Server Collation"]);
        Assert.Equal("False", byLabel["Is Clustered"]);
        Assert.Equal("True", byLabel["Is HADR Enabled"]);
    }

    [Fact]
    public void DLG003_2_RestrictedMissingDmvFieldsRenderUnavailableFallback()
    {
        var restricted = new ServerGeneralProperties(
            Name: "srv01",
            Product: "Microsoft SQL Server Developer Edition (64-bit)",
            OperatingSystem: string.Empty,
            Platform: string.Empty,
            Version: "16.0.4135.4",
            Language: "English (United States)",
            MemoryMb: null,
            Processors: null,
            RootDirectory: string.Empty,
            ServerCollation: "SQL_Latin1_General_CP1_CI_AS",
            IsClustered: false,
            IsHadrEnabled: false);

        var entries = ServerPropertiesModel.BuildGeneralEntries(restricted, key =>
            key == "TaskDetailUnavailable" ? "Unavailable" : key);
        var byId = entries.ToDictionary(entry => entry.Id, entry => entry.Value, StringComparer.Ordinal);

        Assert.Equal("Unavailable", byId["OperatingSystem"]);
        Assert.Equal("Unavailable", byId["Platform"]);
        Assert.Equal("Unavailable", byId["Memory"]);
        Assert.Equal("Unavailable", byId["Processors"]);
        Assert.Equal("Unavailable", byId["RootDirectory"]);
    }

    [Theory]
    [InlineData("Developer Edition (64-bit)", "Microsoft SQL Server Developer Edition (64-bit)")]
    [InlineData("Microsoft SQL Server Standard (64-bit)", "Microsoft SQL Server Standard (64-bit)")]
    [InlineData("", "")]
    public void FormatProductAddsMicrosoftSqlServerPrefixOnce(string input, string expected)
    {
        Assert.Equal(expected, ServerPropertiesModel.FormatProduct(input));
    }

    [Theory]
    [InlineData("Ubuntu", "22.04.4 LTS", "Ubuntu 22.04.4 LTS")]
    [InlineData("Ubuntu 22.04.4 LTS", "22.04.4 LTS", "Ubuntu 22.04.4 LTS")]
    [InlineData("Ubuntu", "", "Ubuntu")]
    [InlineData(null, "22.04", "22.04")]
    public void FormatOperatingSystemCombinesDistributionAndRelease(string? dist, string? release, string expected)
    {
        Assert.Equal(expected, ServerPropertiesModel.FormatOperatingSystem(dist, release));
    }

    [Theory]
    [InlineData("Linux", "Developer Edition (64-bit)", "Linux (x64)")]
    [InlineData("Windows", "Express Edition (32-bit)", "Windows (x86)")]
    [InlineData("Linux (x64)", "Developer Edition (64-bit)", "Linux (x64)")]
    [InlineData("Linux", "", "Linux")]
    public void FormatPlatformAppendsArchitectureFromEdition(string? platform, string? edition, string expected)
    {
        Assert.Equal(expected, ServerPropertiesModel.FormatPlatform(platform, edition));
    }

    [Theory]
    [InlineData("us_english", "English", "English (United States)")]
    [InlineData("Brazilian", "Português (Brasil)", "Português (Brasil)")]
    [InlineData("French", null, "French")]
    public void FormatLanguageMapsUsEnglishAndFallsBackToAlias(string? name, string? alias, string expected)
    {
        Assert.Equal(expected, ServerPropertiesModel.FormatLanguage(name, alias));
    }

    [Theory]
    [InlineData("/var/opt/mssql/", "/var/opt/mssql/data/", "/var/opt/mssql/log/errorlog", "/var/opt/mssql")]
    [InlineData(null, "/var/opt/mssql/data/", null, "/var/opt/mssql")]
    [InlineData(null, null, "/var/opt/mssql/log/errorlog", "/var/opt/mssql")]
    [InlineData(@"C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\", null, null, @"C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL")]
    [InlineData(null, null, null, "")]
    public void DeriveRootDirectoryPrefersSqlPathThenDataPathThenErrorLog(
        string? sqlPath, string? defaultDataPath, string? errorLogFileName, string expected)
    {
        Assert.Equal(expected, ServerPropertiesModel.DeriveRootDirectory(sqlPath, defaultDataPath, errorLogFileName));
    }

    [Fact]
    public void DLG003_3_PageResourceKeysMatchEightDocumentedPages()
    {
        Assert.Equal(
        [
            "ServerPropertiesPageGeneral",
            "ServerPropertiesPageMemory",
            "ServerPropertiesPageProcessors",
            "ServerPropertiesPageSecurity",
            "ServerPropertiesPageConnections",
            "ServerPropertiesPageDatabaseSettings",
            "ServerPropertiesPageAdvanced",
            "ServerPropertiesPagePermissions"
        ], ServerPropertiesModel.PageResourceKeys);
    }
}
