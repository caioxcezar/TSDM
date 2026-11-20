using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ConnectDialogTests
{
    [AvaloniaFact]
    public async Task DLG001_01_FileMenuOpensCollapsedFormWithRequiredControls()
    {
        var owner = new MainWindow();
        owner.Show();
        try
        {
            Find<MenuItem>(owner, "ConnectObjectExplorer").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(owner.OwnedWindows));
            var serverType = Find<ComboBox>(dialog, "ServerType");
            Assert.False(serverType.IsEnabled);
            Assert.Equal("Database Engine", Assert.IsType<ComboBoxItem>(serverType.SelectedItem).Content);
            foreach (var (name, label) in new[]
            {
                ("ServerType", "Server type:"), ("ServerName", "Server name:"),
                ("Authentication", "Authentication:"), ("Login", "Login:"), ("Password", "Password:"),
                ("Encryption", "Encryption:"), ("HostNameInCertificate", "Host name in certificate:")
            })
            {
                var field = Find<Control>(dialog, name);
                Assert.True(field.IsVisible);
                Assert.Equal(label, AutomationProperties.GetName(field));
            }

            foreach (var (name, caption) in new[]
            {
                ("RememberPassword", "Remember password"), ("TrustServerCertificate", "Trust server certificate"),
                ("Connect", "Connect"), ("Cancel", "Cancel"), ("Help", "Help"), ("Options", "Options >>")
            })
            {
                var action = Find<ContentControl>(dialog, name);
                Assert.True(action.IsVisible);
                Assert.Equal(caption, action.Content);
            }
            Assert.Empty(dialog.GetLogicalDescendants().OfType<TabControl>());
            Assert.True(Find<Button>(dialog, "Connect").IsDefault);
            Find<Button>(dialog, "Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            owner.Close();
        }
        await Dispatcher.UIThread.InvokeAsync(() => { });
    }

    [AvaloniaFact]
    public void DLG001_17_AuthenticationOffersExactlyTheThreePhaseOneChoicesInOrder()
    {
        var dialog = CreateDialog();
        var authentication = Find<ComboBox>(dialog, "Authentication");
        Assert.Equal(new[] { "Kerberos Authentication", "SQL Server Authentication", "Microsoft Entra MFA" },
            authentication.Items.Cast<ComboBoxItem>().Select(item => item.Content as string));
        Assert.Equal(1, authentication.SelectedIndex);

        authentication.SelectedIndex = 0;
        Assert.False(Find<TextBox>(dialog, "Login").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "Password").IsEnabled);
        authentication.SelectedIndex = 2;
        Assert.True(Find<TextBox>(dialog, "Login").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "Password").IsEnabled);
    }

    [AvaloniaFact]
    public void DLG001_20_BannerUsesTsdmBranding()
    {
        var dialog = CreateDialog();
        Assert.Equal("Connect to Server", dialog.Title);
        Assert.Equal("TSDM", Find<TextBlock>(dialog, "ConnectionBrand").Text);
        var banner = Assert.IsType<StackPanel>(Find<TextBlock>(dialog, "ConnectionBrand").Parent);
        Assert.Equal(new[] { "TSDM", "Database Engine" }, banner.Children.OfType<TextBlock>().Select(text => text.Text));
    }

    [AvaloniaFact]
    public async Task C01_ConnectSubmitsSqlCredentialsAndClosesOnSuccess()
    {
        ConnectionProfile? submitted = null;
        string? submittedPassword = null;
        var dialog = CreateDialog((profile, password, _) =>
        {
            submitted = profile;
            submittedPassword = password;
            return Task.FromResult(true);
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            var connect = Find<Button>(dialog, "Connect");
            var authentication = Find<ComboBox>(dialog, "Authentication");
            var login = Find<TextBox>(dialog, "Login");
            var password = Find<TextBox>(dialog, "Password");
            Assert.False(connect.IsEnabled);
            Assert.NotEqual(default, password.PasswordChar);
            Find<TextBox>(dialog, "ServerName").Text = " db.example,1433 ";
            login.Text = "sql-login";
            password.Text = "test-password";
            authentication.SelectedIndex = 2;
            Assert.Null(login.Text);
            login.Text = "entra@example.org";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(connect.IsEnabled);
            authentication.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(connect.IsEnabled);
            connect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await dismissed;
            Assert.Equal(new ConnectionProfile("db.example,1433", "sql-login"), submitted);
            Assert.Equal("test-password", submittedPassword);
        }
        finally
        {
            owner.Close();
        }
    }

    private static ConnectDialog CreateDialog(Func<ConnectionProfile, string, CancellationToken, Task<bool>>? open = null) =>
        new(((DesktopApp)Application.Current!).Language, open ?? ((_, _, _) => Task.FromResult(false)));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);
}
