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

        var generalPage = new ServerPropertiesGeneralPage(language, settings);
        var configuration = new ServerConfigurationModel();
        var memoryPage = ServerConfigurationPage.CreateMemory(language, configuration);
        var connectionsPage = ServerConfigurationPage.CreateConnections(language, configuration);
        var databaseSettingsPage = ServerConfigurationPage.CreateDatabaseSettings(language, configuration);
        databaseSettingsPage.Server = server;

        // DLG-003 §7.3: one sp_configure batch for every changed option, then RECONFIGURE.
        var workflow = new TaskDialogWorkflow<IServerPropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                if (configuration.BuildScript() is not { } batch)
                    return;
                progress.Report(10);
                await session.ApplyAsync(batch, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => configuration.HasChanges,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(configuration.BuildScript());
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
                Content: CreatePlaceholderPage(language, "ServerPropertiesProcessorsPlaceholder"),
                HelpUri: ProcessorsHelpUri),
            new(
                Title: language["ServerPropertiesPageSecurity"],
                Content: CreatePlaceholderPage(language, "ServerPropertiesSecurityPlaceholder"),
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
                Content: CreatePlaceholderPage(language, "ServerPropertiesAdvancedPlaceholder"),
                HelpUri: AdvancedHelpUri),
            new(
                Title: language["ServerPropertiesPagePermissions"],
                Content: CreatePlaceholderPage(language, "ServerPropertiesPermissionsPlaceholder"),
                HelpUri: PermissionsHelpUri)
        };

        var window = new TaskDialogWindow<IServerPropertiesSession>(
            title: language.Format("ServerPropertiesTitleFormat", server),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: ServerPropertiesHelpUri);
        databaseSettingsPage.RunPageAction = window.RunPageActionAsync;
        return window;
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
