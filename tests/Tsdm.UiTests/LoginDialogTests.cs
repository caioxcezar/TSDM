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

public class LoginDialogTests
{
    private static readonly LoginDialogCatalog Catalog = new(
        Databases: ["master", "model", "msdb", "Offline", "Sales", "tempdb"],
        Languages: ["Deutsch", "us_english"],
        ServerRoles: ["bulkadmin", "dbcreator", "diskadmin", "processadmin", "public", "securityadmin", "serveradmin", "setupadmin", "sysadmin"],
        InaccessibleDatabases: ["Offline"]);

    private static readonly LoginSnapshot ExistingLogin = new(
        Name: "appuser",
        Authentication: LoginAuthentication.SqlServer,
        IsPolicyChecked: true,
        IsExpirationChecked: false,
        IsMustChange: false,
        DefaultDatabase: "master",
        DefaultLanguage: "us_english",
        ServerRoles: ["dbcreator"],
        Mappings: [new LoginUserMapping("Sales", "appuser", "dbo", ["db_datareader"])],
        IsConnectDenied: false,
        IsDisabled: true,
        IsLockedOut: false);

    private static readonly LoginSnapshot SaLogin = new(
        Name: "sa",
        Authentication: LoginAuthentication.SqlServer,
        IsPolicyChecked: false,
        IsExpirationChecked: false,
        IsMustChange: false,
        DefaultDatabase: "master",
        DefaultLanguage: "us_english",
        ServerRoles: ["sysadmin"],
        Mappings: [],
        IsConnectDenied: false,
        IsDisabled: false,
        IsLockedOut: false);

    private static readonly LoginSnapshot EnabledLogin = new(
        Name: "enableduser",
        Authentication: LoginAuthentication.SqlServer,
        IsPolicyChecked: true,
        IsExpirationChecked: false,
        IsMustChange: false,
        DefaultDatabase: "master",
        DefaultLanguage: "us_english",
        ServerRoles: [],
        Mappings: [],
        IsConnectDenied: false,
        IsDisabled: false,
        IsLockedOut: false);

    [AvaloniaFact]
    public async Task DLG007_1_LoginsNewLoginOpensLoginNewWithFivePages()
    {
        using var harness = new MainWindowHarness();
        await harness.SelectLoginsFolderAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        var item = explorerView.BuildNodeContextMenuItems(harness.LoginsFolder).OfType<MenuItem>()
            .First(menuItem => menuItem.Name == "ObjectExplorerNewLogin");
        Assert.True(item.Command!.CanExecute(null));
        item.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("Login - New", dialog.Title);
        var titles = Find<ListBox>(dialog, "TaskPages").Items.Cast<TaskDialogPage<ILoginSession>>().Select(page => page.Title);
        Assert.Equal(["General", "Server Roles", "User Mapping", "Securables", "Status"], titles);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_2_SqlAuthenticationEnablesPasswordFieldsAndChecksThreePolicyBoxes()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Assert.True(Find<RadioButton>(dialog, "LoginSqlAuthentication").IsChecked);
        Assert.False(Find<RadioButton>(dialog, "LoginWindowsAuthentication").IsChecked);
        Assert.True(Find<TextBox>(dialog, "LoginPassword").IsEnabled);
        Assert.True(Find<TextBox>(dialog, "LoginConfirmPassword").IsEnabled);
        foreach (var name in new[] { "LoginEnforcePolicy", "LoginEnforceExpiration", "LoginMustChange" })
        {
            var check = Find<CheckBox>(dialog, name);
            Assert.True(check.IsEnabled, name);
            Assert.True(check.IsChecked, name);
        }

        Assert.Equal("master", Find<ComboBox>(dialog, "LoginDefaultDatabase").SelectedItem);
        Assert.Equal("<default>", Find<ComboBox>(dialog, "LoginDefaultLanguage").SelectedItem);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_3_UncheckingEnforcePolicyDisablesAndUnchecksDependentBoxes()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Find<CheckBox>(dialog, "LoginEnforcePolicy").IsChecked = false;
        await IdleAsync();

        var expiration = Find<CheckBox>(dialog, "LoginEnforceExpiration");
        var mustChange = Find<CheckBox>(dialog, "LoginMustChange");
        Assert.False(expiration.IsChecked);
        Assert.False(expiration.IsEnabled);
        Assert.False(mustChange.IsChecked);
        Assert.False(mustChange.IsEnabled);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_4_MismatchedPasswordsBlockOkWithMessage()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Find<TextBox>(dialog, "LoginName").Text = "appuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Secret#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Secret#2";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("The password and confirmation password do not match.", validation.Text);
        Assert.Empty(harness.Session.Executed);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_5_OkCreatesLoginAndSelectsItUnderSecurityLogins()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Find<TextBox>(dialog, "LoginName").Text = "newuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Secret#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Secret#1";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        var statement = Assert.Single(harness.Session.Executed);
        Assert.StartsWith("CREATE LOGIN [newuser] WITH PASSWORD = N'Secret#1' MUST_CHANGE", statement, StringComparison.Ordinal);

        var selected = harness.Window.Explorer.SelectedNode;
        Assert.NotNull(selected);
        Assert.Equal("newuser", selected!.ObjectName);
        Assert.Same(harness.LoginsFolder, selected.Parent);
        Assert.True(harness.LoginsFolder.IsExpanded);
    }

