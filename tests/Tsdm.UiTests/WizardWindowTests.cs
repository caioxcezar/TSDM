using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class WizardWindowTests
{
    [AvaloniaFact]
    public async Task DLG002_WizardShowsCurrentStepAndFooter_AndPreservesVisitedPageEdits()
    {
        var edit = new TextBox();
        var wizard = new WizardWindow("Sample wizard",
            [new("Introduction", edit, () => !string.IsNullOrEmpty(edit.Text)),
             new("Summary", new TextBlock(), () => true)],
            "Execution", (_, _) => Task.CompletedTask);
        var owner = new Window();
        owner.Show();

        try
        {
            var dismissed = wizard.ShowDialog(owner);
            var sidebar = Find<StackPanel>(wizard, "WizardSteps");
            var footer = Find<StackPanel>(wizard, "WizardFooter");
            var sidebarPanel = Assert.IsType<Border>(Assert.IsType<ScrollViewer>(sidebar.Parent).Parent);
            Assert.Equal(0, Grid.GetColumn(sidebarPanel));
            Assert.Equal(2, Grid.GetRow(Assert.IsType<Border>(footer.Parent)));
            Assert.Equal(new[] { "WizardPrevious", "WizardNext", "WizardFinish", "WizardCancel" },
                footer.Children.Select(child => child.Name));
            AssertCurrent(wizard, "Introduction");
            Assert.Empty(sidebar.Children.OfType<HyperlinkButton>());

            var next = Find<Button>(wizard, "WizardNext");
            var previous = Find<Button>(wizard, "WizardPrevious");
            Assert.False(previous.IsEnabled);
            Assert.False(next.IsEnabled);
            Assert.False(Find<Button>(wizard, "WizardFinish").IsEnabled);
            edit.Text = "Keep this value";
            wizard.RefreshValidation();
            Assert.True(next.IsEnabled);
            Click(next);
            AssertCurrent(wizard, "Summary");
            Assert.True(previous.IsEnabled);

            var visited = Assert.Single(sidebar.Children.OfType<HyperlinkButton>());
            Assert.Equal("Introduction", visited.Content);
            Click(visited);
            AssertCurrent(wizard, "Introduction");
            Assert.Equal("Keep this value", edit.Text);
            Click(next);
            Click(previous);
            AssertCurrent(wizard, "Introduction");

            Click(Find<Button>(wizard, "WizardCancel"));
            await dismissed;
            Assert.False(wizard.IsVisible);
        }
        finally
        {
            wizard.Close();
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG002_WizardFinishRunsOnce_UpdatesActionAndClosesAfterCompletion()
    {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource<IProgress<WizardProgress>>();
        var count = 0;
        var wizard = new WizardWindow("Sample wizard", [new("Summary", new TextBlock(), () => true)],
            "Execution", async (progress, _) =>
            {
                count++;
                started.SetResult(progress);
                await release.Task;
                progress.Report(new WizardProgress(100, "action", new WizardAction("Sample action", WizardActionStatus.Success)));
            });
        var owner = new Window();
        owner.Show();

        try
        {
            var dismissed = wizard.ShowDialog(owner);
            var finish = Find<Button>(wizard, "WizardFinish");
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);
            var progress = await started.Task;
            AssertCurrent(wizard, "Execution");
            Assert.False(next.IsEnabled);
            Assert.False(finish.IsEnabled);
            Click(finish);
            Assert.Equal(1, count);
            progress.Report(new WizardProgress(35, "action", new WizardAction("Sample action", WizardActionStatus.InProgress)));

            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                Assert.Equal(35, Find<ProgressBar>(wizard, "WizardProgress").Value),
                Avalonia.Threading.DispatcherPriority.Background);
            release.SetResult();
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.ApplicationIdle);

            Assert.True(finish.IsEnabled);
            Assert.Equal(100, Find<ProgressBar>(wizard, "WizardProgress").Value);
            Assert.Single(wizard.GetLogicalDescendants().OfType<TextBlock>(), text => text.Text == "Sample action");
            Assert.Contains(wizard.GetLogicalDescendants().OfType<TextBlock>(), text => text.Text == "✓  Success");
            Click(finish);
            await dismissed;
        }
        finally
        {
            release.TrySetResult();
            wizard.Close();
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG002_WizardErrorOpensErrorDialogWithoutDetails(bool useEmptyDetails)
    {
        var action = useEmptyDetails
            ? new WizardAction("Sample action", WizardActionStatus.Error, [])
            : new WizardAction("Sample action", WizardActionStatus.Error);
        var wizard = new WizardWindow("Sample wizard",
            [new("Summary", new TextBlock(), () => true)], "Execution",
            (progress, _) =>
            {
                progress.Report(new WizardProgress(100, "action", action));
                return Task.CompletedTask;
            });
        var owner = new Window();
        owner.Show();

        try
        {
            var dismissed = wizard.ShowDialog(owner);
            Click(Find<Button>(wizard, "WizardFinish"));
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { },
                Avalonia.Threading.DispatcherPriority.ApplicationIdle);

            var result = Assert.Single(wizard.GetLogicalDescendants().OfType<HyperlinkButton>(),
                link => AutomationProperties.GetName(link) == "Error");
            Click(result);

            var dialog = Assert.IsType<ErrorDialog>(Assert.Single(wizard.OwnedWindows));
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(),
                text => text.Text == "Sample action");
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(),
                text => text.Text == "↳  No error details were provided.");
            dialog.Close();

            Click(Find<Button>(wizard, "WizardFinish"));
            await dismissed;
        }
        finally
        {
            wizard.Close();
            owner.Close();
        }
    }

    private static void AssertCurrent(Window wizard, string title)
    {
        var row = Find<Border>(wizard, "WizardCurrentStep");
        var text = Assert.IsType<TextBlock>(row.Child);
        Assert.Equal(title, text.Text);
        Assert.Equal("Current step", AutomationProperties.GetItemStatus(text));
        Assert.Equal(3, row.BorderThickness.Left);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
