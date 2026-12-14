using System.Xml.Linq;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>SH-001 §10: the Windows build starts without a console window (F-28).</summary>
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
