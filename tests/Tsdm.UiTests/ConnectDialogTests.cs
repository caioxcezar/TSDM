using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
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
    public void P62_AuthenticationOffersSupportedMethodsInClassicOrder()
    {
        var dialog = CreateDialog();
        var authentication = Find<ComboBox>(dialog, "Authentication");
        Assert.Equal(new[]
        {
            "Kerberos Authentication", "SQL Server Authentication", "Microsoft Entra MFA",
            "Microsoft Entra Password", "Microsoft Entra Service Principal",
            "Microsoft Entra Managed Identity", "Microsoft Entra Default"
        },
            authentication.Items.Cast<ComboBoxItem>().Select(item => item.Content as string));
        Assert.Equal(1, authentication.SelectedIndex);

        authentication.SelectedIndex = 0;
        Assert.False(Find<TextBox>(dialog, "Login").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "Password").IsEnabled);
        authentication.SelectedIndex = 2;
        Assert.True(Find<TextBox>(dialog, "Login").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "Password").IsEnabled);
    }

    [AvaloniaTheory]
    [InlineData(3, ConnectionAuthentication.EntraPassword, "User name:", "user@example.org", true)]
    [InlineData(4, ConnectionAuthentication.EntraServicePrincipal, "User name:", "client-id", true)]
    [InlineData(5, ConnectionAuthentication.EntraManagedIdentity, "User assigned identity:", "client-id", false)]
    [InlineData(5, ConnectionAuthentication.EntraManagedIdentity, "User assigned identity:", "", false)]
    [InlineData(6, ConnectionAuthentication.EntraDefault, "User name:", "client-id", false)]
    [InlineData(6, ConnectionAuthentication.EntraDefault, "User name:", "", false)]
    public async Task P62_EntraFieldsValidateAndSubmitOnlySelectedCredentials(int index, ConnectionAuthentication mode,
        string loginLabel, string userName, bool usesPassword)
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
            var authentication = Find<ComboBox>(dialog, "Authentication");
            var login = Find<TextBox>(dialog, "Login");
            var password = Find<TextBox>(dialog, "Password");
            var connect = Find<Button>(dialog, "Connect");
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            login.Text = "sql-user";
            password.Text = "sql-password";
            authentication.SelectedIndex = index;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.True(login.IsEnabled);
            Assert.Equal(loginLabel, AutomationProperties.GetName(login));
            Assert.Equal(usesPassword, password.IsEnabled);
            Assert.True(string.IsNullOrEmpty(login.Text));
            Assert.True(string.IsNullOrEmpty(password.Text));
            Assert.Equal(!usesPassword, connect.IsEnabled);
            login.Text = $" {userName} ";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(!usesPassword, connect.IsEnabled);
            if (usesPassword)
            {
                Assert.NotEqual(default, password.PasswordChar);
                password.Text = "test-secret";
            }
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.True(connect.IsEnabled);
            connect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await dismissed;
            Assert.Equal(new ConnectionProfile("db.example", userName) { Authentication = mode }, submitted);
            Assert.Equal(usesPassword ? "test-secret" : "", submittedPassword);
        }
        finally
        {
            owner.Close();
        }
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

    [AvaloniaFact]
    public async Task DLG001_05_EmptySqlLoginShowsInlineMessageAndNeverOpensConnection()
    {
        var dialog = CreateDialog((_, _, _, _) => throw new InvalidOperationException());
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var connect = Find<Button>(dialog, "Connect");
            Assert.True(connect.IsEnabled);
            Click(connect);
            var error = Find<TextBlock>(dialog, "LoginRequired");
            var login = Find<TextBox>(dialog, "Login");
            Assert.True(error.IsVisible);
            Assert.Equal("Enter a login.", error.Text);
            Assert.True(login.IsFocused);

            login.Text = "sql-user";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(error.IsVisible);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG001_11_CancelDuringSqlConnectRestoresFormWithinOneSecond(bool lookupPending)
    {
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var profile = new ConnectionProfile("db.example", "sql-user");
        var lookup = new TaskCompletionSource<string?>();
        var store = lookupPending ? new TestPasswordStore { PendingRead = lookup.Task } : null;
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, async (_, _, _, token) =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return true;
            }
            finally
            {
                canceled.TrySetResult();
            }
        }, passwordStore: store);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, profile.Server, profile.Login, "secret");
            var connect = Find<Button>(dialog, "Connect");
            var cancel = Find<Button>(dialog, "Cancel");
            var progress = Find<StackPanel>(dialog, "ConnectionProgress");
            var server = Find<TextBox>(dialog, "ServerName");
            Click(connect);
            Assert.True(progress.IsVisible);
            Assert.False(server.IsEffectivelyEnabled);
            Assert.False(connect.IsEnabled);
            Assert.True(cancel.IsEnabled);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Click(cancel);
            await canceled.Task.WaitAsync(TimeSpan.FromSeconds(1));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(1));
            Assert.False(progress.IsVisible);
            Assert.True(server.IsEffectivelyEnabled);
            Assert.True(connect.IsEnabled);
            Assert.True(dialog.IsVisible);
            Click(cancel);
            await dismissed;
        }
        finally
        {
            lookup.TrySetResult(null);
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_19_ConnectionFailureUsesStandardErrorDialog()
    {
        var dialog = CreateDialog((_, _, _, _) =>
            Task.FromException<bool>(new ArgumentException("Provider connection message.")));
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "sql-user", "secret");
            Click(Find<Button>(dialog, "Connect"));
            var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
            Assert.Equal("Connect to Server", error.Title);
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Cannot connect to db.example.", messages);
            Assert.Contains("Additional information:", messages);
            Assert.Contains(messages, text => text?.Contains("Provider connection message.", StringComparison.Ordinal) == true);
            Assert.Equal("Help", Find<DropDownButton>(error, "Help").Content);
            Assert.Equal("Copy message", Find<Button>(error, "CopyMessage").Content);
            Assert.Equal("Show details", Find<Button>(error, "ToggleDetails").Content);
            Assert.Equal("OK", Find<Button>(error, "ErrorOk").Content);

            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(Find<TextBox>(dialog, "ServerName").IsFocused);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_10_WrongPasswordPreservesInputsAndFocusesPassword()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD")),
            "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var dialog = CreateDialog(async (profile, password, _, token) =>
        {
            await using var session = await SqlConnections.OpenAsync(profile, password, token);
            return true;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "127.0.0.1,15417", "sa", "incorrect-password");
            var connect = Find<Button>(dialog, "Connect");
            var trust = Find<CheckBox>(dialog, "TrustServerCertificate");
            trust.IsChecked = true;
            Click(connect);
            var error = await WaitForWindow<ErrorDialog>(dialog);
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Cannot connect to 127.0.0.1,15417.", messages);
            Assert.Contains(messages, text => text?.Contains("Login failed for user", StringComparison.Ordinal) == true);
            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.Equal("127.0.0.1,15417", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("sa", Find<TextBox>(dialog, "Login").Text);
            var password = Find<TextBox>(dialog, "Password");
            Assert.Equal("incorrect-password", password.Text);
            Assert.True(password.IsFocused);
            Assert.True(trust.IsChecked);
            Assert.True(connect.IsEnabled);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task C03_CertificatePromptRetriesOnlyWhenAccepted(bool accept)
    {
        var secret = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(secret), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var attempts = new List<ConnectionProfile>();
        var dialog = CreateDialog(async (profile, password, _, token) =>
        {
            attempts.Add(profile);
            await using var session = await SqlConnections.OpenAsync(profile, password, token);
            return true;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "127.0.0.1,15417", "sa", secret!);
            Click(Find<Button>(dialog, "Connect"));
            var error = await WaitForWindow<ErrorDialog>(dialog);
            Click(Find<Button>(error, "ErrorOk"));
            var prompt = await WaitForWindow<Window>(dialog);
            Assert.IsNotType<ErrorDialog>(prompt);
            Click(Find<Button>(prompt, accept ? "Yes" : "No"));

            if (accept)
            {
                await dismissed.WaitAsync(TimeSpan.FromSeconds(10));
                Assert.Equal(new[] { false, true }, attempts.Select(profile => profile.TrustServerCertificate));
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Assert.Single(attempts);
                Assert.False(Find<CheckBox>(dialog, "TrustServerCertificate").IsChecked);
                Assert.True(Find<Button>(dialog, "Connect").IsEnabled);
                dialog.Close();
                await dismissed;
            }
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_09_SelfSignedCertificateShowsErrorAndManualTrustRetrySucceeds()
    {
        var secret = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(secret), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var attempts = new List<ConnectionProfile>();
        var dialog = CreateDialog(async (profile, password, _, token) =>
        {
            attempts.Add(profile);
            await using var session = await SqlConnections.OpenAsync(profile, password, token);
            return true;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "127.0.0.1,15417", "sa", secret!);
            var connect = Find<Button>(dialog, "Connect");
            var trust = Find<CheckBox>(dialog, "TrustServerCertificate");
            Click(connect);

            var error = await WaitForWindow<ErrorDialog>(dialog);
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Cannot connect to 127.0.0.1,15417.", messages);
            Assert.Contains(messages, text => text?.Contains("certificate", StringComparison.OrdinalIgnoreCase) == true);
            Click(Find<Button>(error, "ErrorOk"));

            // DLG-001 §7 Connecting 6: the first failure of a server outside the MRU list offers the trust prompt.
            var prompt = await WaitForWindow<Window>(dialog);
            Assert.IsNotType<ErrorDialog>(prompt);
            var promptText = Assert.Single(prompt.GetLogicalDescendants().OfType<SelectableTextBlock>()).Text;
            Assert.StartsWith("Connection to 127.0.0.1,15417 failed with error: '", promptText, StringComparison.Ordinal);
            Assert.EndsWith("'. Should TSDM add the 'Trust Server Certificate' setting to the connection to unblock the connection?",
                promptText, StringComparison.Ordinal);
            Assert.Equal(new[] { "Copy message", "Yes", "No" },
                prompt.GetLogicalDescendants().OfType<Button>().Select(button => button.Content as string));
            Click(Find<Button>(prompt, "No"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(trust.IsChecked);

            // A repeated failure shows only the error box; the declined prompt is not offered again.
            Click(connect);
            error = await WaitForWindow<ErrorDialog>(dialog);
            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.Empty(dialog.OwnedWindows);
            Assert.True(connect.IsEnabled);

            trust.IsChecked = true;
            Click(connect);
            await dismissed.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Equal(new[] { false, false, true }, attempts.Select(profile => profile.TrustServerCertificate));
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_06_SuccessPromotesServerAndReopeningRestoresItsProfile()
    {
        using var config = new TemporaryHistory();
        var history = config.Open();
        history.Record(new ConnectionProfile("first", "first-user")
        {
            Authentication = ConnectionAuthentication.EntraMfa,
            Encryption = ConnectionEncryption.Strict,
            HostNameInCertificate = "cert.example",
            Database = "inventory",
            PacketSize = 8192
        });
        history.Record(new ConnectionProfile("second", "second-user"));

        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, password, _, _) =>
            {
                Assert.Equal("first", profile.Server);
                Assert.Equal("inventory", profile.Database);
                Assert.Equal(8192, profile.PacketSize);
                Assert.Empty(password);
                return Task.FromResult(true);
            }, history: config.Open());
            var dismissed = dialog.ShowDialog(owner);
            Assert.Equal("second", Find<TextBox>(dialog, "ServerName").Text);
            Assert.True(Find<TextBox>(dialog, "Password").IsFocused);

            var recent = await OpenRecentServers(dialog);
            Assert.Equal(new[] { "second", "first" }, ServerNames(recent));
            dialog.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Assert.Equal(1, recent.SelectedIndex);
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal("first", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("first-user", Find<TextBox>(dialog, "Login").Text);
            Assert.Equal("cert.example", Find<TextBox>(dialog, "HostNameInCertificate").Text);
            Assert.Equal(ConnectionAuthentication.EntraMfa,
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(dialog, "Authentication").SelectedItem).Tag);
            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));

            var reopened = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: config.Open());
            dismissed = reopened.ShowDialog(owner);
            Assert.Equal("first", Find<TextBox>(reopened, "ServerName").Text);
            Assert.Equal("first-user", Find<TextBox>(reopened, "Login").Text);
            Assert.Equal(new[] { "first", "second" }, ServerNames(await OpenRecentServers(reopened)));
            reopened.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_08_RememberedPasswordRoundTripsWithoutEnteringConnectionHistory()
    {
        using var config = new TemporaryHistory();
        var store = new TestPasswordStore();
        var owner = new Window();
        owner.Show();
        var succeed = false;
        string? submitted = null;
        try
        {
            var dialog = OpenDialog();
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "fixture-password");
            var remember = Find<CheckBox>(dialog, "RememberPassword");
            Assert.True(remember.IsEnabled);
            remember.IsChecked = true;
            Click(Find<Button>(dialog, "Connect"));
            Assert.Equal(0, store.Writes);
            succeed = true;
            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, store.Writes);
            Assert.Equal("fixture-password", submitted);
            Assert.DoesNotContain("fixture-password", config.ReadJson(), StringComparison.Ordinal);

            dialog = OpenDialog();
            dismissed = dialog.ShowDialog(owner);
            var password = Find<TextBox>(dialog, "Password");
            remember = Find<CheckBox>(dialog, "RememberPassword");
            var login = Find<TextBox>(dialog, "Login");
            Assert.Equal("fixture-password", password.Text);
            Assert.True(remember.IsChecked);
            login.Text = "bob";
            Assert.Null(password.Text);
            Assert.False(remember.IsChecked);
            login.Text = "alice";
            Assert.Equal("fixture-password", password.Text);
            remember.IsChecked = false;
            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, store.Writes);
            Assert.Empty(store.Secrets);

            dialog = OpenDialog();
            dismissed = dialog.ShowDialog(owner);
            Assert.Null(Find<TextBox>(dialog, "Password").Text);
            Assert.False(Find<CheckBox>(dialog, "RememberPassword").IsChecked);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }

        ConnectDialog OpenDialog() => new(((DesktopApp)Application.Current!).Language, (_, value, _, _) =>
        {
            submitted = value;
            return Task.FromResult(succeed);
        }, config.Open(), store);
    }

    [AvaloniaTheory]
    [InlineData(false, null)]
    [InlineData(true, "saved-password")]
    [InlineData(true, null)]
    public async Task DLG001_08_UncheckedConnectionClearsSecretWithPendingLookup(bool lookupFinishesFirst, string? lookupResult)
    {
        var lookup = new TaskCompletionSource<string?>();
        var connection = new TaskCompletionSource<bool>();
        var store = new TestPasswordStore { PendingRead = lookup.Task };
        var key = ConnectionPasswordKey.Create("db.example", ConnectionAuthentication.SqlLogin, "alice");
        store.Secrets[key] = "saved-password";
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (_, password, _, _) =>
        {
            Assert.Equal("typed-password", password);
            return connection.Task;
        }, passwordStore: store);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "typed-password");
            Assert.False(Find<CheckBox>(dialog, "RememberPassword").IsChecked);
            Click(Find<Button>(dialog, "Connect"));
            Assert.Equal(0, store.Writes);
            if (lookupFinishesFirst)
                lookup.SetResult(lookupResult);
            connection.SetResult(true);
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            if (!lookupFinishesFirst)
                Assert.False(lookup.Task.IsCompleted);
            Assert.Equal(1, store.Writes);
            Assert.Empty(store.Secrets);
        }
        finally
        {
            lookup.TrySetResult(null);
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG001_08_ConnectWithPendingKeyringProbeCanClearOrCancel(bool cancelAttempt)
    {
        var probe = new TaskCompletionSource<bool>();
        var store = new TestPasswordStore { PendingProbe = probe.Task };
        var key = ConnectionPasswordKey.Create("db.example", ConnectionAuthentication.SqlLogin, "alice");
        store.Secrets[key] = "saved-password";
        var opens = 0;
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (_, password, _, _) =>
        {
            opens++;
            Assert.Equal("typed-password", password);
            return Task.FromResult(true);
        }, passwordStore: store);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "typed-password");
            var connect = Find<Button>(dialog, "Connect");
            var cancel = Find<Button>(dialog, "Cancel");
            Assert.False(Find<CheckBox>(dialog, "RememberPassword").IsChecked);
            Click(connect);
            Assert.Equal(0, opens);
            Assert.True(cancel.IsEnabled);
            if (cancelAttempt)
            {
                Click(cancel);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background).GetTask()
                    .WaitAsync(TimeSpan.FromSeconds(1));
                Assert.True(connect.IsEnabled);
                Assert.False(probe.Task.IsCompleted);
                Assert.Equal(0, opens);
                Assert.Equal(0, store.Writes);
                Click(cancel);
            }
            else
            {
                probe.SetResult(true);
            }

            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            if (!cancelAttempt)
            {
                Assert.Equal(1, opens);
                Assert.Equal(1, store.Writes);
                Assert.Empty(store.Secrets);
            }
        }
        finally
        {
            probe.TrySetResult(false);
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_08_PendingLookupPreservesExplicitUncheckedChoice()
    {
        var lookup = new TaskCompletionSource<string?>();
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(false), passwordStore: new TestPasswordStore { PendingRead = lookup.Task });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "");
            var remember = Find<CheckBox>(dialog, "RememberPassword");
            Assert.True(remember.IsEnabled);
            remember.IsChecked = true;
            remember.IsChecked = false;
            lookup.SetResult("saved-password");
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("saved-password", Find<TextBox>(dialog, "Password").Text);
            Assert.False(remember.IsChecked);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG001_08_DelayedLookupWithTypedPasswordPreservesRememberChoice(bool explicitRemember)
    {
        var lookup = new TaskCompletionSource<string?>();
        var store = new TestPasswordStore { PendingRead = lookup.Task };
        var key = ConnectionPasswordKey.Create("db.example", ConnectionAuthentication.SqlLogin, "alice");
        store.Secrets[key] = "saved-password";
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (_, password, _, _) =>
        {
            Assert.Equal("replacement-password", password);
            return Task.FromResult(true);
        }, passwordStore: store);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "replacement-password");
            var remember = Find<CheckBox>(dialog, "RememberPassword");
            Assert.True(remember.IsEnabled);
            if (explicitRemember)
                remember.IsChecked = true;
            lookup.SetResult("saved-password");
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("replacement-password", Find<TextBox>(dialog, "Password").Text);
            Assert.Equal(explicitRemember, remember.IsChecked);

            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, store.Writes);
            if (explicitRemember)
                Assert.Equal("replacement-password", store.Secrets[key]);
            else
                Assert.Empty(store.Secrets);
        }
        finally
        {
            lookup.TrySetResult(null);
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_11_CancelDuringPendingKeyringSaveRestoresFormWithinOneSecond()
    {
        using var config = new TemporaryHistory();
        var save = new TaskCompletionSource<bool>();
        var store = new TestPasswordStore { PendingSave = save.Task };
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(true), config.Open(), store);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog<bool>(owner);
            await FillSqlLogin(dialog, "db.example", "alice", "fixture-password");
            Find<CheckBox>(dialog, "RememberPassword").IsChecked = true;
            var connect = Find<Button>(dialog, "Connect");
            var cancel = Find<Button>(dialog, "Cancel");
            var progress = Find<StackPanel>(dialog, "ConnectionProgress");

            Click(connect);
            Assert.Equal(1, store.Writes);
            Assert.True(progress.IsVisible);
            Assert.False(connect.IsEnabled);
            Assert.True(cancel.IsEnabled);
            Assert.False(store.LastSaveToken.IsCancellationRequested);

            Click(cancel);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background).GetTask()
                .WaitAsync(TimeSpan.FromSeconds(1));
            Assert.True(store.LastSaveToken.IsCancellationRequested);
            Assert.True(dialog.IsVisible);
            Assert.True(connect.IsEnabled);
            Assert.False(progress.IsVisible);
            Assert.False(save.Task.IsCompleted);
            Assert.Empty(config.Open().Entries);

            Click(cancel);
            Assert.False(await dismissed.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            save.TrySetResult(false);
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_08_UnavailableKeyringDisablesRememberWithTooltip()
    {
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(false), passwordStore: new TestPasswordStore { Available = false });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            var remember = Find<CheckBox>(dialog, "RememberPassword");
            Assert.False(remember.IsEnabled);
            Assert.Equal("No keyring service available", ToolTip.GetTip(remember));
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    private sealed class TestPasswordStore : IConnectionPasswordStore
    {
        public bool Available { get; init; } = true;
        public Task<bool>? PendingProbe { get; init; }
        public Task<string?>? PendingRead { get; init; }
        public Task<bool>? PendingSave { get; init; }
        public CancellationToken LastSaveToken { get; private set; }
        public Dictionary<ConnectionPasswordKey, string> Secrets { get; } = new();
        public int Writes { get; private set; }

        public Task<bool> IsAvailableAsync() => PendingProbe ?? Task.FromResult(Available);

        public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
            PendingRead ?? Task.FromResult(Secrets.GetValueOrDefault(key));

        public Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
            CancellationToken cancellationToken = default)
        {
            Writes++;
            LastSaveToken = cancellationToken;
            if (PendingSave is not null)
                return PendingSave;
            if (password is null)
                Secrets.Remove(key);
            else
                Secrets[key] = password;
            return Task.FromResult(true);
        }
    }

    [AvaloniaFact]
    public async Task DLG001_07_DeleteRemovesHighlightedEntryFromPersistedHistory()
    {
        using var config = new TemporaryHistory();
        var history = config.Open();
        history.Record(new ConnectionProfile("keep", "user"));
        history.Record(new ConnectionProfile("keep", "user") { Database = "TempDb" });

        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: config.Open());
            var dismissed = dialog.ShowDialog(owner);
            var recent = await OpenRecentServers(dialog);
            Assert.Equal(["keep, TempDb (user)", "keep, <default> (user)"], ServerNames(recent));
            Assert.Equal("keep, TempDb (user)", Assert.IsType<ListBoxItem>(recent.SelectedItem).Content);
            dialog.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            Assert.Equal(new[] { "keep" }, ServerNames(recent));
            dialog.Close();
            await dismissed;

            var reopened = config.Open();
            reopened.Reload();
            var remaining = Assert.Single(reopened.Entries);
            Assert.Equal("keep", remaining.Server);
            Assert.Empty(remaining.Database);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_02_OptionsTogglesFourTabsAndPersistsExpandedState()
    {
        using var config = new TemporaryHistory();
        var settings = config.OpenSettings();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), settings: settings);
            var dismissed = dialog.ShowDialog(owner);
            var options = Find<Button>(dialog, "Options");
            Assert.True(options.IsEnabled);
            Assert.Equal("Options >>", options.Content);
            Assert.Empty(dialog.GetLogicalDescendants().OfType<TabControl>());

            Click(options);
            Assert.Equal("Options <<", options.Content);
            var tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            Assert.Equal(
                new[] { "Login", "Connection Properties", "Always Encrypted", "Additional Connection Parameters" },
                tabs.Items.Cast<TabItem>().Select(tab => tab.Header as string));
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.True(settings.Get(SettingsStore.ConnectDialogOptionsExpanded));

            dialog.KeyPress(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null);
            Assert.Equal(1, tabs.SelectedIndex);
            dialog.KeyPress(Key.Tab, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Tab, null);
            Assert.Equal(0, tabs.SelectedIndex);

            tabs.SelectedIndex = 1;
            dialog.KeyPress(Key.O, RawInputModifiers.Alt, PhysicalKey.O, null);
            Assert.Equal("Options >>", options.Content);
            Assert.Empty(dialog.GetLogicalDescendants().OfType<TabControl>());
            Assert.False(settings.Get(SettingsStore.ConnectDialogOptionsExpanded));

            // Collapsing returns to Login tab when expanded again.
            Click(options);
            tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            Assert.Equal(0, tabs.SelectedIndex);
            dialog.Close();
            await dismissed;

            // Persisted expanded state is restored when reopening the dialog.
            var reloaded = config.OpenSettings();
            reloaded.Reload();
            var reopened = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), settings: reloaded);
            dismissed = reopened.ShowDialog(owner);
            Assert.Equal("Options <<", Find<Button>(reopened, "Options").Content);
            Assert.Equal(4, Find<TabControl>(reopened, "ConnectionOptionsTabs").Items.Count);
            reopened.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C07_ColorPickerLocalizesLabelsAndSuppressesStockSpectrumTooltip()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousCulture = app.Language.Culture.Name;
        var owner = new Window();
        owner.Show();
        try
        {
            app.SelectLanguage("pt-BR");
            var dialog = CreateDialog();
            _ = dialog.ShowDialog(owner);
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
            Find<CheckBox>(dialog, "UseCustomColor").IsChecked = true;
            Click(Find<Button>(dialog, "SelectCustomColor"));

            var picker = await WaitForWindow<Window>(dialog);
            Dispatcher.UIThread.RunJobs();
            picker.UpdateLayout();
            var palette = Assert.Single(picker.GetVisualDescendants().OfType<ListBox>());
            var color = Assert.IsType<Color>(palette.Items[0]);
            var hex = FormattableString.Invariant($"#{color.R:X2}{color.G:X2}{color.B:X2}");
            var swatch = Assert.IsType<ListBoxItem>(palette.ContainerFromIndex(0));
            var swatchPeer = ControlAutomationPeer.CreatePeerForElement(swatch);
            Assert.Equal($"Cor de teste {hex}", ToolTip.GetTip(swatch));
            Assert.Equal($"Cor de teste {hex}", swatchPeer!.GetName());

            var view = Find<ColorView>(picker, "ConnectionColorView");
            view.SelectedIndex = (int)ColorViewTab.Spectrum;
            Dispatcher.UIThread.RunJobs();
            picker.UpdateLayout();
            var slider = Assert.Single(picker.GetVisualDescendants().OfType<ColorSlider>(),
                control => control.Name == "ColorSpectrumThirdComponentSlider");
            Assert.Equal("Ajuste de espectro de teste", AutomationProperties.GetName(slider));
            AssertSpectrumTooltipSuppressed(picker, "pt-BR");

            app.SelectLanguage("en");
            AssertSpectrumTooltipSuppressed(picker, "en");
            view.SelectedIndex = (int)ColorViewTab.Palette;
            Dispatcher.UIThread.RunJobs();
            picker.UpdateLayout();
            swatch = Assert.IsType<ListBoxItem>(palette.ContainerFromIndex(0));
            Assert.Equal($"Color {hex}", ToolTip.GetTip(swatch));
            Assert.Equal($"Color {hex}", ControlAutomationPeer.CreatePeerForElement(swatch)!.GetName());
            Assert.Equal("Spectrum adjustment", AutomationProperties.GetName(slider));
        }
        finally
        {
            owner.Close();
            app.SelectLanguage(previousCulture);
        }

        static void AssertSpectrumTooltipSuppressed(Window picker, string culture)
        {
            Assert.Equal(culture, CultureInfo.CurrentUICulture.Name);
            var spectrum = Assert.Single(picker.GetVisualDescendants().OfType<ColorSpectrum>());
            var marker = Assert.Single(spectrum.GetVisualDescendants().OfType<Panel>(),
                panel => panel.Name == "PART_SelectionEllipsePanel");
            Assert.True(Find<Button>(picker, "ApplyConnectionColor").Focus());
            spectrum.Color = Colors.Red;
            Assert.True(spectrum.Focus());
            Assert.False(ToolTip.GetIsOpen(marker));

            // The stock control can write the tooltip text again when the selection changes.
            spectrum.Color = Colors.Blue;
            ToolTip.SetIsOpen(marker, true);
            Assert.False(ToolTip.GetIsOpen(marker));
        }
    }

    [AvaloniaFact]
    public async Task DLG001_15_ResetAllRestoresConnectionPropertiesDefaults()
    {
        var dialog = CreateDialog();
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            Find<TextBox>(dialog, "Login").Text = "sql-user";
            Click(Find<Button>(dialog, "Options"));
            var tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            tabs.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var database = Find<TextBox>(dialog, "ConnectToDatabase");
            var protocol = Find<ComboBox>(dialog, "NetworkProtocol");
            var packetSize = Find<NumericUpDown>(dialog, "NetworkPacketSize");
            var connectionTimeout = Find<NumericUpDown>(dialog, "ConnectionTimeout");
            var executionTimeout = Find<NumericUpDown>(dialog, "ExecutionTimeout");
            var useColor = Find<CheckBox>(dialog, "UseCustomColor");
            var selectColor = Find<Button>(dialog, "SelectCustomColor");

            Assert.Equal("<default>", database.Text);
            Assert.Equal(new[] { "<default>", "TCP/IP" },
                protocol.Items.Cast<ComboBoxItem>().Select(item => item.Content as string));
            Assert.Equal("<default>", Assert.IsType<ComboBoxItem>(protocol.SelectedItem).Content);
            Assert.Equal(4096m, packetSize.Value);
            Assert.Equal(30m, connectionTimeout.Value);
            Assert.Equal(0m, executionTimeout.Value);
            Assert.False(useColor.IsChecked);
            Assert.False(selectColor.IsEnabled);

            database.Text = "reporting";
            protocol.SelectedIndex = 1;
            packetSize.Value = 8192;
            connectionTimeout.Value = 15;
            executionTimeout.Value = 45;
            useColor.IsChecked = true;
            Assert.True(selectColor.IsEnabled);

            Click(Find<Button>(dialog, "ResetAll"));
            Assert.Equal("<default>", database.Text);
            Assert.Equal("<default>", Assert.IsType<ComboBoxItem>(protocol.SelectedItem).Content);
            Assert.Equal(4096m, packetSize.Value);
            Assert.Equal(30m, connectionTimeout.Value);
            Assert.Equal(0m, executionTimeout.Value);
            Assert.False(useColor.IsChecked);
            Assert.False(selectColor.IsEnabled);

            // Reset All leaves Login tab inputs intact.
            tabs.SelectedIndex = 0;
            Assert.Equal("db.example", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("sql-user", Find<TextBox>(dialog, "Login").Text);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C06_ConnectionPropertiesSubmitRecallAndDatabaseDropdownRoundTrip()
    {
        using var config = new TemporaryHistory();
        ConnectionProfile? submitted = null;
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult(true);
            }, history: config.Open());
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example,1433", "sa", "secret");
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Find<TextBox>(dialog, "ConnectToDatabase").Text = " sales ";
            Find<ComboBox>(dialog, "NetworkProtocol").SelectedIndex = 1;
            Find<NumericUpDown>(dialog, "NetworkPacketSize").Value = 8192;
            Find<NumericUpDown>(dialog, "ConnectionTimeout").Value = 12;
            Find<NumericUpDown>(dialog, "ExecutionTimeout").Value = 45;
            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(new ConnectionProfile("db.example,1433", "sa")
            {
                Database = "sales",
                NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
                PacketSize = 8192,
                ConnectionTimeoutSeconds = 12,
                ExecutionTimeoutSeconds = 45
            }, submitted);

            submitted = null;
            var reopened = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult(true);
            }, history: config.Open());
            dismissed = reopened.ShowDialog(owner);
            Click(Find<Button>(reopened, "Options"));
            Find<TabControl>(reopened, "ConnectionOptionsTabs").SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.Equal("sales", Find<TextBox>(reopened, "ConnectToDatabase").Text);
            Assert.Equal("TCP/IP", Assert.IsType<ComboBoxItem>(Find<ComboBox>(reopened, "NetworkProtocol").SelectedItem).Content);
            Assert.Equal(8192m, Find<NumericUpDown>(reopened, "NetworkPacketSize").Value);
            Assert.Equal(12m, Find<NumericUpDown>(reopened, "ConnectionTimeout").Value);
            Assert.Equal(45m, Find<NumericUpDown>(reopened, "ExecutionTimeout").Value);

            var choices = await OpenDatabaseChoices(reopened);
            Assert.Equal(new[] { "<default>", "sales" }, ServerNames(choices));
            choices.SelectedIndex = 0;
            reopened.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal("<default>", Find<TextBox>(reopened, "ConnectToDatabase").Text);

            Click(Find<Button>(reopened, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("", submitted!.Database);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_13_AdditionalParametersAreSubmittedPersistedAndRecalled()
    {
        using var config = new TemporaryHistory();
        ConnectionProfile? submitted = null;
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult(true);
            }, history: config.Open());
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "sa", "secret");
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 3;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            var parameters = Find<TextBox>(dialog, "AdditionalConnectionParameters");
            Assert.True(parameters.IsEffectivelyEnabled);
            parameters.Text = " ApplicationIntent=ReadOnly;MultiSubnetFailover=True ";
            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal("ApplicationIntent=ReadOnly;MultiSubnetFailover=True", submitted!.AdditionalParameters);
            Assert.Contains("ApplicationIntent=ReadOnly", config.ReadJson(), StringComparison.Ordinal);

            var reopened = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(true), history: config.Open());
            dismissed = reopened.ShowDialog(owner);
            Click(Find<Button>(reopened, "Options"));
            Find<TabControl>(reopened, "ConnectionOptionsTabs").SelectedIndex = 3;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("ApplicationIntent=ReadOnly;MultiSubnetFailover=True",
                Find<TextBox>(reopened, "AdditionalConnectionParameters").Text);
            reopened.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("PWD=secret", "Enter the password on the Login tab.")]
    [InlineData("Password = secret;ApplicationIntent=ReadOnly", "Enter the password on the Login tab.")]
    [InlineData("NotAKeyword=1", "The additional connection parameters are not valid:")]
    [InlineData("ApplicationIntent", "The additional connection parameters are not valid:")]
    public async Task C08_InvalidAdditionalParametersShowInlineErrorAndNeverOpenConnection(string text, string message)
    {
        var dialog = CreateDialog((_, _, _, _) => throw new InvalidOperationException());
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "sa", "secret");
            Click(Find<Button>(dialog, "Options"));
            var tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            tabs.SelectedIndex = 3;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Find<TextBox>(dialog, "AdditionalConnectionParameters").Text = text;
            // Connect from the collapsed form re-expands the options and shows the offending tab.
            Click(Find<Button>(dialog, "Options"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Click(Find<Button>(dialog, "Connect"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.Equal(3, tabs.SelectedIndex);
            var error = Find<TextBlock>(dialog, "AdditionalConnectionParametersError");
            Assert.True(error.IsVisible);
            Assert.StartsWith(message, error.Text, StringComparison.Ordinal);
            Assert.True(Find<TextBox>(dialog, "AdditionalConnectionParameters").IsFocused);
            Assert.True(dialog.IsVisible);

            Find<TextBox>(dialog, "AdditionalConnectionParameters").Text = "";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(error.IsVisible);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, 0, EnclaveAttestationProtocol.HostGuardianService)]
    [InlineData(true, 1, EnclaveAttestationProtocol.AzureAttestation)]
    [InlineData(false, 2, EnclaveAttestationProtocol.None)]
    public async Task C12_AlwaysEncryptedControlDependenciesAndHistoryRoundTrip(bool dark, int protocolIndex,
        EnclaveAttestationProtocol expectedProtocol)
    {
        using var config = new TemporaryHistory();
        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var owner = new Window();
        owner.Show();
        try
        {
            ConnectionProfile? submitted = null;
            var dialog = new ConnectDialog(app.Language, (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult(true);
            }, history: config.Open());
            var dismissed = dialog.ShowDialog<bool>(owner);
            await FillSqlLogin(dialog, "dev-server", "analyst", "secret");
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 2;
            var encrypted = Find<CheckBox>(dialog, "EnableAlwaysEncrypted");
            var enclaves = Find<CheckBox>(dialog, "EnableSecureEnclaves");
            var protocol = Find<ComboBox>(dialog, "AttestationProtocol");
            var url = Find<TextBox>(dialog, "AttestationUrl");

            Assert.True(encrypted.IsEnabled);
            Assert.False(encrypted.IsChecked);
            Assert.False(enclaves.IsEnabled);
            Assert.False(protocol.IsEnabled);
            Assert.False(url.IsEnabled);
            Assert.Equal(0, protocol.SelectedIndex);
            encrypted.IsChecked = true;
            Assert.True(enclaves.IsEnabled);
            Assert.False(protocol.IsEnabled);
            enclaves.IsChecked = true;
            Assert.True(protocol.IsEnabled);
            Assert.True(url.IsEnabled);
            url.Text = "https://attestation.example";
            protocol.SelectedIndex = protocolIndex;
            Assert.Equal(expectedProtocol != EnclaveAttestationProtocol.None, url.IsEnabled);
            encrypted.IsChecked = false;
            Assert.False(url.IsEnabled);
            Assert.False(protocol.IsEnabled);
            encrypted.IsChecked = true;

            var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
            if (protocolIndex < 2 && !string.IsNullOrWhiteSpace(outputDir))
            {
                Directory.CreateDirectory(outputDir);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var size = new PixelSize((int)Math.Ceiling(dialog.Bounds.Width), (int)Math.Ceiling(dialog.Bounds.Height));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(outputDir, $"C-12-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            Click(Find<Button>(dialog, "Connect"));
            Assert.True(await dismissed.WaitAsync(TimeSpan.FromSeconds(5)));
            var expectedUrl = expectedProtocol == EnclaveAttestationProtocol.None ? "" : "https://attestation.example";
            Assert.True(submitted!.AlwaysEncrypted);
            Assert.Equal(expectedProtocol, submitted.AttestationProtocol);
            Assert.Equal(expectedUrl, submitted.AttestationUrl);

            var reopened = new ConnectDialog(app.Language, (_, _, _, _) => Task.FromResult(false), history: config.Open());
            var reopenedDismissed = reopened.ShowDialog(owner);
            Click(Find<Button>(reopened, "Options"));
            Find<TabControl>(reopened, "ConnectionOptionsTabs").SelectedIndex = 2;
            Assert.True(Find<CheckBox>(reopened, "EnableAlwaysEncrypted").IsChecked);
            Assert.True(Find<CheckBox>(reopened, "EnableSecureEnclaves").IsChecked);
            Assert.Equal(protocolIndex, Find<ComboBox>(reopened, "AttestationProtocol").SelectedIndex);
            Assert.Equal(expectedUrl, Find<TextBox>(reopened, "AttestationUrl").Text);
            reopened.Close();
            await reopenedDismissed;
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public async Task C08_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        var owner = new Window();
        owner.Show();
        try
        {
            foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                var dialog = CreateDialog((_, _, _, _) => throw new InvalidOperationException());
                var dismissed = dialog.ShowDialog(owner);
                await FillSqlLogin(dialog, "db.example", "sa", "secret");
                Click(Find<Button>(dialog, "Options"));
                Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 3;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Find<TextBox>(dialog, "AdditionalConnectionParameters").Text = "ApplicationIntent=ReadOnly;PWD=secret";
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Click(Find<Button>(dialog, "Connect"));
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

                var size = new PixelSize((int)Math.Ceiling(dialog.Bounds.Width), (int)Math.Ceiling(dialog.Bounds.Height));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(outputDir, $"C-08-{suffix}.png"), new PngBitmapEncoderOptions());
                dialog.Close();
                await dismissed;
            }
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public async Task C06_EmptyLoginFromConnectionPropertiesSwitchesToLoginTab()
    {
        var dialog = CreateDialog((_, _, _, _) => throw new InvalidOperationException());
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<TextBox>(dialog, "ServerName").Text = "db.example";
            Click(Find<Button>(dialog, "Options"));
            var tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            tabs.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Click(Find<Button>(dialog, "Connect"));
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.True(Find<TextBlock>(dialog, "LoginRequired").IsVisible);
            Assert.True(Find<TextBox>(dialog, "Login").IsFocused);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C06_BusyConnectDisablesExpandedTabsAndBlocksAltO()
    {
        var pending = new TaskCompletionSource<bool>();
        var dialog = CreateDialog((_, _, _, token) =>
        {
            token.Register(() => pending.TrySetCanceled(token));
            return pending.Task;
        });
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "db.example", "sa", "secret");
            Click(Find<Button>(dialog, "Options"));
            var tabs = Find<TabControl>(dialog, "ConnectionOptionsTabs");
            tabs.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Click(Find<Button>(dialog, "Connect"));
            Assert.False(tabs.IsEffectivelyEnabled);
            Assert.False(Find<Button>(dialog, "ResetAll").IsEffectivelyEnabled);
            dialog.KeyPress(Key.O, RawInputModifiers.Alt, PhysicalKey.O, null);
            Assert.Equal("Options <<", Find<Button>(dialog, "Options").Content);

            Click(Find<Button>(dialog, "Cancel"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(tabs.IsEffectivelyEnabled);
            Assert.True(Find<Button>(dialog, "ResetAll").IsEffectivelyEnabled);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            pending.TrySetResult(false);
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG001_16_KerberosNoTicketShowsKinitGuidanceAndRefreshEnablesConnect()
    {
        var cache = new MutableKerberosTicketCache(KerberosTicketStatus.None);
        ConnectionProfile? submitted = null;
        string? submittedPassword = null;
        var opens = 0;
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, password, _, _) =>
        {
            opens++;
            submitted = profile;
            submittedPassword = password;
            return Task.FromResult(true);
        }, kerberosTicketCache: cache);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog<bool>(owner);
            var authentication = Find<ComboBox>(dialog, "Authentication");
            var server = Find<TextBox>(dialog, "ServerName");
            var login = Find<TextBox>(dialog, "Login");
            var password = Find<TextBox>(dialog, "Password");
            var remember = Find<CheckBox>(dialog, "RememberPassword");
            var refresh = Find<HyperlinkButton>(dialog, "RefreshKerberosTicket");
            var connect = Find<Button>(dialog, "Connect");

            Assert.False(refresh.IsVisible);
            authentication.SelectedIndex = 0;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.Equal("User name:", AutomationProperties.GetName(login));
            Assert.False(login.IsEnabled);
            Assert.True(login.IsReadOnly);
            Assert.Equal("(no ticket)", login.Text);
            Assert.False(password.IsEnabled);
            Assert.False(remember.IsEnabled);
            Assert.True(refresh.IsVisible);
            Assert.Equal("Refresh", refresh.Content);
            Assert.Equal("Refresh Kerberos ticket", AutomationProperties.GetName(refresh));

            server.Text = "sql2022.f01.test";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(connect.IsEnabled);

            Click(connect);
            var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
            Assert.Equal(0, opens);
            Assert.Equal("Connect to Server", error.Title);
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Cannot connect to sql2022.f01.test.", messages);
            Assert.Contains(messages, text => text?.Contains("No Kerberos ticket found.", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("kinit user@REALM", StringComparison.Ordinal) == true);

            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(dialog.IsVisible);
            Assert.Equal("sql2022.f01.test", server.Text);
            Assert.True(server.IsFocused);

            cache.Status = new KerberosTicketStatus(true, "probe@F01.TEST");
            Click(refresh);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("probe@F01.TEST", login.Text);

            Click(connect);
            Assert.True(await dismissed.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, opens);
            Assert.Equal(new ConnectionProfile("sql2022.f01.test", "probe@F01.TEST")
            {
                Authentication = ConnectionAuthentication.Kerberos
            }, submitted);
            Assert.Empty(submittedPassword!);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C09_KerberosSpnLookupFailureShowsSpnGuidanceAndPreservesDialog()
    {
        var cache = new MutableKerberosTicketCache(new KerberosTicketStatus(true, "probe@F01.TEST"));
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language, (profile, _, _, _) =>
            Task.FromException<bool>(new KerberosAuthenticationException(
                KerberosAuthenticationFailure.SpnLookup,
                Localizer.CoreText("ConnectionKerberosSpnLookupFailed",
                    ConnectionProfile.FormatKerberosSpn(profile.Server)),
                new InvalidOperationException("Server not found in Kerberos database"))),
            kerberosTicketCache: cache);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            Find<ComboBox>(dialog, "Authentication").SelectedIndex = 0;
            Find<TextBox>(dialog, "ServerName").Text = "sql2022.f01.test,1433";
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Click(Find<Button>(dialog, "Connect"));
            var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
            var messages = error.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains("Cannot connect to sql2022.f01.test,1433.", messages);
            Assert.Contains(messages, text => text?.Contains("MSSQLSvc/sql2022.f01.test:1433", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("Server not found in Kerberos database", StringComparison.Ordinal) == true);

            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(dialog.IsVisible);
            Assert.Equal("probe@F01.TEST", Find<TextBox>(dialog, "Login").Text);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C09_KerberosMruRecallShowsLiveTicketAndKeepsSqlLoginSeparate()
    {
        using var config = new TemporaryHistory();
        var history = config.Open();
        history.Record(new ConnectionProfile("sql2022.f01.test", "stale@OLD.REALM")
        {
            Authentication = ConnectionAuthentication.Kerberos
        });

        var cache = new MutableKerberosTicketCache(new KerberosTicketStatus(true, "fresh@F01.TEST"));
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(false), history: config.Open(), kerberosTicketCache: cache);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            var authentication = Find<ComboBox>(dialog, "Authentication");
            var login = Find<TextBox>(dialog, "Login");
            var refresh = Find<HyperlinkButton>(dialog, "RefreshKerberosTicket");

            Assert.Equal(0, authentication.SelectedIndex);
            Assert.Equal("fresh@F01.TEST", login.Text);
            Assert.True(refresh.IsVisible);
            Assert.True(Find<TextBox>(dialog, "ServerName").IsFocused);

            authentication.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(refresh.IsVisible);
            Assert.True(login.IsEnabled);
            Assert.False(login.IsReadOnly);
            Assert.True(string.IsNullOrEmpty(login.Text));

            login.Text = "sa";
            authentication.SelectedIndex = 0;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("fresh@F01.TEST", login.Text);
            Assert.True(refresh.IsVisible);

            authentication.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("sa", login.Text);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C18_WindowsLogonShowsWindowsAuthenticationWithTheAccountAndNoRefresh()
    {
        using var config = new TemporaryHistory();
        var history = config.Open();
        history.Record(new ConnectionProfile("sql01.contoso.test", "")
        {
            Authentication = ConnectionAuthentication.Kerberos
        });

        var cache = new WindowsLogonCache(new KerberosTicketStatus(true, "CONTOSO\\alice"));
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(false), history: config.Open(), kerberosTicketCache: cache);
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var authentication = Find<ComboBox>(dialog, "Authentication");
            var login = Find<TextBox>(dialog, "Login");
            var refresh = Find<HyperlinkButton>(dialog, "RefreshKerberosTicket");

            Assert.Equal(0, authentication.SelectedIndex);
            Assert.Equal("Windows Authentication", ((ComboBoxItem)authentication.Items[0]!).Content);
            Assert.Equal("CONTOSO\\alice", login.Text);
            Assert.True(login.IsReadOnly);
            Assert.False(refresh.IsVisible);

            authentication.SelectedIndex = 1;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            authentication.SelectedIndex = 0;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("CONTOSO\\alice", login.Text);
            Assert.False(refresh.IsVisible);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C18_TicketCacheKeepsKerberosAuthenticationLabel()
    {
        var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
            (_, _, _, _) => Task.FromResult(false),
            kerberosTicketCache: new MutableKerberosTicketCache(KerberosTicketStatus.None));
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            var authentication = Find<ComboBox>(dialog, "Authentication");

            Assert.Equal("Kerberos Authentication", ((ComboBoxItem)authentication.Items[0]!).Content);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C16_StrictRefusalShowsExplanationAndKeepsStrictAfterOk()
    {
        const string providerMessage = "The client was unable to establish a connection because of an error during connection initialization process before login. (provider: SSL Provider, error: 31 - Encryption(ssl/tls) handshake failed)";
        var expectedExplanation = Localizer.CoreText("ConnectionStrictRefused");
        var dialog = CreateDialog((_, _, _, _) => Task.FromException<bool>(
            new StrictEncryptionRefusedException(expectedExplanation, new InvalidOperationException(providerMessage))));
        var owner = new Window();
        owner.Show();
        try
        {
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "sql2022.example,1433", "sa", "secret");
            var encryption = Find<ComboBox>(dialog, "Encryption");
            encryption.SelectedIndex = 2;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(ConnectionEncryption.Strict, Assert.IsType<ComboBoxItem>(encryption.SelectedItem).Tag);

            Click(Find<Button>(dialog, "Connect"));

            var error = await WaitForWindow<ErrorDialog>(dialog);
            var textBlocks = error.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text).ToList();
            var headingIndex = textBlocks.IndexOf("Cannot connect to sql2022.example,1433.");
            var detailIndex = textBlocks.IndexOf(expectedExplanation);
            var additionalIndex = textBlocks.IndexOf("Additional information:");
            var providerIndex = textBlocks.FindIndex(text => text?.Contains(providerMessage, StringComparison.Ordinal) == true);

            Assert.True(headingIndex >= 0, "Expected standard connection failure heading.");
            Assert.True(detailIndex > headingIndex, "Expected TSDM Strict explanation below heading.");
            Assert.True(additionalIndex > detailIndex, "Expected TSDM Strict explanation above Additional information.");
            Assert.True(providerIndex > additionalIndex, "Expected provider message under Additional information.");

            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.True(dialog.IsVisible);
            Assert.True(Find<Button>(dialog, "Connect").IsEnabled);
            Assert.Equal(ConnectionEncryption.Strict, Assert.IsType<ComboBoxItem>(encryption.SelectedItem).Tag);
            var trust = Find<CheckBox>(dialog, "TrustServerCertificate");
            Assert.False(trust.IsChecked);
            Assert.False(trust.IsEnabled);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task C16_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        var owner = new Window();
        owner.Show();
        try
        {
            const string providerMessage = "The client was unable to establish a connection because of an error during connection initialization process before login. Possible causes include the following: the client tried to connect to an unsupported version of SQL Server; the server was too busy to accept new connections; or there was a resource limitation (insufficient memory or maximum allowed connections) on the server. (provider: SSL Provider, error: 31 - Encryption(ssl/tls) handshake failed)";
            var explanation = Localizer.CoreText("ConnectionStrictRefused");
            foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                var dialog = CreateDialog((_, _, _, _) => Task.FromException<bool>(
                    new StrictEncryptionRefusedException(explanation, new InvalidOperationException(providerMessage))));
                var dismissed = dialog.ShowDialog(owner);
                await FillSqlLogin(dialog, "127.0.0.1,15432", "sa", "secret");
                Find<ComboBox>(dialog, "Encryption").SelectedIndex = 2;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                Click(Find<Button>(dialog, "Connect"));

                var error = await WaitForWindow<ErrorDialog>(dialog);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var size = new PixelSize((int)Math.Ceiling(error.Bounds.Width), (int)Math.Ceiling(error.Bounds.Height));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(error);
                bitmap.Save(Path.Combine(outputDir, $"C-16-{suffix}.png"), new PngBitmapEncoderOptions());

                Click(Find<Button>(error, "ErrorOk"));
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                dialog.Close();
                await dismissed;
            }
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task C11_BrowseConfirmsAndSubmitsOnlyTheAcceptedDatabase(bool dark)
    {
        using var config = new TemporaryHistory();
        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var owner = new Window();
        owner.Show();
        try
        {
            var history = config.Open();
            ConnectionProfile? submitted = null;
            var browseCalls = 0;
            var dialog = new ConnectDialog(app.Language, (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult(true);
            }, history: history, browseDatabases: (profile, password, _, _) =>
            {
                browseCalls++;
                Assert.Equal("dev-server", profile.Server);
                Assert.Equal("analyst", profile.Login);
                Assert.Equal("secret", password);
                Assert.Empty(profile.Database);
                return Task.FromResult<IReadOnlyList<string>>(["master", "sales"]);
            });
            var dismissed = dialog.ShowDialog<bool>(owner);
            await FillSqlLogin(dialog, "dev-server", "analyst", "secret");
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
            var database = Find<TextBox>(dialog, "ConnectToDatabase");
            database.Text = "previous";

            var prompt = await StartDatabaseBrowse(dialog);
            Click(Find<Button>(prompt, "DeclineDatabaseBrowse"));
            Assert.Equal(0, browseCalls);
            Assert.Equal("previous", database.Text);

            prompt = await StartDatabaseBrowse(dialog);
            Click(Find<Button>(prompt, "ConfirmDatabaseBrowse"));
            var picker = await WaitForWindow<BrowseDatabaseDialog>(dialog);
            var tree = Find<TreeView>(picker, "ServerDatabases");
            var root = Assert.IsType<TreeViewItem>(Assert.Single(tree.Items));
            Assert.Equal(new[] { "master", "sales" }, root.Items.Cast<TreeViewItem>().Select(item => item.Header));
            Click(Find<Button>(picker, "CancelDatabaseBrowse"));
            Assert.Equal("previous", database.Text);

            prompt = await StartDatabaseBrowse(dialog);
            Click(Find<Button>(prompt, "ConfirmDatabaseBrowse"));
            picker = await WaitForWindow<BrowseDatabaseDialog>(dialog);
            tree = Find<TreeView>(picker, "ServerDatabases");
            root = Assert.IsType<TreeViewItem>(Assert.Single(tree.Items));
            tree.SelectedItem = root.Items[1];
            await CaptureFeatureScreenshot(picker, $"C-11-{(dark ? "dark" : "light")}.png");
            Click(Find<Button>(picker, "SelectDatabase"));
            Assert.Equal("sales", database.Text);
            Assert.Equal(2, browseCalls);
            Assert.Empty(history.Entries);
            Assert.Null(submitted);

            Click(Find<Button>(dialog, "Connect"));
            Assert.True(await dismissed.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal("sales", submitted!.Database);
            Assert.Equal("sales", Assert.Single(history.Entries).Database);
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public async Task C11_BrowseAbortAndProviderFailureKeepTheFormAvailableForRetry()
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var loadStarted = new TaskCompletionSource<CancellationToken>();
            var calls = 0;
            var dialog = new ConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => throw new InvalidOperationException("Browse must not attach a session."),
                browseDatabases: async (_, _, _, token) =>
                {
                    if (++calls == 1)
                    {
                        loadStarted.SetResult(token);
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    }
                    throw new ArgumentException("Catalog unavailable");
                });
            var dismissed = dialog.ShowDialog(owner);
            await FillSqlLogin(dialog, "dev-server", "analyst", "secret");
            Click(Find<Button>(dialog, "Options"));
            Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
            var database = Find<TextBox>(dialog, "ConnectToDatabase");
            database.Text = "previous";
            var prompt = await StartDatabaseBrowse(dialog);
            Click(Find<Button>(prompt, "ConfirmDatabaseBrowse"));
            var token = await loadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Click(Find<Button>(dialog, "Cancel"));
            Assert.True(token.IsCancellationRequested);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            prompt = await StartDatabaseBrowse(dialog);
            Click(Find<Button>(prompt, "ConfirmDatabaseBrowse"));
            var error = await WaitForWindow<ErrorDialog>(dialog);
            Click(Find<Button>(error, "ErrorOk"));
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(dialog.IsVisible);
            Assert.Equal("previous", database.Text);
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    private static async Task<BrowseDatabaseDialog> StartDatabaseBrowse(ConnectDialog dialog)
    {
        var choices = await OpenDatabaseChoices(dialog);
        Assert.Equal(new[] { "<default>", "<Browse server...>" }, ServerNames(choices).Take(2));
        choices.SelectedIndex = 1;
        dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        return await WaitForWindow<BrowseDatabaseDialog>(dialog);
    }

    private static async Task CaptureFeatureScreenshot(Window window, string fileName)
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width), (int)Math.Ceiling(window.Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(outputDir, fileName), new PngBitmapEncoderOptions());
    }

    private sealed class WindowsLogonCache(KerberosTicketStatus status) : IKerberosTicketCache
    {
        public bool UsesWindowsLogon => true;

        public Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(status);
    }

    private sealed class MutableKerberosTicketCache(KerberosTicketStatus initial) : IKerberosTicketCache
    {
        public KerberosTicketStatus Status { get; set; } = initial;

        public Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Status);
    }

    private static async Task<ListBox> OpenDatabaseChoices(ConnectDialog dialog)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Click(Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "ShowDatabaseChoices"));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        return Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), list => list.Name == "DatabaseChoices");
    }

    private static async Task<ListBox> OpenRecentServers(ConnectDialog dialog)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Click(Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "ShowRecentServers"));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        return Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), list => list.Name == "RecentServers");
    }

    private static IEnumerable<string> ServerNames(ListBox list) =>
        list.Items.OfType<ListBoxItem>().Select(item => Assert.IsType<string>(item.Content));

    private sealed class TemporaryHistory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        public ConnectionHistory Open() => new(new AppPaths(_directory.FullName, "", "", ""), _ => { });

        public SettingsStore OpenSettings() => new(new AppPaths(_directory.FullName, "", "", ""), _ => { });

        public string ReadJson() => File.ReadAllText(Path.Combine(_directory.FullName, "connections.json"));

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private static async Task<T> WaitForWindow<T>(Window owner) where T : Window
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            if (owner.OwnedWindows.OfType<T>().SingleOrDefault() is { } window)
                return window;
            await Task.Delay(10, timeout.Token);
        }
    }

    private static async Task FillSqlLogin(ConnectDialog dialog, string server, string login, string password)
    {
        Find<TextBox>(dialog, "ServerName").Text = server;
        Find<TextBox>(dialog, "Login").Text = login;
        Find<TextBox>(dialog, "Password").Text = password;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static ConnectDialog CreateDialog(Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>>? open = null) =>
        new(((DesktopApp)Application.Current!).Language, open ?? ((_, _, _, _) => Task.FromResult(false)));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>().Distinct(), control => control.Name == name);
}
