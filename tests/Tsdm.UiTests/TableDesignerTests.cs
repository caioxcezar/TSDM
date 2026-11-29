using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task DLG008_1_TablesNewTableOpensTabWithTitleAndThreeColumnGrid()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (explorerView, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
            var menuItems = explorerView.BuildNodeContextMenuItems(tablesFolder).OfType<MenuItem>().ToArray();
            var newMenu = Assert.Single(menuItems, item => item.Name == "ObjectExplorerNew");
            var tableItem = Assert.Single(newMenu.Items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerNewTableSubitem");

            window.Explorer.SelectedNode = tablesFolder;
            window.Commands.Refresh();
            Assert.True(tableItem.Command!.CanExecute(null));
            tableItem.Command.Execute(null);
            Update(window);

            var dock = GetDocumentDock(window);
            var active = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("srv01.Sales - dbo.Table_1", active.Title);
            Assert.False(active.IsModified);

            // Table Designer menu is visible while Query menu is hidden.
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var visibleMenus = menu.Items.OfType<MenuItem>()
                .Where(item => item.IsVisible)
                .Select(item => item.Name)
                .ToArray();
            Assert.Contains("TableDesignerMenu", visibleMenus);
            Assert.DoesNotContain("QueryMenu", visibleMenus);

            // Three-column grid headers and one empty placeholder row.
            var view = Assert.IsType<TableDesignerView>(active.Content);
            Assert.Equal("Column Name", Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TableDesignerColumnNameHeader").Text);
            Assert.Equal("Data Type", Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TableDesignerDataTypeHeader").Text);
            Assert.Equal("Allow Nulls", Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TableDesignerAllowNullsHeader").Text);
            Assert.Equal(1, view.RowCount);
            Assert.Empty(view.Model.DefinedColumns);

            // Opening a second new table increments the per-session table number.
            tableItem.Command.Execute(null);
            Update(window);
            var second = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("srv01.Sales - dbo.Table_2", second.Title);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_2_TypingColumnNameAndTabbingFillsNchar10AndChecksAllowNulls()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
            window.Explorer.SelectedNode = tablesFolder;
            window.Commands.Refresh();
            window.Commands[ObjectExplorerContextMenuBuilder.NewTableCommandName].Execute(null);
            Update(window);

            var dock = GetDocumentDock(window);
            var active = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<TableDesignerView>(active.Content);

            var nameBox = GetColumnNameBox(view, 0);
            Assert.True(nameBox.Focus());
            nameBox.Text = "CustomerName";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);

            Assert.Equal(2, view.RowCount);
            Assert.Equal("CustomerName", view.Model.Rows[0].ColumnName);
            Assert.Equal("nchar(10)", view.Model.Rows[0].DataType);
            Assert.True(view.Model.Rows[0].AllowNulls);
            Assert.True(active.IsModified);

            var typeBox = GetDataTypeBox(view, 0);
            var allowNulls = GetAllowNullsCheckBox(view, 0);
            Assert.Equal("nchar(10)", typeBox.Text);
            Assert.True(allowNulls.IsChecked);
            Assert.True(typeBox.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_3_DataTypeListHasStandardTypesAndAcceptsTypedVarchar120()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
            window.Explorer.SelectedNode = tablesFolder;
            window.Commands.Refresh();
            window.Commands[ObjectExplorerContextMenuBuilder.NewTableCommandName].Execute(null);
            Update(window);

            var dock = GetDocumentDock(window);
            var active = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<TableDesignerView>(active.Content);

            var nameBox = GetColumnNameBox(view, 0);
            nameBox.Focus();
            nameBox.Text = "Email";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);

            var typeBox = GetDataTypeBox(view, 0);
            Assert.True(typeBox.IsFocused);

            // Alt+Down opens the standard Data Type list.
            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
            Update(window);

            var popup = GetDataTypePopup(view, 0);
            var list = Assert.IsType<ListBox>(Assert.IsType<Border>(popup.Child).Child);
            Assert.True(popup.IsOpen);
            var items = list.ItemsSource!.Cast<string>().ToArray();
            Assert.Equal(TableDesignerDataTypeCatalog.StandardTypes, items);
            Assert.Contains("nchar(10)", items);
            Assert.Contains("nvarchar(50)", items);
            Assert.Contains("nvarchar(MAX)", items);
            Assert.Contains("decimal(18, 0)", items);
            Assert.Contains("varchar(50)", items);

            // Escape closes the drop-down, then typing varchar(120) and tabbing commits it.
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Update(window);
            Assert.False(popup.IsOpen);

            typeBox.Text = "varchar(120)";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);

            Assert.Equal("varchar(120)", view.Model.Rows[0].DataType);
            Assert.Equal("varchar(120)", typeBox.Text);
            Assert.True(GetAllowNullsCheckBox(view, 0).IsFocused);

            // Tabbing from Allow Nulls moves to row 2's Column Name cell.
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);
            Assert.True(GetColumnNameBox(view, 1).IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_InvalidDataTypeRevertsAndRaisesValidationFailed()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
            window.Explorer.SelectedNode = tablesFolder;
            window.Commands.Refresh();
            window.Commands[ObjectExplorerContextMenuBuilder.NewTableCommandName].Execute(null);
            Update(window);

            var dock = GetDocumentDock(window);
            var active = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<TableDesignerView>(active.Content);

            TableDesignerEditResult? lastError = null;
            view.ValidationFailed += error => lastError = error;

            var nameBox = GetColumnNameBox(view, 0);
            nameBox.Focus();
            nameBox.Text = "Amount";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);

            var typeBox = GetDataTypeBox(view, 0);
            typeBox.Text = "bogus_type(99)";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);

            Assert.NotNull(lastError);
            Assert.Equal(TableDesignerEditErrorKind.InvalidDataType, lastError!.ErrorKind);
            Assert.Equal("nchar(10)", view.Model.Rows[0].DataType);
            Assert.Equal("nchar(10)", typeBox.Text);

            // Close the modal validation ErrorDialog opened by TableDesignerDocument.
            foreach (var owned in window.OwnedWindows.ToArray())
                owned.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D26_CaptureTableDesignerScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D26_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "D-26-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "D-26-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string outputPath)
        {
            var connection = new TableDesignerFakeConnection();
            var window = new MainWindow
            {
                Width = 1040,
                Height = 620,
                RequestedThemeVariant = theme
            };
            window.Show();
            try
            {
                var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
                window.Explorer.SelectedNode = tablesFolder;
                window.Commands.Refresh();
                window.Commands[ObjectExplorerContextMenuBuilder.NewTableCommandName].Execute(null);
                Update(window);

                var dock = GetDocumentDock(window);
                var active = Assert.IsType<Document>(dock.ActiveDockable);
                var view = Assert.IsType<TableDesignerView>(active.Content);

                view.Model.CommitColumnName(0, "CustomerId");
                view.Model.CommitDataType(0, "int");
                view.Model.SetAllowNulls(0, false);

                view.Model.CommitColumnName(1, "Name");
                view.Model.CommitDataType(1, "nvarchar(50)");

                view.Model.CommitColumnName(2, "Email");
                view.Model.CommitDataType(2, "varchar(120)");

                view.Model.CommitColumnName(3, "Notes");
                Update(window);

                var typeBox = GetDataTypeBox(view, 2);
                typeBox.Focus();
                window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.Alt);
                Update(window);

                using var bitmap = new RenderTargetBitmap(new PixelSize(1040, 620), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(outputPath, new PngBitmapEncoderOptions());
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public async Task DLG008_4_SelectingRowShowsColumnPropertiesWithGeneralAndTableDesigner()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, connection);
            view.Model.CommitColumnName(0, "CustomerId");
            view.Model.CommitDataType(0, "int");
            view.Model.CommitColumnName(1, "Name");
            view.Model.CommitDataType(1, "nvarchar(50)");
            Update(window);

            var tab = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "TableDesignerColumnPropertiesTab");
            Assert.Equal("Column Properties", tab.Text);

            Click(window, view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowSelector").ElementAt(1));
            Update(window);

            var list = Assert.Single(view.ColumnPropertiesGrid.GetVisualDescendants().OfType<ListBox>());
            var items = list.Items.ToArray();
            Assert.Equal(new[] { "(General)", "Table Designer" }, items.OfType<PropertyCategory>().Select(c => c.Label));
            var general = items.TakeWhile(item => item is not PropertyCategory { Id: "TableDesigner" }).OfType<PropertyGridEntry>();
            Assert.Equal(new[] { "(Name)", "Allow Nulls", "Data Type", "Default Value or Binding", "Length", "Precision", "Scale" },
                general.Select(e => e.Label));
            Assert.Equal("Name", PropertyText(view, "(Name)").Text);
            Assert.Equal("50", PropertyText(view, "Length").Text);
            Assert.Equal("nvarchar(50)", PropertyText(view, "Condensed Data Type").Text);
            var entries = items.OfType<PropertyGridEntry>().Select(e => e.Id).ToList();
            Assert.Equal(entries.IndexOf("IdentitySpecification") + 1, entries.IndexOf("IsIdentity"));

            // Editing Length in Column Properties updates the grid's Data Type cell.
            var length = PropertyText(view, "Length");
            Click(window, length);
            length.SelectAll();
            window.KeyTextInput("120");
            Assert.Equal("nvarchar(50)", view.Model.Rows[1].DataType);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Update(window);
            Assert.Equal("nvarchar(120)", view.Model.Rows[1].DataType);
            Assert.Equal("nvarchar(120)", GetDataTypeBox(view, 1).Text);
            Assert.Equal("nvarchar(120)", PropertyText(view, "Condensed Data Type").Text);

            // Selecting another row follows it; the empty new-column row shows nothing.
            Click(window, view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowSelector").ElementAt(0));
            Update(window);
            Assert.Equal("CustomerId", PropertyText(view, "(Name)").Text);
            Click(window, view.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "RowSelector").ElementAt(2));
            Update(window);
            Assert.Empty(view.ColumnPropertyEntries);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_6_SettingIsIdentityYesOnIntColumnScriptsIdentity11()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, connection);
            var nameBox = GetColumnNameBox(view, 0);
            nameBox.Focus();
            nameBox.Text = "CustomerId";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            GetDataTypeBox(view, 0).Text = "int";
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Update(window);
            Assert.True(GetAllowNullsCheckBox(view, 0).IsChecked);

            var identity = PropertyEditor<ComboBox>(view, "(Is Identity)");
            Assert.Equal("No", identity.SelectedValue);
            identity.SelectedValue = "Yes";
            Update(window);

            Assert.True(view.Model.Rows[0].IsIdentity);
            Assert.False(GetAllowNullsCheckBox(view, 0).IsChecked);
            Assert.Equal("Yes", PropertyText(view, "Identity Specification").Text);
            Assert.Equal("1", PropertyText(view, "Identity Seed").Text);
            Assert.Equal("1", PropertyText(view, "Identity Increment").Text);
            Assert.Contains("CustomerId int NOT NULL IDENTITY (1, 1)", TableDesignerScript.CreateTable(view.Model), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_F6SwitchesBetweenColumnGridAndColumnProperties()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, connection);
            view.Model.CommitColumnName(0, "CustomerId");
            Update(window);
            var nameBox = GetColumnNameBox(view, 0);
            nameBox.Focus();
            Update(window);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(view.ColumnPropertiesGrid.IsKeyboardFocusWithin);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(nameBox.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D27_CaptureColumnPropertiesScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D27_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        foreach (var (theme, file) in new[] { (ThemeVariant.Light, "D-27-light.png"), (ThemeVariant.Dark, "D-27-dark.png") })
        {
            var window = new MainWindow { Width = 1040, Height = 720, RequestedThemeVariant = theme };
            window.Show();
            try
            {
                var view = await OpenNewDesignerAsync(window, new TableDesignerFakeConnection());
                view.Model.CommitColumnName(0, "CustomerId");
                view.Model.CommitDataType(0, "int");
                view.Model.SetIsIdentity(0, true);
                view.Model.CommitColumnName(1, "Name");
                view.Model.CommitDataType(1, "nvarchar(50)");
                view.Model.CommitColumnName(2, "CreatedAt");
                view.Model.CommitDataType(2, "datetime2(7)");
                view.Model.SelectRow(0);
                Update(window);

                using var bitmap = new RenderTargetBitmap(new PixelSize(1040, 720), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(outputDir, file), new PngBitmapEncoderOptions());
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static async Task<TableDesignerView> OpenNewDesignerAsync(MainWindow window, TableDesignerFakeConnection connection)
    {
        var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
        window.Explorer.SelectedNode = tablesFolder;
        window.Commands.Refresh();
        window.Commands[ObjectExplorerContextMenuBuilder.NewTableCommandName].Execute(null);
        Update(window);
        var active = Assert.IsType<Document>(GetDocumentDock(window).ActiveDockable);
        return Assert.IsType<TableDesignerView>(active.Content);
    }

    private static TextBox PropertyText(TableDesignerView view, string label) => PropertyEditor<TextBox>(view, label);

    private static T PropertyEditor<T>(TableDesignerView view, string label) where T : Control
    {
        var list = Assert.Single(view.ColumnPropertiesGrid.GetVisualDescendants().OfType<ListBox>());
        list.ScrollIntoView(Assert.Single(list.Items.OfType<PropertyGridEntry>(), e => e.Label == label));
        Update(Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel(view)));
        return Assert.Single(view.ColumnPropertiesGrid.GetVisualDescendants().OfType<T>(), t => AutomationProperties.GetName(t) == label);
    }

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
        Update(window);
    }

    private static MainWindow CreateWindow(IObjectExplorerConnection connection) =>
        new()
        {
            Width = 1120,
            Height = 720
        };

    private static async Task<(ObjectExplorerView ExplorerView, ObjectExplorerNode TablesFolder)>
        ConnectAndExpandTablesAsync(MainWindow window, TableDesignerFakeConnection connection)
    {
        Update(window);
        var (serverRoot, _) = window.Explorer.ConnectServer(connection);
        var databases = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databases);
        var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
        await window.Explorer.ExpandNodeAsync(sales);
        var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        Update(window);
        var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        return (explorerView, tables);
    }

    private static DocumentDock GetDocumentDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        return Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));
    }

    private static TextBox GetColumnNameBox(TableDesignerView view, int row) =>
        view.GetVisualDescendants().OfType<TextBox>().Where(t => t.Name == "ColumnNameBox").ElementAt(row);

    private static TextBox GetDataTypeBox(TableDesignerView view, int row) =>
        view.GetVisualDescendants().OfType<TextBox>().Where(t => t.Name == "DataTypeBox").ElementAt(row);

    private static CheckBox GetAllowNullsCheckBox(TableDesignerView view, int row) =>
        view.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Name == "AllowNullsCheckBox").ElementAt(row);

    private static Popup GetDataTypePopup(TableDesignerView view, int row) =>
        view.GetLogicalDescendants().OfType<Popup>().Where(p => p.Name == "DataTypePopup").ElementAt(row);

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class TableDesignerFakeConnection : IObjectExplorerConnection
    {
        /// <summary>Tables listed under Sales ▸ Tables; each load of that folder increments <see cref="TablesLoads"/>.</summary>
        public List<string> Tables { get; } = [];
        public ObjectExplorerNodeKind TableKind { get; init; } = ObjectExplorerNodeKind.Table;
        public int TablesLoads { get; private set; }

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4175.1", "sa", "master");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "db:Sales",
                    Text: "Sales",
                    Kind: ObjectExplorerNodeKind.Database,
                    FolderKind: ObjectExplorerFolderKind.Database,
                    HasLazyChildren: true,
                    DatabaseName: "Sales"));
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Database && node.DatabaseName == "Sales")
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "tables:Sales",
                    Text: "Tables",
                    Kind: ObjectExplorerNodeKind.Folder,
                    FolderKind: ObjectExplorerFolderKind.Tables,
                    LabelKey: "ObjectExplorerTables",
                    HasLazyChildren: true,
                    DatabaseName: "Sales"));
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
            {
                TablesLoads++;
                foreach (var table in Tables)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        Key: $"table:Sales.dbo.{table}",
                        Text: $"dbo.{table}",
                        Kind: TableKind,
                        FolderKind: ObjectExplorerFolderKind.Table,
                        DatabaseName: "Sales",
                        SchemaName: "dbo",
                        ObjectName: table));
                }
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
