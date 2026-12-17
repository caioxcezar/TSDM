using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Modern connection dialog with horizontal/vertical layout toggle, History/Browse lists,
/// favorites, filtering, select-to-fill, and double-click-to-connect (P2-017 §4, §6, §7).</summary>
internal sealed class ModernConnectDialog : Window
{
    /// <summary>The drawn heading row with Maximize and Close (S-39).</summary>
    internal ShellTitleBar TitleBar { get; }

    private const double HorizontalWidth = 840;
    private const double HorizontalHeight = 590;
    private const double VerticalWidth = 520;
    private const double VerticalHeight = 760;

    private static readonly Geometry DatabaseIconGeometry = Geometry.Parse(
        "M 2,3.5 C 2,2 5,1 7,1 C 9,1 12,2 12,3.5 L 12,10.5 C 12,12 9,13 7,13 C 5,13 2,12 2,10.5 Z M 2,3.5 C 2,5 5,6 7,6 C 9,6 12,5 12,3.5");
    private static readonly Geometry PinIconGeometry = Geometry.Parse(
        "M 5,1 L 11,1 L 10,6 L 12,8 L 12,9 L 8.5,9 L 8.5,14 L 7.5,14 L 7.5,9 L 4,9 L 4,8 L 6,6 Z");
    private static readonly Geometry LayoutHorizontalIconGeometry = Geometry.Parse(
        "M 1,2 L 15,2 L 15,14 L 1,14 Z M 7,2 L 7,14 M 2,3 L 6,3 L 6,13 L 2,13 Z");
    private static readonly Geometry LayoutVerticalIconGeometry = Geometry.Parse(
        "M 1,2 L 15,2 L 15,14 L 1,14 Z M 1,8 L 15,8 M 2,3 L 14,3 L 14,7 L 2,7 Z");
    private static readonly Geometry ChevronExpandedGeometry = Geometry.Parse("M 1,3 L 5,7 L 9,3");
    private static readonly Geometry ChevronCollapsedGeometry = Geometry.Parse("M 3,1 L 7,5 L 3,9");

    private readonly Localizer _language;
    private readonly Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> _openConnection;
    private readonly ConnectionHistory? _history;
    private readonly IConnectionPasswordStore? _passwordStore;
    private readonly SettingsStore? _settings;
    private readonly IKerberosTicketCache _ticketCache;
    private readonly Func<ConnectionProfile, string, string, CancellationToken, Task> _changePassword;

    private readonly Grid _bodyGrid;
    private readonly Border _splitDivider;
    private readonly Control _listPane;
    private readonly Control _formPane;
    private readonly Button _historyTab;
    private readonly Button _browseTab;
    private readonly Button _layoutToggle;
    private readonly PathIcon _layoutToggleIcon;
    private readonly TextBox _filterBox;
    private readonly Button _moreOptionsButton;
    private readonly ScrollViewer _historyScroll;
    private readonly TreeView _browseTree;
    private readonly Button _favoritesHeader;
    private readonly PathIcon _favoritesChevron;
    private readonly TextBlock _favoritesHeaderText;
    private readonly StackPanel _favoritesList;
    private readonly Button _recentHeader;
    private readonly PathIcon _recentChevron;
    private readonly TextBlock _recentHeaderText;
    private readonly StackPanel _recentList;

    private readonly Button _propertiesTab;
    private readonly Button _connectionStringTab;
    private readonly Control _propertiesPanel;
    private readonly Control _connectionStringPanel;
    private readonly TextBox _connectionStringBox;
    private readonly TextBlock _connectionStringError;

    private readonly TextBox _serverBox;
    private readonly TextBlock _serverError;
    private readonly ComboBox _authenticationCombo;
    private readonly TextBlock _userLabel;
    private readonly TextBox _userBox;
    private readonly HyperlinkButton _refreshKerberosButton;
    private readonly TextBlock _userError;
    private readonly TextBox _passwordBox;
    private readonly CheckBox _rememberCheck;
    private readonly TextBox _databaseBox;
    private readonly ComboBox _encryptCombo;
    private readonly CheckBox _trustCheck;
    private readonly TextBox _hostNameInCertBox;
    private readonly Button _advancedButton;
    private readonly TextBox _customNameBox;
    private readonly ComboBox _colorCombo;
    private readonly Button _customColorButton;
    private readonly Border _customColorSwatch;
    private readonly TextBlock _deviceCodeText;
    private readonly Button _resetButton;
    private readonly StackPanel _progressPanel;
    private readonly Button _connectButton;
    private readonly Button _cancelButton;

    private readonly HashSet<string> _certificatePrompted = new(StringComparer.OrdinalIgnoreCase);
    private ConnectionDialogLayoutOption _layout;
    private ConnectionHistorySortOrder _sortOrder = ConnectionHistorySortOrder.DateAdded;
    private bool _showingBrowse;
    private bool _showingConnectionString;
    private bool _favoritesExpanded = true;
    private bool _recentExpanded = true;
    private bool _isConnecting;
    private bool _activatingHistoryItem;
    private ConnectionProfile? _selectedHistoryProfile;
    private ConnectionProfile? _activeProfileBase;
    private ModernConnectionAdvancedProperties _advancedProperties = new();
    private string? _selectedCustomColor;
    private bool _updatingColorCombo;
    private string _identityServer = "";
    private ConnectionAuthentication _identityAuth = ConnectionAuthentication.SqlLogin;
    private string _identityUser = "";
    private string _identityDatabase = "";
    private KerberosTicketStatus _kerberosStatus = KerberosTicketStatus.None;
    private CancellationTokenSource? _activeAttempt;
    private CancellationTokenSource? _keyringLookup;
    private Task? _keyringAvailabilityTask;
    private Task? _keyringLookupTask;
    private CancellationTokenSource? _kerberosLookup;
    private bool _updatingForm;
    private bool _keyringAvailable = true;

    public ModernConnectDialog(
        Localizer language,
        Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> openConnection,
        ConnectionHistory? history = null,
        IConnectionPasswordStore? passwordStore = null,
        SettingsStore? settings = null,
        IKerberosTicketCache? kerberosTicketCache = null,
        ConnectionProfile? initialProfile = null,
        Func<ConnectionProfile, string, string, CancellationToken, Task>? changePassword = null,
        bool? nativeTitleBar = null)
    {
        _language = language;
        _openConnection = openConnection;
        _history = history;
        _passwordStore = passwordStore;
        _settings = settings;
        _ticketCache = kerberosTicketCache ?? KerberosTicketCaches.Default;
        _changePassword = changePassword ?? SqlConnections.ChangePasswordAsync;

        Bind(TitleProperty, LocExtension.Bind(language, "ModernConnectTitle"));
        CanMinimize = false;
        CanMaximize = true;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _layout = settings?.Get(SettingsStore.ConnectionDialogLayout)
            ?? SettingsStore.ConnectionDialogLayout.DefaultValue;

        var heading = new TextBlock
        {
            Name = "ModernConnectHeading",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(16, 12, 16, 8)
        };
        heading.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("WizardTitleFontSize"));
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ModernConnectTitle"));

        _historyTab = CreateTabButton("HistoryTab", "ModernConnectTabHistory");
        _browseTab = CreateTabButton("BrowseTab", "ModernConnectTabBrowse");
        _historyTab.Click += (_, _) => SetUpperTab(showBrowse: false);
        _browseTab.Click += (_, _) => SetUpperTab(showBrowse: true);

