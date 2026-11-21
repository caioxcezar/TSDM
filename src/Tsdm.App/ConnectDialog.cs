using System.Data.Common;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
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
        ConnectionHistory? history = null, IConnectionPasswordStore? passwordStore = null)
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
        var recentServers = new ListBox { Name = "RecentServers", MaxHeight = 260 };
        recentServers.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionServerHistory"));
        var serverDropDown = new Popup
        {
            PlacementTarget = server,
            IsLightDismissEnabled = true,
            ShouldUseOverlayLayer = true,
            Child = recentServers
        };
        var historyButton = new Button
        {
            Name = "ShowRecentServers",
            Content = new PathIcon { Data = Geometry.Parse("M 0,0 L 4,4 L 8,0"), Width = 10, Height = 6 },
            IsVisible = history != null
        };
        historyButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionServerHistory"));
        server.InnerRightContent = new Panel { Children = { historyButton, serverDropDown } };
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
        ToolTip.SetShowOnDisabled(remember, true);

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
        ConnectionPasswordKey? passwordKey = null;
        CancellationTokenSource? keyringLookup = null;
        Task<bool>? keyringAvailability = null;
        bool? keyringAvailable = null;
        string? prefilledPassword = null;
        var rememberChanges = 0;
        var updatingIdentity = false;

        remember.PropertyChanged += (_, args) =>
        {
            if (args.Property == ToggleButton.IsCheckedProperty)
                rememberChanges++;
        };

        string LoginName(ConnectionAuthentication mode) =>
            (mode == ConnectionAuthentication.SqlLogin ? login.Text : login.Text?.Trim()) ?? "";

        ConnectionPasswordKey? CurrentPasswordKey()
        {
            var mode = SelectedAuthentication();
            if (!AcceptsPassword(mode) || string.IsNullOrWhiteSpace(server.Text) ||
                string.IsNullOrWhiteSpace(LoginName(mode!.Value)))
                return null;

            return ConnectionPasswordKey.Create(server.Text, mode.Value, LoginName(mode.Value));
        }

        void UpdateRemember()
        {
            var acceptsPassword = AcceptsPassword(SelectedAuthentication());
            remember.IsEnabled = acceptsPassword && keyringAvailable == true;
            ToolTip.SetTip(remember, acceptsPassword && keyringAvailable == false
                ? language["ConnectionKeyringUnavailable"] : null);
        }

        void UpdatePasswordKey(bool preserveDraft = false)
        {
            if (passwordStore is null || updatingIdentity || CurrentPasswordKey() == passwordKey)
                return;

            var clearPassword = passwordKey.HasValue && !preserveDraft;
            passwordKey = CurrentPasswordKey();
            prefilledPassword = null;
            remember.IsChecked = false;
            if (clearPassword)
                password.Text = null;
            LoadPassword();
        }

        async void LoadPassword(bool opening = false)
        {
            keyringLookup?.Cancel();
            if (passwordStore is null || keyringAvailable != true || passwordKey is not { } key)
                return;

            using var lookup = new CancellationTokenSource();
            keyringLookup = lookup;
            var draft = password.Text;
            var changesAtLookup = rememberChanges;
            var saved = await passwordStore.ReadAsync(key, lookup.Token);
            if (ReferenceEquals(keyringLookup, lookup))
                keyringLookup = null;
            if (lookup.IsCancellationRequested || !IsVisible || saved is null)
                return;

            if (attempt != null)
                return;
            if (string.IsNullOrEmpty(draft) && string.IsNullOrEmpty(password.Text))
            {
                prefilledPassword = saved;
                password.Text = saved;
                if (rememberChanges == changesAtLookup)
                    remember.IsChecked = true;
                if (opening && password.IsFocused)
                {
                    server.Focus();
                    server.SelectAll();
                }
            }
            UpdateConnect();
        }

        authentication.SelectionChanged += (_, _) =>
        {
            var recalling = updatingIdentity;
            updatingIdentity = true;
            if (previousMode is { } previous)
            {
                loginInputs[previous] = login.Text;
                if (AcceptsPassword(previous))
                    passwordInputs[previous] = password.Text == prefilledPassword ? null : password.Text;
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
            updatingIdentity = recalling;
            UpdatePasswordKey(preserveDraft: true);
            UpdateRemember();
            UpdateConnect();
        };
        authentication.SelectedItem = sqlChoice;
        server.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                UpdatePasswordKey();
        };
        login.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
                UpdatePasswordKey();
        };
        server.TextChanged += (_, _) => UpdateConnect();
        login.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(login.Text))
                loginError.IsVisible = false;
            UpdateConnect();
        };
        password.TextChanged += (_, _) => UpdateConnect();
        ConnectionProfile? recalled = null;
        history?.Reload();
        if (history?.Entries.FirstOrDefault() is { } latest)
            Recall(latest);

        Closed += (_, _) => keyringLookup?.Cancel();
        Opened += async (_, _) =>
        {
            if (recalled != null && password.IsEnabled && string.IsNullOrEmpty(password.Text))
                password.Focus();
            else
            {
                server.Focus();
                server.SelectAll();
            }

            if (passwordStore is null)
                return;
            keyringAvailable = await (keyringAvailability ??= passwordStore.IsAvailableAsync());
            if (IsVisible)
            {
                UpdateRemember();
                LoadPassword(opening: true);
            }
        };

        historyButton.Click += (_, _) => ShowServerHistory();
        serverDropDown.Opened += (_, _) => Dispatcher.UIThread.Post(FocusHistorySelection, DispatcherPriority.Loaded);
        server.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F4 || (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt))
            {
                ShowServerHistory();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        recentServers.AddHandler(KeyDownEvent, (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Delete when (recentServers.Items.OfType<ListBoxItem>().FirstOrDefault(item => item.IsPointerOver)
                    ?? recentServers.SelectedItem) is ListBoxItem { Tag: ConnectionProfile entry }:
                    var index = recentServers.SelectedIndex;
                    history!.Remove(entry.Server);
                    RefreshHistory(index);
                    if (recentServers.Items.Count == 0)
                        CloseServerHistory();
                    break;
                case Key.Enter when recentServers.SelectedItem is ListBoxItem { Tag: ConnectionProfile entry }:
                    Recall(entry);
                    CloseServerHistory();
                    break;
                case Key.Escape:
                case Key.F4:
                    CloseServerHistory();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        void ShowServerHistory()
        {
            if (serverDropDown.IsOpen)
            {
                CloseServerHistory();
                return;
            }

            RefreshHistory(0);
            if (recentServers.Items.Count == 0)
                return;
            serverDropDown.Width = server.Bounds.Width;
            serverDropDown.IsOpen = true;
        }

        void RefreshHistory(int index)
        {
            recentServers.Items.Clear();
            foreach (var profile in history?.Entries ?? [])
            {
                var item = new ListBoxItem { Content = profile.Server, Tag = profile };
                item.Tapped += (_, _) =>
                {
                    Recall(profile);
                    CloseServerHistory();
                };
                recentServers.Items.Add(item);
            }
            recentServers.SelectedIndex = Math.Min(index, recentServers.Items.Count - 1);
            FocusHistorySelection();
        }

        void FocusHistorySelection()
        {
            if (serverDropDown.IsOpen && recentServers.SelectedItem is ListBoxItem selected)
                selected.Focus();
        }

        void CloseServerHistory()
        {
            serverDropDown.IsOpen = false;
            server.Focus();
        }

        void Recall(ConnectionProfile profile)
        {
            updatingIdentity = true;
            recalled = profile;
            server.Text = profile.Server;
            authentication.SelectedItem = authentication.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, profile.Authentication)) ?? sqlChoice;
            loginInputs.Clear();
            passwordInputs.Clear();
            login.Text = profile.Login;
            password.Text = null;
            prefilledPassword = null;
            remember.IsChecked = false;
            encryption.SelectedItem = encryption.Items.OfType<ComboBoxItem>()
                .First(item => Equals(item.Tag, profile.Encryption));
            trust.IsChecked = profile.Encryption != ConnectionEncryption.Strict && profile.TrustServerCertificate;
            host.Text = profile.HostNameInCertificate;
            updatingIdentity = false;
            if (CurrentPasswordKey() == passwordKey)
                LoadPassword();
            else
                UpdatePasswordKey();
            UpdateConnect();
        }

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

            var userName = LoginName(mode);
            var serverName = server.Text!.Trim();
            var defaults = recalled != null && string.Equals(recalled.Server, serverName, StringComparison.OrdinalIgnoreCase)
                ? recalled : new ConnectionProfile(serverName, "");
            var profile = defaults with
            {
                Server = serverName,
                Login = userName,
                Authentication = mode,
                Encryption = SelectedEncryption(),
                TrustServerCertificate = trust.IsChecked == true,
                HostNameInCertificate = host.IsEnabled ? host.Text?.Trim() ?? "" : ""
            };
            var submittedPassword = AcceptsPassword(mode) ? password.Text ?? "" : "";
            var rememberPassword = remember.IsChecked == true;
            var submittedKey = CurrentPasswordKey();
            using var cancellation = new CancellationTokenSource();
            attempt = cancellation;
            Closed += CancelRequest;
            TextBox? focusAfterAttempt = null;
            var connected = false;
            try
            {
                SetBusy(true);
                var persistPassword = passwordStore is not null && submittedKey.HasValue &&
                    await (keyringAvailability ??= passwordStore.IsAvailableAsync()).WaitAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                connected = await TryOpen(profile, allowTrustPrompt: true, persistPassword);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                focusAfterAttempt = server;
            }
            finally
            {
                Closed -= CancelRequest;
                attempt = null;
                if (connected)
                {
                    if (IsVisible)
                        Close(true);
                }
                else
                {
                    SetBusy(false);
                    if (IsVisible)
                        focusAfterAttempt?.Focus();
                }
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

            async Task<bool> TryOpen(ConnectionProfile candidate, bool allowTrustPrompt, bool persistPassword)
            {
                try
                {
                    var opened = await openConnection(candidate, submittedPassword,
                        ShowDeviceCode, cancellation.Token);
                    if (!opened || cancellation.IsCancellationRequested || !IsVisible)
                        return false;
                    if (persistPassword && passwordStore is not null && submittedKey is { } key)
                    {
                        keyringLookup?.Cancel();
                        var saved = await passwordStore.SaveAsync(key, rememberPassword ? submittedPassword : null,
                            language["ConnectionKeyringItem"], cancellation.Token).WaitAsync(cancellation.Token);
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (!IsVisible)
                            return false;
                        history?.Record(candidate);
                        if (!saved)
                        {
                            SetBusy(false);
                            await new ErrorDialog(language["ConnectDialogTitle"],
                                language["ConnectionKeyringWriteFailed"], []).ShowDialog(this);
                        }
                        return true;
                    }
                    history?.Record(candidate);
                    return true;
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
                        !candidate.TrustServerCertificate && history?.Contains(candidate.Server) != true &&
                        await ConfirmCertificateTrust(candidate.Server, error.Message))
                    {
                        if (!IsVisible || cancellation.IsCancellationRequested)
                            return false;
                        trust.IsChecked = true;
                        SetBusy(true);
                        return await TryOpen(candidate with { TrustServerCertificate = true, HostNameInCertificate = "" },
                            allowTrustPrompt: false, persistPassword);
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
