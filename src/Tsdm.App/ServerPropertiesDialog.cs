using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Server Properties task dialog (DLG-003) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class ServerPropertiesDialog
{
    internal const int PermissionsPageIndex = 7;
    private static readonly Uri ServerPropertiesHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/server-properties-window");

    private static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/general-page");

    private static readonly Uri MemoryHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/memory-page");

    private static readonly Uri ProcessorsHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/processors-page");

    private static readonly Uri SecurityHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/security-page");

    private static readonly Uri ConnectionsHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/connections-page");

    private static readonly Uri DatabaseSettingsHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/database-settings-page");

    private static readonly Uri AdvancedHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/advanced-page");

    private static readonly Uri PermissionsHelpUri =
        new("https://learn.microsoft.com/ssms/server-properties/permissions-page");

    public static TaskDialogWindow<IServerPropertiesSession> Create(
        Localizer language,
        string server,
        string login,
        Func<CancellationToken, Task<TaskDialogSession<IServerPropertiesSession>>> openSession,
        SettingsStore? settings = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(openSession);

        var permissions = new ObjectPermissionsModel();
        var permissionsPage = new ObjectPermissionsPage<IServerPropertiesSession>(language, permissions, ObjectPermissionKind.Server, server);
        var generalPage = new ServerPropertiesGeneralPage(language, settings);
        var configuration = new ServerConfigurationModel();
        var processorsPage = ServerConfigurationPage.CreateProcessors(language, configuration);
        var memoryPage = ServerConfigurationPage.CreateMemory(language, configuration);
        var securityPage = ServerConfigurationPage.CreateSecurity(language, configuration);
        var advancedPage = ServerConfigurationPage.CreateAdvanced(language, configuration, settings);
        var connectionsPage = ServerConfigurationPage.CreateConnections(language, configuration);
        var databaseSettingsPage = ServerConfigurationPage.CreateDatabaseSettings(language, configuration);
        databaseSettingsPage.Server = server;

        // DLG-003 §7.3: one sp_configure batch for every changed option, then RECONFIGURE.
        var workflow = new TaskDialogWorkflow<IServerPropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                if (configuration.BuildScript(includeSecrets: true) is not { } batch)
                {
                    await permissions.ApplyAsync(session, cancellationToken);
                    progress.Report(100);
                    return;
                }
                progress.Report(10);
                if (!configuration.ChangesStartupSecurity)
                {
                    await session.ApplyAsync(batch, cancellationToken);
                    await permissions.ApplyAsync(session, cancellationToken);
                    progress.Report(100);
                    return;
                }

                // DLG-003 §7.5: Linux-hosted engines reject the registry write (the extended procedure
                // fails without a message) but still run the rest of the batch. Re-read the values and
                // explain the failure instead of showing the provider's generic error.
                Exception? failure = null;
                try
                {
                    await session.ApplyAsync(batch, cancellationToken);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    failure = error;
                }
                progress.Report(90);
                var reloaded = await session.LoadConfigurationAsync(cancellationToken);
                if (!configuration.IsStartupSecurityKept(reloaded.Security))
                    throw new InvalidOperationException(language["ServerPropertiesSecurityNotKept"], failure);
                if (failure is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
                await permissions.ApplyAsync(session, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => configuration.HasChanges || permissions.HasChanges,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(ObjectPermissionsPage<IServerPropertiesSession>.CombineScript(configuration.BuildScript(),
                    permissions.BuildScript(language["LoginPermissionCascadeWarning"])));
            });

        async Task LoadConfigurationAsync(IServerPropertiesSession session, ServerConfigurationPage page,
            CancellationToken cancellationToken)
        {
            if (!configuration.IsLoaded)
                configuration.Load(await session.LoadConfigurationAsync(cancellationToken));
            page.Refresh();
        }

        var pages = new TaskDialogPage<IServerPropertiesSession>[]
        {
            new(
                Title: language["ServerPropertiesPageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var general = await session.LoadGeneralAsync(cancellationToken);
                    generalPage.SetProperties(general);
                },
                HelpUri: GeneralHelpUri),
            new(
                Title: language["ServerPropertiesPageMemory"],
                Content: memoryPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, memoryPage, cancellationToken),
                Validate: memoryPage.Validate,
                FocusInvalid: memoryPage.FocusInvalidControl,
                HelpUri: MemoryHelpUri),
            new(
                Title: language["ServerPropertiesPageProcessors"],
                Content: processorsPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, processorsPage, cancellationToken),
                Validate: processorsPage.Validate,
                FocusInvalid: processorsPage.FocusInvalidControl,
                HelpUri: ProcessorsHelpUri),
            new(
                Title: language["ServerPropertiesPageSecurity"],
                Content: securityPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, securityPage, cancellationToken),
                Validate: securityPage.Validate,
                FocusInvalid: securityPage.FocusInvalidControl,
                HelpUri: SecurityHelpUri),
            new(
                Title: language["ServerPropertiesPageConnections"],
                Content: connectionsPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, connectionsPage, cancellationToken),
                Validate: connectionsPage.Validate,
                FocusInvalid: connectionsPage.FocusInvalidControl,
                HelpUri: ConnectionsHelpUri),
            new(
                Title: language["ServerPropertiesPageDatabaseSettings"],
                Content: databaseSettingsPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, databaseSettingsPage, cancellationToken),
                Validate: databaseSettingsPage.Validate,
                FocusInvalid: databaseSettingsPage.FocusInvalidControl,
                HelpUri: DatabaseSettingsHelpUri),
            new(
                Title: language["ServerPropertiesPageAdvanced"],
                Content: advancedPage,
                Load: (session, cancellationToken) => LoadConfigurationAsync(session, advancedPage, cancellationToken),
                Validate: advancedPage.Validate,
                FocusInvalid: advancedPage.FocusInvalidControl,
                HelpUri: AdvancedHelpUri),
            new(
                Title: language["ServerPropertiesPagePermissions"],
                Content: permissionsPage,
                Load: permissionsPage.LoadAsync,
                HelpUri: PermissionsHelpUri,
                LoadOnAccept: false,
                SetCanAlter: permissionsPage.SetCanAlter)
        };

        var window = new TaskDialogWindow<IServerPropertiesSession>(
            title: language.Format("ServerPropertiesTitleFormat", server),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: ServerPropertiesHelpUri);
        databaseSettingsPage.RunPageAction = window.RunPageActionAsync;
        permissionsPage.RunPageAction = window.RunPageActionAsync;
        window.ConfirmApplyAsync = () => permissionsPage.ConfirmApplyAsync(window);
        window.AfterIncompleteApplyAsync = () =>
        {
            permissionsPage.RefreshExplicit();
            return Task.CompletedTask;
        };
        // DLG-003 §7.4, §7.5: restart notice after OK when a change takes effect only at startup.
        window.AfterApplyAsync = () => configuration.RequiresRestart && window.IsVisible
            ? ShowRestartNoticeAsync(window, language)
            : Task.CompletedTask;
        return window;
    }

    /// <summary>Shows "Some of your configuration changes will not take effect until the server is restarted." (DLG-003 §7.4).</summary>
    internal static Task ShowRestartNoticeAsync(Window owner, Localizer language)
    {
        var message = new TextBlock { Name = "ServerRestartNoticeText", TextWrapping = TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ServerPropertiesRestartNotice"));
        var ok = new Button { Name = "ServerRestartNoticeOK", IsDefault = true, IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ErrorOk"));

        var notice = new Window
        {
            Name = "ServerRestartNotice",
            Title = owner.Title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children = { message, ok }
            }
        };
        notice.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerPropertiesRestartNotice"));
        ok.Click += (_, _) => notice.Close();
        return notice.ShowDialog(owner);
    }

    private static Control CreatePlaceholderPage(Localizer language, string resourceKey)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }
}

