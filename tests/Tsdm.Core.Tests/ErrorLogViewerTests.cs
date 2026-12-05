using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ErrorLogViewerTests
{
    private static readonly ErrorLogEntry[] Entries =
    [
        new(new DateTime(2026, 12, 5, 9, 30, 1, 250), "Server", "SQL Server is starting at normal priority base."),
        new(new DateTime(2026, 12, 5, 9, 30, 2, 0), "spid12s", "Starting up database 'master'."),
        new(new DateTime(2026, 12, 5, 9, 31, 0, 0), "Logon", "Login failed for user 'app'.")
    ];

    [Fact]
    public void OE004_ErrorLogEntry_FormatsDateSourceAndMessage()
    {
        Assert.Equal(
            "2026-12-05 09:30:01.25  Server  SQL Server is starting at normal priority base.",
            ErrorLogViewer.FormatEntry(Entries[0]));
    }

    [Fact]
    public void OE004_ErrorLogText_HasOneLinePerEntryInServerOrder()
    {
        var lines = ErrorLogViewer.FormatText(Entries).Split('\n');

        Assert.Equal(3, lines.Length);
        Assert.EndsWith("Login failed for user 'app'.", lines[2], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData("   ", 3)]
    [InlineData("STARTING", 2)]
    [InlineData("logon", 1)]
    [InlineData("2026-12-05 09:30", 2)]
    [InlineData("no such text", 0)]
    public void OE004_FilterBox_MatchesDateSourceOrMessageIgnoringCase(string? filter, int expected)
    {
        Assert.Equal(expected, ErrorLogViewer.Filter(Entries, filter).Count);
    }

    [Fact]
    public void OE004_ViewLog_UsesTheNodeArchiveNumber()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        var archive = Create(root, ObjectExplorerServerCatalog.CreateErrorLogNodes([3])[0]);
        var current = Create(root, ObjectExplorerServerCatalog.CreateErrorLogNodes([0])[0]);

        Assert.Equal(3, ErrorLogViewer.GetArchiveNumber(archive));
        Assert.Equal(0, ErrorLogViewer.GetArchiveNumber(current));
        Assert.Null(ErrorLogViewer.GetArchiveNumber(root));
    }

    private static ObjectExplorerNode Create(ObjectExplorerNode parent, ObjectExplorerNodeDescriptor descriptor) => new(
        owner: null,
        parent: parent,
        connection: parent.Connection,
        kind: descriptor.Kind,
        folderKind: descriptor.FolderKind,
        nodeKey: descriptor.Key,
        text: descriptor.Text,
        hasLazyChildren: false,
        supportsFiltering: false,
        objectId: descriptor.ObjectId);

    private sealed class StubConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
