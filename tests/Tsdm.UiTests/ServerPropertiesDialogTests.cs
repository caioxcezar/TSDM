using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ServerPropertiesDialogTests
{
    private static readonly ServerGeneralProperties SampleGeneral = new(
        Name: "srv01",
        Product: "Microsoft SQL Server Developer Edition (64-bit)",
        OperatingSystem: "Ubuntu 22.04.4 LTS",
        Platform: "Linux (x64)",
        Version: "16.0.4135.4",
        Language: "English (United States)",
        MemoryMb: 32768,
        Processors: 16,
        RootDirectory: "/var/opt/mssql",
        ServerCollation: "SQL_Latin1_General_CP1_CI_AS",
        IsClustered: false,
        IsHadrEnabled: false);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task D40_ServerPermissionsUsesLoginsAndServerPermissionNames(bool dark)
    {
        using var harness = new MainWindowHarness(canAlter: true);
        harness.Session.Permissions = ObjectPermissionsUiChecks.Sample(ObjectPermissionKind.Server);
        var dialog = await harness.OpenDialogAsync();
        await ObjectPermissionsUiChecks.SelectAsync(dialog, ServerPropertiesDialog.PermissionsPageIndex);
        ObjectPermissionsUiChecks.VerifyExplicit(dialog, "VIEW SERVER STATE");
        ObjectPermissionsUiChecks.Capture(dialog, "server", dark);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_1_ServerPropertiesContextMenuOpensServerPropertiesOnGeneralPage()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        await harness.SelectServerRootAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        var items = explorerView.BuildNodeContextMenuItems(harness.ServerRoot);
        var propertiesItem = items.OfType<MenuItem>().First(item => item.Name == "ObjectExplorerProperties");
        Assert.True(propertiesItem.Command!.CanExecute(null));

        propertiesItem.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("Server Properties - srv01", dialog.Title);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        Assert.Equal(0, pageList.SelectedIndex);
        Assert.IsType<ServerPropertiesGeneralPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_2_GeneralListsAllTwelveIdentityFieldsReadOnlyWithWarningStrip()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var page = Find<ServerPropertiesGeneralPage>(dialog, "ServerPropertiesGeneralPage");
        Assert.Equal(12, page.Entries.Count);

        var expectedLabels = new[]
        {
            "Name",
            "Product",
            "Operating System",
            "Platform",
            "Version",
            "Language",
            "Memory",
            "Processors",
            "Root Directory",
            "Server Collation",
            "Is Clustered",
            "Is HADR Enabled"
        };
        Assert.Equal(expectedLabels, page.Entries.Select(entry => entry.Label).ToArray());
        Assert.All(page.Entries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));

        var byLabel = page.Entries.ToDictionary(entry => entry.Label, entry => entry.Value, StringComparer.Ordinal);
        Assert.Equal("srv01", byLabel["Name"]);
        Assert.Equal("Microsoft SQL Server Developer Edition (64-bit)", byLabel["Product"]);
        Assert.Equal("Ubuntu 22.04.4 LTS", byLabel["Operating System"]);
        Assert.Equal("Linux (x64)", byLabel["Platform"]);
        Assert.Equal("16.0.4135.4", byLabel["Version"]);
        Assert.Equal("English (United States)", byLabel["Language"]);
        Assert.Equal("32768 MB", byLabel["Memory"]);
        Assert.Equal("16", byLabel["Processors"]);
        Assert.Equal("/var/opt/mssql", byLabel["Root Directory"]);
        Assert.Equal("SQL_Latin1_General_CP1_CI_AS", byLabel["Server Collation"]);
        Assert.Equal("False", byLabel["Is Clustered"]);
        Assert.Equal("False", byLabel["Is HADR Enabled"]);

        var grid = Find<PropertyGrid>(dialog, "ServerPropertiesGeneralGrid");
        var textBoxes = grid.GetVisualDescendants().OfType<TextBox>().ToArray();
        Assert.NotEmpty(textBoxes);
        Assert.All(textBoxes, box => Assert.True(box.IsReadOnly));

        var warning = Find<TextBlock>(dialog, "ServerPropertiesGeneralWarningText");
        Assert.Contains("performance, security, and availability", warning.Text, StringComparison.Ordinal);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_3_PageListShowsAllEightPagesInOrder()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var titles = pageList.Items
            .Cast<TaskDialogPage<IServerPropertiesSession>>()
            .Select(page => page.Title)
            .ToArray();

        Assert.Equal(
        [
            "General",
            "Memory",
            "Processors",
            "Security",
            "Connections",
            "Database Settings",
            "Advanced",
            "Permissions"
        ], titles);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_8_NonAdminLoginSeesAllPagesReadOnlyWithOkDisabled()
    {
        using var harness = new MainWindowHarness(canAlter: false, login: "app_reader");
        harness.Session.Permissions = ObjectPermissionsUiChecks.Sample(ObjectPermissionKind.Server);
        var dialog = await harness.OpenDialogAsync();

        var okButton = Find<Button>(dialog, "TaskOK");
        Assert.False(okButton.IsEnabled);

        var pageList = Find<ListBox>(dialog, "TaskPages");
        var pageContent = Find<ContentControl>(dialog, "TaskPageContent");
        Assert.True(pageList.IsEnabled);

        for (var i = 0; i < pageList.ItemCount; i++)
        {
            pageList.SelectedIndex = i;
            await IdleAsync();

            var content = Assert.IsAssignableFrom<Control>(pageContent.Content);
            Assert.True(content.IsVisible);
            if (content is ObjectPermissionsPage<IServerPropertiesSession>)
            {
                ObjectPermissionsUiChecks.VerifyExplicit(dialog, "VIEW SERVER STATE");
                var permissionEditors = content.GetVisualDescendants().OfType<CheckBox>().ToArray();
                Assert.NotEmpty(permissionEditors);
                Assert.All(permissionEditors, checkbox => Assert.False(checkbox.IsEffectivelyEnabled));
                Assert.True(Find<TabControl>(content, "ObjectPermissionTabs").IsEffectivelyEnabled);
            }
            else
                Assert.False(content.IsEffectivelyEnabled);
            Assert.False(okButton.IsEnabled);
        }

        // Verify the General page values are still populated for restricted logins.
        pageList.SelectedIndex = 0;
        await IdleAsync();
        var generalPage = Find<ServerPropertiesGeneralPage>(dialog, "ServerPropertiesGeneralPage");
        Assert.Equal(12, generalPage.Entries.Count);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG002_7_10_OpeningServerPropertiesTwiceReusesExistingDialog()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var first = await harness.OpenDialogAsync();

        harness.Window.Commands["NodeProperties"].Execute(null);
        await IdleAsync();

        var single = Assert.Single(harness.Window.OwnedWindows);
        Assert.Same(first, single);

        first.Close();
        await IdleAsync();

        harness.Window.Commands["NodeProperties"].Execute(null);
        await IdleAsync();
        var reopened = Assert.Single(harness.Window.OwnedWindows);
        Assert.NotSame(first, reopened);
        reopened.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG003_CapturesLightAndDarkScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness(canAlter: true);
            var dialog = await harness.OpenDialogAsync();
            try
            {
                var directory = Environment.GetEnvironmentVariable("TSDM_D06_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"D-06-{(dark ? "dark" : "light")}.png"),
                        new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                dialog.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task DLG003_4_ChangingMaximumServerMemoryAndScriptProducesSpConfigureFollowedByReconfigure()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = Assert.IsType<TaskDialogWindow<IServerPropertiesSession>>(await harness.OpenDialogAsync());
        string? captured = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            captured = sql;
            return Task.CompletedTask;
        };

        await SelectPageAsync(dialog, 1);
        var page = Assert.IsType<ServerConfigurationPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal("ServerPropertiesMemoryPage", page.Name);
        var maximum = Find<NumericUpDown>(dialog, "ServerMemoryMaximum");
        Assert.Equal(2147483647m, maximum.Value);
        Assert.Equal(1024m, Find<NumericUpDown>(dialog, "ServerMemoryPerQuery").Value);

        maximum.Value = 8192;
        await IdleAsync();
        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.NotNull(captured);
        var configure = captured.IndexOf("EXEC sys.sp_configure N'max server memory (MB)', N'8192';", StringComparison.Ordinal);
        Assert.True(configure >= 0, captured);
        Assert.True(captured.IndexOf("RECONFIGURE", configure, StringComparison.Ordinal) > configure, captured);
        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.AppliedBatches);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_5_OkAppliesTheChangeAndReopeningShowsTheNewConfiguredValue()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        harness.Session.OnApply = batch =>
        {
            if (batch.Contains("N'max server memory (MB)', N'8192'", StringComparison.Ordinal))
                harness.Session.Configuration = SampleConfiguration(maxServerMemory: 8192);
        };
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 1);
        Find<NumericUpDown>(dialog, "ServerMemoryMaximum").Value = 8192;
        await IdleAsync();

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        var applied = Assert.Single(harness.Session.AppliedBatches);
        Assert.Contains("RECONFIGURE WITH OVERRIDE;", applied, StringComparison.Ordinal);

        var reopened = await harness.OpenDialogAsync();
        Assert.NotSame(dialog, reopened);
        await SelectPageAsync(reopened, 1);
        Assert.Equal(8192m, Find<NumericUpDown>(reopened, "ServerMemoryMaximum").Value);
        reopened.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_6_RunningValuesShowsValuesInUseAndDisablesEditing()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 1);

        var minimum = Find<NumericUpDown>(dialog, "ServerMemoryMinimum");
        minimum.Value = 512;
        await IdleAsync();

        Find<RadioButton>(dialog, "ServerConfigurationRunning").IsChecked = true;
        await IdleAsync();
        Assert.Equal(16m, minimum.Value);
        Assert.False(minimum.IsEnabled);
        Assert.False(Find<NumericUpDown>(dialog, "ServerMemoryMaximum").IsEnabled);
        Assert.True(Find<RadioButton>(dialog, "ServerConfigurationConfigured").IsEffectivelyEnabled);

        Find<RadioButton>(dialog, "ServerConfigurationConfigured").IsChecked = true;
        await IdleAsync();
        Assert.Equal(512m, minimum.Value);
        Assert.True(minimum.IsEnabled);

        // Running values on the Connections and Database Settings pages are read-only too.
        await SelectPageAsync(dialog, 4);
        Find<RadioButton>(dialog, "ServerConfigurationRunning").IsChecked = true;
        await IdleAsync();
        Assert.False(Find<CheckBox>(dialog, "ServerAllowRemote").IsEnabled);
        Assert.False(Find<CheckBox>(dialog, "ServerUserOption2").IsEnabled);

        await SelectPageAsync(dialog, 5);
        Find<RadioButton>(dialog, "ServerConfigurationRunning").IsChecked = true;
        await IdleAsync();
        Assert.False(Find<TextBox>(dialog, "ServerLocationData").IsEnabled);
        Assert.False(Find<NumericUpDown>(dialog, "ServerFillFactor").IsEnabled);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_7_MinimumMemoryGreaterThanMaximumIsRejectedWithAMessage()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 1);
        Find<NumericUpDown>(dialog, "ServerMemoryMinimum").Value = 4096;
        Find<NumericUpDown>(dialog, "ServerMemoryMaximum").Value = 2048;
        await IdleAsync();

        await SelectPageAsync(dialog, 0);
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.AppliedBatches);
        Assert.Equal(1, Find<ListBox>(dialog, "TaskPages").SelectedIndex);
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("Minimum server memory (4096 MB) cannot be greater than maximum server memory (2048 MB).", validation.Text);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_9_ConnectionsAndDatabaseSettingsScriptUserOptionsMaskAndDefaults()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = Assert.IsType<TaskDialogWindow<IServerPropertiesSession>>(await harness.OpenDialogAsync());
        string? captured = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            captured = sql;
            return Task.CompletedTask;
        };

        await SelectPageAsync(dialog, 4);
        var userOptions = Find<StackPanel>(dialog, "ServerDefaultConnectionOptions").Children.OfType<CheckBox>().ToArray();
        Assert.Equal(15, userOptions.Length);
        Assert.Equal("disable deferred constraint checking", userOptions[0].Content);
        Assert.Equal("xact abort", userOptions[14].Content);
        Assert.True(Find<CheckBox>(dialog, "ServerAllowRemote").IsChecked);
        Assert.False(Find<NumericUpDown>(dialog, "ServerQueryGovernorLimit").IsEnabled);
        Find<CheckBox>(dialog, "ServerUserOption2").IsChecked = true;
        Find<CheckBox>(dialog, "ServerUserOption16384").IsChecked = true;
        Find<CheckBox>(dialog, "ServerQueryGovernor").IsChecked = true;
        Assert.True(Find<NumericUpDown>(dialog, "ServerQueryGovernorLimit").IsEnabled);
        Find<NumericUpDown>(dialog, "ServerQueryGovernorLimit").Value = 300;

        await SelectPageAsync(dialog, 5);
        Assert.Equal("/var/opt/mssql/data/", Find<TextBox>(dialog, "ServerLocationData").Text);
        Find<NumericUpDown>(dialog, "ServerFillFactor").Value = 80;
        Find<CheckBox>(dialog, "ServerCompressBackup").IsChecked = true;
        await IdleAsync();

        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.NotNull(captured);
        Assert.Contains("EXEC sys.sp_configure N'user options', N'16386';", captured, StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_configure N'query governor cost limit', N'300';", captured, StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_configure N'fill factor (%)', N'80';", captured, StringComparison.Ordinal);
        Assert.Contains("EXEC sys.sp_configure N'backup compression default', N'1';", captured, StringComparison.Ordinal);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG003_CapturesConfigurationPagesInLightAndDark(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_D07_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness(canAlter: true);
            var dialog = await harness.OpenDialogAsync();
            Directory.CreateDirectory(directory);
            foreach (var (index, name) in new[] { (1, "memory"), (4, "connections"), (5, "database-settings") })
            {
                await SelectPageAsync(dialog, index);
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"D-07-{name}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task DLG003_11_SecurityShowsAuthenticationAuditingProxyAndOptions()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 3);

        var page = Assert.IsType<ServerConfigurationPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal("ServerPropertiesSecurityPage", page.Name);
        var texts = page.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
        Assert.Contains("Server authentication", texts);
        Assert.Contains("Login auditing", texts);
        Assert.Contains("Server proxy account", texts);
        Assert.Contains("Options", texts);

        Assert.Equal("Windows Authentication mode", Find<RadioButton>(dialog, "ServerAuthenticationWindows").Content);
        Assert.Equal("SQL Server and Windows Authentication mode", Find<RadioButton>(dialog, "ServerAuthenticationMixed").Content);
        Assert.True(Find<RadioButton>(dialog, "ServerAuthenticationMixed").IsChecked);
        Assert.Equal(
            ["None", "Failed logins only", "Successful logins only", "Both failed and successful logins"],
            Find<StackPanel>(dialog, "ServerLoginAuditing").Children.OfType<RadioButton>().Select(radio => radio.Content).ToArray());
        Assert.True(Find<RadioButton>(dialog, "ServerLoginAuditingFailed").IsChecked);

        Assert.Equal("Enable server proxy account", Find<CheckBox>(dialog, "ServerProxyEnabled").Content);
        Assert.False(Find<TextBox>(dialog, "ServerProxyAccount").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "ServerProxyPassword").IsEnabled);
        Find<CheckBox>(dialog, "ServerProxyEnabled").IsChecked = true;
        await IdleAsync();
        Assert.True(Find<TextBox>(dialog, "ServerProxyAccount").IsEnabled);
        Assert.True(Find<TextBox>(dialog, "ServerProxyPassword").IsEnabled);
        Find<CheckBox>(dialog, "ServerProxyEnabled").IsChecked = false;

        Assert.Equal("Enable Common Criteria compliance", Find<CheckBox>(dialog, "ServerCommonCriteria").Content);
        Assert.Equal("Enable C2 audit tracing", Find<CheckBox>(dialog, "ServerC2Audit").Content);
        Assert.Equal("Cross database ownership chaining", Find<CheckBox>(dialog, "ServerCrossDbOwnershipChaining").Content);
        // Security has no Configured / Running values radios (D-SRVPROPS).
        Assert.False(Find<StackPanel>(dialog, "ServerConfigurationValueMode").IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_9_ChangingTheAuthenticationModeShowsTheRestartNotice()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        harness.Session.OnApply = batch =>
        {
            if (batch.Contains("N'LoginMode', REG_DWORD, 1;", StringComparison.Ordinal))
                harness.Session.Configuration = SampleConfiguration(authenticationMode: ServerAuthenticationMode.Windows);
        };
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 3);
        Find<RadioButton>(dialog, "ServerAuthenticationWindows").IsChecked = true;
        await IdleAsync();

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        Assert.Contains("N'LoginMode', REG_DWORD, 1;", Assert.Single(harness.Session.AppliedBatches), StringComparison.Ordinal);
        var notice = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("ServerRestartNotice", notice.Name);
        Assert.Equal("Some of your configuration changes will not take effect until the server is restarted.",
            Find<TextBlock>(notice, "ServerRestartNoticeText").Text);
        Assert.True(dialog.IsVisible);

        Find<Button>(notice, "ServerRestartNoticeOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.False(notice.IsVisible);
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG003_11_ProxyValidationRejectsMissingAccountOrPasswordAndStaticOptionShowsRestartNotice()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 3);

        Find<CheckBox>(dialog, "ServerProxyEnabled").IsChecked = true;
        await IdleAsync();

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("Enter the proxy account name.", validation.Text);
        Assert.Empty(harness.Session.AppliedBatches);

        Find<TextBox>(dialog, "ServerProxyAccount").Text = "svc_proxy";
        await IdleAsync();
        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.True(validation.IsVisible);
        Assert.Equal("Enter the proxy account password.", validation.Text);
        Assert.Empty(harness.Session.AppliedBatches);

        Find<CheckBox>(dialog, "ServerProxyEnabled").IsChecked = false;
        Find<CheckBox>(dialog, "ServerC2Audit").IsChecked = true;
        await IdleAsync();

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.Contains("EXEC sys.sp_configure N'c2 audit mode', N'1';",
            Assert.Single(harness.Session.AppliedBatches), StringComparison.Ordinal);
        var notice = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("ServerRestartNotice", notice.Name);
        Find<Button>(notice, "ServerRestartNoticeOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG003_7_5_ServerThatRejectsTheAuthenticationModeWriteExplainsToUseItsConfigurationUtility()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        // Linux-hosted engines fail the registry write without a message and keep the old value.
        harness.Session.OnApply = _ => throw new InvalidOperationException("A severe error occurred on the current command.");
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 3);
        Find<RadioButton>(dialog, "ServerAuthenticationWindows").IsChecked = true;
        await IdleAsync();

        Find<Button>(dialog, "TaskOK").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();

        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        var texts = error.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty)
            .Concat(error.GetVisualDescendants().OfType<TextBox>().Select(text => text.Text ?? string.Empty));
        Assert.Contains(texts, text => text.Contains("change it with the server's configuration utility", StringComparison.Ordinal));
        error.Close();
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG003_4_AdvancedGridEditsScriptSpConfigureAndRunningValuesAreReadOnly()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        var dialog = Assert.IsType<TaskDialogWindow<IServerPropertiesSession>>(await harness.OpenDialogAsync());
        string? captured = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            captured = sql;
            return Task.CompletedTask;
        };
        await SelectPageAsync(dialog, 6);

        var page = Assert.IsType<ServerConfigurationPage>(Find<ContentControl>(dialog, "TaskPageContent").Content);
        Assert.Equal("ServerPropertiesAdvancedPage", page.Name);
        Assert.NotNull(Find<PropertyGrid>(dialog, "ServerPropertiesAdvancedGrid"));
        Assert.Equal(
            ["Containment", "FILESTREAM", "Miscellaneous", "Network", "Parallelism"],
            page.AdvancedEntries.Select(entry => entry.Category.Label).Distinct().ToArray());
        Assert.Equal("Cost Threshold for Parallelism", page.AdvancedEntries.Single(entry => entry.Id == "CostThresholdForParallelism").Label);
        Assert.Equal("English", page.AdvancedEntries.Single(entry => entry.Id == "DefaultLanguage")
            .Choices.Single(choice => choice.Value == "0").Label);

        page.AdvancedEntries.Single(entry => entry.Id == "CostThresholdForParallelism").Value = "50";
        await IdleAsync();
        Find<SplitButton>(dialog, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();
        Assert.NotNull(captured);
        Assert.Contains("EXEC sys.sp_configure N'cost threshold for parallelism', N'50';", captured, StringComparison.Ordinal);

        Find<RadioButton>(dialog, "ServerConfigurationRunning").IsChecked = true;
        await IdleAsync();
        Assert.All(page.AdvancedEntries, entry => Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor));
        Assert.Equal("2", page.AdvancedEntries.Single(entry => entry.Id == "MaxDegreeOfParallelism").Value);
        Assert.Equal("5", page.AdvancedEntries.Single(entry => entry.Id == "CostThresholdForParallelism").Value);

        Find<RadioButton>(dialog, "ServerConfigurationConfigured").IsChecked = true;
        await IdleAsync();
        Assert.Equal("50", page.AdvancedEntries.Single(entry => entry.Id == "CostThresholdForParallelism").Value);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG003_CapturesSecurityAndAdvancedPagesInLightAndDark(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_D08_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness(canAlter: true);
            var dialog = await harness.OpenDialogAsync();
            Directory.CreateDirectory(directory);
            foreach (var (index, name) in new[] { (3, "security"), (6, "advanced") })
            {
                await SelectPageAsync(dialog, index);
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"D-08-{name}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static async Task SelectPageAsync(Window dialog, int index)
    {
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = index;
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task DLG003_10_ProcessorsShowsAffinityAndWorkerThreadsAndNoTapeControls()
    {
        using var harness = new MainWindowHarness(canAlter: true);
        harness.Session.Configuration = ProcessorConfiguration();
        var dialog = await harness.OpenDialogAsync();
        await SelectPageAsync(dialog, 2);

        var grid = Find<StackPanel>(dialog, "ServerProcessorAffinityGrid");
        Assert.Contains(grid.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "Processor Affinity");
        Assert.Contains(grid.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "I/O Affinity");
        Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<TextBlock>(), label =>
            label.Text?.Contains("tape", StringComparison.OrdinalIgnoreCase) == true);

        var workerThreads = Find<NumericUpDown>(dialog, "ServerMaxWorkerThreads");
        Assert.Equal(512, workerThreads.Value);
        workerThreads.Value = 768;
        var auto = Find<CheckBox>(dialog, "ServerProcessorAutomatic");
        Assert.True(auto.IsChecked);
        auto.IsChecked = false;
        Find<CheckBox>(dialog, "ServerProcessorAffinity1").IsChecked = false;

        Find<RadioButton>(dialog, "ServerConfigurationRunning").IsChecked = true;
        Assert.Equal(256, workerThreads.Value);
        Assert.False(workerThreads.IsEnabled);
        Find<RadioButton>(dialog, "ServerConfigurationConfigured").IsChecked = true;
        Assert.Equal(768, workerThreads.Value);
        Assert.False(Find<CheckBox>(dialog, "ServerProcessorAffinity1").IsChecked);

        Find<Button>(dialog, "TaskOK").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await IdleAsync();
        var batch = Assert.Single(harness.Session.AppliedBatches);
        Assert.Contains("max worker threads", batch, StringComparison.Ordinal);
        Assert.Contains("SET PROCESS AFFINITY CPU = 0;", batch, StringComparison.Ordinal);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task D42_CaptureProcessorPageWhenRequested(bool dark)
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D42_DIR");
        if (string.IsNullOrWhiteSpace(output))
            return;
        Directory.CreateDirectory(output);
        using var harness = new MainWindowHarness(canAlter: true);
        harness.Session.Configuration = ProcessorConfiguration();
        var dialog = await harness.OpenDialogAsync();
        dialog.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        await SelectPageAsync(dialog, 2);
        dialog.UpdateLayout();
        var size = new PixelSize((int)dialog.Bounds.Width, (int)dialog.Bounds.Height);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(dialog);
        bitmap.Save(Path.Combine(output, $"D-42-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        dialog.Close();
    }

    private static ServerConfigurationSnapshot ProcessorConfiguration()
    {
        var sample = SampleConfiguration();
        return sample with
        {
            Options = [.. sample.Options, new(ServerConfigurationNames.MaxWorkerThreads, 512, 256, 128, 65535, true, true)],
            Processors = new([new(0, 0, true), new(1, 0, true)], IsManual: false, SupportsIoAffinity: false)
        };
    }

    private sealed class MainWindowHarness : IDisposable
    {
        public MainWindowHarness(bool canAlter, string login = "sa")
        {
            Session = new FakeServerPropertiesSession(SampleGeneral);
            Window = new MainWindow();
            Window.OpenServerPropertiesSession = (_, _) => Task.FromResult(
                new TaskDialogSession<IServerPropertiesSession>(
                    Session,
                    new TaskDialogConnection("srv01", login, "16.0.4135.4", "Developer Edition (64-bit)", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: canAlter));

            var connection = new FakeExplorerConnection(login);
            var (root, _) = Window.Explorer.ConnectServer(connection);
            ServerRoot = root;

            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode ServerRoot { get; }
        public FakeServerPropertiesSession Session { get; }

        public async Task SelectServerRootAsync()
        {
            Window.Explorer.SelectedNode = ServerRoot;
            await IdleAsync();
        }

        public async Task<Window> OpenDialogAsync()
        {
            await SelectServerRootAsync();
            Window.Commands["NodeProperties"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private static ServerConfigurationSnapshot SampleConfiguration(long maxServerMemory = 2147483647,
        ServerAuthenticationMode authenticationMode = ServerAuthenticationMode.Mixed) => new(
    [
        new("show advanced options", 0, 0, 0, 1, true, false),
        new("min server memory (MB)", 0, 16, 0, 2147483647, true, true),
        new("max server memory (MB)", maxServerMemory, 2147483647, 128, 2147483647, true, true),
        new("index create memory (KB)", 0, 0, 704, 2147483647, true, true),
        new("min memory per query (KB)", 1024, 1024, 512, 2147483647, true, true),
        new("user connections", 0, 0, 0, 32767, false, true),
        new("query governor cost limit", 0, 0, 0, 2147483647, true, true),
        new("user options", 0, 0, 0, 32767, true, false),
        new("remote access", 1, 1, 0, 1, false, false),
        new("remote query timeout (s)", 600, 600, 0, 2147483647, true, false),
        new("remote proc trans", 0, 0, 0, 1, true, false),
        new("fill factor (%)", 0, 0, 0, 100, false, true),
        new("media retention", 0, 0, 0, 365, false, true),
        new("backup compression default", 0, 0, 0, 1, true, false),
        new("backup checksum default", 0, 0, 0, 1, true, false),
        new("recovery interval (min)", 0, 0, 0, 32767, true, true),
        new("common criteria compliance enabled", 0, 0, 0, 1, false, true),
        new("c2 audit mode", 0, 0, 0, 1, false, true),
        new("cross db ownership chaining", 0, 0, 0, 1, true, false),
        new("contained database authentication", 0, 0, 0, 1, true, false),
        new("filestream access level", 0, 0, 0, 2, true, false),
        new("nested triggers", 1, 1, 0, 1, true, false),
        new("blocked process threshold (s)", 0, 0, 0, 86400, true, true),
        new("priority boost", 0, 0, 0, 1, false, true),
        new("cursor threshold", -1, -1, -1, 2147483647, true, true),
        new("default full-text language", 1033, 1033, 0, 2147483647, true, true),
        new("default language", 0, 0, 0, 9999, true, false),
        new("max text repl size (B)", 65536, 65536, -1, 2147483647, true, false),
        new("optimize for ad hoc workloads", 0, 0, 0, 1, true, true),
        new("scan for startup procs", 0, 0, 0, 1, false, true),
        new("two digit year cutoff", 2049, 2049, 1753, 9999, true, true),
        new("lightweight pooling", 0, 0, 0, 1, false, true),
        new("network packet size (B)", 4096, 4096, 512, 32767, true, true),
        new("remote login timeout (s)", 10, 10, 0, 2147483647, true, false),
        new("cost threshold for parallelism", 5, 5, 0, 32767, true, true),
        new("locks", 0, 0, 5000, 2147483647, false, true),
        new("max degree of parallelism", 0, 2, 0, 32767, true, true),
        new("query wait (s)", -1, -1, -1, 2147483647, true, true)
    ], new ServerDefaultLocations("/var/opt/mssql/data/", "/var/opt/mssql/data/", "/var/opt/mssql/data"),
        new ServerSecuritySettings(authenticationMode, ServerLoginAuditing.FailedOnly, null),
        new ServerAdvancedSettings("MSSQLSERVER", null, [new(0, "English"), new(1, "German"), new(2, "French")], []));

    private sealed class FakeServerPropertiesSession(ServerGeneralProperties general) : IServerPropertiesSession
    {
        public ServerConfigurationSnapshot Configuration { get; set; } = SampleConfiguration();

        public ObjectPermissionSnapshot Permissions { get; set; } = ObjectPermissionSnapshot.Empty;
        public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) => Task.FromResult(Permissions);

        public List<string> AppliedBatches { get; } = [];

        public Action<string>? OnApply { get; set; }

        public Task<ServerGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(general);

        public Task<ServerConfigurationSnapshot> LoadConfigurationAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Configuration);

        public Task ApplyAsync(string batch, CancellationToken cancellationToken = default)
        {
            AppliedBatches.Add(batch);
            OnApply?.Invoke(batch);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ServerFileSystemEntry>?>([]);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection(string login) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", login);

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135.4", login);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
