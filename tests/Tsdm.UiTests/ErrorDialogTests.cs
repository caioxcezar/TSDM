using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ErrorDialogTests
{
    private static readonly OperationError[] Errors =
    [
        new("The provider rejected the request."),
        new("Database already exists.", 1, new ServerError(1801, 16, 3, "CreateSales", 5), "stack frame"),
        new("An additional server diagnostic.", 1, new ServerError(50000, 16, 1, null, 6))
    ];

    [AvaloniaFact]
    public async Task DLG002_ServerErrorOnOk_ShowsMessageAndNumberAndPreservesOwnerEdits()
    {
        var edit = new TextBox { Text = "Sales" };
        var submit = new Button();
        var owner = new Window { Content = new StackPanel { Children = { edit, submit } } };
        var error = new ErrorDialog("New Database", "Create failed.", Errors);
        Task dismissed = Task.CompletedTask;
        submit.Click += (_, _) => dismissed = error.ShowDialog(owner);

        owner.Show();
        try
        {
            Click(submit);
            Assert.Same(owner, error.Owner);
            Assert.True(error.IsVisible);
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains("Database already exists. (Error: 1801)", StringComparison.Ordinal) == true);

            Click(Find<Button>(error, "ErrorOk"));
            await dismissed;
            Assert.False(error.IsVisible);
            Assert.True(owner.IsVisible);
            Assert.Equal("Sales", edit.Text);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG002_FooterCopiesEntireChainAndTogglesTechnicalDetails()
    {
        var owner = new Window();
        var error = new ErrorDialog(null, "Create failed.", Errors);
        owner.Show();
        try
        {
            var dismissed = error.ShowDialog(owner);
            var help = Find<DropDownButton>(error, "Help");
            var copy = Find<Button>(error, "CopyMessage");
            var toggle = Find<Button>(error, "ToggleDetails");
            var ok = Find<Button>(error, "ErrorOk");
            var details = Find<TextBox>(error, "TechnicalDetails");
            Assert.Equal("TSDM", error.Title);
            Assert.Equal("Help", help.Content);
            Assert.IsType<MenuFlyout>(help.Flyout);
            Assert.Equal("Copy message", copy.Content);
            Assert.Equal("Show details", toggle.Content);
            Assert.Equal("OK", ok.Content);
            Assert.True(ok.IsDefault);
            Assert.False(details.IsVisible);

            Click(copy);
            var clipboard = await error.Clipboard!.TryGetTextAsync();
            Assert.NotNull(clipboard);
            foreach (var fragment in new[] { "Create failed.", "The provider rejected the request.",
                "Database already exists.", "An additional server diagnostic.", "Error: 1801", "stack frame" })
                Assert.Contains(fragment, clipboard, StringComparison.Ordinal);

            Click(toggle);
            Assert.True(details.IsVisible);
            Assert.Equal("Hide details", toggle.Content);
            Assert.NotNull(details.Text);
            Assert.Contains("Severity: 16; State: 3; Line: 5", details.Text, StringComparison.Ordinal);
            Assert.Contains("Procedure: CreateSales", details.Text, StringComparison.Ordinal);
            Assert.Contains("stack frame", details.Text, StringComparison.Ordinal);
            Click(toggle);
            Assert.False(details.IsVisible);
            Assert.Equal("Show details", toggle.Content);

            Click(ok);
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
