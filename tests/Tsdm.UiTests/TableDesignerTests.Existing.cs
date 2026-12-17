using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task DLG008_DesignShowsSpinnerWhileMetadataLoads()
    {
        var connection = new TableDesignerFakeConnection();
        var load = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new ExistingDesignerSession { BeforeLoad = load.Task };
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            await StartExistingDesignerAsync(window, connection, session);
            var dock = GetDocumentDock(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("srv01.Sales - dbo.Customers", tab.Title);
            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<Border>()
                .Any(control => control.Name == "TableDesignerLoading" && control.IsEffectivelyVisible));
            Assert.True(session.LoadStarted);
            Assert.False(window.Commands["SaveDocument"].CanExecute(null));

            load.SetResult();
            await WaitUntilAsync(window, () => tab.GetValue(TableDesignerDocument.StateProperty)?.View is { } view
                && view.GetVisualDescendants().OfType<TextBox>().Any(control => control.Name == "ColumnNameBox"));
            Assert.Same(tab, dock.ActiveDockable);
            Assert.Equal("CustomerId", GetColumnNameBox(tab.GetValue(TableDesignerDocument.StateProperty)!.View, 0).Text);
        }
        finally
        {
            load.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SH006_RestoreClosedTableDesignerRequiresCurrentConnection(bool reconnect)
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var originalRoot = Assert.Single(window.Explorer.Roots);
            window.Commands["CloseDocument"].Execute(null);
            window.Explorer.SelectedNode = originalRoot;
            window.Commands["DisconnectObjectExplorer"].Execute(null);
            Assert.Empty(window.Explorer.Roots);

            var reconnectedRoot = reconnect
                ? window.Explorer.ConnectServer(new TableDesignerFakeConnection()).Node
                : null;
            window.Explorer.SelectedNode = null;
            var reconnectedSession = new ExistingDesignerSession();
            var requestedRoots = new List<ObjectExplorerNode>();
            window.OpenTableDesignerSession = (root, database, _) =>
            {
                Assert.Equal("Sales", database);
                requestedRoots.Add(root);
                return Task.FromResult<ITableDesignerSession>(reconnectedSession);
            };
            var restore = window.Commands["RestoreClosedTab"];
            Assert.True(restore.CanExecute(null));
            restore.Execute(null);

            var dock = GetDocumentDock(window);
            if (!reconnect)
            {
                Assert.Empty(requestedRoots);
                Assert.False(reconnectedSession.LoadStarted);
                Assert.Null(dock.ActiveDockable);
                var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
                Assert.Equal("Restore Closed Tab", dialog.Title);
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text =>
                    text.Text == "Could not reopen this tab because the connection to srv01 is closed.");
                dialog.Close();
                await WaitUntilAsync(window, () => restore.CanExecute(null));
                reconnectedRoot = window.Explorer.ConnectServer(new TableDesignerFakeConnection()).Node;
                restore.Execute(null);
            }

            Assert.Same(reconnectedRoot, Assert.Single(requestedRoots));
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document current
                && current.GetValue(TableDesignerDocument.StateProperty) != null);
            Assert.True(reconnectedSession.LoadStarted);
            var restored = Assert.IsType<Document>(dock.ActiveDockable);
            var restoredView = Assert.IsType<TableDesignerDocument>(restored.GetValue(TableDesignerDocument.StateProperty)).View;
            Assert.NotSame(view, restoredView);
            Assert.Equal(tab.Title, restored.Title);
            Assert.Equal("CustomerId", GetColumnNameBox(restoredView, 0).Text);
            Assert.False(restore.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DLG008_8_DesignLoadsColumnsAndCtrlSAppendsWithOneAlterTable()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            Assert.Equal("srv01.Sales - dbo.Customers", tab.Title);
            Assert.Equal("CustomerId", GetColumnNameBox(view, 0).Text);
            Assert.Equal("nvarchar(100)", GetDataTypeBox(view, 1).Text);
            Assert.True(view.Model.Rows[0].IsPrimaryKey);
            Assert.False(tab.IsModified);

            var newColumn = GetColumnNameBox(view, 2);
            Assert.True(newColumn.Focus());
            window.KeyTextInput("Email");
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            var dataType = GetDataTypeBox(view, 2);
            dataType.SelectAll();
            window.KeyTextInput("nvarchar(256)");
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);

            await WaitUntilAsync(window, () => !tab.IsModified && session.Batches.Count > 0);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal("ALTER TABLE dbo.Customers ADD Email nvarchar(256) NULL\n", Assert.Single(session.Batches));
            Assert.Equal(30, session.Timeout);
            Assert.True(GetColumnNameBox(view, 3).Focus());
            window.KeyTextInput("Notes");
            window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
            await WaitUntilAsync(window, () => !tab.IsModified);
            Assert.Equal("ALTER TABLE dbo.Customers ADD Notes nchar(10) NULL\n", Assert.Single(session.Batches));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_11_FailedAlterSaveListsStepsAndKeepsTheDraftForRetry()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession { Fail = true };
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var dialog = await FailExistingSaveAsync(window, view);
            var messages = dialog.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains(messages, text => text?.Contains("Step 1 was rolled back.", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("Step 2 failed.", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("The new column cannot contain nulls.", StringComparison.Ordinal) == true);
            Assert.True(tab.IsModified);
            Assert.Equal("Flag", view.Model.Rows[3].ColumnName);

            ClickButton(dialog, "ErrorOk");
            await WaitUntilAsync(window, () => window.Commands["SaveDocument"].CanExecute(null));
            session.Fail = false;
            view.Model.SetAllowNulls(3, true);
            window.Commands["SaveDocument"].Execute(null);
            await WaitUntilAsync(window, () => !tab.IsModified);
            Assert.Equal([
                "ALTER TABLE dbo.Customers ADD Email nvarchar(256) NULL\n",
                "ALTER TABLE dbo.Customers ADD Flag int NULL\n"
            ], session.Batches);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_11_DefaultMetadataReadFailureListsEveryStatementAsRolledBack()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession { FailMetadataRead = true };
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var dialog = await FailExistingSaveAsync(window, view);
            var messages = dialog.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToArray();
            Assert.Contains(messages, text => text?.Contains("Step 1 was rolled back.", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("Step 2 was rolled back.", StringComparison.Ordinal) == true);
            Assert.Contains(messages, text => text?.Contains("Default constraint metadata is unavailable.", StringComparison.Ordinal) == true);
            Assert.True(tab.IsModified);
            Assert.Equal("Flag", view.Model.Rows[3].ColumnName);
            ClickButton(dialog, "ErrorOk");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_DesignCanDisplayUnsupportedTableColumnsReadOnly()
    {
        var connection = new TableDesignerFakeConnection { TableKind = ObjectExplorerNodeKind.TemporalTable };
        var session = new ExistingDesignerSession { ReadOnly = true };
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            Assert.False(tab.IsModified);
            Assert.Equal("CustomerId", GetColumnNameBox(view, 0).Text);
            Assert.False(GetColumnNameBox(view, 0).IsEffectivelyEnabled);
            Assert.False(window.Commands["SaveDocument"].CanExecute(null));
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.StartsWith("The columns are read-only", StringComparison.Ordinal) == true);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D29_CaptureExistingDesignerAndFailedSaveWhenRequested()
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D29_DIR");
        if (string.IsNullOrWhiteSpace(output))
            return;

        Directory.CreateDirectory(output);
        foreach (var (theme, suffix) in new[]
        {
            (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark")
        })
        {
            var connection = new TableDesignerFakeConnection();
            var session = new ExistingDesignerSession { Fail = true };
            var window = CreateWindow(connection);
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                var (_, view) = await OpenExistingDesignerAsync(window, connection, session);
                SaveScreenshot(window, Path.Combine(output, $"D-29-designer-{suffix}.png"));
                var dialog = await FailExistingSaveAsync(window, view);
                dialog.RequestedThemeVariant = theme;
                SaveScreenshot(dialog, Path.Combine(output, $"D-29-save-failure-{suffix}.png"));
                ClickButton(dialog, "ErrorOk");
            }
            finally
            {
                window.Close();
            }
        }

        static void SaveScreenshot(Window target, string path)
        {
            Update(target);
            var size = new Avalonia.PixelSize((int)target.Bounds.Width, (int)target.Bounds.Height);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Avalonia.Vector(96, 96));
            bitmap.Render(target);
            bitmap.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static async Task<(Document Tab, TableDesignerView View)> OpenExistingDesignerAsync(
        MainWindow window, TableDesignerFakeConnection connection, ExistingDesignerSession session)
    {
        await StartExistingDesignerAsync(window, connection, session);
        var dock = GetDocumentDock(window);
        await WaitUntilAsync(window, () => (dock.ActiveDockable as Document)?.GetValue(TableDesignerDocument.StateProperty) != null);
        var tab = Assert.IsType<Document>(dock.ActiveDockable);
        return (tab, tab.GetValue(TableDesignerDocument.StateProperty)!.View);
    }

    private static async Task StartExistingDesignerAsync(
        MainWindow window, TableDesignerFakeConnection connection, ExistingDesignerSession session)
    {
        connection.Tables.Add("Customers");
        window.OpenTableDesignerSession = (_, database, _) =>
        {
            Assert.Equal("Sales", database);
            return Task.FromResult<ITableDesignerSession>(session);
        };
        var (explorer, tables) = await ConnectAndExpandTablesAsync(window, connection);
        await window.Explorer.ExpandNodeAsync(tables);
        var table = Assert.Single(tables.Children);
        window.Explorer.SelectedNode = table;
        window.Commands.Refresh();
        var design = Assert.Single(explorer.BuildNodeContextMenuItems(table).OfType<MenuItem>(),
            item => item.Name == "ObjectExplorerDesign");
        Assert.True(design.Command!.CanExecute(null));
        design.Command.Execute(null);
    }

    private static async Task<ErrorDialog> FailExistingSaveAsync(MainWindow window, TableDesignerView view)
    {
        view.Model.CommitColumnName(2, "Email");
        view.Model.CommitDataType(2, "nvarchar(256)");
        view.Model.CommitColumnName(3, "Flag");
        view.Model.CommitDataType(3, "int");
        view.Model.SetAllowNulls(3, false);
        window.Commands["SaveDocument"].Execute(null);
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
        var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
        Assert.Equal("Post-Save Notifications", dialog.Title);
        return dialog;
    }

    private sealed class ExistingDesignerSession : ITableDesignerSession
    {
        public IReadOnlyList<string> Batches { get; private set; } = [];
        public int? Timeout { get; private set; }
        public bool Fail { get; set; }
        public bool FailMetadataRead { get; init; }
        public bool ReadOnly { get; init; }
        public Task BeforeLoad { get; init; } = Task.CompletedTask;
        public bool LoadStarted { get; private set; }

        public async Task<TableDesignerTable?> LoadTableAsync(string schemaName, string tableName,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal("dbo", schemaName);
            Assert.Equal("Customers", tableName);
            LoadStarted = true;
            await BeforeLoad.WaitAsync(cancellationToken);
            return new(
                [new("CustomerId", "int", AllowNulls: false, IsIdentity: true), new("Name", "nvarchar(100)")],
                [], "PK_Customers", ["CustomerId"], IsReadOnly: ReadOnly);
        }

        public TableDesignerRecreationSource Source { get; init; } = new(Indexes:
            [new("PK_Customers", [new("CustomerId")], IsPrimaryKey: true, IsUnique: true, IsClustered: true)]);
        public IReadOnlyList<TableDesignerRelationshipTable> RelationshipTables { get; init; } = [];

        public Task<IReadOnlyList<TableDesignerRelationshipTable>> LoadRelationshipTablesAsync(
            CancellationToken cancellationToken = default) => Task.FromResult(RelationshipTables);

        public bool RecreationSourceLoaded { get; private set; }

        public Task<TableDesignerRecreationSource?> LoadRecreationSourceAsync(string schemaName, string tableName,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal("dbo", schemaName);
            Assert.Equal("Customers", tableName);
            RecreationSourceLoaded = true;
            return Task.FromResult<TableDesignerRecreationSource?>(Source);
        }

        public Task ExecuteInTransactionAsync(IReadOnlyList<string> batches, int? commandTimeoutSeconds,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<string, string>> SaveChangesAsync(
            string schemaName, string tableName, IReadOnlyList<string> batches, int? commandTimeoutSeconds,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal("dbo", schemaName);
            Assert.Equal("Customers", tableName);
            Batches = batches;
            Timeout = commandTimeoutSeconds;
            if (Fail)
                throw new TableDesignerBatchException(1, new InvalidOperationException("The new column cannot contain nulls."));
            if (FailMetadataRead)
                throw new TableDesignerBatchException(batches.Count, new InvalidOperationException("Default constraint metadata is unavailable."));
            return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
