using Avalonia;
using Avalonia.Automation;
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

public class ConnectDialogTests
{
    [AvaloniaFact]
    public async Task DLG001_01_FileMenuOpensCollapsedFormWithRequiredControls()
    {
        var owner = new MainWindow();
        owner.Show();
        try
        {
            Find<MenuItem>(owner, "ConnectObjectExplorer").Command!.Execute(null);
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
    public void DLG001_03_EncryptionDefaultsToMandatoryAndOffersExactlyThreeChoices()
    {
        var dialog = CreateDialog();
        var encryption = Find<ComboBox>(dialog, "Encryption");

        Assert.True(encryption.IsEnabled);
        Assert.Equal(new[] { "Mandatory", "Optional", "Strict (Minimum SQL 2022 or Azure SQL)" },
            encryption.Items.Cast<ComboBoxItem>().Select(item => item.Content as string));
        Assert.Equal("Mandatory", Assert.IsType<ComboBoxItem>(encryption.SelectedItem).Content);
    }

    [AvaloniaFact]
    public void DLG001_04_StrictClearsAndDisablesCertificateTrust()
    {
        var dialog = CreateDialog();
        var encryption = Find<ComboBox>(dialog, "Encryption");
        var trust = Find<CheckBox>(dialog, "TrustServerCertificate");
        var host = Find<TextBox>(dialog, "HostNameInCertificate");

        Assert.True(trust.IsEnabled);
        Assert.False(trust.IsChecked);
        Assert.True(host.IsEnabled);

        trust.IsChecked = true;
        Assert.False(host.IsEnabled);

        encryption.SelectedIndex = 2;
        Assert.False(trust.IsEnabled);
        Assert.False(trust.IsChecked);
        Assert.True(host.IsEnabled);

        encryption.SelectedIndex = 1;
        Assert.True(trust.IsEnabled);
        Assert.False(trust.IsChecked);
        Assert.False(host.IsEnabled);

        encryption.SelectedIndex = 0;
        Assert.True(host.IsEnabled);
    }

    [AvaloniaTheory]
    [InlineData(0, false, ConnectionEncryption.Mandatory, false, "certificate.example")]
    [InlineData(0, true, ConnectionEncryption.Mandatory, true, "")]
    [InlineData(1, true, ConnectionEncryption.Optional, true, "")]
    [InlineData(2, true, ConnectionEncryption.Strict, false, "certificate.example")]
    public async Task C02_ConnectSubmitsApplicableSecuritySettings(int choice, bool checkTrust,
        ConnectionEncryption expectedMode, bool expectedTrust, string expectedHost)
    {
        ConnectionProfile? submitted = null;
        var dialog = CreateDialog((profile, _, _, _) =>
        {
            submitted = profile;
            return Task.FromResult(true);
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            Find<TextBox>(dialog, "Login").Text = "sql-login";
            Find<TextBox>(dialog, "HostNameInCertificate").Text = " certificate.example ";
            Find<CheckBox>(dialog, "TrustServerCertificate").IsChecked = checkTrust;
            Find<ComboBox>(dialog, "Encryption").SelectedIndex = choice;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var connect = Find<Button>(dialog, "Connect");
            Assert.True(connect.IsEnabled);
            connect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await dismissed;
            Assert.Equal(new ConnectionProfile("db.example", "sql-login")
            {
                Encryption = expectedMode,
                TrustServerCertificate = expectedTrust,
                HostNameInCertificate = expectedHost
            }, submitted);
        }
        finally
        {
            owner.Close();
        }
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
        var dialog = CreateDialog((profile, password, _, _) =>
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
            Assert.True(connect.IsEnabled);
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

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("user@example.org")]
    public async Task DLG001_18_EntraSubmitsOptionalHintAndClosesAfterSignIn(string? hint)
    {
        var complete = new TaskCompletionSource<bool>();
        var dialog = CreateDialog((profile, password, _, _) =>
        {
            Assert.Equal(new ConnectionProfile("db.example", hint ?? "")
            {
                Authentication = ConnectionAuthentication.EntraMfa
            }, profile);
            Assert.Empty(password);
            return complete.Task;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            Find<TextBox>(dialog, "Password").Text = "sql-password";
            Find<ComboBox>(dialog, "Authentication").SelectedIndex = 2;
            Find<TextBox>(dialog, "Login").Text = hint;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var connect = Find<Button>(dialog, "Connect");
            Assert.True(connect.IsEnabled);
            connect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(dialog.IsVisible);
            Assert.False(connect.IsEnabled);

            complete.SetResult(true);
            await dismissed;
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C13_CancelClearsDeviceCodeAndRestoresEntraForm()
    {
        var canceled = new TaskCompletionSource();
        var dialog = CreateDialog(async (_, _, showCode, token) =>
        {
            await showCode(new("https://microsoft.com/devicelogin", "ABCD1234"));
            using var registration = token.Register(() => canceled.SetResult());
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return false;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            Find<ComboBox>(dialog, "Authentication").SelectedIndex = 2;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Find<Button>(dialog, "Connect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var instructions = Find<SelectableTextBlock>(dialog, "EntraDeviceCode");
            Assert.True(instructions.IsVisible);
            Assert.Contains("https://microsoft.com/devicelogin", instructions.Text, StringComparison.Ordinal);
            Assert.Contains("ABCD1234", instructions.Text, StringComparison.Ordinal);
            var cancel = Find<Button>(dialog, "Cancel");
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await canceled.Task;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(dialog.IsVisible);
            Assert.False(instructions.IsVisible);
            Assert.True(Find<Button>(dialog, "Connect").IsEnabled);

            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    private static ConnectDialog CreateDialog(Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>>? open = null) =>
        new(((DesktopApp)Application.Current!).Language, open ?? ((_, _, _, _) => Task.FromResult(false)));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);
}
