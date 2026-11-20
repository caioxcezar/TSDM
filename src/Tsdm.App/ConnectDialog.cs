using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> openConnection)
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
        product.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("ConnectionBannerFontSize"));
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
        AddChoice(authentication, "ConnectionSqlAuthentication");
        AddChoice(authentication, "ConnectionEntraMfa");
        var sqlChoice = authentication.Items[1];
        var entraChoice = authentication.Items[2];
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
        AddRow(password, "ConnectionPassword");
        AddRow(remember);
        AddRow(encryption, "ConnectionEncryption");
        AddRow(trust);
        AddRow(host, "ConnectionCertificateHost");

        var connect = CreateButton("Connect", "ConnectionConnect");
        connect.IsDefault = true;
        connect.Classes.Add("accent");
        CancellationTokenSource? entraAttempt = null;
        var cancel = CreateButton("Cancel", "ConnectionCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) =>
        {
            if (entraAttempt != null)
                entraAttempt.Cancel();
            else
                Close();
        };
        var help = CreateButton("Help", "ConnectionHelp");
        help.Click += async (_, _) => await Launcher.LaunchUriAsync(HelpUri);
        var options = CreateButton("Options", "ConnectionOptions");
        options.IsEnabled = false;
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        footer.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { help, options }
        });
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

        bool UsesSqlLogin() => ReferenceEquals(authentication.SelectedItem, sqlChoice);
        bool UsesEntra() => ReferenceEquals(authentication.SelectedItem, entraChoice);
        void UpdateConnect() => connect.IsEnabled = !string.IsNullOrWhiteSpace(server.Text) &&
            (UsesEntra() || (UsesSqlLogin() && !string.IsNullOrWhiteSpace(login.Text)));

        string? sqlLogin = null;
        string? entraHint = null;
        var previousChoice = sqlChoice;
        authentication.SelectionChanged += (_, _) =>
        {
            if (ReferenceEquals(previousChoice, sqlChoice))
                sqlLogin = login.Text;
            else if (ReferenceEquals(previousChoice, entraChoice))
                entraHint = login.Text;

            var usesSqlLogin = UsesSqlLogin();
            previousChoice = authentication.SelectedItem;
            login.Text = usesSqlLogin ? sqlLogin : ReferenceEquals(previousChoice, entraChoice) ? entraHint : null;
            var loginKey = usesSqlLogin ? "ConnectionLogin" : "ConnectionUserName";
            loginLabel!.Bind(TextBlock.TextProperty, LocExtension.Bind(language, loginKey));
            login.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, loginKey));
            login.IsEnabled = !ReferenceEquals(authentication.SelectedItem, authentication.Items[0]);
            password.IsEnabled = usesSqlLogin;
            UpdateConnect();
        };
        authentication.SelectedItem = sqlChoice;
        server.TextChanged += (_, _) => UpdateConnect();
        login.TextChanged += (_, _) => UpdateConnect();
        Opened += (_, _) => server.Focus();

        connect.Click += async (_, _) =>
        {
            if (!form.IsEnabled || !connect.IsEnabled)
                return;

            var profile = new ConnectionProfile(server.Text!.Trim(), (UsesEntra() ? login.Text?.Trim() : login.Text) ?? "")
            {
                Authentication = UsesEntra() ? ConnectionAuthentication.EntraMfa : ConnectionAuthentication.SqlLogin,
                Encryption = SelectedEncryption(),
                TrustServerCertificate = trust.IsChecked == true,
                HostNameInCertificate = host.IsEnabled ? host.Text?.Trim() ?? "" : ""
            };
            using var cancellation = new CancellationTokenSource();
            if (UsesEntra())
                entraAttempt = cancellation;
            void CancelRequest(object? sender, EventArgs args) => cancellation.Cancel();
            Closed += CancelRequest;
            form.IsEnabled = false;
            connect.IsEnabled = false;
            try
            {
                var opened = await openConnection(profile, UsesSqlLogin() ? password.Text ?? "" : "",
                    ShowDeviceCode, cancellation.Token);
                if (opened && IsVisible)
                    Close();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                Closed -= CancelRequest;
                entraAttempt = null;
                deviceCode.IsVisible = false;
                deviceCode.Text = null;
                form.IsEnabled = true;
                UpdateConnect();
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