/// <summary>General page content for the Server Properties task dialog (DLG-003 §4, §7).</summary>
internal sealed class ServerPropertiesGeneralPage : Grid
{
    private readonly Localizer _language;
    private readonly PropertyGrid _grid;

    public ServerPropertiesGeneralPage(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        Name = "ServerPropertiesGeneralPage";
        RowDefinitions = new RowDefinitions("*,Auto");
        RowSpacing = 8;

        _grid = new PropertyGrid(language, settings, settingsScope: "serverPropertiesGeneral")
        {
            Name = "ServerPropertiesGeneralGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerPropertiesPageGeneral"));
        Grid.SetRow(_grid, 0);
        Children.Add(_grid);

        var warningBanner = CreateWarningBanner(language);
        Grid.SetRow(warningBanner, 1);
        Children.Add(warningBanner);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(ServerGeneralProperties properties)
    {
        Entries = ServerPropertiesModel.BuildGeneralEntries(properties, key => _language[key]);
        _grid.SetProperties(Entries);
    }

    private static Border CreateWarningBanner(Localizer language)
    {
        var icon = CreateWarningIcon();
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 0, 0);

        var text = new TextBlock
        {
            Name = "ServerPropertiesGeneralWarningText",
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ServerPropertiesGeneralWarning"));

        var content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 8
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(text, 1);
        content.Children.Add(icon);
        content.Children.Add(text);

        var banner = new Border
        {
            Name = "ServerPropertiesGeneralWarning",
            Classes = { "warningBanner" },
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6),
            Child = content
        };
        banner.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ServerPropertiesGeneralWarning"));
        return banner;
    }

    private static Control CreateWarningIcon()
    {
        var triangle = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M8,1.5 L14.8,13.5 H1.2 Z"),
            StrokeThickness = 1.5,
            StrokeJoin = PenLineJoin.Round
        };
        triangle.Bind(Shape.StrokeProperty, new DynamicResourceExtension("WarningBannerIconBrush"));

        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M8,5.5 V9.5 M8,11.3 V12"),
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round
        };
        mark.Bind(Shape.StrokeProperty, new DynamicResourceExtension("WarningBannerIconBrush"));

        return new Panel
        {
            Width = 16,
            Height = 16,
            Children = { triangle, mark }
        };
    }
}
