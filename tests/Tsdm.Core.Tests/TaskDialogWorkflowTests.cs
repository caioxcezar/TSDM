using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TaskDialogWorkflowTests
{
    private static readonly TaskDialogConnection Facts =
        new("srv01", "sa", "17.0", "Developer", 55, "SQL", "TRUE", "Latin1_General_CI_AS");

    [Fact]
    public void ChangeTracker_TracksModifiedValuesAndClearsWhenRevertedToInitial()
    {
        var tracker = new TaskDialogChangeTracker();
        var notifications = 0;
        tracker.Changed += (_, _) => notifications++;

        tracker.SetInitial("RecoveryModel", "FULL");
        Assert.False(tracker.HasChanges);
        Assert.False(tracker.IsChanged("RecoveryModel"));
        Assert.Equal(0, notifications);

        tracker.SetValue("RecoveryModel", "SIMPLE");
        Assert.True(tracker.HasChanges);
        Assert.True(tracker.IsChanged("RecoveryModel"));
        Assert.Equal(["RecoveryModel"], tracker.ChangedKeys);
        Assert.Equal(1, notifications);

        tracker.SetValue("RecoveryModel", "SIMPLE");
        Assert.Equal(1, notifications);

        tracker.SetValue("RecoveryModel", "FULL");
        Assert.False(tracker.HasChanges);
        Assert.False(tracker.IsChanged("RecoveryModel"));
        Assert.Empty(tracker.ChangedKeys);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void ChangeTracker_MarkChangedClearChangeAndReset_UpdateState()
    {
        var tracker = new TaskDialogChangeTracker();
        var notifications = 0;
        tracker.Changed += (_, _) => notifications++;

        tracker.MarkChanged("Files");
        Assert.True(tracker.HasChanges);
        Assert.True(tracker.IsChanged("Files"));
        Assert.Equal(1, notifications);

        tracker.ClearChange("Files");
        Assert.False(tracker.HasChanges);
        Assert.Equal(2, notifications);

        tracker.SetInitial("Name", "Sales");
        tracker.SetValue("Name", "Archive");
        Assert.True(tracker.HasChanges);
        Assert.Equal(3, notifications);

        tracker.Reset();
        Assert.False(tracker.HasChanges);
        Assert.Empty(tracker.ChangedKeys);
        Assert.Equal(4, notifications);
    }

    [Fact]
    public void Workflow_CanScript_ReflectsScriptGeneratorPresence()
    {
        var withoutScript = new TaskDialogWorkflow<FakeSession>(
            _ => Task.FromResult(new TaskDialogSession<FakeSession>(new FakeSession(), Facts, true)),
            (_, _, _) => Task.CompletedTask,
            () => true);
        Assert.False(withoutScript.CanScript);

        var withScript = new TaskDialogWorkflow<FakeSession>(
            _ => Task.FromResult(new TaskDialogSession<FakeSession>(new FakeSession(), Facts, true)),
            (_, _, _) => Task.CompletedTask,
            () => true,
            script: (_, _) => Task.FromResult<string?>("SELECT 1;"));
        Assert.True(withScript.CanScript);
    }

    [Fact]
    public async Task Workflow_GenerateScriptAsync_WithChanges_ReturnsSqlWithoutApplyingOrRefreshing()
    {
        var tracker = new TaskDialogChangeTracker();
        tracker.SetInitial("MaxMemoryMb", 2147483647);
        tracker.SetValue("MaxMemoryMb", 4096);

        var applies = 0;
        var refreshes = 0;
        var session = new TaskDialogSession<FakeSession>(new FakeSession(), Facts, true);
        var workflow = new TaskDialogWorkflow<FakeSession>(
            _ => Task.FromResult(session),
            (_, _, _) =>
            {
                applies++;
                return Task.CompletedTask;
            },
            tracker,
            refresh: () => refreshes++,
            script: (_, _) => Task.FromResult<string?>("EXEC sp_configure N'max server memory (MB)', 4096;\nRECONFIGURE;"));

        var result = await workflow.GenerateScriptAsync(session, CancellationToken.None);

        Assert.True(result.HasAction);
        Assert.Contains("sp_configure", result.Sql, StringComparison.Ordinal);
        Assert.Equal(0, applies);
        Assert.Equal(0, refreshes);
    }

    [Fact]
    public async Task Workflow_GenerateScriptAsync_WithoutChangesOrEmptySql_ReturnsNoAction()
    {
        var tracker = new TaskDialogChangeTracker();
        tracker.SetInitial("Name", "Sales");
        var scriptCalls = 0;
        var session = new TaskDialogSession<FakeSession>(new FakeSession(), Facts, true);
        var workflow = new TaskDialogWorkflow<FakeSession>(
            _ => Task.FromResult(session),
            (_, _, _) => Task.CompletedTask,
            tracker,
            script: (_, _) =>
            {
                scriptCalls++;
                return Task.FromResult<string?>("   ");
            });

        var unchanged = await workflow.GenerateScriptAsync(session, CancellationToken.None);
        Assert.False(unchanged.HasAction);
        Assert.Equal(string.Empty, unchanged.Sql);
        Assert.Equal(0, scriptCalls);

        tracker.SetValue("Name", "Sales2");
        var blank = await workflow.GenerateScriptAsync(session, CancellationToken.None);
        Assert.False(blank.HasAction);
        Assert.Equal(string.Empty, blank.Sql);
        Assert.Equal(1, scriptCalls);
    }

    [Fact]
    public async Task Workflow_GenerateScriptAsync_WithoutGenerator_Throws()
    {
        var session = new TaskDialogSession<FakeSession>(new FakeSession(), Facts, true);
        var workflow = new TaskDialogWorkflow<FakeSession>(
            _ => Task.FromResult(session),
            (_, _, _) => Task.CompletedTask,
            () => true);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            workflow.GenerateScriptAsync(session, CancellationToken.None));
    }

    [Theory]
    [InlineData("Database Properties - Sales", "Database Properties - Sales.sql")]
    [InlineData("Server Properties - srv/01", "Server Properties - srv_01.sql")]
    [InlineData("already.sql", "already.sql")]
    [InlineData("   ", "script.sql")]
    [InlineData(null, "script.sql")]
    public void ScriptFileName_Suggest_SanitizesAndAppendsExtension(string? title, string expected)
    {
        Assert.Equal(expected, TaskDialogScriptFileName.Suggest(title));
    }

    private sealed class FakeSession : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
