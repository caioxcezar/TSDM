using System.Xml.Linq;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>SH-001 §10: the Windows build starts without a console window (F-28) and carries the TSDM icon (F-29).</summary>
public class WindowsBuildTests
{
    [Fact]
    public void F28_AppProjectBuildsAGuiExecutable()
    {
        var project = XDocument.Load(RepositoryFile("src", "Tsdm.App", "Tsdm.App.csproj"));

        var outputTypes = project.Descendants("OutputType").Select(element => element.Value).ToList();

        Assert.Equal(["WinExe"], outputTypes);
    }

    [Fact]
    public void F28_MainAttachesToTheParentConsoleBeforeUsingTheConsole()
    {
        var program = File.ReadAllText(RepositoryFile("src", "Tsdm.App", "Program.cs"));

        var main = program.IndexOf("static int Main(", StringComparison.Ordinal);
        var attach = program.IndexOf("ParentConsole.Attach();", StringComparison.Ordinal);

        Assert.True(main >= 0 && attach > main, "Main must call ParentConsole.Attach().");
        Assert.DoesNotContain("Console.", program[main..attach], StringComparison.Ordinal);
    }

    [Fact]
    public void F29_AppProjectGivesTheExecutableTheTsdmIconOnEveryPlatform()
    {
        var project = XDocument.Load(RepositoryFile("src", "Tsdm.App", "Tsdm.App.csproj"));

        var icon = Assert.Single(project.Descendants("ApplicationIcon"));

        Assert.Equal("Assets/AppIcon/tsdm.ico", icon.Value);
        Assert.Null(icon.Attribute("Condition"));
        Assert.Null(icon.Parent!.Attribute("Condition"));
        Assert.True(File.Exists(RepositoryFile("src", "Tsdm.App", "Assets", "AppIcon", "tsdm.ico")));
    }

    private static string RepositoryFile(params string[] parts)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
                return Path.Combine([directory.FullName, .. parts]);
        }
        throw new DirectoryNotFoundException("Repository root not found.");
    }
}