        _layoutToggleIcon = new PathIcon { Width = 16, Height = 16 };
        _layoutToggle = new Button
        {
            Name = "LayoutToggle",
            Content = _layoutToggleIcon,
            Padding = new Thickness(6, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        _layoutToggle.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectLayoutToggleName"));
        _layoutToggle.Click += (_, _) => ToggleLayout();

        var upperTabBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_layoutToggle, DockSide.Right);
        upperTabBar.Children.Add(_layoutToggle);
        upperTabBar.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children = { _historyTab, _browseTab }
        });

        _filterBox = new TextBox { Name = "HistoryFilter" };
        _filterBox.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "ModernConnectFilterPlaceholder"));
        _filterBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectFilterName"));
        _filterBox.TextChanged += (_, _) =>
        {
            RefreshHistoryLists();
            RefreshBrowseTree();
        };

        _moreOptionsButton = new Button
        {
            Name = "MoreOptions",
            Content = "...",
            Padding = new Thickness(8, 4),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _moreOptionsButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectMoreOptionsName"));
        _moreOptionsButton.Flyout = BuildMoreMenuFlyout();

        var filterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_moreOptionsButton, DockSide.Right);
        filterRow.Children.Add(_moreOptionsButton);
        filterRow.Children.Add(_filterBox);

        (_favoritesHeader, _favoritesChevron, _favoritesHeaderText) = CreateGroupHeader("FavoritesHeader", "ModernConnectFavorites");
        _favoritesHeader.Click += (_, _) =>
        {
            _favoritesExpanded = !_favoritesExpanded;
            UpdateGroupExpansion();
        };
        _favoritesList = new StackPanel { Name = "FavoritesList", Spacing = 2, Margin = new Thickness(0, 2, 0, 8) };

        (_recentHeader, _recentChevron, _recentHeaderText) = CreateGroupHeader("RecentHeader", "ModernConnectRecentConnections");
        _recentHeader.Click += (_, _) =>
        {
            _recentExpanded = !_recentExpanded;
            UpdateGroupExpansion();
        };
        _recentList = new StackPanel { Name = "RecentList", Spacing = 2, Margin = new Thickness(0, 2, 0, 4) };

        _historyScroll = new ScrollViewer
        {
            Name = "HistoryPanel",
            Content = new StackPanel
            {
                Children = { _favoritesHeader, _favoritesList, _recentHeader, _recentList }
            }
        };

        _browseTree = new TreeView
        {
            Name = "BrowseTree",
            IsVisible = false
        };
        _browseTree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectTabBrowse"));

        var listContentHost = new Grid();
        listContentHost.Children.Add(_historyScroll);
        listContentHost.Children.Add(_browseTree);

        var listPaneLayout = new DockPanel { Margin = new Thickness(16, 0, 16, 12) };
        DockPanel.SetDock(upperTabBar, DockSide.Top);
        DockPanel.SetDock(filterRow, DockSide.Top);
        listPaneLayout.Children.Add(upperTabBar);
        listPaneLayout.Children.Add(filterRow);
        listPaneLayout.Children.Add(listContentHost);
        _listPane = listPaneLayout;

        _splitDivider = new Border();
        _splitDivider.Bind(Border.BackgroundProperty, new DynamicResourceExtension("PaneBorderBrush"));

        // Form pane (Connection Properties / Connection String + Custom Properties)
        _propertiesTab = CreateTabButton("ConnectionPropertiesTab", "ModernConnectTabProperties");
        _connectionStringTab = CreateTabButton("ConnectionStringTab", "ModernConnectTabConnectionString");
        _propertiesTab.Click += (_, _) => SetFormTab(showConnectionString: false);
        _connectionStringTab.Click += (_, _) => SetFormTab(showConnectionString: true);
        var formHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(0, 0, 0, 10),
            Children = { _propertiesTab, _connectionStringTab }
        };

        _serverError = CreateInlineError("ServerError");
        _userError = CreateInlineError("UserError");
        _connectionStringError = CreateInlineError("ConnectionStringError");

        _serverBox = new TextBox { Name = "ServerName" };
        _serverBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectServerName"));
        _serverBox.TextChanged += (_, _) =>
        {
            _serverError.IsVisible = false;
            UpdateConnectEnabled();
            if (!_updatingForm)
            {
                OnIdentityChanged();
                ScheduleKeyringLookup();
            }
        };

        _authenticationCombo = new ComboBox { Name = "Authentication", HorizontalAlignment = HorizontalAlignment.Stretch };
        _authenticationCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectAuthentication"));
        AddChoice(_authenticationCombo, _ticketCache.UsesWindowsLogon ? "ConnectionWindowsAuthentication" : "ConnectionKerberos",
            ConnectionAuthentication.Kerberos);
        AddChoice(_authenticationCombo, "ConnectionSqlAuthentication", ConnectionAuthentication.SqlLogin);
        AddChoice(_authenticationCombo, "ConnectionEntraPassword", ConnectionAuthentication.EntraPassword);
        AddChoice(_authenticationCombo, "ConnectionEntraMfa", ConnectionAuthentication.EntraMfa);
        AddChoice(_authenticationCombo, "ConnectionEntraManagedIdentity", ConnectionAuthentication.EntraManagedIdentity);
        AddChoice(_authenticationCombo, "ConnectionEntraServicePrincipal", ConnectionAuthentication.EntraServicePrincipal);
        AddChoice(_authenticationCombo, "ConnectionEntraDefault", ConnectionAuthentication.EntraDefault);
        _authenticationCombo.SelectionChanged += (_, _) =>
        {
            _userError.IsVisible = false;
            UpdateAuthenticationFields();
            if (!_updatingForm)
            {
                OnIdentityChanged();
                ScheduleKeyringLookup();
            }
        };

        _userLabel = CreateFieldLabel("ModernConnectUserName");
        _userBox = new TextBox { Name = "UserName" };
        _userBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectUserName"));
        _userBox.TextChanged += (_, _) =>
        {
            _userError.IsVisible = false;
            if (!_updatingForm)
            {
                OnIdentityChanged();
                ScheduleKeyringLookup();
            }
        };

        _refreshKerberosButton = new HyperlinkButton
        {
            Name = "RefreshKerberosTicket",
            IsVisible = false,
            Padding = new Thickness(4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _refreshKerberosButton.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionKerberosRefresh"));
        _refreshKerberosButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ConnectionKerberosRefreshName"));
        _refreshKerberosButton.Click += (_, _) => _ = RefreshKerberosAsync();

        _passwordBox = new TextBox { Name = "Password", PasswordChar = '●' };
        _passwordBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectPassword"));
        DisablePasswordCopy(_passwordBox);

        _rememberCheck = new CheckBox { Name = "RememberPassword" };
        _rememberCheck.Bind(ContentProperty, LocExtension.Bind(language, "ModernConnectRememberPassword"));

        _databaseBox = new TextBox { Name = "DatabaseName", Text = language["ConnectionDefaultValue"] };
        _databaseBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectDatabaseName"));
        _databaseBox.TextChanged += (_, _) =>
        {
            if (!_updatingForm)
                OnIdentityChanged();
        };

        _encryptCombo = new ComboBox { Name = "Encrypt", HorizontalAlignment = HorizontalAlignment.Stretch };
        _encryptCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectEncrypt"));
        AddChoice(_encryptCombo, "ConnectionMandatory", ConnectionEncryption.Mandatory);
        AddChoice(_encryptCombo, "ConnectionOptional", ConnectionEncryption.Optional);
        AddChoice(_encryptCombo, "ConnectionStrict", ConnectionEncryption.Strict);
        _encryptCombo.SelectionChanged += (_, _) => UpdateSecurityFields();

        _trustCheck = new CheckBox { Name = "TrustServerCertificate" };
        _trustCheck.Bind(ContentProperty, LocExtension.Bind(language, "ModernConnectTrustServerCertificate"));
        _trustCheck.IsCheckedChanged += (_, _) => UpdateSecurityFields();

        _hostNameInCertBox = new TextBox { Name = "HostNameInCertificate" };
        _hostNameInCertBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectHostNameInCertificate"));

        _advancedButton = new Button
        {
            Name = "AdvancedButton",
            HorizontalAlignment = HorizontalAlignment.Right,
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _advancedButton.Bind(ContentProperty, LocExtension.Bind(language, "ModernConnectAdvancedButton"));
        _advancedButton.Click += async (_, _) => await OpenAdvancedPropertiesAsync();

        _deviceCodeText = new TextBlock
        {
            Name = "EntraDeviceCode",
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        };

        var formFields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("160, *"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto,Auto"),
            RowSpacing = 8,
            ColumnSpacing = 12
        };

        AddFormRow(formFields, 0, CreateFieldLabel("ModernConnectServerName"), new StackPanel { Children = { _serverBox, _serverError } });
        AddFormRow(formFields, 1, CreateFieldLabel("ModernConnectAuthentication"), _authenticationCombo);

        var userRow = new DockPanel();
        DockPanel.SetDock(_refreshKerberosButton, DockSide.Right);
        userRow.Children.Add(_refreshKerberosButton);
        userRow.Children.Add(_userBox);
        AddFormRow(formFields, 2, _userLabel, new StackPanel { Children = { userRow, _userError } });

        AddFormRow(formFields, 3, CreateFieldLabel("ModernConnectPassword"), _passwordBox);
        AddFormRow(formFields, 4, null, _rememberCheck);
        AddFormRow(formFields, 5, CreateFieldLabel("ModernConnectDatabaseName"), _databaseBox);
        AddFormRow(formFields, 6, CreateFieldLabel("ModernConnectEncrypt"), _encryptCombo);
        AddFormRow(formFields, 7, null, _trustCheck);
        AddFormRow(formFields, 8, CreateFieldLabel("ModernConnectHostNameInCertificate"), _hostNameInCertBox);
        AddFormRow(formFields, 9, null, _advancedButton);
        Grid.SetRow(_deviceCodeText, 10);
        Grid.SetColumnSpan(_deviceCodeText, 2);
        formFields.Children.Add(_deviceCodeText);
        _propertiesPanel = formFields;

        // Connection String tab (P2-017 §5, D-CONNECT-CONNSTR)
        var connStrCaption = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        connStrCaption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ModernConnectConnectionStringCaption"));

        _connectionStringBox = new TextBox
        {
            Name = "ConnectionStringEditor",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 132,
            MaxHeight = 180
        };
        _connectionStringBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectConnectionStringName"));
        _connectionStringBox.TextChanged += (_, _) => _connectionStringError.IsVisible = false;

        var copyConnStr = CreateActionButton("CopyConnectionString", "ModernConnectCopy");
        copyConnStr.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard && !string.IsNullOrEmpty(_connectionStringBox.Text))
                await clipboard.SetTextAsync(_connectionStringBox.Text);
        };
        var pasteConnStr = CreateActionButton("PasteConnectionString", "ModernConnectPaste");
        pasteConnStr.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                var pasted = await clipboard.TryGetTextAsync();
                if (!string.IsNullOrEmpty(pasted))
                    _connectionStringBox.Text = pasted;
            }
        };
        var applyConnStr = CreateActionButton("ApplyConnectionString", "ModernConnectApply");
        applyConnStr.Click += (_, _) => ApplyConnectionStringText();
        var resetConnStr = CreateActionButton("ResetConnectionString", "ModernConnectReset");
        resetConnStr.Click += (_, _) => RefreshConnectionStringPreview();

        var connStrActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { copyConnStr, pasteConnStr, applyConnStr, resetConnStr }
        };
        _connectionStringPanel = new StackPanel
        {
            Name = "ConnectionStringPanel",
            IsVisible = false,
            Children = { connStrCaption, _connectionStringBox, _connectionStringError, connStrActions }
        };

        // Custom Properties section (stays visible under both tabs per D-CONNECT-CONNSTR)
        var customHeaderLabel = new TextBlock { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        customHeaderLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ModernConnectCustomProperties"));
        var customRule = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        customRule.Bind(Border.BackgroundProperty, new DynamicResourceExtension("PaneBorderBrush"));
        var customHeader = new DockPanel { Margin = new Thickness(0, 12, 0, 8) };
        DockPanel.SetDock(customHeaderLabel, DockSide.Left);
        customHeader.Children.Add(customHeaderLabel);
        customHeader.Children.Add(customRule);

        _customNameBox = new TextBox { Name = "CustomName" };
        _customNameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectCustomName"));

        _colorCombo = new ComboBox { Name = "ColorPreset", HorizontalAlignment = HorizontalAlignment.Stretch };
        _colorCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectColor"));
        foreach (var preset in ModernConnectionColorCatalog.Presets)
            AddChoice(_colorCombo, preset.ResourceKey, preset);
        _colorCombo.SelectionChanged += (_, _) =>
        {
            if (_updatingColorCombo)
                return;
            if (_colorCombo.SelectedItem is ComboBoxItem { Tag: ModernConnectionColorPreset preset })
                ApplyCustomColor(preset.HexColor, updateCombo: false);
        };

        _customColorButton = CreateActionButton("CustomColorButton", "ModernConnectColorCustom");
        _customColorButton.Margin = new Thickness(8, 0, 0, 0);
        _customColorButton.Click += async (_, _) => await PickCustomColorAsync();

        _customColorSwatch = new Border
        {
            Name = "CustomColorSwatch",
            Classes = { "connectionColorSwatch" },
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var colorRow = new DockPanel();
        DockPanel.SetDock(_customColorSwatch, DockSide.Right);
        DockPanel.SetDock(_customColorButton, DockSide.Right);
        colorRow.Children.Add(_customColorSwatch);
        colorRow.Children.Add(_customColorButton);
        colorRow.Children.Add(_colorCombo);

        var customGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("160, *"),
            RowDefinitions = new RowDefinitions("Auto, Auto"),
            RowSpacing = 8,
            ColumnSpacing = 12
        };
        AddFormRow(customGrid, 0, CreateFieldLabel("ModernConnectCustomName"), _customNameBox);
        AddFormRow(customGrid, 1, CreateFieldLabel("ModernConnectColor"), colorRow);

        var formTabHost = new Grid();
        formTabHost.Children.Add(_propertiesPanel);
        formTabHost.Children.Add(_connectionStringPanel);

        var formScroll = new ScrollViewer
        {
            Content = new StackPanel
            {
                Children = { formHeader, formTabHost, customHeader, customGrid }
            }
        };
        _formPane = new Border { Padding = new Thickness(16, 0, 16, 12), Child = formScroll };

        // Footer
        _resetButton = CreateActionButton("ResetButton", "ModernConnectReset");
        _resetButton.MinWidth = 84;
        _resetButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _resetButton.Click += (_, _) => ResetForm();

        var spinner = new ProgressBar { IsIndeterminate = true, Width = 80, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        var connectingLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        connectingLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ConnectionProgress"));
        _progressPanel = new StackPanel
        {
            Name = "ConnectingProgress",
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { spinner, connectingLabel }
        };

        _connectButton = new Button
        {
            Name = "Connect",
            IsDefault = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _connectButton.Classes.Add("accent");
        _connectButton.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionConnect"));
        _connectButton.Click += async (_, _) => await StartConnectAsync();

        _cancelButton = new Button
        {
            Name = "Cancel",
            IsCancel = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _cancelButton.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        _cancelButton.Click += (_, _) =>
        {
            if (_isConnecting)
                _activeAttempt?.Cancel();
            else
                Close(false);
        };

        var footerButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _connectButton, _cancelButton }
        };
        var footerLeft = new Panel { Children = { _resetButton, _progressPanel } };
        var footer = new DockPanel { Margin = new Thickness(16, 10, 16, 14) };
        DockPanel.SetDock(footerButtons, DockSide.Right);
        footer.Children.Add(footerButtons);
        footer.Children.Add(footerLeft);

        var footerDivider = new Border { Height = 1 };
        footerDivider.Bind(Border.BackgroundProperty, new DynamicResourceExtension("PaneBorderBrush"));

        _bodyGrid = new Grid();
        _bodyGrid.Children.Add(_listPane);
        _bodyGrid.Children.Add(_splitDivider);
        _bodyGrid.Children.Add(_formPane);

        // S-39: the heading row is the title bar, with Maximize and Close (D-CONNECT-HISTORY).
        TitleBar = new ShellTitleBar(this, heading,
            nativeTitleBar ?? ShellTitleBar.NativeTitleBarRequested(Environment.GetEnvironmentVariable),
            showIconAndTitle: false);
        var root = new DockPanel();
        DockPanel.SetDock(TitleBar, DockSide.Top);
        DockPanel.SetDock(footer, DockSide.Bottom);
        DockPanel.SetDock(footerDivider, DockSide.Bottom);
        root.Children.Add(TitleBar);
        root.Children.Add(footer);
        root.Children.Add(footerDivider);
        root.Children.Add(_bodyGrid);
        Content = root;
        if (!TitleBar.IsNative)
            ShellTitleBar.ApplyDecorations(this, root);

        AddHandler(KeyDownEvent, OnDialogKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Closed += (_, _) =>
        {
            _activeAttempt?.Cancel();
            _activeAttempt?.Dispose();
            _keyringLookup?.Cancel();
            _keyringLookup?.Dispose();
            _kerberosLookup?.Cancel();
            _kerberosLookup?.Dispose();
        };

        // Initial state
        SelectAuthentication(ConnectionAuthentication.SqlLogin);
        SelectEncryption(ConnectionEncryption.Mandatory);
        ApplyCustomColor(null, updateCombo: true);
        ApplyLayout(_layout, persist: false);
        SetUpperTab(showBrowse: false);
        SetFormTab(showConnectionString: false);
        UpdateGroupExpansion();
        RefreshBrowseTree();
        _history?.Reload();
        RefreshHistoryLists();

        var autoSelect = settings?.Get(SettingsStore.AutoSelectMostRecentConnection)
            ?? SettingsStore.AutoSelectMostRecentConnection.DefaultValue;
        var seed = initialProfile ?? (autoSelect ? history?.Entries.FirstOrDefault() : null);
        if (seed != null)
        {
            _selectedHistoryProfile = seed;
            ApplyProfileToForm(seed);
            RefreshHistoryLists();
        }
        else
        {
            UpdateAuthenticationFields();
            UpdateSecurityFields();
            UpdateConnectEnabled();
        }

        Opened += (_, _) =>
        {
            _keyringAvailabilityTask = CheckKeyringAvailabilityAsync();
            _ = RefreshKerberosAsync();
            if (!string.IsNullOrWhiteSpace(_serverBox.Text) && RequiresPassword(SelectedAuthentication) && string.IsNullOrEmpty(_passwordBox.Text))
                _passwordBox.Focus();
            else
            {
                _serverBox.Focus();
                _serverBox.SelectAll();
            }
        };
    }

    internal ConnectionDialogLayoutOption CurrentLayout => _layout;

    internal ConnectionHistorySortOrder CurrentSortOrder => _sortOrder;

    /// <summary>Optional file picker override for Import... (used by headless UI tests).</summary>
    internal Func<Task<string?>>? PickImportFilePath { get; set; }

    /// <summary>Optional file picker override for Export... (used by headless UI tests).</summary>
    internal Func<Task<string?>>? PickExportFilePath { get; set; }

    private ConnectionAuthentication SelectedAuthentication =>
        (_authenticationCombo.SelectedItem as ComboBoxItem)?.Tag is ConnectionAuthentication auth
            ? auth
            : ConnectionAuthentication.SqlLogin;

    private ConnectionEncryption SelectedEncryption =>
        (_encryptCombo.SelectedItem as ComboBoxItem)?.Tag is ConnectionEncryption enc
            ? enc
            : ConnectionEncryption.Mandatory;

    private void ToggleLayout()
    {
        var next = _layout == ConnectionDialogLayoutOption.Horizontal
            ? ConnectionDialogLayoutOption.Vertical
            : ConnectionDialogLayoutOption.Horizontal;
        ApplyLayout(next, persist: true);
    }

    private void ApplyLayout(ConnectionDialogLayoutOption layout, bool persist)
    {
        _layout = layout;
        _bodyGrid.ColumnDefinitions.Clear();
        _bodyGrid.RowDefinitions.Clear();

        if (layout == ConnectionDialogLayoutOption.Horizontal)
        {
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 280 });
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Pixel));
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition(1.15, GridUnitType.Star) { MinWidth = 360 });
            _bodyGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));

            Grid.SetColumn(_listPane, 0);
            Grid.SetRow(_listPane, 0);
            Grid.SetColumn(_splitDivider, 1);
            Grid.SetRow(_splitDivider, 0);
            _splitDivider.Width = 1;
            _splitDivider.Height = double.NaN;
            Grid.SetColumn(_formPane, 2);
            Grid.SetRow(_formPane, 0);

            MinWidth = 720;
            MinHeight = 460;
            Width = HorizontalWidth;
            Height = HorizontalHeight;
            _layoutToggleIcon.Data = LayoutVerticalIconGeometry;
            ToolTip.SetTip(_layoutToggle, _language["ModernConnectLayoutSwitchToVertical"]);
        }
        else
        {
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            _bodyGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star) { MinHeight = 160 });
            _bodyGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Pixel));
            _bodyGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            Grid.SetColumn(_listPane, 0);
            Grid.SetRow(_listPane, 0);
            Grid.SetColumn(_splitDivider, 0);
            Grid.SetRow(_splitDivider, 1);
            _splitDivider.Height = 1;
            _splitDivider.Width = double.NaN;
            Grid.SetColumn(_formPane, 0);
            Grid.SetRow(_formPane, 2);

            MinWidth = 460;
            MinHeight = 580;
            Width = VerticalWidth;
            Height = VerticalHeight;
            _layoutToggleIcon.Data = LayoutHorizontalIconGeometry;
            ToolTip.SetTip(_layoutToggle, _language["ModernConnectLayoutSwitchToHorizontal"]);
        }

        if (persist)
            _settings?.Set(SettingsStore.ConnectionDialogLayout, layout);
    }

    private void SetUpperTab(bool showBrowse)
    {
        _showingBrowse = showBrowse;
        _historyScroll.IsVisible = !showBrowse;
        _browseTree.IsVisible = showBrowse;
        _moreOptionsButton.IsVisible = !showBrowse;
        StyleTabButton(_historyTab, active: !showBrowse);
        StyleTabButton(_browseTab, active: showBrowse);
    }

    private void UpdateGroupExpansion()
    {
        _favoritesList.IsVisible = _favoritesExpanded;
        _favoritesChevron.Data = _favoritesExpanded ? ChevronExpandedGeometry : ChevronCollapsedGeometry;
        _recentList.IsVisible = _recentExpanded;
        _recentChevron.Data = _recentExpanded ? ChevronExpandedGeometry : ChevronCollapsedGeometry;
    }

    private void RefreshHistoryLists()
    {
        var defaultDb = _language["ConnectionDefaultValue"];
        var groups = ModernConnectionListModel.BuildGroups(
            _history, _filterBox.Text, _sortOrder, defaultDb, _kerberosStatus.Principal);

        _favoritesHeaderText.Text = groups.Favorites.Count > 0
            ? _language.Format("ModernConnectFavoritesWithCount", groups.Favorites.Count)
            : _language["ModernConnectFavorites"];
        _recentHeaderText.Text = groups.Recent.Count > 0
            ? _language.Format("ModernConnectRecentConnectionsWithCount", groups.Recent.Count)
            : _language["ModernConnectRecentConnections"];

        PopulateHistoryGroup(_favoritesList, groups.Favorites, "NoFavoritesText", "ModernConnectNoFavorites");
        PopulateHistoryGroup(_recentList, groups.Recent, "NoRecentText", "ModernConnectNoRecentConnections");
    }

    private void PopulateHistoryGroup(StackPanel host, IReadOnlyList<ModernConnectionListItem> items,
        string emptyName, string emptyKey)
    {
        host.Children.Clear();
        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Name = emptyName,
                Margin = new Thickness(20, 4, 4, 4),
                Opacity = 0.7
            };
            empty.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, emptyKey));
            host.Children.Add(empty);
            return;
        }

        foreach (var item in items)
            host.Children.Add(BuildHistoryRow(item));
    }

    private Border BuildHistoryRow(ModernConnectionListItem item)
    {
        var selected = ConnectionHistory.SameConnection(_selectedHistoryProfile, item.Profile);

        var accentBar = new Border
        {
            Name = "SelectionAccentBar",
            Width = 3,
            Margin = new Thickness(0, 2, 6, 2),
            CornerRadius = new CornerRadius(1.5),
            IsVisible = selected
        };
        accentBar.Bind(Border.BackgroundProperty, new DynamicResourceExtension("AccentBrush"));

        var dbIcon = new PathIcon
        {
            Data = DatabaseIconGeometry,
            Width = 14,
            Height = 14,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var label = new TextBlock
        {
            Name = "HistoryEntryText",
            Text = item.DisplayText,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(label, item.DisplayText);

        var pinKey = item.IsFavorite ? "ModernConnectUnpin" : "ModernConnectPin";
        var pinButton = new Button
        {
            Name = "PinButton",
            Classes = { "modernConnectPinButton" },
            Content = new PathIcon { Data = PinIconGeometry, Width = 12, Height = 12 },
            Padding = new Thickness(4, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = item.IsFavorite ? 1.0 : 0.65
        };
        pinButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, pinKey));
        ToolTip.SetTip(pinButton, _language[pinKey]);
        pinButton.Click += (_, e) =>
        {
            e.Handled = true;
            TogglePin(item);
        };

        var content = new DockPanel { Margin = new Thickness(4, 4, 4, 4) };
        DockPanel.SetDock(accentBar, DockSide.Left);
        DockPanel.SetDock(dbIcon, DockSide.Left);
        DockPanel.SetDock(pinButton, DockSide.Right);
        content.Children.Add(accentBar);
        content.Children.Add(dbIcon);
        content.Children.Add(pinButton);
        content.Children.Add(label);

        var row = new Border
        {
            Name = item.IsFavorite ? "FavoriteRow" : "RecentRow",
            Classes = { "modernConnectRow" },
            Tag = item,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = content,
            ContextMenu = BuildRowContextMenu(item)
        };
        row.Classes.Set("selected", selected);

        row.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed || _isConnecting)
                return;
            if (e.ClickCount >= 2)
                _ = ActivateHistoryItemAsync(item);
            else
                SelectHistoryItem(item);
        };

        return row;
    }

    private void SelectHistoryItem(ModernConnectionListItem item)
    {
        _selectedHistoryProfile = item.Profile;
        ApplyProfileToForm(item.Profile);
        RefreshHistoryLists();
    }

    private async Task ActivateHistoryItemAsync(ModernConnectionListItem item)
    {
        if (_isConnecting || _activatingHistoryItem)
            return;
        _activatingHistoryItem = true;
        try
        {
            SelectHistoryItem(item);
            await WaitForPendingKeyringLookupAsync();
            if (!IsVisible || _isConnecting ||
                !ConnectionHistory.SameConnection(_selectedHistoryProfile, item.Profile))
                return;
            await StartConnectAsync();
        }
        finally
        {
            _activatingHistoryItem = false;
        }
    }

    private async Task WaitForPendingKeyringLookupAsync()
    {
        while (true)
        {
            if (_keyringAvailabilityTask is { IsCompleted: false } availabilityTask)
            {
                await availabilityTask;
                continue;
            }
            if (_keyringLookupTask is { IsCompleted: false } lookupTask)
            {
                await lookupTask;
                continue;
            }
            break;
        }
    }

    private void TogglePin(ModernConnectionListItem item)
    {
        if (_history == null)
            return;
        if (item.IsFavorite)
            _history.Unpin(item.Profile);
        else
            _history.Pin(item.Profile);
        RefreshHistoryLists();
    }

    private void RemoveHistoryProfile(ConnectionProfile profile)
    {
        if (_history == null)
            return;
        _history.Remove(profile);
        if (ConnectionHistory.SameConnection(_selectedHistoryProfile, profile))
            _selectedHistoryProfile = null;
        RefreshHistoryLists();
    }

    private MenuFlyout BuildMoreMenuFlyout()
    {
        var flyout = new MenuFlyout();
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            foreach (var item in BuildHistoryMenuItems(rowItem: null))
                flyout.Items.Add(item);
        };
        return flyout;
    }

    private ContextMenu BuildRowContextMenu(ModernConnectionListItem item)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var entry in BuildHistoryMenuItems(item))
                menu.Items.Add(entry);
        };
        return menu;
    }

    private IEnumerable<object> BuildHistoryMenuItems(ModernConnectionListItem? rowItem)
    {
        if (rowItem != null)
        {
            var pin = new MenuItem { Name = rowItem.IsFavorite ? "UnpinMenuItem" : "PinMenuItem" };
            pin.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, rowItem.IsFavorite ? "ModernConnectUnpin" : "ModernConnectPin"));
            pin.Click += (_, _) => TogglePin(rowItem);
            yield return pin;

            var remove = new MenuItem { Name = "RemoveFromHistoryMenuItem" };
            remove.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectRemoveFromHistory"));
            remove.Click += (_, _) => RemoveHistoryProfile(rowItem.Profile);
            yield return remove;

            yield return new Separator();
        }

        var clearFavorites = new MenuItem { Name = "ClearFavoritesMenuItem" };
        clearFavorites.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectClearFavorites"));
        clearFavorites.Click += (_, _) =>
        {
            _history?.ClearFavorites();
            RefreshHistoryLists();
        };
        yield return clearFavorites;

        var clearRecent = new MenuItem { Name = "ClearRecentMenuItem" };
        clearRecent.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectClearRecent"));
        clearRecent.Click += (_, _) =>
        {
            _history?.ClearRecent();
            RefreshHistoryLists();
        };
        yield return clearRecent;

        yield return new Separator();

        var sortDate = new MenuItem
        {
            Name = "SortDateAddedMenuItem",
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _sortOrder == ConnectionHistorySortOrder.DateAdded
        };
        sortDate.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectSortDateAdded"));
        sortDate.Click += (_, _) =>
        {
            _sortOrder = ConnectionHistorySortOrder.DateAdded;
            RefreshHistoryLists();
        };

        var sortName = new MenuItem
        {
            Name = "SortNameMenuItem",
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _sortOrder == ConnectionHistorySortOrder.Name
        };
        sortName.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectSortName"));
        sortName.Click += (_, _) =>
        {
            _sortOrder = ConnectionHistorySortOrder.Name;
            RefreshHistoryLists();
        };

        var sortBy = new MenuItem { Name = "SortByMenuItem" };
        sortBy.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectSortBy"));
        sortBy.Items.Add(sortDate);
        sortBy.Items.Add(sortName);
        yield return sortBy;

        yield return new Separator();

        var importItem = new MenuItem { Name = "ImportMenuItem", IsEnabled = _history != null };
        importItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectImport"));
        importItem.Click += async (_, _) => await ImportHistoryAsync();
        yield return importItem;

        var exportItem = new MenuItem { Name = "ExportMenuItem", IsEnabled = _history != null };
        exportItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "ModernConnectExport"));
        exportItem.Click += async (_, _) => await ExportHistoryAsync();
        yield return exportItem;
    }

    private async Task ImportHistoryAsync()
    {
        if (_history == null)
            return;
        try
        {
            string? json = null;
            if (PickImportFilePath != null)
            {
                var path = await PickImportFilePath();
                if (string.IsNullOrWhiteSpace(path))
                    return;
                json = await File.ReadAllTextAsync(path, Encoding.UTF8);
            }
            else
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = _language["ModernConnectImportTitle"],
                    AllowMultiple = false,
                    FileTypeFilter =
                    [
                        new FilePickerFileType(_language["ModernConnectJsonFileType"]) { Patterns = ["*.json"] }
                    ]
                });
                if (files.Count == 0)
                    return;
                await using var stream = await files[0].OpenReadAsync();
                using var reader = new StreamReader(stream, Encoding.UTF8);
                json = await reader.ReadToEndAsync();
            }

            _history.ImportJson(json);
            RefreshHistoryLists();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            await new ErrorDialog(_language["ModernConnectTitle"],
                _language["ModernConnectImportFailed"],
                OperationErrors.Capture(error)).ShowDialog(this);
        }
    }

    private async Task ExportHistoryAsync()
    {
        if (_history == null)
            return;
        try
        {
            var json = _history.ExportJson();
            if (PickExportFilePath != null)
            {
                var path = await PickExportFilePath();
                if (string.IsNullOrWhiteSpace(path))
                    return;
                await File.WriteAllTextAsync(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            else
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = _language["ModernConnectExportTitle"],
                    SuggestedFileName = "tsdm-connections.json",
                    DefaultExtension = "json",
                    FileTypeChoices =
                    [
                        new FilePickerFileType(_language["ModernConnectJsonFileType"]) { Patterns = ["*.json"] }
                    ]
                });
                if (file == null)
                    return;
                await using var stream = await file.OpenWriteAsync();
                stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                await writer.WriteAsync(json);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(_language["ModernConnectTitle"],
                _language["ModernConnectExportFailed"],
                OperationErrors.Capture(error)).ShowDialog(this);
        }
    }

    private void RefreshBrowseTree()
    {
        var filter = _filterBox.Text?.Trim() ?? "";
        _browseTree.Items.Clear();
        foreach (var root in ModernConnectionListModel.BrowseRoots)
        {
            var (name, key) = root switch
            {
                ModernConnectionBrowseRoot.Local => ("BrowseRootLocal", "ModernConnectBrowseLocal"),
                ModernConnectionBrowseRoot.Network => ("BrowseRootNetwork", "ModernConnectBrowseNetwork"),
                ModernConnectionBrowseRoot.RegisteredServers => ("BrowseRootRegisteredServers", "ModernConnectBrowseRegisteredServers"),
                _ => throw new ArgumentOutOfRangeException(nameof(root))
            };
            var text = _language[key];
            if (filter.Length > 0 && !text.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            var node = new TreeViewItem
            {
                Name = name,
                Header = text,
                IsExpanded = false
            };
            _browseTree.Items.Add(node);
        }
    }

    private void ApplyProfileToForm(ConnectionProfile profile)
    {
        var sameCredentials = string.Equals(_serverBox.Text?.Trim(), profile.Server, StringComparison.OrdinalIgnoreCase) &&
            SelectedAuthentication == profile.Authentication &&
            (!RequiresLogin(profile.Authentication) ||
             string.Equals(_userBox.Text?.Trim(), profile.Login, StringComparison.OrdinalIgnoreCase));
        var preservePassword = sameCredentials && !string.IsNullOrEmpty(_passwordBox.Text);

        _updatingForm = true;
        try
        {
            _activeProfileBase = profile;
            _advancedProperties = ModernConnectionAdvancedProperties.FromProfile(profile);
            _serverBox.Text = profile.Server;
            SelectAuthentication(profile.Authentication);
            if (profile.Authentication != ConnectionAuthentication.Kerberos)
                _userBox.Text = profile.Login;
            if (!preservePassword)
            {
                _passwordBox.Text = "";
                _rememberCheck.IsChecked = false;
            }
            var db = ConnectionProfile.NormalizeDatabase(profile.Database);
            _identityServer = profile.Server.Trim();
            _identityAuth = profile.Authentication;
            _identityUser = profile.Authentication == ConnectionAuthentication.Kerberos ? "" : profile.Login.Trim();
            _identityDatabase = db;
            _databaseBox.Text = db.Length == 0 ? _language["ConnectionDefaultValue"] : db;
            SelectEncryption(profile.Encryption);
            _trustCheck.IsChecked = profile.Encryption != ConnectionEncryption.Strict && profile.TrustServerCertificate;
            _hostNameInCertBox.Text = profile.HostNameInCertificate;
            _customNameBox.Text = profile.CustomName;
            ApplyCustomColor(profile.CustomColor, updateCombo: true);
            _serverError.IsVisible = false;
            _userError.IsVisible = false;
            _connectionStringError.IsVisible = false;
        }
        finally
        {
            _updatingForm = false;
        }

        UpdateAuthenticationFields();
        UpdateSecurityFields();
        UpdateConnectEnabled();
        if (_showingConnectionString)
            RefreshConnectionStringPreview();
        if (!preservePassword && (!sameCredentials || _keyringLookupTask is not { IsCompleted: false }))
            ScheduleKeyringLookup();
    }

    private ConnectionProfile BuildCandidateProfile()
    {
        var baseProfile = _activeProfileBase;
        var server = _serverBox.Text?.Trim() ?? "";
        var auth = SelectedAuthentication;
        var login = auth == ConnectionAuthentication.Kerberos
            ? (_kerberosStatus.Principal ?? "")
            : (_userBox.Text?.Trim() ?? "");
        var encryption = SelectedEncryption;
        var trust = encryption != ConnectionEncryption.Strict && _trustCheck.IsChecked == true;
        var hostNameInCert = !trust && encryption != ConnectionEncryption.Optional
            ? (_hostNameInCertBox.Text?.Trim() ?? "")
            : "";
        var database = ConnectionProfile.NormalizeDatabase(_databaseBox.Text, _language["ConnectionDefaultValue"]);

        var seed = new ConnectionProfile(server, login)
        {
            Authentication = auth,
            Encryption = encryption,
            TrustServerCertificate = trust,
            HostNameInCertificate = hostNameInCert,
            Database = database,
            CustomName = _customNameBox.Text?.Trim() ?? "",
            CustomColor = _selectedCustomColor,
            AlwaysEncrypted = baseProfile?.AlwaysEncrypted ?? false,
            AttestationProtocol = baseProfile?.AttestationProtocol,
            AttestationUrl = baseProfile?.AttestationUrl ?? "",
            AdditionalParameters = baseProfile?.AdditionalParameters ?? ""
        };
        return _advancedProperties.ApplyTo(seed);
    }

    private void SetFormTab(bool showConnectionString)
    {
        _showingConnectionString = showConnectionString;
        _propertiesPanel.IsVisible = !showConnectionString;
        _connectionStringPanel.IsVisible = showConnectionString;
        StyleTabButton(_propertiesTab, active: !showConnectionString);
        StyleTabButton(_connectionStringTab, active: showConnectionString);
        if (showConnectionString)
            RefreshConnectionStringPreview();
    }

    private void RefreshConnectionStringPreview()
    {
        _connectionStringError.IsVisible = false;
        try
        {
            var candidate = BuildCandidateProfile();
            var password = RequiresPassword(candidate.Authentication) ? (_passwordBox.Text ?? "") : "";
            _connectionStringBox.Text = SqlConnections.FormatMaskedConnectionString(candidate, password);
        }
        catch (ArgumentException ex)
        {
            _connectionStringError.Text = ex.Message;
            _connectionStringError.IsVisible = true;
        }
    }

    private void ApplyConnectionStringText()
    {
        var current = BuildCandidateProfile();
        var currentPassword = RequiresPassword(current.Authentication) ? (_passwordBox.Text ?? "") : "";
        if (!SqlConnections.TryParseConnectionString(_connectionStringBox.Text, current, currentPassword,
                out var updatedProfile, out var updatedPassword, out var error))
        {
            _connectionStringError.Text = error ?? "";
            _connectionStringError.IsVisible = true;
            return;
        }

        _connectionStringError.IsVisible = false;
        ApplyProfileToForm(updatedProfile);
        if (RequiresPassword(updatedProfile.Authentication))
            _passwordBox.Text = updatedPassword;
        RefreshConnectionStringPreview();
    }

    private async Task OpenAdvancedPropertiesAsync()
    {
        var dialog = new ModernAdvancedPropertiesDialog(_language, _advancedProperties);
        if (await dialog.ShowDialog<ModernConnectionAdvancedProperties?>(this) is { } updated)
        {
            _advancedProperties = updated;
            if (_showingConnectionString)
                RefreshConnectionStringPreview();
        }
    }

    private void OnIdentityChanged()
    {
        var server = _serverBox.Text?.Trim() ?? "";
        var auth = SelectedAuthentication;
        var user = auth == ConnectionAuthentication.Kerberos ? "" : (_userBox.Text?.Trim() ?? "");
        var database = ConnectionProfile.NormalizeDatabase(_databaseBox.Text, _language["ConnectionDefaultValue"]);

        var changed =
            !string.Equals(server, _identityServer, StringComparison.OrdinalIgnoreCase) ||
            auth != _identityAuth ||
            !string.Equals(user, _identityUser, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(database, _identityDatabase, StringComparison.OrdinalIgnoreCase);

        if (!changed)
            return;

        _identityServer = server;
        _identityAuth = auth;
        _identityUser = user;
        _identityDatabase = database;
        if (!string.IsNullOrEmpty(_customNameBox.Text))
            _customNameBox.Text = "";
    }

    private void ApplyCustomColor(string? hex, bool updateCombo)
    {
        _selectedCustomColor = ConnectionProfile.NormalizeCustomColor(hex);
        _customColorSwatch.Background = _selectedCustomColor != null && Color.TryParse(_selectedCustomColor, out var parsed)
            ? new SolidColorBrush(parsed)
            : null;

        if (!updateCombo)
            return;

        _updatingColorCombo = true;
        try
        {
            var preset = ModernConnectionColorCatalog.FindPresetByHex(_selectedCustomColor);
            if (preset == null)
            {
                _colorCombo.SelectedIndex = -1;
            }
            else
            {
                for (var i = 0; i < _colorCombo.Items.Count; i++)
                {
                    if (_colorCombo.Items[i] is ComboBoxItem { Tag: ModernConnectionColorPreset item } &&
                        string.Equals(item.Id, preset.Id, StringComparison.Ordinal))
                    {
                        _colorCombo.SelectedIndex = i;
                        break;
                    }
                }
            }
        }
        finally
        {
            _updatingColorCombo = false;
        }
    }

    private async Task PickCustomColorAsync()
    {
        var colorView = new ColorView
        {
            Name = "ConnectionColorView",
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            SelectedIndex = (int)ColorViewTab.Palette
        };
        if (_selectedCustomColor is { } hex && Color.TryParse(hex, out var currentColor))
            colorView.Color = currentColor;
        else if (Application.Current?.TryGetResource("EditorStatusBarDefaultBrush", ActualThemeVariant, out var resource) == true &&
            resource is ISolidColorBrush background)
            colorView.Color = background.Color;
        colorView.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ConnectionColorPickerTitle"));

        var apply = CreateActionButton("ApplyConnectionColor", "DialogOk");
        apply.IsDefault = true;
        var dismiss = CreateActionButton("CancelConnectionColor", "ConnectionCancel");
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
        picker.Bind(TitleProperty, LocExtension.Bind(_language, "ConnectionColorPickerTitle"));
        apply.Click += (_, _) => picker.Close(colorView.Color);
        dismiss.Click += (_, _) => picker.Close();
        if (await picker.ShowDialog<Color?>(this) is { } color)
            ApplyCustomColor(string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}"), updateCombo: true);
    }

    private void ResetForm()
    {
        _keyringLookup?.Cancel();
        _updatingForm = true;
        try
        {
            _selectedHistoryProfile = null;
            _activeProfileBase = null;
            _advancedProperties = new ModernConnectionAdvancedProperties();
            _identityServer = "";
            _identityAuth = ConnectionAuthentication.SqlLogin;
            _identityUser = "";
            _identityDatabase = "";
            _serverBox.Text = "";
            SelectAuthentication(ConnectionAuthentication.SqlLogin);
            _userBox.Text = "";
            _passwordBox.Text = "";
            _rememberCheck.IsChecked = false;
            _databaseBox.Text = _language["ConnectionDefaultValue"];
            SelectEncryption(ConnectionEncryption.Mandatory);
            _trustCheck.IsChecked = false;
            _hostNameInCertBox.Text = "";
            _customNameBox.Text = "";
            ApplyCustomColor(null, updateCombo: true);
            _serverError.IsVisible = false;
            _userError.IsVisible = false;
            _connectionStringError.IsVisible = false;
        }
        finally
        {
            _updatingForm = false;
        }

        UpdateAuthenticationFields();
        UpdateSecurityFields();
        UpdateConnectEnabled();
        RefreshHistoryLists();
        if (_showingConnectionString)
            RefreshConnectionStringPreview();
    }

    private void UpdateAuthenticationFields()
    {
        var auth = SelectedAuthentication;
        var isKerberos = auth == ConnectionAuthentication.Kerberos;
        var usesPassword = RequiresPassword(auth);

        _userLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, auth switch
        {
            ConnectionAuthentication.EntraManagedIdentity => "ConnectionUserAssignedIdentity",
            _ => "ModernConnectUserName"
        }));

        _userBox.IsReadOnly = isKerberos;
        _userBox.IsEnabled = !isKerberos;
        _refreshKerberosButton.IsVisible = isKerberos && !_ticketCache.UsesWindowsLogon;
        if (isKerberos)
            ApplyKerberosDisplay();

        _passwordBox.IsEnabled = usesPassword;
        if (!usesPassword)
            _passwordBox.Text = "";

        _rememberCheck.IsEnabled = usesPassword && _keyringAvailable && _passwordStore != null;
        if (!usesPassword)
            _rememberCheck.IsChecked = false;
    }

    private void UpdateSecurityFields()
    {
        var encryption = SelectedEncryption;
        if (encryption == ConnectionEncryption.Strict)
        {
            _trustCheck.IsChecked = false;
            _trustCheck.IsEnabled = false;
        }
        else
        {
            _trustCheck.IsEnabled = true;
        }

        _hostNameInCertBox.IsEnabled = encryption != ConnectionEncryption.Optional && _trustCheck.IsChecked != true;
    }

    private void UpdateConnectEnabled()
    {
        _connectButton.IsEnabled = !_isConnecting && !string.IsNullOrWhiteSpace(_serverBox.Text);
    }

    private void SetBusy(bool busy)
    {
        _isConnecting = busy;
        _listPane.IsEnabled = !busy;
        _formPane.IsEnabled = !busy;
        _resetButton.IsVisible = !busy;
        _progressPanel.IsVisible = busy;
        if (!busy)
        {
            _deviceCodeText.IsVisible = false;
            _deviceCodeText.Text = null;
        }
        UpdateConnectEnabled();
    }

    private async Task StartConnectAsync()
    {
        if (_isConnecting)
            return;

        var candidate = BuildCandidateProfile();
        if (string.IsNullOrWhiteSpace(candidate.Server))
        {
            _serverError.Text = _language["ConnectionServerRequired"];
            _serverError.IsVisible = true;
            _serverBox.Focus();
            return;
        }

        if (RequiresLogin(candidate.Authentication) && string.IsNullOrWhiteSpace(candidate.Login))
        {
            _userError.Text = _language["ConnectionLoginRequired"];
            _userError.IsVisible = true;
            _userBox.Focus();
            return;
        }

        var submittedPassword = RequiresPassword(candidate.Authentication) ? (_passwordBox.Text ?? "") : "";
        var rememberPassword = _rememberCheck.IsEnabled && _rememberCheck.IsChecked == true;
        var passwordKey = RequiresPassword(candidate.Authentication) && !string.IsNullOrWhiteSpace(candidate.Login)
            ? new ConnectionPasswordKey(candidate.Server, candidate.Authentication, candidate.Login)
            : (ConnectionPasswordKey?)null;

        _activeAttempt?.Cancel();
        _activeAttempt?.Dispose();
        var attempt = _activeAttempt = new CancellationTokenSource();
        SetBusy(true);

        Control focusAfterAttempt = _serverBox;
        var connected = false;
        try
        {
            connected = await TryOpenAsync(candidate, submittedPassword, rememberPassword, passwordKey,
                allowTrustPrompt: true, attempt.Token, target => focusAfterAttempt = target);
        }
        catch (OperationCanceledException)
        {
            connected = false;
        }
        finally
        {
            if (ReferenceEquals(_activeAttempt, attempt))
            {
                _activeAttempt = null;
                if (!connected && IsVisible)
                {
                    SetBusy(false);
                    focusAfterAttempt.Focus();
                }
            }
            attempt.Dispose();
        }

        if (connected && IsVisible)
            Close(true);
    }

    private async Task<bool> TryOpenAsync(
        ConnectionProfile candidate,
        string submittedPassword,
        bool rememberPassword,
        ConnectionPasswordKey? passwordKey,
        bool allowTrustPrompt,
        CancellationToken cancellationToken,
        Action<Control> setFocus)
    {
        try
        {
            var opened = await _openConnection(candidate, submittedPassword, ShowDeviceCodeAsync, cancellationToken);
            if (!opened || cancellationToken.IsCancellationRequested || !IsVisible)
                return false;

            if (_passwordStore != null && passwordKey is { } key)
            {
                _keyringLookup?.Cancel();
                var saved = await _passwordStore.SaveAsync(key, rememberPassword ? submittedPassword : null,
                    _language["ConnectionKeyringItem"], cancellationToken).WaitAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsVisible)
                    return false;
                _history?.Record(candidate);
                RefreshHistoryLists();
                if (!saved)
                {
                    SetBusy(false);
                    await new ErrorDialog(_language["ConnectDialogTitle"],
                        _language["ConnectionKeyringWriteFailed"], []).ShowDialog(this);
                }
                return true;
            }

            _history?.Record(candidate);
            RefreshHistoryLists();
            return true;
        }
        catch (PasswordChangeRequiredException error) when (candidate.Authentication == ConnectionAuthentication.SqlLogin)
        {
            if (cancellationToken.IsCancellationRequested || !IsVisible)
                return false;
            return await ChangePasswordAndRetryAsync(candidate, submittedPassword, rememberPassword, passwordKey,
                error.Message, allowTrustPrompt, cancellationToken, setFocus);
        }
        catch (Exception error) when (error is DbException or CertificateValidationException
            or ArgumentException or EntraSignInException or KerberosAuthenticationException)
        {
            if (cancellationToken.IsCancellationRequested || !IsVisible)
                return false;

            if (error is KerberosAuthenticationException { Failure: KerberosAuthenticationFailure.NoTicket })
            {
                _kerberosStatus = KerberosTicketStatus.None;
                ApplyKerberosDisplay();
            }

            var heading = error is EntraSignInException entraError
                ? _language[entraError.Failure switch
                {
                    EntraSignInFailure.Configuration => "ConnectionEntraConfiguration",
                    EntraSignInFailure.AccountMismatch => "ConnectionEntraAccountMismatch",
                    _ => "ConnectionEntraSignInError"
                }]
                : _language.Format("ConnectionFailed", candidate.Server);

            var detail = error is StrictEncryptionRefusedException ? error.Message : null;
            var errors = OperationErrors.Capture(error is (CertificateValidationException or StrictEncryptionRefusedException)
                && error.InnerException is { } provider
                ? provider : error);
            setFocus(errors.Any(entry => entry.Server?.Number == 18456) ? _passwordBox : _serverBox);
            SetBusy(false);
            await new ErrorDialog(_language["ConnectDialogTitle"], heading, errors, detail).ShowDialog(this);

            if (allowTrustPrompt && IsVisible && !cancellationToken.IsCancellationRequested &&
                error is CertificateValidationException && candidate.Encryption == ConnectionEncryption.Mandatory &&
                !candidate.TrustServerCertificate && _history?.Contains(candidate.Server) != true &&
                _certificatePrompted.Add(candidate.Server) &&
                await ConfirmCertificateTrustAsync(candidate.Server, error.Message))
            {
                if (!IsVisible || cancellationToken.IsCancellationRequested)
                    return false;
                _trustCheck.IsChecked = true;
                SetBusy(true);
                return await TryOpenAsync(candidate with { TrustServerCertificate = true, HostNameInCertificate = "" },
                    submittedPassword, rememberPassword, passwordKey, allowTrustPrompt: false, cancellationToken, setFocus);
            }
            return false;
        }
    }

    private async Task<bool> ChangePasswordAndRetryAsync(
        ConnectionProfile candidate,
        string currentPassword,
        bool rememberPassword,
        ConnectionPasswordKey? passwordKey,
        string serverMessage,
        bool allowTrustPrompt,
        CancellationToken cancellationToken,
        Action<Control> setFocus)
    {
        var activePassword = currentPassword;
        while (true)
        {
            SetBusy(false);
            setFocus(_passwordBox);
            var replacement = await new ChangePasswordDialog(_language, candidate.Login, candidate.Server, serverMessage)
                .ShowDialog<string?>(this);
            if (replacement is null || !IsVisible || cancellationToken.IsCancellationRequested)
                return false;

            SetBusy(true);
            try
            {
                await _changePassword(candidate, activePassword, replacement, cancellationToken);
            }
            catch (Exception error) when (error is DbException or CertificateValidationException or ArgumentException or InvalidOperationException)
            {
                if (cancellationToken.IsCancellationRequested || !IsVisible)
                    return false;
                SetBusy(false);
                await new ErrorDialog(_language["ConnectDialogTitle"],
                    _language.Format("ChangePasswordFailed", candidate.Login),
                    OperationErrors.Capture(error is CertificateValidationException { InnerException: { } provider }
                        ? provider : error)).ShowDialog(this);
                if (!IsVisible || cancellationToken.IsCancellationRequested)
                    return false;
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!IsVisible)
                return false;
            activePassword = replacement;
            _passwordBox.Text = replacement;
            return await TryOpenAsync(candidate, activePassword, rememberPassword, passwordKey,
                allowTrustPrompt, cancellationToken, setFocus);
        }
    }

    private async Task ShowDeviceCodeAsync(EntraDeviceCode code) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_activeAttempt is { IsCancellationRequested: false })
            {
                _deviceCodeText.Text = _language.Format("ConnectionEntraDeviceInstructions", code.VerificationUrl, code.Code);
                _deviceCodeText.IsVisible = true;
            }
        });

    private Task<bool> ConfirmCertificateTrustAsync(string serverName, string providerMessage)
    {
        var message = _language.Format("ConnectionTrustPrompt", serverName, providerMessage);
        var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
        note.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ConnectionTrustNote"));
        var copy = new Button { Name = "CopyMessage" };
        copy.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorCopy"));
        var yes = new Button { Name = "Yes", MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        yes.Bind(ContentProperty, LocExtension.Bind(_language, "ConnectionTrustYes"));
        var no = new Button { Name = "No", MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true, IsCancel = true };
        no.Bind(ContentProperty, LocExtension.Bind(_language, "ConnectionTrustNo"));

        var prompt = new Window
        {
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            CanMaximize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        prompt.Bind(TitleProperty, LocExtension.Bind(_language, "ConnectDialogTitle"));
        copy.Click += async (_, _) =>
        {
            if (prompt.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(message + Environment.NewLine + Environment.NewLine + _language["ConnectionTrustNote"]);
        };
        yes.Click += (_, _) => prompt.Close(true);
        no.Click += (_, _) => prompt.Close(false);

        var actions = new DockPanel { Margin = new Thickness(16, 0, 16, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } };
        DockPanel.SetDock(right, DockSide.Right);
        actions.Children.Add(right);
        actions.Children.Add(copy);

        var body = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                note
            }
        };
        var content = new DockPanel();
        DockPanel.SetDock(actions, DockSide.Bottom);
        content.Children.Add(actions);
        content.Children.Add(body);
        prompt.Content = content;
        return prompt.ShowDialog<bool>(this);
    }

    private void OnDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            if (!_isConnecting)
            {
                _filterBox.Focus();
                _filterBox.SelectAll();
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None && !_isConnecting && !_showingBrowse &&
            _selectedHistoryProfile is { } selected &&
            e.Source is not TextBox && FocusManager?.GetFocusedElement() is not TextBox)
        {
            RemoveHistoryProfile(selected);
            e.Handled = true;
        }
    }

    private async Task CheckKeyringAvailabilityAsync()
    {
        if (_passwordStore == null)
        {
            _keyringAvailable = false;
            UpdateAuthenticationFields();
            return;
        }
        try
        {
            _keyringAvailable = await _passwordStore.IsAvailableAsync();
        }
        catch
        {
            _keyringAvailable = false;
        }
        if (!_keyringAvailable)
            ToolTip.SetTip(_rememberCheck, _language["ConnectionKeyringUnavailable"]);
        UpdateAuthenticationFields();
        if (_keyringAvailable && string.IsNullOrEmpty(_passwordBox.Text))
            ScheduleKeyringLookup();
    }

    private void ScheduleKeyringLookup()
    {
        _keyringLookup?.Cancel();
        _keyringLookup?.Dispose();
        _keyringLookup = null;
        _keyringLookupTask = null;

        if (!_keyringAvailable || _passwordStore == null || !RequiresPassword(SelectedAuthentication))
            return;
        var server = _serverBox.Text?.Trim() ?? "";
        var login = _userBox.Text?.Trim() ?? "";
        if (server.Length == 0 || login.Length == 0)
            return;

        var key = new ConnectionPasswordKey(server, SelectedAuthentication, login);
        var cts = _keyringLookup = new CancellationTokenSource();
        _keyringLookupTask = LoadSavedPasswordAsync(key, cts.Token);
    }

    private async Task LoadSavedPasswordAsync(ConnectionPasswordKey key, CancellationToken cancellationToken)
    {
        if (_passwordStore == null)
            return;
        try
        {
            var secret = await _passwordStore.ReadAsync(key, cancellationToken);
            if (cancellationToken.IsCancellationRequested || !IsVisible)
                return;
            if (!string.IsNullOrEmpty(secret) && string.IsNullOrEmpty(_passwordBox.Text))
            {
                _passwordBox.Text = secret;
                _rememberCheck.IsChecked = true;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RefreshKerberosAsync()
    {
        _kerberosLookup?.Cancel();
        _kerberosLookup?.Dispose();
        var cts = _kerberosLookup = new CancellationTokenSource();
        try
        {
            _kerberosStatus = await _ticketCache.ReadAsync(cts.Token);
            if (cts.IsCancellationRequested || !IsVisible)
                return;
            if (SelectedAuthentication == ConnectionAuthentication.Kerberos)
                ApplyKerberosDisplay();
            RefreshHistoryLists();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void ApplyKerberosDisplay()
    {
        _userBox.Text = _kerberosStatus.HasValidTicket && !string.IsNullOrWhiteSpace(_kerberosStatus.Principal)
            ? _kerberosStatus.Principal
            : _language["ConnectionKerberosNoTicketDisplay"];
    }

    private void SelectAuthentication(ConnectionAuthentication auth)
    {
        for (var i = 0; i < _authenticationCombo.Items.Count; i++)
        {
            if (_authenticationCombo.Items[i] is ComboBoxItem { Tag: ConnectionAuthentication candidate } && candidate == auth)
            {
                _authenticationCombo.SelectedIndex = i;
                return;
            }
        }
    }

    private void SelectEncryption(ConnectionEncryption encryption)
    {
        for (var i = 0; i < _encryptCombo.Items.Count; i++)
        {
            if (_encryptCombo.Items[i] is ComboBoxItem { Tag: ConnectionEncryption candidate } && candidate == encryption)
            {
                _encryptCombo.SelectedIndex = i;
                return;
            }
        }
    }

    private Button CreateActionButton(string name, string textKey)
    {
        var button = new Button { Name = name };
        button.Bind(ContentProperty, LocExtension.Bind(_language, textKey));
        return button;
    }

    private Button CreateTabButton(string name, string textKey)
    {
        var button = new Button
        {
            Name = name,
            Classes = { "modernConnectTab" },
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        button.Bind(ContentProperty, LocExtension.Bind(_language, textKey));
        StyleTabButton(button, active: true);
        return button;
    }

    private static void StyleTabButton(Button button, bool active) =>
        button.Classes.Set("active", active);

    private (Button Header, PathIcon Chevron, TextBlock Title) CreateGroupHeader(string name, string textKey)
    {
        var chevron = new PathIcon
        {
            Data = ChevronExpandedGeometry,
            Width = 10,
            Height = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        var title = new TextBlock
        {
            Name = name + "Text",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        title.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, textKey));
        var button = new Button
        {
            Name = name,
            Classes = { "modernConnectGroupHeader" },
            Padding = new Thickness(2, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { chevron, title }
            }
        };
        return (button, chevron, title);
    }

    private TextBlock CreateFieldLabel(string key)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return label;
    }

    private static TextBlock CreateInlineError(string name)
    {
        var text = new TextBlock
        {
            Name = name,
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        };
        text.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("ErrorIconBrush"));
        return text;
    }

    private static void AddFormRow(Grid grid, int row, Control? label, Control field)
    {
        if (label != null)
        {
            Grid.SetRow(label, row);
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);
        }
        Grid.SetRow(field, row);
        Grid.SetColumn(field, 1);
        grid.Children.Add(field);
    }

    private void AddChoice<T>(ComboBox combo, string key, T tag)
    {
        var item = new ComboBoxItem { Tag = tag };
        item.Bind(ContentProperty, LocExtension.Bind(_language, key));
        combo.Items.Add(item);
    }

    private static void DisablePasswordCopy(TextBox box)
    {
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key is Key.C or Key.X)
                e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private static bool RequiresLogin(ConnectionAuthentication auth) => auth is
        ConnectionAuthentication.SqlLogin or
        ConnectionAuthentication.EntraPassword or
        ConnectionAuthentication.EntraServicePrincipal;

    private static bool RequiresPassword(ConnectionAuthentication auth) => auth is
        ConnectionAuthentication.SqlLogin or
        ConnectionAuthentication.EntraPassword or
        ConnectionAuthentication.EntraServicePrincipal;
}
