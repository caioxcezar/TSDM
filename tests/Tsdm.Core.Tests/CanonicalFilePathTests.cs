using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class CanonicalFilePathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tsdm-canonical-" + Guid.NewGuid().ToString("N"));

    public CanonicalFilePathTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Resolve_MatchesFileSymlinkAndTarget()
    {
        var realFile = Path.Combine(_root, "orders.sql");
        File.WriteAllText(realFile, "SELECT 1;");
        var linkFile = Path.Combine(_root, "orders-link.sql");
        File.CreateSymbolicLink(linkFile, realFile);

        Assert.Equal(CanonicalFilePath.Resolve(realFile), CanonicalFilePath.Resolve(linkFile));
        Assert.True(CanonicalFilePath.Equals(realFile, linkFile));
    }

    [Fact]
    public void Resolve_MatchesParentDirectorySymlinkAndTarget()
    {
        var realDir = Path.Combine(_root, "real");
        Directory.CreateDirectory(realDir);
        var realFile = Path.Combine(realDir, "query.sql");
        File.WriteAllText(realFile, "SELECT 1;");

        var linkDir = Path.Combine(_root, "linked");
        Directory.CreateSymbolicLink(linkDir, realDir);
        var viaLink = Path.Combine(linkDir, "query.sql");

        Assert.Equal(CanonicalFilePath.Resolve(realFile), CanonicalFilePath.Resolve(viaLink));
        Assert.True(CanonicalFilePath.Equals(realFile, viaLink));
    }

    [Fact]
    public void Resolve_NonExistentFileStillResolvesExistingParentSymlink()
    {
        var realDir = Path.Combine(_root, "real");
        Directory.CreateDirectory(realDir);
        var linkDir = Path.Combine(_root, "linked");
        Directory.CreateSymbolicLink(linkDir, realDir);

        var expected = CanonicalFilePath.Resolve(Path.Combine(realDir, "future.sql"));
        var actual = CanonicalFilePath.Resolve(Path.Combine(linkDir, "future.sql"));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Equals_IsCaseSensitiveOnLinux()
    {
        if (OperatingSystem.IsWindows())
            return;

        var lower = Path.Combine(_root, "query.sql");
        var upper = Path.Combine(_root, "Query.sql");
        Assert.False(CanonicalFilePath.Equals(lower, upper));
    }
}
