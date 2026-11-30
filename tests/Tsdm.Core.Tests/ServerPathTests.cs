using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ServerPathTests
{
    [Fact]
    public void DLG005_11_LinuxPathSplitsIntoRootAndComponents()
    {
        var path = ServerPath.Parse("/var/opt/mssql/data/")!;

        Assert.Equal("/", path.Root);
        Assert.Equal('/', path.Separator);
        Assert.Equal(["var", "opt", "mssql", "data"], path.Components);
        Assert.Equal("/var/opt/mssql/data", path.Append("/var/opt/mssql", "data"));
        Assert.Equal("/var", path.Append("/", "var"));
    }

    [Fact]
    public void DLG005_11_WindowsDrivePathKeepsBackslashSyntax()
    {
        var path = ServerPath.Parse(@"C:\Program Files\Microsoft SQL Server\MSSQL16.MSSQLSERVER\MSSQL\DATA")!;

        Assert.Equal(@"C:\", path.Root);
        Assert.Equal('\\', path.Separator);
        Assert.Equal(["Program Files", "Microsoft SQL Server", "MSSQL16.MSSQLSERVER", "MSSQL", "DATA"], path.Components);
        Assert.Equal(@"C:\Data", path.Append(@"C:\", "Data"));
        Assert.Equal(@"C:\Data\Logs", path.Append(@"C:\Data", "Logs"));
        Assert.Equal(["Data"], ServerPath.Parse("D:/Data")!.Components);
        Assert.Equal(@"D:\", ServerPath.Parse(@"d:\data")!.Root);
    }

    [Fact]
    public void DLG005_11_UncPathUsesShareAsRoot()
    {
        var path = ServerPath.Parse(@"\\files\sql\backups")!;

        Assert.Equal(@"\\files\sql\", path.Root);
        Assert.Equal(["backups"], path.Components);
    }

    [Theory]
    [InlineData("")]
    [InlineData("data")]
    [InlineData(@"C:relative")]
    [InlineData(@"\\server")]
    public void DLG005_11_RelativeOrIncompletePathsDoNotParse(string text) =>
        Assert.Null(ServerPath.Parse(text));

    [Fact]
    public void DLG005_11_NameRulesFollowServerSyntax()
    {
        var linux = ServerPath.Parse("/")!;
        var windows = ServerPath.Parse(@"C:\")!;

        Assert.True(linux.IsEntryName("Back:up?.bak"));
        Assert.False(linux.IsEntryName("a/b"));
        Assert.False(windows.IsEntryName("a:b"));
        Assert.False(windows.IsEntryName(@"a\b"));
        Assert.False(linux.IsEntryName(".."));
        Assert.False(linux.IsEntryName(" "));

        Assert.Equal(0, windows.NameComparer.Compare("DATA", "data"));
        Assert.NotEqual(0, linux.NameComparer.Compare("DATA", "data"));
        Assert.True(windows.Matches("*.bak", "SHOP.BAK"));
        Assert.False(linux.Matches("*.bak", "SHOP.BAK"));
        Assert.True(linux.Matches("*.*", "README"));
    }

    [Fact]
    public void DLG005_11_BrowseStartsAtTypedPathOrServerDefault()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(NewDatabaseDefaults.Fallback with
        {
            DefaultDataPath = "/srv/data",
            DefaultLogPath = "/srv/log"
        });
        var data = model.Files[0];
        var log = model.Files[1];

        data.Path = "/mnt/fast/";
        Assert.Equal(["mnt", "fast"], model.BrowseLocation(data).Components);

        data.Path = "relative";
        Assert.Equal(["srv", "data"], model.BrowseLocation(data).Components);

        log.Path = string.Empty;
        Assert.Equal(["srv", "log"], model.BrowseLocation(log).Components);
    }
}
