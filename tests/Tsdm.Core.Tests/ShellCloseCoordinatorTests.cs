using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ShellCloseCoordinatorTests
{
    [Fact]
    public void SH001_NeedsConfirmation_ReturnsFalseWhenNoDocumentNeedsPromptOrCheck()
    {
        CloseDocumentEntry[] docs =
        [
            new("SQLQuery1.sql*", RequiresSavePrompt: false, IsExecuting: false, ShouldCheckOpenTransactions: false),
            new("notes.txt*", RequiresSavePrompt: false, IsExecuting: false, ShouldCheckOpenTransactions: false)
        ];

        Assert.False(ShellCloseCoordinator.NeedsConfirmation(docs));
    }

    [Fact]
    public async Task SH001_10_ConfirmClose_ShowsOneCombinedSavePromptAndCancelAborts()
    {
        var promptCalls = 0;
        IReadOnlyList<string>? promptedItems = null;
        var saved = new List<string>();
        var transactionChecks = 0;

        CloseDocumentEntry[] docs =
        [
            new("SQLQuery1.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { saved.Add("SQLQuery1.sql"); return Task.FromResult(true); },
                ResolveOpenTransactionsAsync: () => { transactionChecks++; return Task.FromResult(true); }),
            new("SQLQuery2.sql*", RequiresSavePrompt: false, IsExecuting: false, ShouldCheckOpenTransactions: false),
            new("SQLQuery3.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { saved.Add("SQLQuery3.sql"); return Task.FromResult(true); },
                ResolveOpenTransactionsAsync: () => { transactionChecks++; return Task.FromResult(true); })
        ];

        var canClose = await ShellCloseCoordinator.ConfirmCloseAsync(docs, items =>
        {
            promptCalls++;
            promptedItems = items;
            return Task.FromResult(SaveChangesDecision.Cancel);
        });

        Assert.False(canClose);
        Assert.Equal(1, promptCalls);
        Assert.Equal(["SQLQuery1.sql*", "SQLQuery3.sql*"], promptedItems);
        Assert.Empty(saved);
        Assert.Equal(0, transactionChecks);
    }

    [Fact]
    public async Task SH001_ConfirmClose_SaveAbortsIfAnyDocumentSaveFailsOrIsCanceled()
    {
        var saved = new List<string>();
        var transactionChecks = 0;

        CloseDocumentEntry[] docs =
        [
            new("SQLQuery1.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { saved.Add("SQLQuery1.sql"); return Task.FromResult(true); },
                ResolveOpenTransactionsAsync: () => { transactionChecks++; return Task.FromResult(true); }),
            new("SQLQuery2.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { saved.Add("SQLQuery2.sql"); return Task.FromResult(false); },
                ResolveOpenTransactionsAsync: () => { transactionChecks++; return Task.FromResult(true); }),
            new("SQLQuery3.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: false,
                SaveAsync: () => { saved.Add("SQLQuery3.sql"); return Task.FromResult(true); })
        ];

        var canClose = await ShellCloseCoordinator.ConfirmCloseAsync(docs, _ => Task.FromResult(SaveChangesDecision.Save));

        Assert.False(canClose);
        Assert.Equal(["SQLQuery1.sql", "SQLQuery2.sql"], saved);
        Assert.Equal(0, transactionChecks);
    }

    [Fact]
    public async Task SH001_ConfirmClose_RunsSaveThenExecutingCancelThenTransactionChecksInOrder()
    {
        var steps = new List<string>();

        CloseDocumentEntry[] docs =
        [
            new("SQLQuery1.sql*", RequiresSavePrompt: true, IsExecuting: true, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { steps.Add("save:1"); return Task.FromResult(true); },
                ConfirmCancelExecutionAsync: () => { steps.Add("cancel:1"); return Task.FromResult(true); },
                ResolveOpenTransactionsAsync: () => { steps.Add("tran:1"); return Task.FromResult(true); }),
            new("SQLQuery2.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                SaveAsync: () => { steps.Add("save:2"); return Task.FromResult(true); },
                ResolveOpenTransactionsAsync: () => { steps.Add("tran:2"); return Task.FromResult(true); })
        ];

        var canClose = await ShellCloseCoordinator.ConfirmCloseAsync(docs, items =>
        {
            steps.Add("prompt:" + string.Join(",", items));
            return Task.FromResult(SaveChangesDecision.Save);
        });

        Assert.True(canClose);
        Assert.Equal(["prompt:SQLQuery1.sql*,SQLQuery2.sql*", "save:1", "save:2", "cancel:1", "tran:1", "tran:2"], steps);
    }

    [Fact]
    public async Task SH001_ConfirmClose_CancelOnTransactionCheckAbortsRemainingChecks()
    {
        var checkedDocs = new List<string>();

        CloseDocumentEntry[] docs =
        [
            new("SQLQuery1.sql*", RequiresSavePrompt: true, IsExecuting: false, ShouldCheckOpenTransactions: true,
                ResolveOpenTransactionsAsync: () => { checkedDocs.Add("1"); return Task.FromResult(false); }),
            new("SQLQuery2.sql*", RequiresSavePrompt: false, IsExecuting: false, ShouldCheckOpenTransactions: true,
                ResolveOpenTransactionsAsync: () => { checkedDocs.Add("2"); return Task.FromResult(true); })
        ];

        var canClose = await ShellCloseCoordinator.ConfirmCloseAsync(docs, _ => Task.FromResult(SaveChangesDecision.Discard));

        Assert.False(canClose);
        Assert.Equal(["1"], checkedDocs);
    }
}
