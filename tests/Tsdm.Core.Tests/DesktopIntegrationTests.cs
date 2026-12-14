using System.Xml.Linq;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>SH-001 §10: the desktop entry registers TSDM for .sql and .sqlplan files and hands
/// the selected files to the command line.</summary>
public class DesktopIntegrationTests
{
    private const string PlanMimeType = "application/x-sqlplan";

    [Fact]
    public void SH001_DesktopEntryRegistersSqlAndSqlplanMimeTypes()
    {
        var entry = ReadDesktopEntry();

        var mimeTypes = entry["MimeType"].Split(';', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("application/sql", mimeTypes);
        Assert.Contains(PlanMimeType, mimeTypes);
        Assert.Equal("Application", entry["Type"]);
        Assert.Equal("org.tsdm.TSDM", entry["Icon"]);
    }

    [Fact]
    public void SH001_DesktopEntryPassesSelectedFilesAsSeparatePaths()
    {
        var exec = ReadDesktopEntry()["Exec"].Split(' ');

        Assert.Equal(["Tsdm.App", "%F"], exec);
    }

    [Fact]
    public void SH001_MimePackageDefinesSqlplanAsXmlByExtension()
    {
        XNamespace ns = "http://www.freedesktop.org/standards/shared-mime-info";
        var package = XDocument.Load(PackagingFile("org.tsdm.TSDM.xml"));

        var type = Assert.Single(package.Root!.Elements(ns + "mime-type"));
        Assert.Equal(PlanMimeType, (string?)type.Attribute("type"));
        Assert.Equal("*.sqlplan", (string?)Assert.Single(type.Elements(ns + "glob")).Attribute("pattern"));
        Assert.Equal("application/xml", (string?)Assert.Single(type.Elements(ns + "sub-class-of")).Attribute("type"));
    }

    [Fact]
    public void SH001_DesktopLaunchKeepsAnExistingFileWithCommasWhole()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s31-");
        try
        {
            var plan = Path.Combine(directory.FullName, "plan, v2.sqlplan");
            var query = Path.Combine(directory.FullName, "a,b.sql");
            File.WriteAllText(plan, "<ShowPlanXML />");
            File.WriteAllText(query, "SELECT 1;");

            var startup = StartupArguments.Parse([plan, query, "x.sql,y.sql"]);

            Assert.Equal([plan, query, "x.sql", "y.sql"], startup.Files);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Dictionary<string, string> ReadDesktopEntry()
    {
        var lines = File.ReadAllLines(PackagingFile("org.tsdm.TSDM.desktop"));
        Assert.Equal("[Desktop Entry]", lines[0]);
        return lines.Skip(1)
            .Where(line => line.Contains('=', StringComparison.Ordinal) && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1]);
    }

    private static string PackagingFile(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
                return Path.Combine(directory.FullName, "packaging", "linux", name);
        }
        throw new DirectoryNotFoundException("Repository root not found.");
    }
}
