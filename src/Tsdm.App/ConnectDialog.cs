using System.Data.Common;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Turns DLG-001 into the New Server Registration dialog (P2-004 §4): tabs always shown, a
/// Registered server group at the bottom of the General tab and Test / Save in place of Connect / Options.</summary>
internal sealed record ConnectDialogRegistration(string Name, string Description, bool Editing,
    Func<string, bool> IsNameAvailable);

/// <summary>What the registration dialog saved; the password, when remembered, went to the keyring.</summary>
internal sealed record RegisteredServerDraft(string Name, string Description, ConnectionProfile Profile);

internal sealed class ConnectDialog : Window
{
    private static readonly Uri HelpUri = new(
        "https://learn.microsoft.com/ssms/f1-help/connect-to-server-login-page-database-engine");
    private static readonly Uri RegistrationHelpUri = new(
        "https://learn.microsoft.com/ssms/register-servers/create-a-new-registered-server-sql-server-management-studio");

    /// <summary>The saved registration, set when the dialog closes with Save.</summary>
    internal RegisteredServerDraft? Registration { get; private set; }

    public ConnectDialog(Localizer language,
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> openConnection,
        ConnectionHistory? history = null, IConnectionPasswordStore? passwordStore = null,
        SettingsStore? settings = null, IKerberosTicketCache? kerberosTicketCache = null,
        ConnectionProfile? initialProfile = null,
        Func<ConnectionProfile, string, string, CancellationToken, Task>? changePassword = null,
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<IReadOnlyList<string>>>?
            browseDatabases = null,
        ConnectDialogRegistration? registration = null)
    {
        var ticketCache = kerberosTicketCache ?? KerberosTicketCaches.Default;
        changePassword ??= SqlConnections.ChangePasswordAsync;
        var dialogTitleKey = registration == null ? "ConnectDialogTitle"
            : registration.Editing ? "RegisteredServerEditTitle" : "RegisteredServerNewTitle";
        Bind(TitleProperty, LocExtension.Bind(language, dialogTitleKey));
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
        var kerberosChoice = AddChoice(authentication,
            ticketCache.UsesWindowsLogon ? "ConnectionWindowsAuthentication" : "ConnectionKerberos");
        kerberosChoice.Tag = ConnectionAuthentication.Kerberos;
        var sqlChoice = AddChoice(authentication, "ConnectionSqlAuthentication");
        sqlChoice.Tag = ConnectionAuthentication.SqlLogin;
        AddChoice(authentication, "ConnectionEntraMfa").Tag = ConnectionAuthentication.EntraMfa;
        AddChoice(authentication, "ConnectionEntraPassword").Tag = ConnectionAuthentication.EntraPassword;
        AddChoice(authentication, "ConnectionEntraServicePrincipal").Tag = ConnectionAuthentication.EntraServicePrincipal;
        AddChoice(authentication, "ConnectionEntraManagedIdentity").Tag = ConnectionAuthentication.EntraManagedIdentity;
        AddChoice(authentication, "ConnectionEntraDefault").Tag = ConnectionAuthentication.EntraDefault;
        var login = new TextBox { Name = "Login" };
        var refreshTicket = new HyperlinkButton
        {
            Name = "RefreshKerberosTicket",
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 2),
            Margin = new Thickness(8, 0, 0, 0)
        };
        refreshTicket.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionKerberosRefresh"));
        refreshTicket.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionKerberosRefreshName"));
        refreshTicket.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ConnectionKerberosRefreshName"));
        Grid.SetColumn(refreshTicket, 1);
        var loginField = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { login, refreshTicket }
        };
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
        var serverGroup = AddSectionHeader(form, "ConnectionGroupServer");
        serverGroup.IsVisible = false;
        AddRow(form, serverType, "ConnectionServerType");
        AddRow(form, server, "ConnectionServerName");
        AddRow(form, authentication, "ConnectionAuthentication");
        var loginLabel = AddRow(form, loginField, "ConnectionLogin", login);
        var loginError = new TextBlock { Name = "LoginRequired", IsVisible = false };
        loginError.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionLoginRequired"));
        AddRow(form, loginError);
        AddRow(form, password, "ConnectionPassword");
        AddRow(form, remember);
        var securityGroup = AddSectionHeader(form, "ConnectionGroupSecurity");
        securityGroup.IsVisible = false;
        AddRow(form, encryption, "ConnectionEncryption");
        AddRow(form, trust);
        AddRow(form, host, "ConnectionCertificateHost");
        var registeredName = new TextBox { Name = "RegisteredServerName", MaxLength = RegisteredServerStore.MaximumNameLength };
        var registeredDescription = new TextBox { Name = "RegisteredServerDescription" };
        if (registration != null)
        {
            AddSectionHeader(form, "RegisteredServerGroup");
            AddRow(form, registeredName, "RegisteredServerNameLabel");
            AddRow(form, registeredDescription, "RegisteredServerDescriptionLabel");
        }

        // Connection Properties tab (DLG-001 §4, §5).
        var databasePrompt = new TextBlock { TextWrapping = TextWrapping.Wrap };
        databasePrompt.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionDatabasePrompt"));
        var connectToDatabase = new TextBox
        {
            Name = "ConnectToDatabase",
            Text = language["ConnectionDefaultValue"]
        };
        var databaseChoices = new ListBox { Name = "DatabaseChoices", MaxHeight = 200 };
        databaseChoices.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionDatabaseHistory"));
        var databaseDropDown = new Popup
        {
            PlacementTarget = connectToDatabase,
            IsLightDismissEnabled = true,
            ShouldUseOverlayLayer = true,
            Child = databaseChoices
        };
        var databaseButton = new Button
        {
            Name = "ShowDatabaseChoices",
            Content = new PathIcon { Data = Geometry.Parse("M 0,0 L 4,4 L 8,0"), Width = 10, Height = 6 }
        };
        databaseButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionDatabaseHistory"));
        connectToDatabase.InnerRightContent = new Panel { Children = { databaseButton, databaseDropDown } };

        var networkProtocol = new ComboBox { Name = "NetworkProtocol" };
        var defaultProtocolChoice = AddChoice(networkProtocol, "ConnectionDefaultValue");
        defaultProtocolChoice.Tag = ConnectionNetworkProtocol.Default;
        AddChoice(networkProtocol, "ConnectionProtocolTcpIp").Tag = ConnectionNetworkProtocol.TcpIp;
        networkProtocol.SelectedItem = defaultProtocolChoice;

        var packetSize = CreateIntegerSpinBox("NetworkPacketSize", ConnectionProfile.MinimumPacketSize,
            ConnectionProfile.MaximumPacketSize, ConnectionProfile.DefaultPacketSize);
        var connectionTimeout = CreateIntegerSpinBox("ConnectionTimeout", ConnectionProfile.MinimumTimeoutSeconds,
            ConnectionProfile.MaximumTimeoutSeconds, ConnectionProfile.DefaultConnectionTimeoutSeconds);
        var executionTimeout = CreateIntegerSpinBox("ExecutionTimeout", ConnectionProfile.MinimumTimeoutSeconds,
            ConnectionProfile.MaximumTimeoutSeconds, ConnectionProfile.DefaultExecutionTimeoutSeconds);

        var useCustomColor = new CheckBox { Name = "UseCustomColor", VerticalAlignment = VerticalAlignment.Center };
        useCustomColor.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionUseCustomColor"));
        var selectCustomColor = CreateButton("SelectCustomColor", "ConnectionSelectColor");
        selectCustomColor.IsEnabled = false;
        var customColorPreview = new Border
        {
            Name = "CustomColorPreview",
            Classes = { "connectionColorSwatch" }
        };
        string? selectedCustomColor = null;
        void ApplyCustomColor(string? hex)
        {
            selectedCustomColor = ConnectionProfile.NormalizeCustomColor(hex);
            useCustomColor.IsChecked = selectedCustomColor != null;
            customColorPreview.Background = selectedCustomColor != null && Color.TryParse(selectedCustomColor, out var parsed)
                ? new SolidColorBrush(parsed)
                : null;
        }
        useCustomColor.IsCheckedChanged += (_, _) => selectCustomColor.IsEnabled = useCustomColor.IsChecked == true;
        selectCustomColor.Click += async (_, _) =>
        {
            var colorView = new ColorView
            {
                Name = "ConnectionColorView",
                IsAlphaEnabled = false,
                IsAlphaVisible = false,
                SelectedIndex = (int)ColorViewTab.Palette
            };
            if (selectedCustomColor is { } hex)
                colorView.Color = Color.Parse(hex);
            else if (Application.Current?.TryGetResource("EditorStatusBarDefaultBrush", ActualThemeVariant, out var resource) == true &&
                resource is ISolidColorBrush background)
                colorView.Color = background.Color;

            colorView.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionColorPickerTitle"));
            colorView.TemplateApplied += (_, e) =>
            {
                if (e.NameScope.Find<TabControl>("PART_TabControl") is { } tabs)
                {
                    NameTab(ColorViewTab.Spectrum, "ConnectionColorSpectrum");
                    NameTab(ColorViewTab.Palette, "ConnectionColorPalette");
                    NameTab(ColorViewTab.Components, "ConnectionColorComponents");
                    if ((int)ColorViewTab.Palette < tabs.Items.Count &&
                        tabs.Items[(int)ColorViewTab.Palette] is TabItem { Content: ListBox palette })
                        LocalizeColorPalette(palette, language);

                    void NameTab(ColorViewTab tab, string key)
                    {
                        if ((int)tab < tabs.Items.Count && tabs.Items[(int)tab] is TabItem item)
                            item.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
                    }
                }
                if (e.NameScope.Find<TextBox>("PART_HexTextBox") is { } input)
                    input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionColorHex"));
                if (e.NameScope.Find<ColorSlider>("ColorSpectrumThirdComponentSlider") is { } slider)
                    slider.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionColorSpectrumAdjustment"));
                if (e.NameScope.Find<ColorSpectrum>("ColorSpectrum") is { } spectrum)
                {
                    spectrum.TemplateApplied += (_, spectrumTemplate) =>
                    {
                        // Avalonia writes an English color name here again whenever the color changes.
                        if (spectrumTemplate.NameScope.Find<Panel>("PART_SelectionEllipsePanel") is { } marker)
                            ToolTip.AddToolTipOpeningHandler(marker, (_, opening) => opening.Cancel = true);
                    };
                }
            };
            var apply = CreateButton("ApplyConnectionColor", "DialogOk");
            apply.IsDefault = true;
            var dismiss = CreateButton("CancelConnectionColor", "ConnectionCancel");
            dismiss.IsCancel = true;
            var picker = new Window
            {
                Name = "ConnectionColorPicker",
                SizeToContent = SizeToContent.WidthAndHeight,
                CanResize = false,
                CanMinimize = false,
                CanMaximize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(12),
                    Spacing = 12,
                    Children =
                    {
                        colorView,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { apply, dismiss }
                        }
                    }
                }
            };
            picker.Bind(TitleProperty, LocExtension.Bind(language, "ConnectionColorPickerTitle"));
            apply.Click += (_, _) => picker.Close(colorView.Color);
            dismiss.Click += (_, _) => picker.Close();
            if (await picker.ShowDialog<Color?>(this) is { } color)
                ApplyCustomColor(FormatRgbHex(color));
        };

        var resetAll = CreateButton("ResetAll", "ConnectionResetAll");
        resetAll.HorizontalAlignment = HorizontalAlignment.Right;

        var propertiesGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        AddRow(propertiesGrid, connectToDatabase, "ConnectionConnectToDatabase");
        AddSectionHeader(propertiesGrid, "ConnectionGroupNetwork");
        AddRow(propertiesGrid, networkProtocol, "ConnectionNetworkProtocol");
        AddNumericRow(propertiesGrid, packetSize, "ConnectionNetworkPacketSize", "ConnectionUnitBytes");
        AddSectionHeader(propertiesGrid, "ConnectionGroupConnection");
        AddNumericRow(propertiesGrid, connectionTimeout, "ConnectionTimeout", "ConnectionUnitSeconds");
        AddNumericRow(propertiesGrid, executionTimeout, "ConnectionExecutionTimeout", "ConnectionUnitSeconds");
        var colorRow = propertiesGrid.RowDefinitions.Count;
        propertiesGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        useCustomColor.Margin = new Thickness(0, 4, 16, 2);
        Grid.SetRow(useCustomColor, colorRow);
        propertiesGrid.Children.Add(useCustomColor);
        var colorControls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 0, 2),
            Children = { selectCustomColor, customColorPreview }
        };
        Grid.SetRow(colorControls, colorRow);
        Grid.SetColumn(colorControls, 1);
        propertiesGrid.Children.Add(colorControls);

        var propertiesPage = new DockPanel { LastChildFill = false };
        var propertiesTop = new StackPanel
        {
            Spacing = 8,
            Children = { databasePrompt, propertiesGrid }
        };
        DockPanel.SetDock(propertiesTop, Avalonia.Controls.Dock.Top);
        propertiesPage.Children.Add(propertiesTop);
        resetAll.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(resetAll, Avalonia.Controls.Dock.Bottom);
        propertiesPage.Children.Add(resetAll);

        // Always Encrypted tab (DLG-001 §5).
        var enableAlwaysEncrypted = new CheckBox { Name = "EnableAlwaysEncrypted" };
        enableAlwaysEncrypted.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionEnableAlwaysEncrypted"));
        var enableSecureEnclaves = new CheckBox { Name = "EnableSecureEnclaves", IsEnabled = false };
        enableSecureEnclaves.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionEnableSecureEnclaves"));
        var attestationProtocol = new ComboBox { Name = "AttestationProtocol", IsEnabled = false };
        var defaultAttestation = AddChoice(attestationProtocol, "ConnectionAttestationHostGuardian");
        defaultAttestation.Tag = EnclaveAttestationProtocol.HostGuardianService;
        AddChoice(attestationProtocol, "ConnectionAttestationAzure").Tag = EnclaveAttestationProtocol.AzureAttestation;
        AddChoice(attestationProtocol, "ConnectionAttestationNone").Tag = EnclaveAttestationProtocol.None;
        attestationProtocol.SelectedItem = defaultAttestation;
        var attestationUrl = new TextBox { Name = "AttestationUrl", IsEnabled = false };
        var attestationGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        AddSectionHeader(attestationGrid, "ConnectionGroupEnclaveAttestation");
        AddRow(attestationGrid, attestationProtocol, "ConnectionAttestationProtocol");
        AddRow(attestationGrid, attestationUrl, "ConnectionAttestationUrl");
        var learnMore = new HyperlinkButton { HorizontalAlignment = HorizontalAlignment.Right };
        learnMore.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionAlwaysEncryptedLearnMore"));
        learnMore.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(
            "https://learn.microsoft.com/sql/connect/ado-net/sql/sqlclient-support-always-encrypted"));
        var alwaysEncryptedPage = new StackPanel
        {
            Spacing = 8,
            Children = { enableAlwaysEncrypted, enableSecureEnclaves, attestationGrid, learnMore }
        };
        enableAlwaysEncrypted.IsCheckedChanged += (_, _) => UpdateAttestationControls();
        enableSecureEnclaves.IsCheckedChanged += (_, _) => UpdateAttestationControls();
        attestationProtocol.SelectionChanged += (_, _) => UpdateAttestationControls();

        EnclaveAttestationProtocol SelectedAttestation() =>
            (EnclaveAttestationProtocol)((ComboBoxItem)attestationProtocol.SelectedItem!).Tag!;

        void UpdateAttestationControls()
        {
            enableSecureEnclaves.IsEnabled = enableAlwaysEncrypted.IsChecked == true;
            attestationGrid.IsEnabled = enableSecureEnclaves.IsEnabled && enableSecureEnclaves.IsChecked == true;
            attestationProtocol.IsEnabled = attestationGrid.IsEnabled;
            attestationUrl.IsEnabled = attestationGrid.IsEnabled && SelectedAttestation() != EnclaveAttestationProtocol.None;
        }

        UpdateAttestationControls();

        // Additional Connection Parameters tab: applied last by SqlConnections.BuildOptions (DLG-001 §7 Connecting 3).
        var additionalPrompt = new TextBlock { TextWrapping = TextWrapping.Wrap };
        additionalPrompt.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionAdditionalParametersPrompt"));
        var additionalParameters = new TextBox
        {
            Name = "AdditionalConnectionParameters",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 140
        };
        additionalParameters.Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(language, "ConnectionAdditionalParametersName"));
        var additionalNote = new TextBlock { TextWrapping = TextWrapping.Wrap };
        additionalNote.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionAdditionalParametersNote"));
        var additionalParametersError = new TextBlock
        {
            Name = "AdditionalConnectionParametersError",
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        additionalParameters.TextChanged += (_, _) => additionalParametersError.IsVisible = false;
        var additionalParametersPage = new StackPanel
        {
            Spacing = 8,
            Children = { additionalPrompt, additionalParameters, additionalParametersError, additionalNote }
        };

        var loginTab = CreateTab("LoginTab", registration == null ? "ConnectionTabLogin" : "ConnectionTabGeneral");
        var propertiesTab = CreateTab("ConnectionPropertiesTab", "ConnectionTabProperties", propertiesPage);
        var alwaysEncryptedTab = CreateTab("AlwaysEncryptedTab", "ConnectionTabAlwaysEncrypted", alwaysEncryptedPage);
        var additionalParametersTab = CreateTab("AdditionalConnectionParametersTab",
            "ConnectionTabAdditionalParameters", additionalParametersPage);
        var optionsTabs = new TabControl
        {
            Name = "ConnectionOptionsTabs",
            Classes = { "connectOptionsTabs" },
            MinHeight = 330,
            Items = { loginTab, propertiesTab, alwaysEncryptedTab, additionalParametersTab }
        };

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
        help.Click += async (_, _) => await Launcher.LaunchUriAsync(registration == null ? HelpUri : RegistrationHelpUri);
        var options = CreateButton("Options", "ConnectionOptions");
        var test = CreateButton("TestRegistration", "RegisteredServerTest");
        var save = CreateButton("SaveRegistration", "RegisteredServerSave");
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
        if (registration != null)
        {
            // P2-004 §4: Test and Save replace Connect and Options; the footer reads Test, Save, Cancel, Help.
            connect.IsDefault = false;
            connect.IsVisible = false;
            save.IsDefault = true;
            save.Classes.Add("accent");
            secondaryActions.Children.Clear();
            primaryActions.Children.Clear();
            primaryActions.Children.Add(test);
            primaryActions.Children.Add(save);
            primaryActions.Children.Add(cancel);
            primaryActions.Children.Add(help);
        }

        var deviceCode = new SelectableTextBlock
        {
            Name = "EntraDeviceCode",
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        deviceCode.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionEntraDeviceCode"));
        var formHost = new Decorator { Child = form };
        var body = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children = { banner, formHost, deviceCode, footer }
        };
        Content = body;

        var optionsExpanded = false;
        void SetOptionsExpanded(bool expanded, bool persist)
        {
            if (expanded == optionsExpanded)
                return;

            optionsExpanded = expanded;
            Width = expanded ? 550 : 520;
            options.Bind(ContentProperty, LocExtension.Bind(language,
                expanded ? "ConnectionOptionsExpanded" : "ConnectionOptions"));
            serverGroup.IsVisible = expanded;
            securityGroup.IsVisible = expanded;
            if (expanded)
            {
                formHost.Child = null;
                loginTab.Content = form;
                optionsTabs.SelectedIndex = 0;
                formHost.Child = optionsTabs;
            }
            else
            {
                optionsTabs.SelectedIndex = 0;
                formHost.Child = null;
                loginTab.Content = null;
                formHost.Child = form;
            }

            if (persist && settings != null)
            {
                try
                {
                    settings.Set(SettingsStore.ConnectDialogOptionsExpanded, expanded);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine(language.Format("ConnectionOptionsSaveError", ex.Message));
                }
            }
        }

        options.Click += (_, _) => SetOptionsExpanded(!optionsExpanded, persist: true);
        if (registration != null || settings?.Get(SettingsStore.ConnectDialogOptionsExpanded) == true)
            SetOptionsExpanded(true, persist: false);

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.O && e.KeyModifiers == KeyModifiers.Alt && registration == null &&
                secondaryActions.IsVisible && options.IsEffectivelyEnabled)
            {
                SetOptionsExpanded(!optionsExpanded, persist: true);
                e.Handled = true;
            }
            else if (e.Key == Key.Tab && optionsExpanded && optionsTabs.IsEffectivelyEnabled &&
                e.KeyModifiers is KeyModifiers.Control or (KeyModifiers.Control | KeyModifiers.Shift))
            {
                var count = optionsTabs.Items.Count;
                var delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1;
                optionsTabs.SelectedIndex = (optionsTabs.SelectedIndex + delta + count) % count;
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        void ResetConnectionProperties()
        {
            connectToDatabase.Text = language["ConnectionDefaultValue"];
            networkProtocol.SelectedItem = defaultProtocolChoice;
            SetInteger(packetSize, ConnectionProfile.DefaultPacketSize);
            SetInteger(connectionTimeout, ConnectionProfile.DefaultConnectionTimeoutSeconds);
            SetInteger(executionTimeout, ConnectionProfile.DefaultExecutionTimeoutSeconds);
            ApplyCustomColor(null);
        }

        resetAll.Click += (_, _) => ResetConnectionProperties();

        var sessionDatabases = new List<string>();
        void RememberTypedDatabase(string database)
        {
            var normalized = ConnectionProfile.NormalizeDatabase(database, language["ConnectionDefaultValue"]);
            if (normalized.Length == 0)
                return;
            sessionDatabases.RemoveAll(existing => string.Equals(existing, normalized, StringComparison.OrdinalIgnoreCase));
            sessionDatabases.Insert(0, normalized);
        }

        const string browseDatabaseTag = "BrowseServer";
        void ShowDatabaseChoices()
        {
            if (databaseDropDown.IsOpen)
            {
                CloseDatabaseChoices();
                return;
            }

            databaseChoices.Items.Clear();
            var defaultLabel = language["ConnectionDefaultValue"];
            AddDatabaseChoice(defaultLabel);
            if (browseDatabases != null)
                AddDatabaseChoice(language["ConnectionBrowseServer"], browseDatabaseTag);

            var current = connectToDatabase.Text?.Trim() ?? "";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { defaultLabel };
            var selectedIndex = 0;
            foreach (var name in sessionDatabases.Concat(history?.RecentDatabases ?? []))
            {
                if (!seen.Add(name))
                    continue;
                if (string.Equals(name, current, StringComparison.OrdinalIgnoreCase))
                    selectedIndex = databaseChoices.Items.Count;
                AddDatabaseChoice(name);
            }
            databaseChoices.SelectedIndex = selectedIndex;
            databaseDropDown.Width = connectToDatabase.Bounds.Width;
            databaseDropDown.IsOpen = true;

            void AddDatabaseChoice(string caption, string? tag = null)
            {
                var item = new ListBoxItem { Content = caption, Tag = tag };
                item.Tapped += async (_, _) => await PickDatabaseChoice(item);
                databaseChoices.Items.Add(item);
            }
        }

        async Task PickDatabaseChoice(ListBoxItem item)
        {
            CloseDatabaseChoices();
            if (Equals(item.Tag, browseDatabaseTag))
                await SubmitConnection(browse: true);
            else
                connectToDatabase.Text = (string)item.Content!;
        }

        void FocusDatabaseSelection()
        {
            if (databaseDropDown.IsOpen && databaseChoices.SelectedItem is ListBoxItem selected)
                selected.Focus();
        }

        void CloseDatabaseChoices()
        {
            databaseDropDown.IsOpen = false;
            connectToDatabase.Focus();
        }

        ConnectionNetworkProtocol SelectedNetworkProtocol() =>
            networkProtocol.SelectedItem is ComboBoxItem { Tag: ConnectionNetworkProtocol protocol }
                ? protocol : ConnectionNetworkProtocol.Default;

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
            test.IsEnabled = connect.IsEnabled;
            save.IsEnabled = connect.IsEnabled;
        }

        var loginInputs = new Dictionary<ConnectionAuthentication, string?>();
        var passwordInputs = new Dictionary<ConnectionAuthentication, string?>();
        ConnectionAuthentication? previousMode = null;
        ConnectionPasswordKey? passwordKey = null;
        CancellationTokenSource? keyringLookup = null;
        CancellationTokenSource? kerberosLookup = null;
        KerberosTicketStatus? currentKerberosTicket = null;
        Task<bool>? keyringAvailability = null;
        bool? keyringAvailable = null;
        string? prefilledPassword = null;
        var rememberChanges = 0;
        var updatingIdentity = false;

        void ApplyKerberosStatus(KerberosTicketStatus status)
        {
            currentKerberosTicket = status;
            if (SelectedAuthentication() != ConnectionAuthentication.Kerberos)
                return;
            login.Text = status.HasValidTicket && !string.IsNullOrEmpty(status.Principal)
                ? status.Principal
                : language["ConnectionKerberosNoTicketDisplay"];
        }

        async void RefreshKerberosTicket()
        {
            kerberosLookup?.Cancel();
            if (SelectedAuthentication() != ConnectionAuthentication.Kerberos)
                return;

            using var lookup = new CancellationTokenSource();
            kerberosLookup = lookup;
            KerberosTicketStatus status;
            try
            {
                status = await ticketCache.ReadAsync(lookup.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (ReferenceEquals(kerberosLookup, lookup))
                    kerberosLookup = null;
            }

            if (lookup.IsCancellationRequested || SelectedAuthentication() != ConnectionAuthentication.Kerberos)
                return;

            ApplyKerberosStatus(status);
        }

        void UpdateLocalizedKerberosPlaceholder(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (SelectedAuthentication() == ConnectionAuthentication.Kerberos &&
                (currentKerberosTicket is null || !currentKerberosTicket.HasValidTicket))
            {
                login.Text = language["ConnectionKerberosNoTicketDisplay"];
            }
        }

        language.PropertyChanged += UpdateLocalizedKerberosPlaceholder;
        refreshTicket.Click += (_, _) => RefreshKerberosTicket();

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
            if (previousMode is { } previous && previous != ConnectionAuthentication.Kerberos)
            {
                loginInputs[previous] = login.Text;
                if (AcceptsPassword(previous))
                    passwordInputs[previous] = password.Text == prefilledPassword ? null : password.Text;
            }

            loginError.IsVisible = false;
            var mode = SelectedAuthentication();
            previousMode = mode;
            var isKerberos = mode == ConnectionAuthentication.Kerberos;
            if (!isKerberos)
                kerberosLookup?.Cancel();
            login.Text = mode.HasValue && !isKerberos ? loginInputs.GetValueOrDefault(mode.Value) : null;
            password.Text = mode.HasValue ? passwordInputs.GetValueOrDefault(mode.Value) : null;
            var loginKey = mode switch
            {
                ConnectionAuthentication.SqlLogin => "ConnectionLogin",
                ConnectionAuthentication.EntraManagedIdentity => "ConnectionUserAssignedIdentity",
                _ => "ConnectionUserName"
            };
            loginLabel!.Bind(TextBlock.TextProperty, LocExtension.Bind(language, loginKey));
            login.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, loginKey));
            login.IsEnabled = mode.HasValue && !isKerberos;
            login.IsReadOnly = isKerberos;
            refreshTicket.IsVisible = isKerberos && !ticketCache.UsesWindowsLogon;
            password.IsEnabled = AcceptsPassword(mode);
            updatingIdentity = recalling;
            if (isKerberos)
                RefreshKerberosTicket();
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
        // P2-004 §5: the registered server name follows the server name until it is edited.
        var syncingName = false;
        var nameEdited = false;
        server.PropertyChanged += (_, args) =>
        {
            if (args.Property != TextBox.TextProperty || registration == null || nameEdited)
                return;
            syncingName = true;
            registeredName.Text = server.Text?.Trim();
            syncingName = false;
        };
        registeredName.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty && !syncingName)
                nameEdited = !string.IsNullOrEmpty(registeredName.Text) &&
                    !string.Equals(registeredName.Text.Trim(), server.Text?.Trim(), StringComparison.Ordinal);
        };
        history?.Reload();
        if (initialProfile != null)
            Recall(initialProfile);
        else if (registration != null)
        {
            // A new registration starts empty rather than from the most recent connection.
        }
        else if ((settings?.Get(SettingsStore.AutoSelectMostRecentConnection) ?? SettingsStore.AutoSelectMostRecentConnection.DefaultValue) &&
            history?.Entries.FirstOrDefault() is { } latest)
            Recall(latest);

        if (registration != null)
        {
            if (registration.Name.Length > 0)
                registeredName.Text = registration.Name;
            registeredDescription.Text = registration.Description;
        }

        Closed += (_, _) =>
        {
            keyringLookup?.Cancel();
            kerberosLookup?.Cancel();
            language.PropertyChanged -= UpdateLocalizedKerberosPlaceholder;
        };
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
                    history!.Remove(entry);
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
            var profiles = history?.Entries ?? [];
            var sharedServers = profiles.GroupBy(profile => profile.Server.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Skip(1).Any()).Select(group => group.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profiles)
            {
                var label = sharedServers.Contains(profile.Server.Trim())
                    ? ModernConnectionListModel.FormatEntryText(profile, language["ConnectionDefaultValue"])
                    : profile.Server;
                var item = new ListBoxItem { Content = label, Tag = profile };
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
            var targetAuthentication = authentication.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, profile.Authentication)) ?? sqlChoice;
            var authenticationChanged = !ReferenceEquals(authentication.SelectedItem, targetAuthentication);
            authentication.SelectedItem = targetAuthentication;
            loginInputs.Clear();
            passwordInputs.Clear();
            if (profile.Authentication == ConnectionAuthentication.Kerberos)
            {
                if (!authenticationChanged)
                    RefreshKerberosTicket();
            }
            else
            {
                login.Text = profile.Login;
            }
            password.Text = null;
            prefilledPassword = null;
            remember.IsChecked = false;
            encryption.SelectedItem = encryption.Items.OfType<ComboBoxItem>()
                .First(item => Equals(item.Tag, profile.Encryption));
            trust.IsChecked = profile.Encryption != ConnectionEncryption.Strict && profile.TrustServerCertificate;
            host.Text = profile.HostNameInCertificate;
            var database = ConnectionProfile.NormalizeDatabase(profile.Database);
            connectToDatabase.Text = database.Length == 0 ? language["ConnectionDefaultValue"] : database;
            networkProtocol.SelectedItem = networkProtocol.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, profile.NetworkProtocol)) ?? defaultProtocolChoice;
            SetInteger(packetSize, ConnectionProfile.NormalizePacketSize(profile.PacketSize));
            SetInteger(connectionTimeout, ConnectionProfile.NormalizeTimeout(profile.ConnectionTimeoutSeconds));
            SetInteger(executionTimeout, ConnectionProfile.NormalizeTimeout(profile.ExecutionTimeoutSeconds));
            ApplyCustomColor(profile.CustomColor);
            enableAlwaysEncrypted.IsChecked = profile.AlwaysEncrypted;
            enableSecureEnclaves.IsChecked = profile.AttestationProtocol.HasValue;
            attestationProtocol.SelectedItem = attestationProtocol.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => Equals(item.Tag, profile.AttestationProtocol)) ?? defaultAttestation;
            attestationUrl.Text = profile.AttestationUrl;
            additionalParameters.Text = profile.AdditionalParameters;
            updatingIdentity = false;
            if (CurrentPasswordKey() == passwordKey)
                LoadPassword();
            else
                UpdatePasswordKey();
            UpdateConnect();
        }

        // DLG-001 §7 Connecting 6: the trust prompt follows only the first certificate failure of a server, so a
        // declined prompt is not repeated while this dialog stays open; the error box alone reports later failures.
        var certificatePrompted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        databaseButton.Click += (_, _) => ShowDatabaseChoices();
        databaseDropDown.Opened += (_, _) => Dispatcher.UIThread.Post(FocusDatabaseSelection, DispatcherPriority.Loaded);
        connectToDatabase.GotFocus += (_, _) =>
        {
            if (string.Equals(connectToDatabase.Text, language["ConnectionDefaultValue"], StringComparison.OrdinalIgnoreCase))
                connectToDatabase.SelectAll();
        };
        connectToDatabase.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F4 || (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt))
            {
                ShowDatabaseChoices();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        databaseChoices.AddHandler(KeyDownEvent, async (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter when databaseChoices.SelectedItem is ListBoxItem item:
                    e.Handled = true;
                    await PickDatabaseChoice(item);
                    return;
                case Key.Escape:
                case Key.F4:
                    CloseDatabaseChoices();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        connect.Click += async (_, _) => await SubmitConnection(browse: false);
        test.Click += async (_, _) => await SubmitConnection(browse: false, testOnly: true);
        save.Click += async (_, _) => await SaveRegistration();

        bool ValidateForm(ConnectionAuthentication mode)
        {
            if (mode == ConnectionAuthentication.SqlLogin && string.IsNullOrWhiteSpace(login.Text))
            {
                if (optionsExpanded)
                    optionsTabs.SelectedIndex = 0;
                loginError.IsVisible = true;
                login.Focus();
                return false;
            }

            if (SqlConnections.ValidateAdditionalParameters(additionalParameters.Text?.Trim() ?? "") is { } additionalError)
            {
                SetOptionsExpanded(true, persist: false);
                optionsTabs.SelectedItem = additionalParametersTab;
                additionalParametersError.Text = additionalError;
                additionalParametersError.IsVisible = true;
                additionalParameters.Focus();
                return false;
            }
            return true;
        }

        ConnectionProfile BuildProfile(ConnectionAuthentication mode, bool browse)
        {
            var userName = LoginName(mode);
            var serverName = server.Text!.Trim();
            var databaseName = ConnectionProfile.NormalizeDatabase(connectToDatabase.Text, language["ConnectionDefaultValue"]);
            if (!browse)
                RememberTypedDatabase(databaseName);
            var defaults = recalled != null && string.Equals(recalled.Server, serverName, StringComparison.OrdinalIgnoreCase)
                ? recalled : new ConnectionProfile(serverName, "");
            return defaults with
            {
                Server = serverName,
                Login = userName,
                Authentication = mode,
                Encryption = SelectedEncryption(),
                TrustServerCertificate = trust.IsChecked == true,
                HostNameInCertificate = host.IsEnabled ? host.Text?.Trim() ?? "" : "",
                Database = browse ? "" : databaseName,
                NetworkProtocol = SelectedNetworkProtocol(),
                PacketSize = ReadInteger(packetSize, ConnectionProfile.DefaultPacketSize,
                    ConnectionProfile.MinimumPacketSize, ConnectionProfile.MaximumPacketSize),
                ConnectionTimeoutSeconds = ReadInteger(connectionTimeout, ConnectionProfile.DefaultConnectionTimeoutSeconds,
                    ConnectionProfile.MinimumTimeoutSeconds, ConnectionProfile.MaximumTimeoutSeconds),
                ExecutionTimeoutSeconds = ReadInteger(executionTimeout, ConnectionProfile.DefaultExecutionTimeoutSeconds,
                    ConnectionProfile.MinimumTimeoutSeconds, ConnectionProfile.MaximumTimeoutSeconds),
                CustomColor = useCustomColor.IsChecked == true ? selectedCustomColor : null,
                AlwaysEncrypted = enableAlwaysEncrypted.IsChecked == true,
                AttestationProtocol = attestationGrid.IsEnabled ? SelectedAttestation() : null,
                AttestationUrl = attestationUrl.IsEnabled ? attestationUrl.Text?.Trim() ?? "" : "",
                AdditionalParameters = additionalParameters.Text?.Trim() ?? ""
            };
        }

        // P2-004 §5 Save: stores the registration; the password goes to the keyring only with Remember password.
        async Task SaveRegistration()
        {
            if (registration == null || attempt != null || !save.IsEnabled || SelectedAuthentication() is not { } mode ||
                !ValidateForm(mode))
                return;

            var name = string.IsNullOrWhiteSpace(registeredName.Text) ? server.Text!.Trim() : registeredName.Text.Trim();
            if (!registration.IsNameAvailable(name))
            {
                await new ErrorDialog(language[dialogTitleKey], Localizer.CoreText("RegisteredServersDuplicateName", name), [])
                    .ShowDialog(this);
                registeredName.Focus();
                registeredName.SelectAll();
                return;
            }

            var profile = BuildProfile(mode, browse: false);
            if (mode == ConnectionAuthentication.Kerberos)
                profile = profile with { Login = currentKerberosTicket?.HasValidTicket == true ? currentKerberosTicket.Principal ?? "" : "" };
            if (passwordStore is not null && CurrentPasswordKey() is { } key && keyringAvailable == true)
            {
                keyringLookup?.Cancel();
                var saved = await passwordStore.SaveAsync(key, remember.IsChecked == true ? password.Text ?? "" : null,
                    language["ConnectionKeyringItem"]);
                if (!IsVisible)
                    return;
                if (!saved && remember.IsChecked == true)
                    await new ErrorDialog(language[dialogTitleKey], language["ConnectionKeyringWriteFailed"], []).ShowDialog(this);
            }
            Registration = new RegisteredServerDraft(name, registeredDescription.Text?.Trim() ?? "", profile);
            Close(true);
        }

        async Task SubmitConnection(bool browse, bool testOnly = false)
        {
            if (attempt != null || !connect.IsEnabled || SelectedAuthentication() is not { } mode)
                return;

            if (!ValidateForm(mode))
                return;

            var serverName = server.Text!.Trim();
            var profile = BuildProfile(mode, browse);
            if (browse && !await BrowseDatabaseDialog.ConfirmAsync(this, language, serverName))
                return;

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
                if (mode == ConnectionAuthentication.Kerberos)
                {
                    var status = await ticketCache.ReadAsync(cancellation.Token);
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (!IsVisible)
                        return;
                    ApplyKerberosStatus(status);
                    if (!status.HasValidTicket)
                    {
                        var noTicket = new KerberosAuthenticationException(KerberosAuthenticationFailure.NoTicket,
                            Localizer.CoreText("ConnectionKerberosNoTicket"));
                        focusAfterAttempt = server;
                        SetBusy(false);
                        await new ErrorDialog(language["ConnectDialogTitle"],
                            language.Format("ConnectionFailed", serverName),
                            OperationErrors.Capture(noTicket)).ShowDialog(this);
                        return;
                    }
                    profile = profile with { Login = status.Principal ?? "" };
                }
                var persistPassword = !browse && !testOnly && passwordStore is not null && submittedKey.HasValue &&
                    await (keyringAvailability ??= passwordStore.IsAvailableAsync()).WaitAsync(cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                connected = await TryOpen(profile, allowTrustPrompt: true, persistPassword);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                focusAfterAttempt = browse ? connectToDatabase : server;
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
                    if (IsVisible && focusAfterAttempt != null)
                    {
                        if (optionsExpanded && (focusAfterAttempt == server || focusAfterAttempt == password))
                            optionsTabs.SelectedIndex = 0;
                        focusAfterAttempt.Focus();
                    }
                }
            }

            void CancelRequest(object? sender, EventArgs args) => cancellation.Cancel();

            void SetBusy(bool busy)
            {
                formHost.IsEnabled = !busy;
                secondaryActions.IsVisible = !busy;
                progress.IsVisible = busy;
                if (busy)
                {
                    connect.IsEnabled = false;
                    test.IsEnabled = false;
                    save.IsEnabled = false;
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
                    if (browse)
                    {
                        var databases = await browseDatabases!(candidate, submittedPassword, ShowDeviceCode, cancellation.Token);
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (IsVisible)
                        {
                            SetBusy(false);
                            focusAfterAttempt = connectToDatabase;
                            var selected = await BrowseDatabaseDialog.PickAsync(this, language, candidate.Server, databases);
                            if (selected != null)
                                connectToDatabase.Text = selected;
                        }
                        return false;
                    }

                    var opened = await openConnection(candidate, submittedPassword,
                        ShowDeviceCode, cancellation.Token);
                    if (!opened || cancellation.IsCancellationRequested || !IsVisible)
                        return false;
                    if (testOnly)
                    {
                        // P2-004 §5 Test †: report success and keep the dialog open.
                        SetBusy(false);
                        focusAfterAttempt = server;
                        await ShowTestSucceeded();
                        return false;
                    }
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
                catch (PasswordChangeRequiredException error) when (!browse && candidate.Authentication == ConnectionAuthentication.SqlLogin)
                {
                    if (cancellation.IsCancellationRequested || !IsVisible)
                        return false;
                    return await ChangePasswordAndRetry(candidate, error.Message, allowTrustPrompt, persistPassword);
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or ArgumentException or EntraSignInException or KerberosAuthenticationException)
                {
                    if (cancellation.IsCancellationRequested || !IsVisible)
                        return false;

                    if (error is KerberosAuthenticationException { Failure: KerberosAuthenticationFailure.NoTicket })
                        ApplyKerberosStatus(KerberosTicketStatus.None);

                    var heading = error is EntraSignInException entraError
                        ? language[entraError.Failure switch
                        {
                            EntraSignInFailure.Configuration => "ConnectionEntraConfiguration",
                            EntraSignInFailure.AccountMismatch => "ConnectionEntraAccountMismatch",
                            _ => "ConnectionEntraSignInError"
                        }]
                        : language.Format("ConnectionFailed", candidate.Server);
                    var detail = error is StrictEncryptionRefusedException ? error.Message : null;
                    var errors = OperationErrors.Capture(error is (CertificateValidationException or StrictEncryptionRefusedException)
                        && error.InnerException is { } provider
                        ? provider : error);
                    focusAfterAttempt = errors.Any(entry => entry.Server?.Number == 18456) ? password : server;
                    SetBusy(false);
                    var failure = new ErrorDialog(language["ConnectDialogTitle"], heading, errors, detail);
                    await failure.ShowDialog(this);

                    if (allowTrustPrompt && IsVisible && !cancellation.IsCancellationRequested &&
                        error is CertificateValidationException && candidate.Encryption == ConnectionEncryption.Mandatory &&
                        !candidate.TrustServerCertificate && history?.Contains(candidate.Server) != true &&
                        certificatePrompted.Add(candidate.Server) &&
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

            // DLG-001 §7 Connecting 7 †: collect a new password, change it with the old one and retry the connection.
            // A rejected change shows the standard error box and asks again; Cancel returns to the form.
            async Task<bool> ChangePasswordAndRetry(ConnectionProfile candidate, string serverMessage,
                bool allowTrustPrompt, bool persistPassword)
            {
                while (true)
                {
                    SetBusy(false);
                    focusAfterAttempt = password;
                    var replacement = await new ChangePasswordDialog(language, candidate.Login, candidate.Server, serverMessage)
                        .ShowDialog<string?>(this);
                    if (replacement is null || !IsVisible || cancellation.IsCancellationRequested)
                        return false;

                    SetBusy(true);
                    try
                    {
                        await changePassword(candidate, submittedPassword, replacement, cancellation.Token);
                    }
                    catch (Exception error) when (error is DbException or CertificateValidationException or ArgumentException
                        or InvalidOperationException)
                    {
                        if (cancellation.IsCancellationRequested || !IsVisible)
                            return false;
                        SetBusy(false);
                        await new ErrorDialog(language["ConnectDialogTitle"],
                            language.Format("ChangePasswordFailed", candidate.Login),
                            OperationErrors.Capture(error is (CertificateValidationException or StrictEncryptionRefusedException)
                                && error.InnerException is { } provider
                                ? provider : error),
                            error is StrictEncryptionRefusedException ? error.Message : null).ShowDialog(this);
                        if (!IsVisible || cancellation.IsCancellationRequested)
                            return false;
                        continue;
                    }
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (!IsVisible)
                        return false;
                    submittedPassword = replacement;
                    password.Text = replacement;
                    return await TryOpen(candidate, allowTrustPrompt, persistPassword);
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
        }

        Task ShowTestSucceeded()
        {
            var ok = CreateButton("TestSucceededOk", "DialogOk");
            ok.IsDefault = true;
            ok.IsCancel = true;
            ok.MinWidth = 80;
            var message = new TextBlock { Name = "TestSucceededMessage", TextWrapping = TextWrapping.Wrap };
            message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "RegisteredServerTestSucceeded"));
            var notice = new Window
            {
                Name = "RegisteredServerTestResult",
                Width = 380,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                CanMinimize = false,
                CanMaximize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(16),
                    Spacing = 12,
                    Children = { message, new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { ok } } }
                }
            };
            notice.Bind(TitleProperty, LocExtension.Bind(language, dialogTitleKey));
            ok.Click += (_, _) => notice.Close();
            return notice.ShowDialog(this);
        }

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

        Grid AddSectionHeader(Grid target, string labelKey)
        {
            var row = target.RowDefinitions.Count;
            target.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var title = new TextBlock
            {
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            title.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            var rule = new Border { Classes = { "connectionSectionRule" } };
            Grid.SetColumn(rule, 1);
            var header = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(0, row == 0 ? 0 : 8, 0, 4),
                Children = { title, rule }
            };
            Grid.SetRow(header, row);
            Grid.SetColumnSpan(header, 2);
            target.Children.Add(header);
            return header;
        }

        TextBlock? AddRow(Grid target, Control input, string? labelKey = null, Control? labeledControl = null)
        {
            var row = target.RowDefinitions.Count;
            target.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            input.Margin = new Thickness(0, 2);
            input.HorizontalAlignment = HorizontalAlignment.Stretch;
            target.Children.Add(input);
            if (labelKey == null)
                return null;

            (labeledControl ?? input).Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
            var label = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            Grid.SetRow(label, row);
            target.Children.Add(label);
            return label;
        }

        void AddNumericRow(Grid target, NumericUpDown input, string labelKey, string unitKey)
        {
            input.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
            var unit = new TextBlock
            {
                MinWidth = 52,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            unit.Bind(TextBlock.TextProperty, LocExtension.Bind(language, unitKey));
            Grid.SetColumn(unit, 1);
            var field = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children = { input, unit }
            };
            var row = target.RowDefinitions.Count;
            target.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(field, row);
            Grid.SetColumn(field, 1);
            field.Margin = new Thickness(0, 2);
            target.Children.Add(field);

            var label = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 16, 0)
            };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, labelKey));
            Grid.SetRow(label, row);
            target.Children.Add(label);
        }

        NumericUpDown CreateIntegerSpinBox(string name, int minimum, int maximum, int initialValue) => new()
        {
            Name = name,
            Minimum = minimum,
            Maximum = maximum,
            Value = initialValue,
            Increment = 1,
            FormatString = "0",
            ParsingNumberStyle = NumberStyles.Integer,
            ClipValueToMinMax = true,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        static void SetInteger(NumericUpDown input, int value)
        {
            input.Value = value;
            input.Text = value.ToString(CultureInfo.CurrentCulture);
        }

        static int ReadInteger(NumericUpDown input, int fallback, int minimum, int maximum)
        {
            if (!string.IsNullOrWhiteSpace(input.Text) &&
                int.TryParse(input.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsed))
                return Math.Clamp(parsed, minimum, maximum);
            if (input.Value is { } value)
                return (int)Math.Clamp(Math.Truncate(value), minimum, maximum);
            return fallback;
        }

        TabItem CreateTab(string name, string headerKey, object? content = null)
        {
            var tab = new TabItem { Name = name, Content = content };
            tab.Bind(HeaderedContentControl.HeaderProperty, LocExtension.Bind(language, headerKey));
            return tab;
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

    private static void LocalizeColorPalette(ListBox palette, Localizer language)
    {
        // Keep the Fluent swatch layers and put both labels on the selectable item.
        palette.ItemTemplate = new FuncDataTemplate<Color>((color, _) =>
        {
            var checkered = new Border();
            checkered.Bind(BackgroundProperty, new DynamicResourceExtension("ColorControlCheckeredBackgroundBrush"));
            return new Panel
            {
                Children = { checkered, new Border { Background = new SolidColorBrush(color) } }
            };
        });
        var label = new MultiBinding
        {
            Bindings = { LocExtension.Bind(language, "ConnectionColorSwatch"), new Binding() },
            Converter = new FuncMultiValueConverter<object, string?>(values => values is [string format, Color color]
                ? string.Format(CultureInfo.InvariantCulture, format, FormatRgbHex(color))
                : null)
        };
        palette.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(AutomationProperties.NameProperty, label),
                new Setter(ToolTip.TipProperty, label)
            }
        });
    }

    private static string FormatRgbHex(Color color) => FormattableString.Invariant($"#{color.R:X2}{color.G:X2}{color.B:X2}");
}
