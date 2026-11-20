using System.Data.Common;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed class ConnectDialog : Window
{
    private static readonly Uri HelpUri = new(
        "https://learn.microsoft.com/ssms/f1-help/connect-to-server-login-page-database-engine");

    public ConnectDialog(Localizer language,
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> openConnection,
        Func<string, bool>? isKnownServer = null)
    {
        Bind(TitleProperty, LocExtension.Bind(language, "ConnectDialogTitle"));
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var product = new TextBlock { Name = "ConnectionBrand", FontWeight = FontWeight.Bold };
        product.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ProductName"));
        product.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("ProductBannerFontSize"));
        var engine = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        engine.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionDatabaseEngine"));
        var banner = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { product, engine }
        };

        var serverType = new ComboBox { Name = "ServerType", IsEnabled = false };
        AddChoice(serverType, "ConnectionDatabaseEngine");
        serverType.SelectedIndex = 0;
        var server = new TextBox { Name = "ServerName" };
        var authentication = new ComboBox { Name = "Authentication" };
        AddChoice(authentication, "ConnectionKerberos");
        var sqlChoice = AddChoice(authentication, "ConnectionSqlAuthentication");
        sqlChoice.Tag = ConnectionAuthentication.SqlLogin;
        AddChoice(authentication, "ConnectionEntraMfa").Tag = ConnectionAuthentication.EntraMfa;
        AddChoice(authentication, "ConnectionEntraPassword").Tag = ConnectionAuthentication.EntraPassword;
        AddChoice(authentication, "ConnectionEntraServicePrincipal").Tag = ConnectionAuthentication.EntraServicePrincipal;
        AddChoice(authentication, "ConnectionEntraManagedIdentity").Tag = ConnectionAuthentication.EntraManagedIdentity;
        AddChoice(authentication, "ConnectionEntraDefault").Tag = ConnectionAuthentication.EntraDefault;
        var login = new TextBox { Name = "Login" };
        var password = new TextBox { Name = "Password", PasswordChar = '●' };
        password.CopyingToClipboard += (_, e) => e.Handled = true;
        password.CuttingToClipboard += (_, e) => e.Handled = true;
        var remember = new CheckBox { Name = "RememberPassword", IsEnabled = false };
        remember.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionRememberPassword"));

        var encryption = new ComboBox { Name = "Encryption" };
        AddChoice(encryption, "ConnectionMandatory").Tag = ConnectionEncryption.Mandatory;
        AddChoice(encryption, "ConnectionOptional").Tag = ConnectionEncryption.Optional;
        AddChoice(encryption, "ConnectionStrict").Tag = ConnectionEncryption.Strict;
        encryption.SelectedIndex = 0;
        var trust = new CheckBox { Name = "TrustServerCertificate" };
        trust.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionTrustCertificate"));
        var host = new TextBox { Name = "HostNameInCertificate" };

        ConnectionEncryption SelectedEncryption() =>
            encryption.SelectedItem is ComboBoxItem { Tag: ConnectionEncryption mode }
                ? mode : ConnectionEncryption.Mandatory;

        void UpdateCertificateControls()
        {
            var mode = SelectedEncryption();
            trust.IsEnabled = mode != ConnectionEncryption.Strict;
            if (!trust.IsEnabled)
                trust.IsChecked = false;
            host.IsEnabled = mode != ConnectionEncryption.Optional && trust.IsChecked != true;
        }

        encryption.SelectionChanged += (_, _) => UpdateCertificateControls();
        trust.IsCheckedChanged += (_, _) => UpdateCertificateControls();
        UpdateCertificateControls();

        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        AddRow(serverType, "ConnectionServerType");
        AddRow(server, "ConnectionServerName");
        AddRow(authentication, "ConnectionAuthentication");
        var loginLabel = AddRow(login, "ConnectionLogin");
        var loginError = new TextBlock { Name = "LoginRequired", IsVisible = false };
        loginError.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionLoginRequired"));
        AddRow(loginError);
        AddRow(password, "ConnectionPassword");
        AddRow(remember);
        AddRow(encryption, "ConnectionEncryption");
        AddRow(trust);
        AddRow(host, "ConnectionCertificateHost");

        var connect = CreateButton("Connect", "ConnectionConnect");
        connect.IsDefault = true;
        connect.Classes.Add("accent");
        CancellationTokenSource? attempt = null;
        var cancel = CreateButton("Cancel", "ConnectionCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) =>
        {
            if (attempt != null)
                attempt.Cancel();
            else
                Close();
        };
        var help = CreateButton("Help", "ConnectionHelp");
        help.Click += async (_, _) => await Launcher.LaunchUriAsync(HelpUri);
        var options = CreateButton("Options", "ConnectionOptions");
        options.IsEnabled = false;
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var secondaryActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { help, options }
        };
        footer.Children.Add(secondaryActions);
        var connectingLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        connectingLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionConnecting"));
        var indicator = new ProgressBar { IsIndeterminate = true, Width = 32 };
        indicator.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionConnecting"));
        var progress = new StackPanel
        {
            Name = "ConnectionProgress",
            IsVisible = false,
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { indicator, connectingLabel }
        };
        footer.Children.Add(progress);
        var primaryActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { cancel, connect }
        };
        Grid.SetColumn(primaryActions, 1);
        footer.Children.Add(primaryActions);

        var deviceCode = new SelectableTextBlock
        {
            Name = "EntraDeviceCode",
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        deviceCode.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionEntraDeviceCode"));
        var body = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children = { banner, form, deviceCode, footer }
        };
        Content = body;

        ConnectionAuthentication? SelectedAuthentication() =>
            (authentication.SelectedItem as ComboBoxItem)?.Tag as ConnectionAuthentication?;

        static bool AcceptsPassword(ConnectionAuthentication? mode) =>
            mode is ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
                or ConnectionAuthentication.EntraServicePrincipal;

        void UpdateConnect()
        {
            var mode = SelectedAuthentication();
            connect.IsEnabled = mode.HasValue && !string.IsNullOrWhiteSpace(server.Text) &&
                (mode is not (ConnectionAuthentication.EntraPassword or ConnectionAuthentication.EntraServicePrincipal)
                    || !string.IsNullOrWhiteSpace(login.Text)) &&
                (mode is not (ConnectionAuthentication.EntraPassword or ConnectionAuthentication.EntraServicePrincipal)
                    || !string.IsNullOrEmpty(password.Text));
        }

        var loginInputs = new Dictionary<ConnectionAuthentication, string?>();
        var passwordInputs = new Dictionary<ConnectionAuthentication, string?>();
        ConnectionAuthentication? previousMode = null;
        authentication.SelectionChanged += (_, _) =>
        {
            if (previousMode is { } previous)
            {
                loginInputs[previous] = login.Text;
                if (AcceptsPassword(previous))
                    passwordInputs[previous] = password.Text;
            }

            loginError.IsVisible = false;
            var mode = SelectedAuthentication();
            previousMode = mode;
            login.Text = mode.HasValue ? loginInputs.GetValueOrDefault(mode.Value) : null;
            password.Text = mode.HasValue ? passwordInputs.GetValueOrDefault(mode.Value) : null;
            var loginKey = mode switch
            {
                ConnectionAuthentication.SqlLogin => "ConnectionLogin",
                ConnectionAuthentication.EntraManagedIdentity => "ConnectionUserAssignedIdentity",
                _ => "ConnectionUserName"
            };
            loginLabel!.Bind(TextBlock.TextProperty, LocExtension.Bind(language, loginKey));
            login.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, loginKey));
            login.IsEnabled = mode.HasValue;
            password.IsEnabled = AcceptsPassword(mode);
            UpdateConnect();
        };
        authentication.SelectedItem = sqlChoice;
        server.TextChanged += (_, _) => UpdateConnect();
        login.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(login.Text))
                loginError.IsVisible = false;
            UpdateConnect();
        };
        password.TextChanged += (_, _) => UpdateConnect();
        Opened += (_, _) => server.Focus();

        connect.Click += async (_, _) =>
        {
            if (attempt != null || !connect.IsEnabled || SelectedAuthentication() is not { } mode)
                return;

            if (mode == ConnectionAuthentication.SqlLogin && string.IsNullOrWhiteSpace(login.Text))
            {
                loginError.IsVisible = true;
                login.Focus();
                return;
            }

            var userName = mode == ConnectionAuthentication.SqlLogin ? login.Text : login.Text?.Trim();
            var profile = new ConnectionProfile(server.Text!.Trim(), userName ?? "")
            {
                Authentication = mode,
                Encryption = SelectedEncryption(),
                TrustServerCertificate = trust.IsChecked == true,
                HostNameInCertificate = host.IsEnabled ? host.Text?.Trim() ?? "" : ""
            };
            using var cancellation = new CancellationTokenSource();
            attempt = cancellation;
            Closed += CancelRequest;
            TextBox? focusAfterAttempt = null;
            try
            {
                SetBusy(true);
                if (await TryOpen(profile, allowTrustPrompt: true))
                    Close();

            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                focusAfterAttempt = server;
            }
            finally
            {
                Closed -= CancelRequest;
                attempt = null;
                SetBusy(false);
                if (IsVisible)
                    focusAfterAttempt?.Focus();
            }

            void CancelRequest(object? sender, EventArgs args) => cancellation.Cancel();

            void SetBusy(bool busy)
            {
                form.IsEnabled = !busy;
                secondaryActions.IsVisible = !busy;
                progress.IsVisible = busy;
                if (busy)
                {
                    connect.IsEnabled = false;
                    return;
                }
                deviceCode.IsVisible = false;
                deviceCode.Text = null;
                UpdateConnect();
            }

            async Task<bool> TryOpen(ConnectionProfile candidate, bool allowTrustPrompt)
            {
                try
                {
                    var opened = await openConnection(candidate, AcceptsPassword(mode) ? password.Text ?? "" : "",
                        ShowDeviceCode, cancellation.Token);
                    return opened && !cancellation.IsCancellationRequested && IsVisible;
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or ArgumentException or EntraSignInException)
                {
                    if (cancellation.IsCancellationRequested || !IsVisible)
                        return false;

                    var heading = error is EntraSignInException entraError
                        ? language[entraError.Failure switch
                        {
                            EntraSignInFailure.Configuration => "ConnectionEntraConfiguration",
                            EntraSignInFailure.AccountMismatch => "ConnectionEntraAccountMismatch",
                            _ => "ConnectionEntraSignInError"
                        }]
                        : language.Format("ConnectionFailed", candidate.Server);
                    var errors = OperationErrors.Capture(error is CertificateValidationException { InnerException: { } provider }
                        ? provider : error);
                    focusAfterAttempt = errors.Any(entry => entry.Server?.Number == 18456) ? password : server;
                    SetBusy(false);
                    var failure = new ErrorDialog(language["ConnectDialogTitle"], heading, errors);
                    await failure.ShowDialog(this);

                    if (allowTrustPrompt && IsVisible && !cancellation.IsCancellationRequested &&
                        error is CertificateValidationException && candidate.Encryption == ConnectionEncryption.Mandatory &&
                        !candidate.TrustServerCertificate && isKnownServer?.Invoke(candidate.Server) != true &&
                        await ConfirmCertificateTrust(candidate.Server, error.Message))
                    {
                        if (!IsVisible || cancellation.IsCancellationRequested)
                            return false;
                        trust.IsChecked = true;
                        SetBusy(true);
                        return await TryOpen(candidate with { TrustServerCertificate = true, HostNameInCertificate = "" },
                            allowTrustPrompt: false);
                    }
                    return false;
                }
            }

            async Task ShowDeviceCode(EntraDeviceCode code) =>
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!cancellation.IsCancellationRequested)
                    {
                        deviceCode.Text = language.Format("ConnectionEntraDeviceInstructions", code.VerificationUrl, code.Code);
                        deviceCode.IsVisible = true;
                    }
                });
        };

        Task<bool> ConfirmCertificateTrust(string serverName, string providerMessage)
        {
            var message = language.Format("ConnectionTrustPrompt", serverName, providerMessage);
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
            note.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionTrustNote"));
            var copy = CreateButton("CopyMessage", "ErrorCopy");
            var yes = CreateButton("Yes", "ConnectionTrustYes");
            var no = CreateButton("No", "ConnectionTrustNo");
            no.IsDefault = true;
            no.IsCancel = true;
            var prompt = new Window
            {
                Width = 520,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(24),
                    Spacing = 12,
                    Children =
                    {
                        new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxHeight = 200 },
                        note,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { copy, yes, no }
                        }
                    }
                }
            };
            prompt.Bind(TitleProperty, LocExtension.Bind(language, "ConnectDialogTitle"));
            copy.Click += async (_, _) =>
            {
                if (prompt.Clipboard is { } clipboard)
                    await clipboard.SetTextAsync(message);
            };
            yes.Click += (_, _) => prompt.Close(true);
            no.Click += (_, _) => prompt.Close(false);
            return prompt.ShowDialog<bool>(this);
        }

        TextBlock? AddRow(Control input, string? labelKey = null)
        {
            var row = form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            input.Margin = new Thickness(0, 2);
            input.HorizontalAlignment = HorizontalAlignment.Stretch;
            form.Children.Add(input);
            if (labelKey == null)
                return null;

            input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
            var label = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            Grid.SetRow(label, row);
            form.Children.Add(label);
            return label;
        }

        ComboBoxItem AddChoice(ComboBox box, string key)
        {
            var item = new ComboBoxItem();
            item.Bind(ContentProperty, LocExtension.Bind(language, key));
            box.Items.Add(item);
            return item;
        }

        Button CreateButton(string name, string key)
        {
            var button = new Button { Name = name };
            button.Bind(ContentProperty, LocExtension.Bind(language, key));
            return button;
        }
    }
}
