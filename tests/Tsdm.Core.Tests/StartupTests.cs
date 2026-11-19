using Xunit;

namespace Tsdm.Core.Tests;

public class StartupTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/path")]
    public void XdgPaths_UseHomeDefaultsForMissingOrRelativeValues(string? value)
    {
        var paths = AppPaths.Resolve("/home/test", _ => value);
        Assert.Equal(new AppPaths("/home/test/.config/tsdm", "/home/test/.local/share/tsdm",
            "/home/test/.cache/tsdm", "/home/test/.local/state/tsdm"), paths);
    }

    [Fact]
    public void XdgPaths_HonorEachAbsoluteOverride()
    {
        var paths = AppPaths.Resolve("/home/test", key => "/" + key);
        Assert.Equal(new AppPaths("/XDG_CONFIG_HOME/tsdm", "/XDG_DATA_HOME/tsdm",
            "/XDG_CACHE_HOME/tsdm", "/XDG_STATE_HOME/tsdm"), paths);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActivityLog_AppendsToDefaultOrExplicitFile(bool explicitFile)
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            var file = explicitFile ? Path.Combine(home.FullName, "custom.log") : Path.Combine(paths.State, "activity.log");
            string[] args = explicitFile ? ["-log", file] : ["-log"];
            Assert.Null(ActivityLog.Open([], paths));
            using (var log = ActivityLog.Open(args, paths))
                log!.WriteLine("first");
            using (var log = ActivityLog.Open(args, paths))
                log!.WriteLine("second");
            Assert.Equal(["first", "second"], File.ReadAllLines(file));
        }
        finally
        {
            home.Delete(true);
        }
    }
}
