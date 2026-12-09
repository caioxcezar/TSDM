using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ShellStatusTests
{
    [Fact]
    public void SH005_1_StartsReady()
    {
        using var status = new ShellStatus();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
    }

    [Fact]
    public void SH005_2_IncrementalSearchReportsTextAndMiss_ThenReturnsToReady()
    {
        using var status = new ShellStatus();
        var changes = 0;
        status.Changed += (_, _) => changes++;

        status.ShowIncrementalSearch("sel", found: true);
        Assert.Equal(new ShellStatusMessage(ShellStatusKind.IncrementalSearch, "sel", false), status.Message);
        status.ShowIncrementalSearch("selx", found: false);
        Assert.True(status.Message.NotFound);
        Assert.Equal("selx", status.Message.SearchText);

        status.EndIncrementalSearch();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void P2018_5_FormatSqlSyntaxErrorMessageRevertsToReady()
    {
        var time = new ManualTimeProvider();
        using var status = new ShellStatus(time);

        status.ShowFormatSqlSyntaxErrors();
        Assert.Equal(ShellStatusKind.FormatSqlSyntaxErrors, status.Message.Kind);
        Assert.Equal(ShellStatus.SavedMessageDuration, time.LastDue);
        time.Fire();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
    }

    [Fact]
    public void SH005_ItemsSavedRevertsToReadyAfterFiveSeconds()
    {
        var time = new ManualTimeProvider();
        using var status = new ShellStatus(time);

        status.ShowItemsSaved();
        Assert.Equal(ShellStatusKind.ItemsSaved, status.Message.Kind);
        Assert.Equal(TimeSpan.FromSeconds(5), time.LastDue);

        time.Fire();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
    }

    [Fact]
    public void SH005_ItemsSavedTimerDoesNotOverrideLaterSearchText()
    {
        var time = new ManualTimeProvider();
        using var status = new ShellStatus(time);

        status.ShowItemsSaved();
        status.ShowIncrementalSearch("a", found: true);
        time.Fire();
        Assert.Equal(ShellStatusKind.IncrementalSearch, status.Message.Kind);
    }

    [Fact]
    public void SH005_4_NotificationAddedOnlyWhenOwnerUnfocused_WithBadgeCount()
    {
        var center = new NotificationCenter();
        Assert.False(center.AddIfUnfocused(ownerFocused: true, "Generate Scripts", "done"));
        Assert.Empty(center.Items);
        Assert.Equal(0, center.UnreadCount);

        Assert.True(center.AddIfUnfocused(ownerFocused: false, "Generate Scripts", "done"));
        center.Add("Connection", "lost");
        Assert.Equal(2, center.UnreadCount);
        Assert.Equal(["Connection", "Generate Scripts"], center.Items.Select(item => item.Title));
    }

    [Fact]
    public void SH005_NotificationsMarkReadKeepsItemsAndClearAllRemovesThem()
    {
        var center = new NotificationCenter();
        center.Add("A", "a");
        center.MarkAllRead();
        Assert.Equal(0, center.UnreadCount);
        Assert.Single(center.Items);

        center.Add("B", "b");
        center.ClearAll();
        Assert.Empty(center.Items);
        Assert.Equal(0, center.UnreadCount);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private TimerCallback? _callback;
        private object? _state;

        public TimeSpan LastDue { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _callback = callback;
            _state = state;
            LastDue = dueTime;
            return new Timer(this);
        }

        public void Fire() => _callback?.Invoke(_state);

        private sealed class Timer(ManualTimeProvider owner) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() => owner._callback = null;
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
