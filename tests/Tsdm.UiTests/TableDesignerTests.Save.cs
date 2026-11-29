using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task DLG008_5_SetPrimaryKeyPutsKeyGlyphOnRowAndUnchecksAllowNulls()
    {
        var window = CreateWindow(new TableDesignerFakeConnection());
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, new TableDesignerFakeConnection());
            view.Model.CommitColumnName(0, "CustomerId");
            view.Model.CommitDataType(0, "int");
            view.Model.CommitColumnName(1, "Name");
            view.Model.SelectRow(0);
            Update(window);
            Assert.True(GetAllowNullsCheckBox(view, 0).IsChecked);

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var designerMenu = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "TableDesignerMenu");
            var primaryKey = Assert.Single(designerMenu.Items.OfType<MenuItem>(), item => item.Name == "PrimaryKey");
            designerMenu.IsSubMenuOpen = true;
            Update(window);
            Assert.Equal("Set Primary Key", primaryKey.Header);
            Assert.True(primaryKey.Command!.CanExecute(null));
            designerMenu.IsSubMenuOpen = false;

            primaryKey.Command.Execute(null);
            Update(window);

            var glyphs = view.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                .Where(path => path.Name == "PrimaryKeyGlyph").ToArray();
            Assert.True(glyphs[0].IsVisible);
            Assert.False(glyphs[1].IsVisible);
            Assert.False(GetAllowNullsCheckBox(view, 0).IsChecked);
            Assert.True(GetAllowNullsCheckBox(view, 1).IsChecked);
            Assert.True(view.Model.Rows[0].IsPrimaryKey);

            // The current row is now the key, so the menu offers Remove Primary Key.
            designerMenu.IsSubMenuOpen = true;
            Update(window);
            Assert.Equal("Remove Primary Key", primaryKey.Header);
            designerMenu.IsSubMenuOpen = false;
            primaryKey.Command.Execute(null);
            Update(window);
            Assert.False(glyphs[0].IsVisible);
            Assert.Empty(view.Model.PrimaryKeyColumns);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_WarnOnNullPrimaryKeysAsksBeforeSettingKey()
    {
        var temp = Directory.CreateTempSubdirectory("tsdm-d28-");
        var settings = new SettingsStore(AppPaths.Resolve(temp.FullName, _ => null), _ => { });
        settings.Set(SettingsStore.DesignerWarnOnNullPrimaryKeys, true);
        var window = new MainWindow(settings: settings) { Width = 1120, Height = 720 };
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, new TableDesignerFakeConnection());
            view.Model.CommitColumnName(0, "Id");
            view.Model.SelectRow(0);
            Update(window);

            window.Commands["PrimaryKey"].Execute(null);
            var dialog = await WaitForDialogAsync(window, "TableDesignerConfirmDialog");
            ClickButton(dialog, "No");
            await WaitUntilAsync(window, () => !dialog.IsVisible);
            Assert.False(view.Model.Rows[0].IsPrimaryKey);
            Assert.True(view.Model.Rows[0].AllowNulls);

            window.Commands["PrimaryKey"].Execute(null);
            dialog = await WaitForDialogAsync(window, "TableDesignerConfirmDialog");
            ClickButton(dialog, "Yes");
            await WaitUntilAsync(window, () => view.Model.Rows[0].IsPrimaryKey);
            Assert.False(view.Model.Rows[0].AllowNulls);
        }
        finally
        {
            window.Close();
            temp.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG008_7_CtrlSOnNewTableAsksForNameThenCreatesTableAndUpdatesTitleAndTablesFolder()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new FakeTableDesignerSession(connection);
        var window = CreateWindow(connection);
        string? openedDatabase = null;
        window.OpenTableDesignerSession = (_, database, _) =>
        {
            openedDatabase = database;
            return Task.FromResult<ITableDesignerSession>(session);
        };
        window.Show();
        try
        {
            var (_, tablesFolder) = await ConnectAndExpandTablesAsync(window, connection);
            await window.Explorer.ExpandNodeAsync(tablesFolder);
            Assert.Equal(1, connection.TablesLoads);
            Assert.Empty(tablesFolder.Children);

            var view = await OpenNewDesignerAsync(window, connection);
            var tab = Assert.IsType<Document>(GetDocumentDock(window).ActiveDockable);
            view.Model.CommitColumnName(0, "CustomerId");
            view.Model.CommitDataType(0, "int");
            view.Model.SelectRow(0);
            view.Model.TogglePrimaryKey();
            view.Model.CommitColumnName(1, "Name");
            view.Model.CommitDataType(1, "nvarchar(50)");
            Update(window);
            Assert.True(tab.IsModified);

            var nameBox = GetColumnNameBox(view, 1);
            Assert.True(nameBox.Focus());
            window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
            var dialog = Assert.IsType<ChooseNameDialog>(await WaitForDialogAsync(window, "ChooseNameDialog"));
            Assert.Equal("Choose Name", dialog.Title);
            Assert.Equal("Table_1", dialog.NameInput.Text);

            dialog.NameInput.Text = "Customers";
            ClickButton(dialog, "Ok");
            await WaitUntilAsync(window, () => !tab.IsModified && tablesFolder.Children.Count == 1);

            Assert.Equal("Sales", openedDatabase);
            Assert.Equal(2, session.Batches.Count);
            Assert.StartsWith("CREATE TABLE dbo.Customers\n", session.Batches[0], StringComparison.Ordinal);
            Assert.Equal("ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (CustomerId)\n",
                session.Batches[1]);
            Assert.Equal(30, session.CommandTimeout);
            Assert.True(session.Disposed);
            Assert.Equal("srv01.Sales - dbo.Customers", tab.Title);
            Assert.False(view.Model.IsNewTable);
            Assert.Equal(2, connection.TablesLoads);
            Assert.Equal("dbo.Customers", tablesFolder.Children[0].BaseText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_7_CancelInChooseNameOrFailedCreateKeepsDesignerModified()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new FakeTableDesignerSession(connection) { Failure = new InvalidOperationException("There is already an object named 'Customers'.") };
        var window = CreateWindow(connection);
        window.OpenTableDesignerSession = (_, _, _) => Task.FromResult<ITableDesignerSession>(session);
        window.Show();
        try
        {
            var view = await OpenNewDesignerAsync(window, connection);
            var tab = Assert.IsType<Document>(GetDocumentDock(window).ActiveDockable);
            view.Model.CommitColumnName(0, "Id");
            Update(window);

            window.Commands["SaveDocument"].Execute(null);
            var dialog = await WaitForDialogAsync(window, "ChooseNameDialog");
            ClickButton(dialog, "Cancel");
            await WaitUntilAsync(window, () => !dialog.IsVisible);
            Assert.True(tab.IsModified);
            Assert.Empty(session.Batches);

            window.Commands["SaveDocument"].Execute(null);
            dialog = Assert.IsType<ChooseNameDialog>(await WaitForDialogAsync(window, "ChooseNameDialog"));
            ((ChooseNameDialog)dialog).NameInput.Text = "Customers";
            ClickButton(dialog, "Ok");
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());

            Assert.Single(session.Batches);
            Assert.True(tab.IsModified);
            Assert.True(view.Model.IsNewTable);
            Assert.Equal("srv01.Sales - dbo.Table_1", tab.Title);
            Assert.True(session.Disposed);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_12_ClosingModifiedDesignerPromptsToSave()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new FakeTableDesignerSession(connection);
        var window = CreateWindow(connection);
        window.OpenTableDesignerSession = (_, _, _) => Task.FromResult<ITableDesignerSession>(session);
        window.Show();
        try
        {
            var dock = GetDocumentDock(window);
            var view = await OpenNewDesignerAsync(window, connection);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);

            // An unmodified designer closes without a prompt.
            dock.Factory!.CloseDockable(tab);
            await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(tab));
            Assert.Empty(window.OwnedWindows.OfType<SaveChangesDialog>());

            view = await OpenNewDesignerAsync(window, connection);
            tab = Assert.IsType<Document>(dock.ActiveDockable);
            view.Model.CommitColumnName(0, "Id");
            Update(window);

            dock.Factory!.CloseDockable(tab);
            var prompt = await WaitForDialogAsync(window, "SaveChangesDialog");
            var list = Assert.Single(prompt.GetVisualDescendants().OfType<ListBox>(), l => l.Name == "ModifiedDocumentsList");
            Assert.Equal(["srv01.Sales - dbo.Table_2*"], list.ItemsSource!.Cast<string>().ToArray());
            ClickButton(prompt, "Cancel");
            await WaitUntilAsync(window, () => !prompt.IsVisible);
            Assert.Contains(tab, dock.VisibleDockables!);
            Assert.True(tab.IsModified);

            // Save asks for the name, creates the table and closes the tab.
            dock.Factory!.CloseDockable(tab);
            prompt = await WaitForDialogAsync(window, "SaveChangesDialog");
            ClickButton(prompt, "Save");
            var chooseName = Assert.IsType<ChooseNameDialog>(await WaitForDialogAsync(window, "ChooseNameDialog"));
            chooseName.NameInput.Text = "Orders";
            ClickButton(chooseName, "Ok");
            await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(tab));
            Assert.StartsWith("CREATE TABLE dbo.Orders\n", Assert.Single(session.Batches), StringComparison.Ordinal);

            // Don't Save closes without creating anything.
            view = await OpenNewDesignerAsync(window, connection);
            tab = Assert.IsType<Document>(dock.ActiveDockable);
            view.Model.CommitColumnName(0, "Id");
            Update(window);
            dock.Factory!.CloseDockable(tab);
            prompt = await WaitForDialogAsync(window, "SaveChangesDialog");
            ClickButton(prompt, "DontSave");
            await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(tab));
            Assert.Single(session.Batches);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D28_CapturePrimaryKeyAndChooseNameScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D28_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        foreach (var (theme, suffix) in new[] { (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark") })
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
                view.Model.SelectRow(0);
                view.Model.TogglePrimaryKey();
                view.Model.SelectRow(1);
                Update(window);
                Save(window, new Avalonia.PixelSize(1040, 720), Path.Combine(outputDir, $"D-28-primary-key-{suffix}.png"));

                window.Commands["SaveDocument"].Execute(null);
                var dialog = await WaitForDialogAsync(window, "ChooseNameDialog");
                dialog.RequestedThemeVariant = theme;
                Update(dialog);
                Save(dialog, new Avalonia.PixelSize((int)dialog.Bounds.Width, (int)dialog.Bounds.Height),
                    Path.Combine(outputDir, $"D-28-choose-name-{suffix}.png"));
                ClickButton(dialog, "Cancel");
                Update(window);
            }
            finally
            {
                window.Close();
            }
        }

        static void Save(Window target, Avalonia.PixelSize size, string path)
        {
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Avalonia.Vector(96, 96));
            bitmap.Render(target);
            bitmap.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static async Task<Window> WaitForDialogAsync(MainWindow window, string name)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.Any(w => w.Name == name && w.IsVisible));
        return Assert.Single(window.OwnedWindows, w => w.Name == name && w.IsVisible);
    }

    private static void ClickButton(Window dialog, string buttonName)
    {
        var button = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == buttonName);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 300; i++)
        {
            Update(window);
            if (condition())
                return;
            await Task.Delay(10);
        }

        Update(window);
        Assert.True(condition());
    }

    private sealed class FakeTableDesignerSession(TableDesignerFakeConnection connection) : ITableDesignerSession
    {
        public List<string> Batches { get; } = [];
        public int? CommandTimeout { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? Failure { get; init; }

        public Task<TableDesignerTable?> LoadTableAsync(string schemaName, string tableName,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<TableDesignerRecreationSource?> LoadRecreationSourceAsync(string schemaName, string tableName,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<string, string>> SaveChangesAsync(
            string schemaName, string tableName, IReadOnlyList<string> batches, int? commandTimeoutSeconds,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ExecuteInTransactionAsync(IReadOnlyList<string> batches, int? commandTimeoutSeconds,
            CancellationToken cancellationToken = default)
        {
            Disposed = false;
            CommandTimeout = commandTimeoutSeconds;
            Batches.AddRange(batches);
            if (Failure != null)
                throw Failure;
            var created = System.Text.RegularExpressions.Regex.Match(batches[0], @"^CREATE TABLE dbo\.(\S+)");
            connection.Tables.Add(created.Groups[1].Value);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
