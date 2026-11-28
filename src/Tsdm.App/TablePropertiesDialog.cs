using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Table Properties task dialog (DLG-006) on top of <see cref="TaskDialogWindow{TSession}"/>.</summary>
internal static class TablePropertiesDialog
{
    private static readonly Uri GeneralHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/tables/table-properties-ssms");

    private static readonly Uri StorageHelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/tables/table-properties-ssms");

    public static TaskDialogWindow<ITablePropertiesSession> Create(
        Localizer language,
        string server,
        string login,
        string tableName,
        Func<CancellationToken, Task<TaskDialogSession<ITablePropertiesSession>>> openSession,
        SettingsStore? settings = null,
        Action? onApplied = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(openSession);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        var generalModel = new TablePropertiesGeneralModel();
        var generalPage = new TablePropertiesGeneralPage(language, generalModel, settings);
        var storagePage = new TablePropertiesStoragePage(language, settings);

        var permissionsPlaceholder = CreatePlaceholderPage(language, "TablePropertiesPermissionsPlaceholder");
        var changeTrackingPlaceholder = CreatePlaceholderPage(language, "TablePropertiesChangeTrackingPlaceholder");
        var extendedPropertiesPlaceholder = CreatePlaceholderPage(language, "TablePropertiesExtendedPropertiesPlaceholder");

        var workflow = new TaskDialogWorkflow<ITablePropertiesSession>(
            open: openSession,
            apply: async (session, progress, cancellationToken) =>
            {
                var batches = generalModel.BuildBatches();
                if (batches.Count == 0)
                    return;

                progress.Report(10);
                await session.ApplyBatchesAsync(batches, cancellationToken);
                progress.Report(100);
            },
            hasChanges: () => generalModel.HasChanges,
            refresh: onApplied,
            script: (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(TablePropertiesModel.FormatScript(generalModel.BuildBatches()));
            });

        var pages = new TaskDialogPage<ITablePropertiesSession>[]
        {
            new(
                Title: language["TablePropertiesPageGeneral"],
                Content: generalPage,
                Load: async (session, cancellationToken) =>
                {
                    var general = await session.LoadGeneralAsync(cancellationToken);
                    generalPage.SetProperties(general);
                },
                HelpUri: GeneralHelpUri),
            new(
                Title: language["TablePropertiesPagePermissions"],
                Content: permissionsPlaceholder,
                HelpUri: GeneralHelpUri),
            new(
                Title: language["TablePropertiesPageChangeTracking"],
                Content: changeTrackingPlaceholder,
                HelpUri: GeneralHelpUri),
            new(
                Title: language["TablePropertiesPageStorage"],
                Content: storagePage,
                Load: async (session, cancellationToken) =>
                {
                    var storage = await session.LoadStorageAsync(cancellationToken);
                    storagePage.SetProperties(storage);
                },
                HelpUri: StorageHelpUri),
            new(
                Title: language["TablePropertiesPageExtendedProperties"],
                Content: extendedPropertiesPlaceholder,
                HelpUri: GeneralHelpUri)
        };

        return new TaskDialogWindow<ITablePropertiesSession>(
            title: language.Format("TablePropertiesTitleFormat", tableName),
            server: server,
            login: login,
            pages: pages,
            workflow: workflow,
            helpUri: GeneralHelpUri);
    }

    private static TextBlock CreatePlaceholderPage(Localizer language, string resourceKey)
    {
        var text = new TextBlock
        {
            Name = resourceKey,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, resourceKey));
        return text;
    }
}

/// <summary>General page content for the Table Properties task dialog (DLG-006 §4, §5).</summary>
internal sealed class TablePropertiesGeneralPage : Grid
{
    private readonly Localizer _language;
    private readonly TablePropertiesGeneralModel _model;
    private readonly PropertyGrid _grid;

    public TablePropertiesGeneralPage(
        Localizer language,
        TablePropertiesGeneralModel model,
        SettingsStore? settings = null)
    {
        _language = language;
        _model = model;
        Name = "TablePropertiesGeneralPage";

        _grid = new PropertyGrid(language, settings, settingsScope: "tablePropertiesGeneral")
        {
            Name = "TablePropertiesGeneralGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageGeneral"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(TableGeneralProperties properties)
    {
        _model.Load(properties);
        var entries = TablePropertiesModel.BuildGeneralEntries(properties, key => _language[key]);
        foreach (var entry in entries)
        {
            if (string.Equals(entry.Id, "LockEscalation", StringComparison.Ordinal))
            {
                entry.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(PropertyGridEntry.Value))
                        _model.LockEscalation = entry.Value;
                };
            }
        }

        Entries = entries;
        _grid.SetProperties(Entries);
    }
}

/// <summary>Storage page content for the Table Properties task dialog (DLG-006 §4).</summary>
internal sealed class TablePropertiesStoragePage : Grid
{
    private readonly Localizer _language;
    private readonly PropertyGrid _grid;

    public TablePropertiesStoragePage(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        Name = "TablePropertiesStoragePage";

        _grid = new PropertyGrid(language, settings, settingsScope: "tablePropertiesStorage")
        {
            Name = "TablePropertiesStorageGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TablePropertiesPageStorage"));
        Children.Add(_grid);
    }

    public IReadOnlyList<PropertyGridEntry> Entries { get; private set; } = [];

    public void SetProperties(TableStorageProperties properties)
    {
        Entries = TablePropertiesModel.BuildStorageEntries(properties, key => _language[key]);
        _grid.SetProperties(Entries);
    }
}
