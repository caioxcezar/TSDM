using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Modal Advanced Properties grid for the modern connection dialog (P2-017 §5, D-CONNECT-ADVANCED).</summary>
internal sealed class ModernAdvancedPropertiesDialog : Window
{
    public ModernAdvancedPropertiesDialog(Localizer language, ModernConnectionAdvancedProperties initial)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(initial);

        Bind(TitleProperty, LocExtension.Bind(language, "ModernConnectAdvancedTitle"));
        Width = 490;
        Height = 595;
        MinWidth = 420;
        MinHeight = 420;
        CanMinimize = false;
        CanMaximize = true;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var heading = new TextBlock
        {
            Name = "AdvancedPropertiesHeading",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(16, 12, 16, 8)
        };
        heading.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("WizardTitleFontSize"));
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ModernConnectAdvancedTitle"));

        var commandTimeout = CreateText("CommandTimeout", initial.CommandTimeout.ToString(CultureInfo.InvariantCulture), language, "ModernConnectAdvCommandTimeout");
        var connectTimeout = CreateText("ConnectTimeout", initial.ConnectTimeout.ToString(CultureInfo.InvariantCulture), language, "ModernConnectAdvConnectTimeout");
        var mars = CreateBoolCombo("MultipleActiveResultSets", initial.MultipleActiveResultSets, language, "ModernConnectAdvMars");
        var networkLibrary = CreateNetworkProtocolCombo("NetworkLibrary", initial.NetworkProtocol, language);
        var packetSize = CreateText("PacketSize", initial.PacketSize.ToString(CultureInfo.InvariantCulture), language, "ModernConnectAdvPacketSize");
        var typeSystemVersion = CreateText("TypeSystemVersion", initial.TypeSystemVersion, language, "ModernConnectAdvTypeSystemVersion");
        var retryCount = CreateText("ConnectRetryCount", initial.ConnectRetryCount.ToString(CultureInfo.InvariantCulture), language, "ModernConnectAdvConnectRetryCount");
        var retryInterval = CreateText("ConnectRetryInterval", initial.ConnectRetryInterval.ToString(CultureInfo.InvariantCulture), language, "ModernConnectAdvConnectRetryInterval");
        var appName = CreateText("ApplicationName", initial.ApplicationName, language, "ModernConnectAdvApplicationName");
        var workstationId = CreateText("WorkstationId", initial.WorkstationId, language, "ModernConnectAdvWorkstationId");
        var appIntent = CreateStringCombo("ApplicationIntent", ["ReadWrite", "ReadOnly"], initial.ApplicationIntent, language, "ModernConnectAdvApplicationIntent");
        var currentLanguage = CreateText("CurrentLanguage", initial.CurrentLanguage, language, "ModernConnectAdvCurrentLanguage");
        var replication = CreateBoolCombo("Replication", initial.Replication, language, "ModernConnectAdvReplication");
        var ipPreference = CreateStringCombo("IpAddressPreference", ["IPv4First", "IPv6First", "UsePlatformDefault"], initial.IpAddressPreference, language, "ModernConnectAdvIpPreference");
        var attachDb = CreateText("AttachDbFileName", initial.AttachDbFileName, language, "ModernConnectAdvAttachDbFileName");
        var failoverPartner = CreateText("FailoverPartner", initial.FailoverPartner, language, "ModernConnectAdvFailoverPartner");
        var failoverPartnerSpn = CreateText("FailoverPartnerSpn", initial.FailoverPartnerSpn, language, "ModernConnectAdvFailoverPartnerSpn");
        var multiSubnet = CreateBoolCombo("MultiSubnetFailover", initial.MultiSubnetFailover, language, "ModernConnectAdvMultiSubnetFailover");
        var serverSpn = CreateText("ServerSpn", initial.ServerSpn, language, "ModernConnectAdvServerSpn");

        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(16, 4, 16, 16) };
        AddGroup(panel, language, "ModernConnectAdvancedGroupCommon",
            ("ModernConnectAdvCommandTimeout", commandTimeout),
            ("ModernConnectAdvConnectTimeout", connectTimeout));
        AddGroup(panel, language, "ModernConnectAdvancedGroupAdvanced",
            ("ModernConnectAdvMars", mars),
            ("ModernConnectAdvNetworkLibrary", networkLibrary),
            ("ModernConnectAdvPacketSize", packetSize),
            ("ModernConnectAdvTypeSystemVersion", typeSystemVersion));
        AddGroup(panel, language, "ModernConnectAdvancedGroupResiliency",
            ("ModernConnectAdvConnectRetryCount", retryCount),
            ("ModernConnectAdvConnectRetryInterval", retryInterval));
        AddGroup(panel, language, "ModernConnectAdvancedGroupContext",
            ("ModernConnectAdvApplicationName", appName),
            ("ModernConnectAdvWorkstationId", workstationId));
        AddGroup(panel, language, "ModernConnectAdvancedGroupInitialization",
            ("ModernConnectAdvApplicationIntent", appIntent),
            ("ModernConnectAdvCurrentLanguage", currentLanguage));
        AddGroup(panel, language, "ModernConnectAdvancedGroupReplication",
            ("ModernConnectAdvReplication", replication));
        AddGroup(panel, language, "ModernConnectAdvancedGroupSecurity",
            ("ModernConnectAdvIpPreference", ipPreference));
        AddGroup(panel, language, "ModernConnectAdvancedGroupSource",
            ("ModernConnectAdvAttachDbFileName", attachDb),
            ("ModernConnectAdvFailoverPartner", failoverPartner),
            ("ModernConnectAdvFailoverPartnerSpn", failoverPartnerSpn),
            ("ModernConnectAdvMultiSubnetFailover", multiSubnet),
            ("ModernConnectAdvServerSpn", serverSpn));

        var ok = new Button
        {
            Name = "AdvancedOk",
            IsDefault = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        ok.Classes.Add("accent");
        ok.Bind(ContentProperty, LocExtension.Bind(language, "DialogOk"));
        ok.Click += (_, _) =>
        {
            var result = new ModernConnectionAdvancedProperties
            {
                CommandTimeout = ParseInt(commandTimeout.Text, initial.CommandTimeout),
                ConnectTimeout = ParseInt(connectTimeout.Text, initial.ConnectTimeout),
                MultipleActiveResultSets = ReadBool(mars),
                NetworkProtocol = ReadNetworkProtocol(networkLibrary),
                PacketSize = ParseInt(packetSize.Text, initial.PacketSize),
                TypeSystemVersion = typeSystemVersion.Text?.Trim() ?? ModernConnectionAdvancedProperties.DefaultTypeSystemVersion,
                ConnectRetryCount = ParseInt(retryCount.Text, initial.ConnectRetryCount),
                ConnectRetryInterval = ParseInt(retryInterval.Text, initial.ConnectRetryInterval),
                ApplicationName = appName.Text?.Trim() ?? ModernConnectionAdvancedProperties.DefaultApplicationName,
                WorkstationId = workstationId.Text?.Trim() ?? "",
                ApplicationIntent = ReadString(appIntent, ModernConnectionAdvancedProperties.DefaultApplicationIntent),
                CurrentLanguage = currentLanguage.Text?.Trim() ?? "",
                Replication = ReadBool(replication),
                IpAddressPreference = ReadString(ipPreference, ModernConnectionAdvancedProperties.DefaultIpAddressPreference),
                AttachDbFileName = attachDb.Text?.Trim() ?? "",
                FailoverPartner = failoverPartner.Text?.Trim() ?? "",
                FailoverPartnerSpn = failoverPartnerSpn.Text?.Trim() ?? "",
                MultiSubnetFailover = ReadBool(multiSubnet),
                ServerSpn = serverSpn.Text?.Trim() ?? ""
            };
            Close(result);
        };

        var cancel = new Button
        {
            Name = "AdvancedCancel",
            IsCancel = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancel.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(16, 10, 16, 14),
            Children = { ok, cancel }
        };
        var divider = new Border { Height = 1 };
        divider.Bind(Border.BackgroundProperty, new DynamicResourceExtension("PaneBorderBrush"));

        var root = new DockPanel();
        DockPanel.SetDock(heading, DockSide.Top);
        DockPanel.SetDock(footer, DockSide.Bottom);
        DockPanel.SetDock(divider, DockSide.Bottom);
        root.Children.Add(heading);
        root.Children.Add(footer);
        root.Children.Add(divider);
        root.Children.Add(new ScrollViewer { Content = panel });
        Content = root;
    }

    private static void AddGroup(StackPanel panel, Localizer language, string groupKey,
        params (string LabelKey, Control Field)[] rows)
    {
        var headerLabel = new TextBlock { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        headerLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, groupKey));
        var rule = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        rule.Bind(Border.BackgroundProperty, new DynamicResourceExtension("PaneBorderBrush"));

        var header = new DockPanel { Margin = new Thickness(0, 6, 0, 2) };
        DockPanel.SetDock(headerLabel, DockSide.Left);
        header.Children.Add(headerLabel);
        header.Children.Add(rule);
        panel.Children.Add(header);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("195, *"),
            RowSpacing = 6,
            ColumnSpacing = 12
        };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, rows[i].LabelKey));
            Grid.SetRow(label, i);
            Grid.SetColumn(label, 0);
            Grid.SetRow(rows[i].Field, i);
            Grid.SetColumn(rows[i].Field, 1);
            grid.Children.Add(label);
            grid.Children.Add(rows[i].Field);
        }
        panel.Children.Add(grid);
    }

    private static TextBox CreateText(string name, string value, Localizer language, string labelKey)
    {
        var box = new TextBox { Name = name, Text = value };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        return box;
    }

    private static ComboBox CreateBoolCombo(string name, bool value, Localizer language, string labelKey)
    {
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        var falseItem = new ComboBoxItem { Tag = false };
        falseItem.Bind(ContentProperty, LocExtension.Bind(language, "ModernConnectBooleanFalse"));
        var trueItem = new ComboBoxItem { Tag = true };
        trueItem.Bind(ContentProperty, LocExtension.Bind(language, "ModernConnectBooleanTrue"));
        combo.Items.Add(falseItem);
        combo.Items.Add(trueItem);
        combo.SelectedIndex = value ? 1 : 0;
        return combo;
    }

    private static ComboBox CreateNetworkProtocolCombo(string name, ConnectionNetworkProtocol value, Localizer language)
    {
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ModernConnectAdvNetworkLibrary"));
        var defaultItem = new ComboBoxItem { Tag = ConnectionNetworkProtocol.Default };
        defaultItem.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionDefaultValue"));
        var tcpItem = new ComboBoxItem { Tag = ConnectionNetworkProtocol.TcpIp };
        tcpItem.Bind(ContentProperty, LocExtension.Bind(language, "ConnectionProtocolTcpIp"));
        combo.Items.Add(defaultItem);
        combo.Items.Add(tcpItem);
        combo.SelectedIndex = value == ConnectionNetworkProtocol.TcpIp ? 1 : 0;
        return combo;
    }

    private static ComboBox CreateStringCombo(string name, string[] options, string current, Localizer language, string labelKey)
    {
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, labelKey));
        var selected = 0;
        for (var i = 0; i < options.Length; i++)
        {
            combo.Items.Add(new ComboBoxItem { Content = options[i], Tag = options[i] });
            if (string.Equals(options[i], current, StringComparison.OrdinalIgnoreCase))
                selected = i;
        }
        combo.SelectedIndex = selected;
        return combo;
    }

    private static int ParseInt(string? text, int fallback) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

    private static bool ReadBool(ComboBox combo) =>
        combo.SelectedItem is ComboBoxItem { Tag: bool flag } && flag;

    private static ConnectionNetworkProtocol ReadNetworkProtocol(ComboBox combo) =>
        combo.SelectedItem is ComboBoxItem { Tag: ConnectionNetworkProtocol proto }
            ? proto
            : ConnectionNetworkProtocol.Default;

    private static string ReadString(ComboBox combo, string fallback) =>
        combo.SelectedItem is ComboBoxItem { Tag: string text } ? text : fallback;
}