    [AvaloniaFact]
    public async Task DLG007_9_ScriptForNewLoginOpensCreateLoginInQueryWindow()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Find<TextBox>(dialog, "LoginName").Text = "newuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Secret#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Secret#1";
        await IdleAsync();

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.Executed);
        var sql = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor.Text;
        Assert.StartsWith("-- Warning: this script contains the password in clear text.", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE LOGIN [newuser] WITH PASSWORD = N'Secret#1'", sql, StringComparison.Ordinal);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_10_ExistingLoginShowsRolesMappingsStatusAndScriptsSingleDefaultDatabaseAlter()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenPropertiesAsync("appuser");

        Assert.Equal("Login Properties - appuser", dialog.Title);
        var name = Find<TextBox>(dialog, "LoginName");
        Assert.Equal("appuser", name.Text);
        Assert.True(name.IsReadOnly);
        Assert.False(Find<RadioButton>(dialog, "LoginSqlAuthentication").IsEnabled);
        Assert.Equal(LoginModel.PasswordMask, Find<TextBox>(dialog, "LoginPassword").Text);

        var pages = Find<ListBox>(dialog, "TaskPages");
        pages.SelectedIndex = 1;
        await IdleAsync();
        var roles = dialog.GetVisualDescendants().OfType<CheckBox>().Where(check => check.Name == "LoginServerRole").ToArray();
        Assert.True(roles.Single(check => (string?)check.Content == "dbcreator").IsChecked);
        Assert.True(roles.Single(check => (string?)check.Content == "public").IsChecked);
        Assert.False(roles.Single(check => (string?)check.Content == "sysadmin").IsChecked);

        pages.SelectedIndex = 2;
        await IdleAsync();
        Assert.Contains(dialog.GetVisualDescendants().OfType<TextBox>(), text => text.Name == "LoginMappedUser" && text.Text == "appuser");
        Assert.Equal("Database role membership for: Sales", Find<TextBlock>(dialog, "LoginDatabaseRolesCaption").Text);

        pages.SelectedIndex = 4;
        await IdleAsync();
        Assert.True(Find<RadioButton>(dialog, "LoginStatusDisabled").IsChecked);
        Assert.True(Find<RadioButton>(dialog, "LoginStatusGrant").IsChecked);

        pages.SelectedIndex = 0;
        await IdleAsync();
        Find<ComboBox>(dialog, "LoginDefaultDatabase").SelectedItem = "Sales";
        await IdleAsync();
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();

        var sql = harness.Window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor.Text;
        Assert.Equal("ALTER LOGIN [appuser] WITH DEFAULT_DATABASE = [Sales];", sql.Trim());
        Assert.Empty(harness.Session.Executed);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_6_CheckingDbcreatorAddsRoleAndPublicAndSaSysadminCannotBeUnchecked()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Find<TextBox>(dialog, "LoginName").Text = "roleuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Secret#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Secret#1";
        await IdleAsync();

        var pages = Find<ListBox>(dialog, "TaskPages");
        pages.SelectedIndex = 1;
        await IdleAsync();

        var roles = dialog.GetVisualDescendants().OfType<CheckBox>().Where(check => check.Name == "LoginServerRole").ToArray();
        var publicCheck = roles.Single(check => (string?)check.Content == "public");
        Assert.True(publicCheck.IsChecked);
        Assert.False(publicCheck.IsEnabled);

        var dbcreatorCheck = roles.Single(check => (string?)check.Content == "dbcreator");
        Assert.True(dbcreatorCheck.IsEnabled);
        Assert.False(dbcreatorCheck.IsChecked);
        dbcreatorCheck.IsChecked = true;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.Contains("ALTER SERVER ROLE [dbcreator] ADD MEMBER [roleuser];", harness.Session.Executed);

        var saDialog = await harness.OpenPropertiesAsync("sa");
        Find<ListBox>(saDialog, "TaskPages").SelectedIndex = 1;
        await IdleAsync();
        var saRoles = saDialog.GetVisualDescendants().OfType<CheckBox>().Where(check => check.Name == "LoginServerRole").ToArray();
        var sysadminCheck = saRoles.Single(check => (string?)check.Content == "sysadmin");
        Assert.True(sysadminCheck.IsChecked);
        Assert.False(sysadminCheck.IsEnabled);
        saDialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_8_StatusDisabledDisablesLoginAndShowsDisabledBadgeAfterRefresh()
    {
        using var harness = new MainWindowHarness();
        await harness.SelectLoginsFolderAsync();
        var before = harness.LoginsFolder.Children.Single(child => child.ObjectName == "enableduser");
        Assert.Equal(ObjectExplorerNodeKind.Login, before.Kind);

        var dialog = await harness.OpenPropertiesAsync("enableduser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 4;
        await IdleAsync();

        var grant = Find<RadioButton>(dialog, "LoginStatusGrant");
        var deny = Find<RadioButton>(dialog, "LoginStatusDeny");
        var enabled = Find<RadioButton>(dialog, "LoginStatusEnabled");
        var disabled = Find<RadioButton>(dialog, "LoginStatusDisabled");
        var lockedOut = Find<CheckBox>(dialog, "LoginLockedOut");

        Assert.True(grant.IsEnabled && grant.IsChecked == true);
        Assert.True(deny.IsEnabled && deny.IsChecked == false);
        Assert.True(enabled.IsEnabled && enabled.IsChecked == true);
        Assert.True(disabled.IsEnabled && disabled.IsChecked == false);
        Assert.False(lockedOut.IsEnabled);

        deny.IsChecked = true;
        disabled.IsChecked = true;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.Equal(
        [
            "DENY CONNECT SQL TO [enableduser] AS [sa];",
            "ALTER LOGIN [enableduser] DISABLE;"
        ], harness.Session.Executed);

        var selected = harness.Window.Explorer.SelectedNode;
        Assert.NotNull(selected);
        Assert.Equal("enableduser", selected!.ObjectName);
        Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, selected.Kind);
        Assert.Equal("login.disabled", ObjectExplorerIcons.KeyFor(selected.Kind));
    }

    [AvaloniaFact]
    public async Task DLG007_7_UserMappingCreatesChosenUserSchemaAndRole()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();
        Find<TextBox>(dialog, "LoginName").Text = "newuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Password#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Password#1";
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
        await IdleAsync();

        var rows = Find<ListBox>(dialog, "LoginUserMappingGrid");
        var guest = Find<CheckBox>(dialog, "LoginDatabaseGuest");
        Assert.True(guest.IsChecked);
        Assert.False(guest.IsEnabled);
        Assert.False(MappingRow(rows, "Offline").IsEnabled);

        var sales = MappingRow(rows, "Sales");
        rows.SelectedItem = sales;
        await IdleAsync();
        Assert.Equal("Guest account enabled for: Sales", guest.Content);
        Assert.False(guest.IsChecked);
        Find<CheckBox>(sales, "LoginMapDatabase").IsChecked = true;
        var user = Find<TextBox>(sales, "LoginMappedUser");
        var schema = Find<TextBox>(sales, "LoginMappedSchema");
        Assert.Equal("newuser", user.Text);
        Assert.Equal("dbo", schema.Text);
        user.Text = "salesuser";

        Click(Find<Button>(sales, "LoginBrowseSchema"));
        await IdleAsync();
        var picker = Assert.Single(dialog.OwnedWindows);
        Find<ListBox>(picker, "LoginSchemaChoices").SelectedItem = "reporting";
        Click(Find<Button>(picker, "LoginSelectSchema"));
        await IdleAsync();
        Assert.Equal("reporting", schema.Text);

        var roles = Find<StackPanel>(dialog, "LoginDatabaseRolesList").Children.OfType<CheckBox>();
        var publicRole = roles.Single(check => Equals(check.Content, "public"));
        Assert.True(publicRole.IsChecked);
        Assert.False(publicRole.IsEnabled);
        roles.Single(check => Equals(check.Content, "SalesReporting")).IsChecked = true;

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        var commands = harness.Session.Executed;
        Assert.Equal(3, commands.Count);
        Assert.Equal(
        [
            "CREATE LOGIN [newuser] WITH PASSWORD = N'Password#1' MUST_CHANGE, DEFAULT_DATABASE = [master], CHECK_EXPIRATION = ON, CHECK_POLICY = ON;",
            "EXEC [Sales].sys.sp_executesql N'CREATE USER [salesuser] FOR LOGIN [newuser] WITH DEFAULT_SCHEMA = [reporting];';"
        ], commands.Take(2));
        Assert.StartsWith("EXEC [Sales].sys.sp_executesql N'IF NOT EXISTS", commands[2], StringComparison.Ordinal);
        Assert.Contains("u.name = N''salesuser''", commands[2], StringComparison.Ordinal);
        Assert.Contains("p.name = N''newuser''", commands[2], StringComparison.Ordinal);
        Assert.EndsWith("ALTER ROLE [SalesReporting] ADD MEMBER [salesuser];';", commands[2], StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task DLG007_7_SchemaBrowseEnablesAfterDatabaseMetadataLoads()
    {
        using var harness = new MainWindowHarness();
        var metadata = new TaskCompletionSource<LoginDatabaseMetadata>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.LoadMetadata = (database, token) => database == "Sales" ? metadata.Task.WaitAsync(token) : null;
        var dialog = await harness.OpenNewAsync();
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
        await IdleAsync();

        var rows = Find<ListBox>(dialog, "LoginUserMappingGrid");
        var sales = MappingRow(rows, "Sales");
        Find<CheckBox>(sales, "LoginMapDatabase").IsChecked = true;
        var browse = Find<Button>(sales, "LoginBrowseSchema");
        Assert.Same(sales, rows.SelectedItem);
        Assert.False(browse.IsEffectivelyEnabled);

        metadata.SetResult(new LoginDatabaseMetadata([], ["dbo", "reporting"], false));
        await IdleAsync();
        Assert.True(browse.IsEffectivelyEnabled);
        Click(browse);
        await IdleAsync();
        var picker = Assert.Single(dialog.OwnedWindows);
        var choices = Find<ListBox>(picker, "LoginSchemaChoices");
        choices.SelectedItem = "reporting";
        Click(Find<Button>(picker, "LoginSelectSchema"));
        await IdleAsync();
        Assert.Equal("reporting", Find<TextBox>(sales, "LoginMappedSchema").Text);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_7_PartiallySavedLoginAppearsInExplorerWhenClosing(bool discardViaCancel)
    {
        using var harness = new MainWindowHarness();
        harness.Session.ApplyFailure = statement => statement.Contains("CREATE USER", StringComparison.Ordinal)
            ? new InvalidOperationException("The database user already exists.")
            : null;
        var dialog = await harness.OpenNewAsync();
        Find<TextBox>(dialog, "LoginName").Text = "newuser";
        Find<TextBox>(dialog, "LoginPassword").Text = "Password#1";
        Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Password#1";
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
        await IdleAsync();

        var sales = MappingRow(Find<ListBox>(dialog, "LoginUserMappingGrid"), "Sales");
        var map = Find<CheckBox>(sales, "LoginMapDatabase");
        map.IsChecked = true;
        await IdleAsync();
        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();

        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.True(map.IsChecked);

        if (discardViaCancel)
            Click(Find<Button>(dialog, "TaskCancel"));
        else
        {
            map.IsChecked = false;
            Click(ok);
        }
        await IdleAsync();

        Assert.False(dialog.IsVisible);
        Assert.StartsWith("CREATE LOGIN [newuser]", Assert.Single(harness.Session.Executed), StringComparison.Ordinal);
        Assert.Contains(harness.LoginsFolder.Children, child => child.ObjectName == "newuser");
    }

    [AvaloniaFact]
    public async Task DLG007_7_UnmappingRequiresConfirmationAndListsTheUser()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
        await IdleAsync();

        var rows = Find<ListBox>(dialog, "LoginUserMappingGrid");
        Find<CheckBox>(MappingRow(rows, "Sales"), "LoginMapDatabase").IsChecked = false;
        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();

        var prompt = Assert.Single(dialog.OwnedWindows);
        Assert.Contains("appuser (Sales)", prompt.GetVisualDescendants().OfType<ListBox>().Single().Items.Cast<string>());
        Click(prompt.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "No")));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.Executed);

        Click(ok);
        await IdleAsync();
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "LoginConfirmDropUsers"));
        await IdleAsync();
        Assert.False(dialog.IsVisible);
        var executed = Assert.Single(harness.Session.Executed);
        Assert.StartsWith("EXEC [Sales].sys.sp_executesql ", executed, StringComparison.Ordinal);
        Assert.Contains("DROP USER [appuser];", executed, StringComparison.Ordinal);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D18_CaptureScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_D18_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness();
            var dialog = await harness.OpenPropertiesAsync("appuser");
            try
            {
                Find<ListBox>(dialog, "TaskPages").SelectedIndex = 2;
                await IdleAsync();
                Directory.CreateDirectory(directory);
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"D-18-user-mapping-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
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

    private static ListBoxItem MappingRow(ListBox rows, string database) =>
        rows.Items.OfType<ListBoxItem>().Single(item => Equals(item.Tag, database));

    [AvaloniaFact]
    public async Task DLG007_11_NoWindowsPrincipalPickerIsShown()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenNewAsync();

        Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<Button>(), button =>
            button.Content is string text && text.StartsWith("Search", StringComparison.Ordinal));

        var hint = Find<TextBlock>(dialog, "LoginWindowsHint");
        Assert.False(hint.IsVisible);
        Find<RadioButton>(dialog, "LoginWindowsAuthentication").IsChecked = true;
        await IdleAsync();
        Assert.True(hint.IsVisible);
        Assert.Equal(@"Enter the domain account as DOMAIN\name.", hint.Text);
        Assert.False(Find<TextBox>(dialog, "LoginPassword").IsEnabled);
        Assert.False(Find<CheckBox>(dialog, "LoginEnforcePolicy").IsEnabled);
        Assert.True(Find<CheckBox>(dialog, "LoginEnforcePolicy").IsChecked);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_CaptureScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness();
            var dialog = await harness.OpenNewAsync();
            try
            {
                Find<TextBox>(dialog, "LoginName").Text = "appuser";
                Find<TextBox>(dialog, "LoginPassword").Text = "Secret#1";
                Find<TextBox>(dialog, "LoginConfirmPassword").Text = "Secret#1";
                Find<CheckBox>(dialog, "LoginEnforceExpiration").IsChecked = false;
                await IdleAsync();

                var directory = Environment.GetEnvironmentVariable("TSDM_D16_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"D-16-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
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

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D17_CaptureScreenshots(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness();
            var dialog = await harness.OpenPropertiesAsync("appuser");
            try
            {
                var directory = Environment.GetEnvironmentVariable("TSDM_D17_CAPTURE_DIR");
                var pages = Find<ListBox>(dialog, "TaskPages");

                pages.SelectedIndex = 1;
                await IdleAsync();
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var rolesBitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    rolesBitmap.Render(dialog);
                    rolesBitmap.Save(Path.Combine(directory, $"D-17-roles-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
                }

                pages.SelectedIndex = 4;
                await IdleAsync();
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    dialog.UpdateLayout();
                    using var statusBitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    statusBitmap.Render(dialog);
                    statusBitmap.Save(Path.Combine(directory, $"D-17-status-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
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
    public async Task DLG007_D39_PicksSpecificEndpointAndScriptsOnlyItsPendingPermission()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        Click(Find<Button>(dialog, "LoginSecurablesSearch"));
        await IdleAsync();
        var addObjects = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("Add Objects", addObjects.Title);
        Click(Find<Button>(addObjects, "LoginSecurablePickerOk"));
        await IdleAsync();

        var select = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("Select Objects", select.Title);
        Find<TextBox>(select, "LoginSecurableObjectNames").Text = "TSQL Default TCP";
        Click(Find<Button>(select, "LoginSecurableCheckNames"));
        Click(Find<Button>(select, "LoginSecurablePickerOk"));
        await IdleAsync();

        var selected = Assert.IsType<ListBoxItem>(Find<ListBox>(dialog, "LoginSecurableObjects").SelectedItem);
        Assert.Equal(new LoginSecurable(LoginSecurableKind.Endpoint, "TSQL Default TCP"), selected.Tag);
        var row = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "CONNECT");
        var withGrant = Find<CheckBox>(row, "LoginSecurableWithGrant");
        Assert.False(withGrant.IsEnabled);
        var grant = Find<CheckBox>(row, "LoginSecurableGrant");
        grant.IsChecked = true;
        Click(grant);
        Assert.False(Find<CheckBox>(row, "LoginSecurableDeny").IsChecked);

        Find<TabControl>(dialog, "LoginPermissionTabs").SelectedIndex = 1;
        await IdleAsync();
        Assert.Equal("VIEW DEFINITION", Assert.Single(Find<ListBox>(dialog, "LoginEffectivePermissions").Items));
        Assert.Empty(harness.Session.Executed);
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        Assert.Empty(harness.Session.Executed);
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal("GRANT CONNECT ON ENDPOINT::[TSQL Default TCP] TO [appuser];", query.Editor.Text.Trim());

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Equal("GRANT CONNECT ON ENDPOINT::[TSQL Default TCP] TO [appuser];", Assert.Single(harness.Session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D39_PartialApplyRefreshesEffectiveAndKeepsFailedGrantPending(bool leaveEffectiveOpen)
    {
        const string appliedGrant = "GRANT VIEW SERVER STATE TO [appuser];";
        const string failedGrant = "GRANT VIEW ANY DEFINITION TO [appuser];";
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetEffectivePermissions = _ => session.Executed.Contains(appliedGrant)
            ? ["CONNECT SQL", "VIEW SERVER STATE"] : ["CONNECT SQL"];
        session.ApplyFailure = statement => statement == failedGrant
            ? new InvalidOperationException("The permission could not be granted.") : null;
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        var tabs = Find<TabControl>(dialog, "LoginPermissionTabs");
        tabs.SelectedIndex = 1;
        await IdleAsync();
        var effective = Find<ListBox>(dialog, "LoginEffectivePermissions");
        Assert.Equal("CONNECT SQL", Assert.Single(effective.Items));

        tabs.SelectedIndex = 0;
        await IdleAsync();
        var rows = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>();
        foreach (var permission in new[] { "VIEW SERVER STATE", "VIEW ANY DEFINITION" })
        {
            var row = rows.Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == permission);
            var grant = Find<CheckBox>(row, "LoginSecurableGrant");
            grant.IsChecked = true;
            Click(grant);
        }

        if (leaveEffectiveOpen)
        {
            tabs.SelectedIndex = 1;
            await IdleAsync();
            Assert.Equal("CONNECT SQL", Assert.Single(effective.Items));
        }

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Equal(appliedGrant, Assert.Single(session.Executed));

        tabs.SelectedIndex = 1;
        await IdleAsync();
        Assert.Equal(["CONNECT SQL", "VIEW SERVER STATE"], effective.Items.Cast<string>());
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal(failedGrant, query.Editor.Text.Trim());
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D39_PartialApplyRefreshesGrantorsAndKeepsFailedGrantPending(bool leaveSecurablesOpen)
    {
        const string revoked = "REVOKE VIEW ANY DATABASE FROM [appuser] CASCADE AS [sa];";
        const string granted = "GRANT VIEW SERVER STATE TO [appuser];";
        const string failed = "GRANT VIEW ANY DEFINITION TO [appuser];";
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetServerPermissions = () =>
        [
            new("CONNECT SQL", "sa", LoginPermissionState.Grant),
            session.Executed.Contains(revoked) ? new("VIEW ANY DATABASE") :
                new("VIEW ANY DATABASE", "sa", LoginPermissionState.GrantWithOption),
            session.Executed.Contains(granted) ? new("VIEW SERVER STATE", "operator", LoginPermissionState.Grant) :
                new("VIEW SERVER STATE"),
            new("VIEW ANY DEFINITION")
        ];
        session.ApplyFailure = statement => statement == failed
            ? new InvalidOperationException("The permission could not be granted.") : null;
        var dialog = await harness.OpenPropertiesAsync("appuser");
        var pages = Find<ListBox>(dialog, "TaskPages");
        pages.SelectedIndex = 3;
        await IdleAsync();

        ListBoxItem Row(string permission) =>
            Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
                .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == permission);

        string? Grantor(string permission) =>
            Assert.IsType<TextBlock>(Assert.IsType<Grid>(Row(permission).Content).Children[1]).Text;

        Assert.Equal("sa", Grantor("VIEW ANY DATABASE"));
        Assert.True(string.IsNullOrEmpty(Grantor("VIEW SERVER STATE")));
        foreach (var (permission, value) in new[]
        {
            ("VIEW ANY DATABASE", false), ("VIEW SERVER STATE", true), ("VIEW ANY DEFINITION", true)
        })
        {
            var grant = Find<CheckBox>(Row(permission), "LoginSecurableGrant");
            grant.IsChecked = value;
            Click(grant);
        }

        if (!leaveSecurablesOpen)
        {
            pages.SelectedIndex = 4;
            await IdleAsync();
        }

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "LoginConfirmPermissionCascade"));
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Equal([revoked, granted], session.Executed);
        pages.SelectedIndex = 3;
        await IdleAsync();
        Assert.True(string.IsNullOrEmpty(Grantor("VIEW ANY DATABASE")));
        Assert.Equal("operator", Grantor("VIEW SERVER STATE"));
        Assert.True(Find<CheckBox>(Row("VIEW ANY DEFINITION"), "LoginSecurableGrant").IsChecked);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal(failed, query.Editor.Text.Trim());
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task DLG007_D39_BrowseAndTypesAddVisibleObjectsWithoutDuplicates()
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();
        var securables = Find<ListBox>(dialog, "LoginSecurableObjects");
        Assert.Single(securables.Items);

        Click(Find<Button>(dialog, "LoginSecurablesSearch"));
        await IdleAsync();
        var add = Assert.Single(dialog.OwnedWindows);
        Find<RadioButton>(add, "LoginSecurableTypes").IsChecked = true;
        Click(Find<Button>(add, "LoginSecurablePickerOk"));
        await IdleAsync();

        var types = Assert.Single(dialog.OwnedWindows);
        Assert.Equal("Select Object Types", types.Title);
        types.GetVisualDescendants().OfType<CheckBox>()
            .Single(choice => (LoginSecurableKind)choice.Tag! == LoginSecurableKind.Endpoint).IsChecked = true;
        Click(Find<Button>(types, "LoginSecurablePickerOk"));
        await IdleAsync();
        Assert.Equal(2, securables.ItemCount);

        Click(Find<Button>(dialog, "LoginSecurablesSearch"));
        await IdleAsync();
        add = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(add, "LoginSecurablePickerOk"));
        await IdleAsync();
        var select = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(select, "LoginSecurableBrowse"));
        await IdleAsync();

        var browse = Assert.Single(select.OwnedWindows);
        var role = Find<ListBox>(browse, "LoginSecurableBrowseList").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginSecurable)item.Tag!).Kind == LoginSecurableKind.ServerRole);
        Assert.Single(role.GetVisualDescendants().OfType<CheckBox>()).IsChecked = true;
        Click(Find<Button>(browse, "LoginSecurablePickerOk"));
        await IdleAsync();
        Click(Find<Button>(select, "LoginSecurablePickerOk"));
        await IdleAsync();
        Assert.Equal(3, securables.ItemCount);

        Click(Find<Button>(dialog, "LoginSecurablesSearch"));
        await IdleAsync();
        add = Assert.Single(dialog.OwnedWindows);
        Find<RadioButton>(add, "LoginSecurableServer").IsChecked = true;
        Click(Find<Button>(add, "LoginSecurablePickerOk"));
        await IdleAsync();
        Assert.Equal(3, securables.ItemCount);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D39_SecurablesShowsGrantorAndExistingGrantOption(bool dark)
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new MainWindowHarness();
            var dialog = await harness.OpenPropertiesAsync("appuser");
            try
            {
                Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
                await IdleAsync();
                var row = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
                    .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");
                Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "sa");
                Assert.True(Find<CheckBox>(row, "LoginSecurableGrant").IsChecked);
                var withGrant = Find<CheckBox>(row, "LoginSecurableWithGrant");
                Assert.True(withGrant.IsChecked);
                Assert.False(withGrant.IsEnabled);

                var directory = Environment.GetEnvironmentVariable("TSDM_D39_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"D-39-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
                }

                var grant = Find<CheckBox>(row, "LoginSecurableGrant");
                grant.IsChecked = false;
                Click(grant);
                Assert.False(grant.IsChecked);
                Assert.True(withGrant.IsChecked);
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
    public async Task DLG007_D39_EffectiveReadErrorKeepsExplicitEditPending()
    {
        const string engineError = "Cannot execute in the selected login's context.";
        using var harness = new MainWindowHarness();
        harness.Session.GetEffectivePermissions = _ => throw new InvalidOperationException(engineError);
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();
        var row = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW SERVER STATE");
        var grant = Find<CheckBox>(row, "LoginSecurableGrant");
        grant.IsChecked = true;
        Click(grant);

        var tabs = Find<TabControl>(dialog, "LoginPermissionTabs");
        tabs.SelectedIndex = 1;
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(), text =>
            text.Text?.Contains(engineError, StringComparison.Ordinal) == true);
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);

        tabs.SelectedIndex = 0;
        await IdleAsync();
        Assert.True(grant.IsVisible);
        Assert.True(grant.IsChecked);
        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Equal("GRANT VIEW SERVER STATE TO [appuser];", query.Editor.Text.Trim());
        Assert.Empty(harness.Session.Executed);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData("LoginSecurableDeny", true, "DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [sa];")]
    [InlineData("LoginSecurableGrant", false, "REVOKE VIEW ANY DATABASE FROM [appuser] CASCADE AS [sa];")]
    public async Task DLG007_D39_ChangingGrantWithOptionWarnsInScriptAndRequiresConfirmation(
        string checkboxName, bool isChecked, string statement)
    {
        using var harness = new MainWindowHarness();
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();
        var row = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");
        var checkbox = Find<CheckBox>(row, checkboxName);
        checkbox.IsChecked = isChecked;
        Click(checkbox);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Contains("-- Denying or revoking a permission held with grant option", query.Editor.Text, StringComparison.Ordinal);
        Assert.EndsWith(statement, query.Editor.Text.Trim(), StringComparison.Ordinal);
        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var confirmation = Assert.Single(dialog.OwnedWindows);
        Assert.Empty(harness.Session.Executed);
        confirmation.Close();
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.Executed);

        Click(ok);
        await IdleAsync();
        confirmation = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(confirmation, "LoginConfirmPermissionCascade"));
        await IdleAsync();
        Assert.Equal(statement, Assert.Single(harness.Session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DLG007_D39_StatusDenyWithGrantOptionWarnsInScriptAndRequiresConfirmationWithoutOpeningSecurables(bool scriptFirst)
    {
        const string statement = "DENY CONNECT SQL TO [appuser] CASCADE AS [sa];";
        using var harness = new MainWindowHarness();
        harness.Session.GetServerPermissions = () =>
        [
            new("CONNECT SQL", "sa", LoginPermissionState.GrantWithOption),
            new("VIEW SERVER STATE")
        ];
        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 4;
        await IdleAsync();

        Find<RadioButton>(dialog, "LoginStatusDeny").IsChecked = true;
        await IdleAsync();

        if (scriptFirst)
        {
            Click(Find<SplitButton>(dialog, "TaskScript"));
            await IdleAsync();
            var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
            Assert.Contains("-- Denying or revoking a permission held with grant option", query.Editor.Text, StringComparison.Ordinal);
            Assert.EndsWith(statement, query.Editor.Text.Trim(), StringComparison.Ordinal);
            Assert.Empty(harness.Session.Executed);
        }

        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var confirmation = Assert.Single(dialog.OwnedWindows);
        Assert.Empty(harness.Session.Executed);
        confirmation.Close();
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(harness.Session.Executed);

        Click(ok);
        await IdleAsync();
        confirmation = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(confirmation, "LoginConfirmPermissionCascade"));
        await IdleAsync();
        Assert.Equal(statement, Assert.Single(harness.Session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG007_D39_FailedApplyRebasesPendingRevokeOnRefreshedGrantOption()
    {
        const string staleRevoke = "REVOKE VIEW ANY DATABASE FROM [appuser] AS [sa];";
        const string cascadeRevoke = "REVOKE VIEW ANY DATABASE FROM [appuser] CASCADE AS [sa];";
        var upgraded = false;
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetServerPermissions = () =>
        [
            new("CONNECT SQL", "sa", LoginPermissionState.Grant),
            new("VIEW ANY DATABASE", "sa", upgraded ? LoginPermissionState.GrantWithOption : LoginPermissionState.Grant)
        ];
        session.ApplyFailure = statement => statement == staleRevoke
            ? new InvalidOperationException("Use the CASCADE option to revoke a permission granted with GRANT OPTION.")
            : null;

        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        ListBoxItem Row() => Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");

        var grant = Find<CheckBox>(Row(), "LoginSecurableGrant");
        var withGrant = Find<CheckBox>(Row(), "LoginSecurableWithGrant");
        Assert.True(grant.IsChecked);
        Assert.False(withGrant.IsChecked);

        grant.IsChecked = false;
        Click(grant);
        upgraded = true;

        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(session.Executed);

        var refreshedRow = Row();
        Assert.False(Find<CheckBox>(refreshedRow, "LoginSecurableGrant").IsChecked);
        Assert.True(Find<CheckBox>(refreshedRow, "LoginSecurableWithGrant").IsChecked);
        Assert.False(Find<CheckBox>(refreshedRow, "LoginSecurableDeny").IsChecked);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Contains("-- Denying or revoking a permission held with grant option", query.Editor.Text, StringComparison.Ordinal);
        Assert.EndsWith(cascadeRevoke, query.Editor.Text.Trim(), StringComparison.Ordinal);
        Assert.Empty(session.Executed);

        Click(ok);
        await IdleAsync();
        var confirmation = Assert.Single(dialog.OwnedWindows);
        Assert.Empty(session.Executed);
        confirmation.Close();
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(session.Executed);

        Click(ok);
        await IdleAsync();
        confirmation = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(confirmation, "LoginConfirmPermissionCascade"));
        await IdleAsync();
        Assert.Equal(cascadeRevoke, Assert.Single(session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG007_D39_FailedApplyReconcilesBlankRowDenyWithRefreshedGrantOption()
    {
        const string plainDeny = "DENY VIEW ANY DATABASE TO [appuser];";
        const string cascadeDeny = "DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [sa];";
        var grantedWithOption = false;
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetServerPermissions = () =>
        [
            new("CONNECT SQL", "sa", LoginPermissionState.Grant),
            grantedWithOption
                ? new("VIEW ANY DATABASE", "sa", LoginPermissionState.GrantWithOption)
                : new("VIEW ANY DATABASE")
        ];
        session.ApplyFailure = statement => statement == plainDeny
            ? new InvalidOperationException("To revoke or deny grantable privileges, specify the CASCADE option.")
            : null;

        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        ListBoxItem Row() => Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");

        var deny = Find<CheckBox>(Row(), "LoginSecurableDeny");
        deny.IsChecked = true;
        Click(deny);
        grantedWithOption = true;

        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(session.Executed);

        var refreshedRow = Row();
        Assert.Contains(refreshedRow.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "sa");
        Assert.False(Find<CheckBox>(refreshedRow, "LoginSecurableGrant").IsChecked);
        Assert.True(Find<CheckBox>(refreshedRow, "LoginSecurableWithGrant").IsChecked);
        Assert.True(Find<CheckBox>(refreshedRow, "LoginSecurableDeny").IsChecked);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var query = Assert.Single(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Contains("-- Denying or revoking a permission held with grant option", query.Editor.Text, StringComparison.Ordinal);
        Assert.EndsWith(cascadeDeny, query.Editor.Text.Trim(), StringComparison.Ordinal);
        Assert.Empty(session.Executed);

        Click(ok);
        await IdleAsync();
        var confirmation = Assert.Single(dialog.OwnedWindows);
        Assert.Empty(session.Executed);
        Click(Find<Button>(confirmation, "LoginConfirmPermissionCascade"));
        await IdleAsync();
        Assert.Equal(cascadeDeny, Assert.Single(session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG007_D39_FailedApplyBlocksRetryOnAmbiguousGrantorConflictUntilReviewed()
    {
        const string plainDeny = "DENY VIEW ANY DATABASE TO [appuser];";
        const string cascadeDeny = "DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [grantor_a];";
        var grantedByMultiple = false;
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetServerPermissions = () => grantedByMultiple
            ? [
                new("CONNECT SQL", "sa", LoginPermissionState.Grant),
                new("VIEW ANY DATABASE", "grantor_a", LoginPermissionState.GrantWithOption),
                new("VIEW ANY DATABASE", "grantor_b", LoginPermissionState.Grant)
            ]
            : [
                new("CONNECT SQL", "sa", LoginPermissionState.Grant),
                new("VIEW ANY DATABASE")
            ];
        session.ApplyFailure = statement => statement == plainDeny
            ? new InvalidOperationException("To revoke or deny grantable privileges, specify the CASCADE option.")
            : null;

        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        var initialRow = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");
        var deny = Find<CheckBox>(initialRow, "LoginSecurableDeny");
        deny.IsChecked = true;
        Click(deny);
        grantedByMultiple = true;

        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(session.Executed);

        var refreshedRows = Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Where(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE")
            .ToArray();
        Assert.Equal(2, refreshedRows.Length);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Contains("VIEW ANY DATABASE", validation.Text, StringComparison.Ordinal);
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Empty(session.Executed);

        Click(ok);
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.True(validation.IsVisible);
        Assert.Empty(dialog.OwnedWindows);
        Assert.Empty(session.Executed);

        var grantorARow = Assert.Single(refreshedRows,
            item => ((LoginPermissionEdit)item.Tag!).Original.Grantor == "grantor_a");
        var grantorADeny = Find<CheckBox>(grantorARow, "LoginSecurableDeny");
        grantorADeny.IsChecked = true;
        Click(grantorADeny);

        Click(ok);
        await IdleAsync();
        var confirmation = Assert.Single(dialog.OwnedWindows);
        Click(Find<Button>(confirmation, "LoginConfirmPermissionCascade"));
        await IdleAsync();
        Assert.Equal(cascadeDeny, Assert.Single(session.Executed));
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG007_D39_FailedApplyDoesNotReassignPendingGrantToOtherGrantorsDenial()
    {
        const string plainGrant = "GRANT VIEW ANY DATABASE TO [appuser];";
        const string explicitGrant = "GRANT VIEW ANY DATABASE TO [appuser] AS [other_grantor];";
        var deniedByOther = false;
        using var harness = new MainWindowHarness();
        var session = harness.Session;
        session.GetServerPermissions = () =>
        [
            new("CONNECT SQL", "sa", LoginPermissionState.Grant),
            deniedByOther
                ? new("VIEW ANY DATABASE", "other_grantor", LoginPermissionState.Deny)
                : new("VIEW ANY DATABASE")
        ];
        session.ApplyFailure = statement => statement == plainGrant
            ? new InvalidOperationException("Permission conflict.")
            : null;

        var dialog = await harness.OpenPropertiesAsync("appuser");
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = 3;
        await IdleAsync();

        ListBoxItem Row() => Find<ListBox>(dialog, "LoginExplicitPermissions").Items.Cast<ListBoxItem>()
            .Single(item => ((LoginPermissionEdit)item.Tag!).Original.Name == "VIEW ANY DATABASE");

        var grant = Find<CheckBox>(Row(), "LoginSecurableGrant");
        grant.IsChecked = true;
        Click(grant);
        deniedByOther = true;

        var ok = Find<Button>(dialog, "TaskOK");
        Click(ok);
        await IdleAsync();
        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        Click(Find<Button>(error, "ErrorOk"));
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.Empty(session.Executed);

        var refreshedRow = Row();
        Assert.Contains(refreshedRow.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "other_grantor");
        Assert.False(Find<CheckBox>(refreshedRow, "LoginSecurableGrant").IsChecked);
        Assert.True(Find<CheckBox>(refreshedRow, "LoginSecurableDeny").IsChecked);

        Click(Find<SplitButton>(dialog, "TaskScript"));
        await IdleAsync();
        var validation = Find<TextBlock>(dialog, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Contains("VIEW ANY DATABASE", validation.Text, StringComparison.Ordinal);
        Assert.Empty(harness.Window.GetVisualDescendants().OfType<QueryDocumentView>());
        Assert.Empty(session.Executed);

        Click(ok);
        await IdleAsync();
        Assert.True(dialog.IsVisible);
        Assert.True(validation.IsVisible);
        Assert.Empty(session.Executed);

        var refreshedGrant = Find<CheckBox>(refreshedRow, "LoginSecurableGrant");
        refreshedGrant.IsChecked = true;
        Click(refreshedGrant);

        Click(ok);
        await IdleAsync();
        Assert.Equal(explicitGrant, Assert.Single(session.Executed));
        Assert.False(dialog.IsVisible);
    }

    private sealed class MainWindowHarness : IDisposable
    {
        private readonly List<ServerLoginCatalogEntry> _logins =
        [
            new("appuser", 300, "S", IsDisabled: true),
            new("enableduser", 301, "S", IsDisabled: false),
            new("sa", 1, "S", IsDisabled: false)
        ];

        public MainWindowHarness()
        {
            Session = new FakeLoginSession(statements =>
            {
                foreach (var statement in statements)
                {
                    const string createMarker = "CREATE LOGIN [";
                    if (statement.StartsWith(createMarker, StringComparison.Ordinal))
                    {
                        var end = statement.IndexOf(']', createMarker.Length);
                        _logins.Add(new ServerLoginCatalogEntry(statement[createMarker.Length..end], 400, "S"));
                        continue;
                    }

                    const string alterMarker = "ALTER LOGIN [";
                    if (statement.StartsWith(alterMarker, StringComparison.Ordinal))
                    {
                        var end = statement.IndexOf(']', alterMarker.Length);
                        var name = statement[alterMarker.Length..end];
                        var index = _logins.FindIndex(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
                        if (index >= 0)
                        {
                            if (statement.EndsWith(" DISABLE;", StringComparison.Ordinal))
                                _logins[index] = _logins[index] with { IsDisabled = true };
                            else if (statement.EndsWith(" ENABLE;", StringComparison.Ordinal))
                                _logins[index] = _logins[index] with { IsDisabled = false };
                        }
                    }
                }
            });

            Window = new MainWindow { OpenDisconnectedNewQuery = true };
            Window.OpenLoginSession = (_, _, _) => Task.FromResult(new TaskDialogSession<ILoginSession>(
                Session,
                new TaskDialogConnection("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
                CanAlter: true));

            var (root, _) = Window.Explorer.ConnectServer(new FakeExplorerConnection(_logins));
            ServerRoot = root;
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public MainWindow Window { get; }

        public ObjectExplorerNode ServerRoot { get; }

        public FakeLoginSession Session { get; }

        public ObjectExplorerNode LoginsFolder =>
            ServerRoot.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Security)
                .Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Logins);

        public async Task SelectLoginsFolderAsync()
        {
            var security = ServerRoot.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Security);
            await Window.Explorer.LoadNodeAsync(security);
            await IdleAsync();
            await Window.Explorer.LoadNodeAsync(LoginsFolder);
            await IdleAsync();
            Window.Explorer.SelectedNode = LoginsFolder;
            await IdleAsync();
        }

        public async Task<Window> OpenNewAsync()
        {
            await SelectLoginsFolderAsync();
            Window.Commands["NewLogin"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public async Task<Window> OpenPropertiesAsync(string loginName)
        {
            await SelectLoginsFolderAsync();
            Window.Explorer.SelectedNode = LoginsFolder.Children.Single(child => child.ObjectName == loginName);
            await IdleAsync();
            Window.Commands["NodeProperties"].Execute(null);
            await IdleAsync();
            return Assert.Single(Window.OwnedWindows);
        }

        public void Dispose() => Window.Close();
    }

    private sealed class FakeLoginSession(Action<IReadOnlyList<string>> onApply) : ILoginSession
    {
        public List<string> Executed { get; } = [];
        public Func<string, CancellationToken, Task<LoginDatabaseMetadata>?>? LoadMetadata { get; set; }
        public Func<string, Exception?>? ApplyFailure { get; set; }
        public Func<LoginSecurable, IReadOnlyList<string>>? GetEffectivePermissions { get; set; }
        public Func<IReadOnlyList<LoginPermission>>? GetServerPermissions { get; set; }

        public Task<IReadOnlyList<LoginSecurablePermissions>> LoadSecurablesAsync(string? loginName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LoginSecurablePermissions>>(
            [
                new(new(LoginSecurableKind.Server, "srv01"), GetServerPermissions?.Invoke() ??
                [
                    new("CONNECT SQL", "sa", LoginPermissionState.Grant),
                    new("VIEW ANY DATABASE", "sa", LoginPermissionState.GrantWithOption),
                    new("VIEW SERVER STATE"),
                    new("VIEW ANY DEFINITION")
                ]),
                new(new(LoginSecurableKind.Endpoint, "TSQL Default TCP"), [new("CONNECT"), new("VIEW DEFINITION")]),
                new(new(LoginSecurableKind.ServerRole, "reporting"), [new("VIEW DEFINITION")])
            ]);

        public Task<IReadOnlyList<string>> LoadEffectivePermissionsAsync(string loginName, LoginSecurable securable, CancellationToken cancellationToken = default) =>
            Task.FromResult(GetEffectivePermissions?.Invoke(securable) ?? ["VIEW DEFINITION"]);

        public Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Catalog);

        public Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database, CancellationToken cancellationToken = default) =>
            LoadMetadata?.Invoke(database, cancellationToken) ??
            Task.FromResult(new LoginDatabaseMetadata(["db_accessadmin", "db_backupoperator", "db_datareader", "db_datawriter", "public", "SalesReporting"], ["dbo", "reporting"], database == "master"));

        public Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default) =>
            Task.FromResult<LoginSnapshot?>(loginName switch
            {
                "appuser" => ExistingLogin,
                "enableduser" => EnabledLogin,
                "sa" => SaLogin,
                _ => null
            });

        public Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default)
        {
            foreach (var statement in statements)
            {
                if (ApplyFailure?.Invoke(statement) is { } error)
                    return Task.FromException(error);
            }
            onApply(statements);
            Executed.AddRange(statements);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerConnection(List<ServerLoginCatalogEntry> logins) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.1000.6", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Security => ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                ObjectExplorerFolderKind.Logins => ObjectExplorerServerSecurity.CreateLoginNodes(logins),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(SplitButton button) => button.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));

    private static async Task IdleAsync()
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
