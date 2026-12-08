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
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerFilterTests
{
    [AvaloniaFact]
    public async Task OE005_1_2_3_4_5_6_FilterSettingsWorkflowAndRemoveFilter()
    {
        var session = new FilterFakeSession();
        var window = CreateWindow();
        window.Show();
        try
        {
            var (explorerView, tables) = await ConnectToTablesFolderAsync(window, session);
            window.Explorer.SelectedNode = tables;
            Update(window);

            // OE-005 #4: Remove Filter is disabled on an unfiltered folder.
            var initialFilterMenu = Assert.Single(
                explorerView.BuildNodeContextMenuItems(tables).OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerFilter");
            var initialRemoveItem = Assert.Single(
                initialFilterMenu.Items.OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerRemoveFilter");
            var initialSettingsItem = Assert.Single(
                initialFilterMenu.Items.OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerFilterSettings");
            Assert.False(initialRemoveItem.IsEnabled);
            Assert.True(initialSettingsItem.IsEnabled);
            Assert.False(window.Commands["RemoveObjectExplorerFilter"].CanExecute(null));

            // OE-005 #1 & #2: Tables -> Filter -> Filter Settings shows server and database names,
            // Name Contains "Cust" then OK shows only matching tables and labels folder "Tables (filtered)".
            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);

                Assert.Equal("Filter Settings", dialog.Title);
                Assert.Equal("srv01", FindByName<TextBlock>(dialog, "FilterServerValue").Text);
                Assert.Equal("Sales", FindByName<TextBlock>(dialog, "FilterDatabaseValue").Text);

                var clearBtn = FindByName<Button>(dialog, "ClearFilterButton");
                Assert.False(clearBtn.IsEnabled);

                var nameBox = FindByName<TextBox>(dialog, "FilterValue_Name");
                nameBox.Text = "Cust";
                Update(dialog);
                Assert.True(clearBtn.IsEnabled);

                var result = dialog.BuildFilter();
                dialog.Close();
                return Task.FromResult<ObjectExplorerFolderFilter?>(result);
            };

            initialSettingsItem.Command!.Execute(null);
            await FlushAsync(window);

            Assert.True(tables.IsFiltered);
            Assert.Equal("Tables (filtered)", tables.Text);
            Assert.Equal("folder.filtered", tables.IconKey);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.Customer", "Sales.CustomerOrder"],
                tables.Children.Select(c => c.Text).ToArray());

            var filterButton = FindByName<Button>(explorerView, "ObjectExplorerFilter");
            Assert.Contains("active", filterButton.Classes);

            // OE-005 #5 & #3: Reopening shows current criteria; adding Schema Contains "Sales" restricts with AND.
            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);

                var nameBox = FindByName<TextBox>(dialog, "FilterValue_Name");
                var schemaBox = FindByName<TextBox>(dialog, "FilterValue_Schema");
                Assert.Equal("Cust", nameBox.Text);
                Assert.Equal(string.Empty, schemaBox.Text);

                schemaBox.Text = "Sales";
                Update(dialog);

                var result = dialog.BuildFilter();
                dialog.Close();
                return Task.FromResult<ObjectExplorerFolderFilter?>(result);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);

            Assert.Equal("Tables (filtered)", tables.Text);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "Sales.CustomerOrder"],
                tables.Children.Select(c => c.Text).ToArray());

            // OE-005 #6: Clear Filter empties all value cells and resets operators.
            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);

                var nameOp = FindByName<ComboBox>(dialog, "FilterOperator_Name");
                var nameBox = FindByName<TextBox>(dialog, "FilterValue_Name");
                var schemaBox = FindByName<TextBox>(dialog, "FilterValue_Schema");
                var clearBtn = FindByName<Button>(dialog, "ClearFilterButton");

                Assert.Equal("Cust", nameBox.Text);
                Assert.Equal("Sales", schemaBox.Text);
                Assert.True(clearBtn.IsEnabled);

                // Change operator away from default Contains (index 1) to Equals (index 0).
                nameOp.SelectedIndex = 0;
                clearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Update(dialog);

                Assert.Equal(string.Empty, nameBox.Text);
                Assert.Equal(string.Empty, schemaBox.Text);
                Assert.Equal(1, nameOp.SelectedIndex);
                Assert.False(clearBtn.IsEnabled);

                dialog.Close();
                return Task.FromResult<ObjectExplorerFolderFilter?>(null);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);

            // Cancel kept the previous filter active.
            Assert.True(tables.IsFiltered);

            // OE-005 #4: Remove Filter is enabled on a filtered folder and restores the full list.
            var filteredMenu = Assert.Single(
                explorerView.BuildNodeContextMenuItems(tables).OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerFilter");
            var removeItem = Assert.Single(
                filteredMenu.Items.OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerRemoveFilter");
            Assert.True(removeItem.IsEnabled);
            Assert.True(window.Commands["RemoveObjectExplorerFilter"].CanExecute(null));

            removeItem.Command!.Execute(null);
            await FlushAsync(window);

            Assert.False(tables.IsFiltered);
            Assert.Equal("Tables", tables.Text);
            Assert.Equal("folder", tables.IconKey);
            Assert.DoesNotContain("active", filterButton.Classes);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
                tables.Children.Select(c => c.Text).ToArray());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE005_9_FilterToolbarButtonDisabledForTableNodeAndEnabledForFolder()
    {
        var session = new FilterFakeSession();
        var window = CreateWindow();
        window.Show();
        try
        {
            var (explorerView, tables) = await ConnectToTablesFolderAsync(window, session);
            var filterButton = FindByName<Button>(explorerView, "ObjectExplorerFilter");

            window.Explorer.SelectedNode = tables;
            Update(window);
            Assert.True(filterButton.IsEffectivelyEnabled);

            var customerTable = Assert.Single(tables.Children, c => c.Text == "dbo.Customer");
            window.Explorer.SelectedNode = customerTable;
            Update(window);
            Assert.False(filterButton.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE005_10_FiltersDoNotSurviveDisconnectReconnect()
    {
        var session = new FilterFakeSession();
        var window = CreateWindow();
        window.Show();
        try
        {
            var (_, tables) = await ConnectToTablesFolderAsync(window, session);
            await window.Explorer.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
            ]));
            Update(window);
            Assert.True(tables.IsFiltered);
            Assert.Equal("Tables (filtered)", tables.Text);

            window.Explorer.SelectedNode = tables.ServerRoot;
            window.Commands["DisconnectObjectExplorer"].Execute(null);
            await FlushAsync(window);

            var (_, reconnectedTables) = await ConnectToTablesFolderAsync(window, new FilterFakeSession());
            Assert.False(reconnectedTables.IsFiltered);
            Assert.Null(reconnectedTables.Filter);
            Assert.Equal("Tables", reconnectedTables.Text);
            Assert.Equal(8, reconnectedTables.Children.Count);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE005_CaptureFilterSettingsScreenshotsWhenRequested()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O24_DIR");
        if (string.IsNullOrWhiteSpace(captureDir))
            return;

        Directory.CreateDirectory(captureDir);

        var session = new FilterFakeSession();
        var window = CreateWindow();
        window.Width = 1000;
        window.Height = 640;
        window.Show();
        try
        {
            var (_, tables) = await ConnectToTablesFolderAsync(window, session);
            var filter = ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust"),
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterOperator.Contains, "Sales")
            ]);
            await window.Explorer.ApplyFilterAsync(tables, filter);
            window.Explorer.SelectedNode = tables;
            Update(window);

            FilterSettingsDialog? capturedDialog = null;
            window.ShowFilterSettingsDialog = dialog =>
            {
                capturedDialog = dialog;
                dialog.Show(window);
                Update(dialog);

                Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
                Update(window);
                Update(dialog);
                SaveControl(dialog, Path.Combine(captureDir, "O-24-dialog-light.png"));
                SaveControl(window, Path.Combine(captureDir, "O-24-tree-light.png"));

                Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
                Update(window);
                Update(dialog);
                SaveControl(dialog, Path.Combine(captureDir, "O-24-dialog-dark.png"));
                SaveControl(window, Path.Combine(captureDir, "O-24-tree-dark.png"));

                dialog.Close();
                Application.Current.RequestedThemeVariant = ThemeVariant.Default;
                return Task.FromResult<ObjectExplorerFolderFilter?>(null);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);
            Assert.NotNull(capturedDialog);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE005_8_11_CreationDateBetweenEditorsAndInvalidDateRejection()
    {
        var session = new FilterFakeSession();
        var window = CreateWindow();
        window.Show();
        try
        {
            var (_, tables) = await ConnectToTablesFolderAsync(window, session);
            window.Explorer.SelectedNode = tables;
            Update(window);

            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);

                // Rows per OE-005 §5 (Durability Type / Is Memory Optimized are out of scope).
                Assert.Equal("Owner", FindByName<TextBlock>(dialog, "FilterProperty_Owner").Text);
                Assert.Equal("Creation Date", FindByName<TextBlock>(dialog, "FilterProperty_CreationDate").Text);
                var ownerOp = FindByName<ComboBox>(dialog, "FilterOperator_Owner");
                Assert.Equal(["Equals", "Does not equal"], ownerOp.Items.Select(i => i!.ToString()));
                Assert.Equal("Equals", ownerOp.SelectedItem!.ToString());

                var dateOp = FindByName<ComboBox>(dialog, "FilterOperator_CreationDate");
                Assert.Equal(
                    ["Equals", "Less than", "Less than or equal", "Greater than", "Greater than or equal", "Between", "Not between"],
                    dateOp.Items.Select(i => i!.ToString()));
                var firstDate = FindByName<CalendarDatePicker>(dialog, "FilterValue_CreationDate");
                var secondDate = FindByName<CalendarDatePicker>(dialog, "FilterSecondValue_CreationDate");
                Assert.False(secondDate.IsVisible);

                // Between shows a second date editor.
                dateOp.SelectedIndex = 5;
                Update(dialog);
                Assert.True(secondDate.IsVisible);

                // OE-005 #11: an invalid date is rejected on OK with a message.
                var clearBtn = FindByName<Button>(dialog, "ClearFilterButton");
                // Typed into the picker's text box, then focus leaves it, as when the user clicks OK.
                var firstText = firstDate.GetVisualDescendants().OfType<TextBox>().First();
                var secondText = secondDate.GetVisualDescendants().OfType<TextBox>().First();
                firstText.Focus();
                firstText.Text = "2026-02-30";
                secondText.Focus();
                secondText.Text = "2026-03-31";
                FindByName<Button>(dialog, "OkButton").Focus();
                Update(dialog);
                Assert.True(clearBtn.IsEnabled);
                Assert.False(dialog.TryBuildFilter(out _));
                Assert.Equal("Enter a valid date.", FindByName<TextBlock>(dialog, "FilterDescriptionText").Text);
                FindByName<Button>(dialog, "OkButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Update(dialog);
                Assert.True(dialog.IsVisible);

                firstText.Text = "2026-03-01";
                Update(dialog);
                Assert.True(dialog.TryBuildFilter(out var result));
                var criterion = Assert.Single(result.Criteria);
                Assert.Equal(
                    new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2026-03-01", "2026-03-31"),
                    criterion);

                dialog.Close();
                return Task.FromResult<ObjectExplorerFolderFilter?>(result);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);

            // OE-005 #8: only tables created between the two dates (inclusive days) remain.
            Assert.Equal("Tables (filtered)", tables.Text);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "Sales.CustomerOrder", "Sales.Invoice"],
                tables.Children.Select(c => c.Text).ToArray());

            // Reopening pre-fills both dates and the Between operator; Clear Filter empties them.
            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);

                var dateOp = FindByName<ComboBox>(dialog, "FilterOperator_CreationDate");
                var firstDate = FindByName<CalendarDatePicker>(dialog, "FilterValue_CreationDate");
                var secondDate = FindByName<CalendarDatePicker>(dialog, "FilterSecondValue_CreationDate");
                Assert.Equal("Between", dateOp.SelectedItem!.ToString());
                Assert.True(secondDate.IsVisible);
                Assert.Equal(new DateTime(2026, 3, 1), firstDate.SelectedDate);
                Assert.Equal(new DateTime(2026, 3, 31), secondDate.SelectedDate);

                // OE-005 #11: replacing a pre-filled date with an invalid one is still rejected on OK
                // (the picker would otherwise revert to the old date when focus leaves).
                var firstText = firstDate.GetVisualDescendants().OfType<TextBox>().First();
                firstText.Focus();
                firstText.Text = "not a date";
                FindByName<Button>(dialog, "OkButton").Focus();
                Update(dialog);
                Assert.Equal("not a date", firstText.Text);
                Assert.False(dialog.TryBuildFilter(out _));

                dialog.ClearAllCriteria();
                Update(dialog);
                Assert.Null(firstDate.SelectedDate);
                Assert.Equal("Equals", dateOp.SelectedItem!.ToString());
                Assert.False(secondDate.IsVisible);
                Assert.False(FindByName<Button>(dialog, "ClearFilterButton").IsEnabled);
                Assert.True(dialog.BuildFilter().IsEmpty);

                dialog.Close();
                return Task.FromResult<ObjectExplorerFolderFilter?>(null);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE005_CaptureCreationDateFilterScreenshotsWhenRequested()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O25_DIR");
        if (string.IsNullOrWhiteSpace(captureDir))
            return;

        Directory.CreateDirectory(captureDir);

        var window = CreateWindow();
        window.Show();
        try
        {
            var (_, tables) = await ConnectToTablesFolderAsync(window, new FilterFakeSession());
            await window.Explorer.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "50%"),
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.DoesNotEqual, "dbo"),
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2026-03-01", "2026-03-31")
            ]));
            window.Explorer.SelectedNode = tables;
            Update(window);

            window.ShowFilterSettingsDialog = dialog =>
            {
                dialog.Show(window);
                Update(dialog);
                foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    Update(dialog);
                    SaveControl(dialog, Path.Combine(captureDir, $"O-25-dialog-{suffix}.png"));
                }

                FindByName<CalendarDatePicker>(dialog, "FilterValue_CreationDate")
                    .GetVisualDescendants().OfType<TextBox>().First().Text = "2026-02-30";
                Update(dialog);
                dialog.TryBuildFilter(out _);
                Update(dialog);
                SaveControl(dialog, Path.Combine(captureDir, "O-25-invalid-date-dark.png"));

                dialog.Close();
                Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
                return Task.FromResult<ObjectExplorerFolderFilter?>(null);
            };

            window.Commands["FilterObjectExplorer"].Execute(null);
            await FlushAsync(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static MainWindow CreateWindow() =>
        new()
        {
            Width = 1000,
            Height = 640
        };

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Tables)> ConnectToTablesFolderAsync(
        MainWindow window,
        FilterFakeSession session)
    {
        var (root, _) = window.Explorer.ConnectServer(session);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await window.Explorer.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.ExpandNodeAsync(tables);
        Update(window);

        var view = window.GetVisualDescendants().OfType<ObjectExplorerView>().First();
        return (view, tables);
    }

    private static T FindByName<T>(Visual root, string name) where T : Control =>
        Assert.Single(root.GetVisualDescendants().OfType<T>(), c => c.Name == name);

    private static void Update(TopLevel window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task FlushAsync(TopLevel window)
    {
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void SaveControl(TopLevel window, string path)
    {
        var width = Math.Max(1, (int)Math.Ceiling(window.Bounds.Width > 0 ? window.Bounds.Width : window.Width));
        var height = Math.Max(1, (int)Math.Ceiling(window.Bounds.Height > 0 ? window.Bounds.Height : window.Height));
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private sealed class FilterFakeSession : IServerSession
    {
        private static readonly TableCatalogEntry[] AllTables =
        [
            new("dbo", "Customer", 1, false, new DateTime(2026, 1, 10, 9, 30, 0)),
            new("Sales", "CustomerOrder", 2, false, new DateTime(2026, 3, 1, 0, 0, 0)),
            new("Sales", "Invoice", 3, false, new DateTime(2026, 3, 31, 23, 59, 0)),
            new("dbo", "AuditLog", 4, false, new DateTime(2026, 5, 1, 8, 0, 0))
        ];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabasesFolderChildren([new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")]))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Database:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Tables:
                    var filtered = node.Filter is { HasActiveCriteria: true } filter
                        ? AllTables.Where(t => filter.Matches(t.Name, t.SchemaName, createDate: t.CreateDate))
                        : AllTables;
                    foreach (var d in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(node.DatabaseName!, filtered))
                        onChild(d);
                    break;
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
