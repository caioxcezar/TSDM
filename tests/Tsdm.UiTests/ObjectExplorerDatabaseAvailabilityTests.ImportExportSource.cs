using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_4_WritingAQueryCopiesExactlyItsResult_ParseReportsSyntaxErrors(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([new("Sales", "Customer"), new("dbo", "Orders"), new("Sales", "vCustomer", IsView: true)]),
            ["Archive"] = new([new("dbo", "Query")])
        };
        var session = new AvailabilityFakeSession();
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Archive", "Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenExportWizardAsync(window, session);
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
            Click(next);

            // Copy to another database on the same server so Select Source Tables and Views follows.
            Find<ComboBox>(wizard, "ImportExportDestinationProvider").SelectedIndex = 1;
            var destinationDatabase = Find<ComboBox>(wizard, "ImportExportDestinationDatabase");
            await WaitUntilAsync(wizard, () => destinationDatabase.SelectedItem is "Sales");
            destinationDatabase.SelectedItem = "Archive";
            Update(wizard);
            Assert.Equal(["Welcome to the Import and Export Wizard", "Choose a Data Source", "Choose a Destination",
                "Specify Table Copy or Query", "Select Source Tables and Views", "Save and Run Package",
                "Complete the Wizard", "Performing Operation"], StepTitles(wizard));
            Click(next);

            Assert.Equal("Specify Table Copy or Query", CurrentStep(wizard));
            Assert.True(Find<RadioButton>(wizard, "ImportExportCopyTables").IsChecked);
            Find<RadioButton>(wizard, "ImportExportWriteQuery").IsChecked = true;
            Update(wizard);
            Assert.Equal(["Welcome to the Import and Export Wizard", "Choose a Data Source", "Choose a Destination",
                "Specify Table Copy or Query", "Provide a Source Query", "Select Source Tables and Views",
                "Save and Run Package", "Complete the Wizard", "Performing Operation"], StepTitles(wizard));
            Capture(wizard, theme, "transfer", "P-50");
            Click(next);

            Assert.Equal("Provide a Source Query", CurrentStep(wizard));
            var query = Find<TextBox>(wizard, "ImportExportQuery");
            var status = Find<TextBlock>(wizard, "ImportExportParseStatus");
            Assert.False(next.IsEnabled);

            // P2-010 #4: Parse reports syntax errors, and Next does not leave the page with an invalid statement.
            query.Text = "SELEC Name FROM Sales.Customer";
            Update(wizard);
            Assert.True(next.IsEnabled);
            Click(Find<Button>(wizard, "ImportExportParse"));
            await WaitUntilAsync(wizard, () => status.Text?.StartsWith("The statement could not be parsed", StringComparison.Ordinal) == true);
            Assert.Contains("Incorrect syntax near 'SELEC'.", status.Text, StringComparison.Ordinal);
            Click(next);
            await WaitUntilAsync(wizard, () => next.IsEnabled);
            Assert.Equal("Provide a Source Query", CurrentStep(wizard));
            Assert.Contains("Incorrect syntax near 'SELEC'.", status.Text, StringComparison.Ordinal);

            const string statement = "SELECT Name, Total FROM Sales.Customer WHERE Total > 10 ORDER BY Name";
            query.Text = statement;
            Update(wizard);
            Assert.False(status.IsVisible);
            Click(Find<Button>(wizard, "ImportExportParse"));
            await WaitUntilAsync(wizard, () => status.Text == "This SQL statement is valid.");
            Capture(wizard, theme, "query", "P-50");

            Click(next);
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Select Source Tables and Views");
            await WaitUntilAsync(wizard, () => next.IsEnabled || Find<Button>(wizard, "ImportExportPreview").IsEnabled);

            // With a query the only source row is [Query]; it maps to the existing [dbo].[Query] table.
            var row = Assert.Single(Rows(wizard));
            Assert.Equal("[Query]", row.Source.Text);
            Assert.True(row.Selected.IsChecked);
            Assert.False(row.Selected.IsEnabled);
            Assert.Equal("[dbo].[Query]", row.Destination.Text);
            Capture(wizard, theme, "tables", "P-50");

            // Preview reads exactly the query, as written, from the source database.
            Click(Find<Button>(wizard, "ImportExportPreview"));
            var preview = await WaitForAsync(wizard, () => wizard.OwnedWindows.SingleOrDefault());
            Assert.Equal("Preview Data", preview.Title);
            var read = Assert.Single(catalogs["Sales"].Reads);
            Assert.Equal(statement, read.Source.SelectStatement);
            Assert.Equal(ImportExportSource.PreviewRowLimit, read.MaxRows);
            Assert.Empty(catalogs["Archive"].Reads);
            Click(Assert.Single(preview.GetLogicalDescendants().OfType<Button>(), button => button.Name == "ImportExportPreviewClose"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            Assert.Equal(["SELEC Name FROM Sales.Customer", "SELEC Name FROM Sales.Customer", statement, statement],
                catalogs["Sales"].Parsed);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2010_CopyTables_ListsSourceTablesAndViewsMappedToDestinationTables()
    {
        using var settings = new ImportExportSettingsScope();
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([new("Sales", "Customer"), new("dbo", "Orders"), new("Sales", "vCustomer", IsView: true)]),
            ["Archive"] = new([new("dbo", "orders"), new("Sales", "vCustomer", IsView: true)])
        };
        var session = new AvailabilityFakeSession();
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Archive", "Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenExportWizardAsync(window, session);
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
            Click(next);
            Find<ComboBox>(wizard, "ImportExportDestinationProvider").SelectedIndex = 1;
            var destinationDatabase = Find<ComboBox>(wizard, "ImportExportDestinationDatabase");
            await WaitUntilAsync(wizard, () => destinationDatabase.SelectedItem is "Sales");
            destinationDatabase.SelectedItem = "Archive";
            Update(wizard);
            Click(next);
            Click(next);
            await WaitUntilAsync(wizard, () => Rows(wizard).Count == 3);

            var rows = Rows(wizard);
            Assert.Equal(["[Sales].[Customer]", "[dbo].[Orders]", "[Sales].[vCustomer]"], rows.Select(row => row.Source.Text));
            Assert.All(rows, row => Assert.False(row.Selected.IsChecked));
            // Destinations default to the same name: an existing table (case-insensitively) or a new one. A view
            // in the destination is not a target table.
            Assert.Equal(["[Sales].[Customer]", "[dbo].[orders]", "[Sales].[vCustomer]"], rows.Select(row => row.Destination.Text));
            Assert.Equal(["[dbo].[orders]"], Assert.IsType<string[]>(rows[0].Destination.ItemsSource));
            // Nothing is checked yet, so Next is disabled until at least one source table is selected.
            Assert.False(next.IsEnabled);

            rows[1].Selected.IsChecked = true;
            Update(wizard);
            Assert.True(Find<Button>(wizard, "ImportExportPreview").IsEnabled);
            Click(Find<Button>(wizard, "ImportExportPreview"));
            var preview = await WaitForAsync(wizard, () => wizard.OwnedWindows.SingleOrDefault());
            Assert.Equal("SELECT * FROM [dbo].[Orders];", Assert.Single(catalogs["Sales"].Reads).Source.SelectStatement);
            preview.Close();
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private async Task<WizardWindow> OpenExportWizardAsync(MainWindow window, AvailabilityFakeSession session)
    {
        var (view, databases) = await ConnectAndExpandDatabasesAsync(window, session);
        var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
        window.Explorer.SelectedNode = sales;
        Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerExportData").Command!.Execute(null);
        return Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
    }

    private static IReadOnlyList<(CheckBox Selected, TextBlock Source, ComboBox Destination)> Rows(WizardWindow wizard)
    {
        var descendants = wizard.GetLogicalDescendants().OfType<Control>().ToArray();
        var checks = descendants.OfType<CheckBox>().Where(control => control.Name == "ImportExportSourceSelected").ToArray();
        var sources = descendants.OfType<TextBlock>().Where(control => control.Name == "ImportExportSourceName").ToArray();
        var destinations = descendants.OfType<ComboBox>().Where(control => control.Name == "ImportExportDestinationName").ToArray();
        return checks.Select((check, index) => (check, sources[index], destinations[index])).ToArray();
    }

    private static async Task<T> WaitForAsync<T>(Window window, Func<T?> probe) where T : class
    {
        T? value = null;
        await WaitUntilAsync(window, () => (value = probe()) is not null);
        return value!;
    }

    private sealed class FakeImportExportCatalog(IReadOnlyList<ImportExportTable> tables,
        IReadOnlyDictionary<string, IReadOnlyList<ImportExportColumn>>? columns = null) : IImportExportCatalog
    {
        public List<string> Parsed { get; } = [];
        public List<ImportExportSource> Described { get; } = [];

        public async Task<IReadOnlyList<ImportExportColumn>> DescribeAsync(ImportExportSource source,
            CancellationToken cancellationToken)
        {
            Described.Add(source);
            await Task.Yield();
            return columns?[source.SelectStatement] ?? [new("Name", "nvarchar(50)", true), new("Total", "int", true)];
        }
        public List<(ImportExportSource Source, int? MaxRows)> Reads { get; } = [];

        public Task<IReadOnlyList<ImportExportTable>> ListTablesAndViewsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(tables);

        public async Task<ImportExportParseResult> ParseQueryAsync(string query, CancellationToken cancellationToken)
        {
            Parsed.Add(query);
            await Task.Yield();
            return query.StartsWith("SELEC ", StringComparison.Ordinal)
                ? ImportExportParseResult.Failed("Incorrect syntax near 'SELEC'.")
                : new ImportExportParseResult([new("Name", "nvarchar(50)"), new("Total", "int")]);
        }

        public List<FakeImportExportDestinationSession> Sessions { get; } = [];
        public Func<CancellationToken, Task>? OnBeforeWriteBatch { get; set; }
        public Func<CancellationToken, Task<IImportExportDestinationSession>>? OnOpenDestination { get; set; }
        public Func<ImportExportSource, int?, Action<IReadOnlyList<ImportExportColumn>>, Action<object?[]>, CancellationToken, Task<long>>? ReadOverride { get; set; }

        public Task<IImportExportDestinationSession> OpenDestinationAsync(CancellationToken cancellationToken)
        {
            if (OnOpenDestination is not null)
                return OnOpenDestination(cancellationToken);
            var session = new FakeImportExportDestinationSession(OnBeforeWriteBatch);
            Sessions.Add(session);
            return Task.FromResult<IImportExportDestinationSession>(session);
        }

        public async Task<long> ReadAsync(ImportExportSource source, int? maxRows,
            Action<IReadOnlyList<ImportExportColumn>> onColumns, Action<object?[]> onRow, CancellationToken cancellationToken)
        {
            Reads.Add((source, maxRows));
            if (ReadOverride is not null)
                return await ReadOverride(source, maxRows, onColumns, onRow, cancellationToken);
            await Task.Yield();
            onColumns([new("Name", "nvarchar"), new("Total", "int")]);
            onRow(["Ada", 12]);
            onRow(["Grace", null]);
            return 2;
        }
    }

    private sealed class FakeImportExportDestinationSession(Func<CancellationToken, Task>? onBeforeWriteBatch = null)
        : IImportExportDestinationSession
    {
        public List<string> ExecutedSql { get; } = [];
        public List<(ImportExportTable Destination, IReadOnlyList<ImportExportColumnMapping> Columns, IReadOnlyList<object?[]> Rows, bool IdentityInsert)> WrittenBatches { get; } = [];
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }

        public Task ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ExecutedSql.Add(sql);
            return Task.CompletedTask;
        }

        public async Task WriteBatchAsync(ImportExportTable destination, IReadOnlyList<ImportExportColumnMapping> columns,
            IReadOnlyList<object?[]> rows, bool enableIdentityInsert, CancellationToken cancellationToken)
        {
            if (onBeforeWriteBatch is not null)
                await onBeforeWriteBatch(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            WrittenBatches.Add((destination, columns.ToArray(), rows.ToArray(), enableIdentityInsert));
        }

        public Task CommitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Committed = true;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken)
        {
            RolledBack = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
