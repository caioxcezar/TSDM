using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>C-10 / DLG-001 §7 Connecting 7: expired or must-change SQL login passwords.</summary>
public class ConnectDialogChangePasswordTests
{
    private const string Server = "db.example,1433";
    private const string LoginName = "app_login";
    private const string OldPassword = "Old!secret1";
    private const string NewPassword = "N3w!secret2";
    private const string ServerMessage =
        "Login failed for user 'app_login'. Reason: The password of the account must be changed.";

    [AvaloniaTheory]
    [InlineData(18487)]
    [InlineData(18488)]
    public async Task C10_PasswordChangeErrorPromptsForNewPasswordAndRetriesWithIt(int errorNumber)
    {
        var attempts = new List<string>();
        var changes = new List<(ConnectionProfile Profile, string Old, string New)>();
        var dialog = CreateDialog((_, password, _, _) =>
        {
            attempts.Add(password);
            return password == OldPassword
                ? Task.FromException<bool>(new PasswordChangeRequiredException(ServerMessage, errorNumber))
                : Task.FromResult(true);
        }, (profile, old, replacement, _) =>
        {
            changes.Add((profile, old, replacement));
            return Task.CompletedTask;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog<bool>(owner);
            await FillSqlLogin(dialog);
            Click(Find<Button>(dialog, "Connect"));

            var prompt = await WaitForWindow<ChangePasswordDialog>(dialog);
            Assert.Empty(dialog.OwnedWindows.OfType<ErrorDialog>());
            var texts = prompt.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains(texts, text => text?.Contains(LoginName, StringComparison.Ordinal) == true
                && text.Contains(Server, StringComparison.Ordinal));
            Assert.Contains(ServerMessage, texts);
            Assert.Equal(LoginName, Find<TextBox>(prompt, "ChangePasswordLoginName").Text);
            Assert.NotEqual(default, prompt.NewPassword.PasswordChar);
            Assert.NotEqual(default, prompt.ConfirmPassword.PasswordChar);
            Assert.False(prompt.OkButton.IsEnabled);

            prompt.NewPassword.Text = NewPassword;
            prompt.ConfirmPassword.Text = NewPassword;
            Assert.True(prompt.OkButton.IsEnabled);
            Click(prompt.OkButton);

            Assert.True(await dismissed.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal([OldPassword, NewPassword], attempts);
            var change = Assert.Single(changes);
            Assert.Equal((LoginName, Server), (change.Profile.Login, change.Profile.Server));
            Assert.Equal((OldPassword, NewPassword), (change.Old, change.New));
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C10_MismatchedConfirmationStaysInPromptAndCancelReturnsToForm()
    {
        var changed = false;
        var dialog = CreateDialog((_, _, _, _) =>
            Task.FromException<bool>(new PasswordChangeRequiredException(ServerMessage, 18488)),
            (_, _, _, _) =>
            {
                changed = true;
                return Task.CompletedTask;
            });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog);
            Click(Find<Button>(dialog, "Connect"));
            var prompt = await WaitForWindow<ChangePasswordDialog>(dialog);

            prompt.NewPassword.Text = NewPassword;
            prompt.ConfirmPassword.Text = "different";
            Assert.False(prompt.Mismatch.IsVisible);
            Click(prompt.OkButton);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(prompt.IsVisible);
            Assert.True(prompt.Mismatch.IsVisible);
            prompt.ConfirmPassword.Text = NewPassword;
            Assert.False(prompt.Mismatch.IsVisible);

            Click(Find<Button>(prompt, "ChangePasswordCancel"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.False(changed);
            Assert.Empty(dialog.OwnedWindows);
            var password = Find<TextBox>(dialog, "Password");
            Assert.Equal(OldPassword, password.Text);
            Assert.True(password.IsFocused);
            Assert.Equal(LoginName, Find<TextBox>(dialog, "Login").Text);
            Assert.True(Find<Button>(dialog, "Connect").IsEnabled);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C10_RejectedNewPasswordShowsErrorAndPromptsAgain()
    {
        var attempts = 0;
        var changeCalls = 0;
        var dialog = CreateDialog((_, password, _, _) =>
        {
            attempts++;
            return password == OldPassword
                ? Task.FromException<bool>(new PasswordChangeRequiredException(ServerMessage, 18488))
                : Task.FromResult(true);
        }, (_, _, _, _) =>
        {
            changeCalls++;
            return changeCalls == 1
                ? Task.FromException(new InvalidOperationException("Password validation failed."))
                : Task.CompletedTask;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog<bool>(owner);
            await FillSqlLogin(dialog);
            Click(Find<Button>(dialog, "Connect"));

            var prompt = await WaitForWindow<ChangePasswordDialog>(dialog);
            prompt.NewPassword.Text = "weak";
            prompt.ConfirmPassword.Text = "weak";
            Click(prompt.OkButton);

            var error = await WaitForWindow<ErrorDialog>(dialog);
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains($"Cannot change the password for {LoginName}.", messages);
            Assert.Contains(messages, text => text?.Contains("Password validation failed.", StringComparison.Ordinal) == true);
            Click(Find<Button>(error, "ErrorOk"));

            var again = await WaitForWindow<ChangePasswordDialog>(dialog);
            Assert.NotSame(prompt, again);
            again.NewPassword.Text = NewPassword;
            again.ConfirmPassword.Text = NewPassword;
            Click(again.OkButton);

            Assert.True(await dismissed.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Equal(2, changeCalls);
            Assert.Equal(2, attempts);
        }
        finally
        {
            owner.Close();
        }
    }

    private static ConnectDialog CreateDialog(
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> open,
        Func<ConnectionProfile, string, string, CancellationToken, Task> changePassword) =>
        new(((DesktopApp)Application.Current!).Language, open, changePassword: changePassword);

    private static async Task FillSqlLogin(ConnectDialog dialog)
    {
        Find<TextBox>(dialog, "ServerName").Text = Server;
        Find<TextBox>(dialog, "Login").Text = LoginName;
        Find<TextBox>(dialog, "Password").Text = OldPassword;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static async Task<T> WaitForWindow<T>(Window owner) where T : Window
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            if (owner.OwnedWindows.OfType<T>().SingleOrDefault(window => window.IsVisible) is { } window)
                return window;
            await Task.Delay(10, timeout.Token);
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>().Distinct(), control => control.Name == name);
}
