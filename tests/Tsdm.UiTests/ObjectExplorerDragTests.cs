using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerDragTests
{
    [AvaloniaFact]
    public async Task OE001_11_DraggingDboCustomersIntoEditor_InsertsBracketedSchemaAndNameWithDefaultOptions()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        var commands = new CommandRegistry();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection()).Node;
        var table = await ExpandToTableAsync(model, root);

        var explorer = new ObjectExplorerView(language, commands, model, settings);
        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT * FROM  WHERE 1 = 1"
        };

        IDataTransfer? capturedTransfer = null;
        explorer.DragDropLauncher = (_, data, _) =>
        {
            capturedTransfer = data;
            return Task.FromResult(DragDropEffects.Copy);
        };

        var window = new Window
        {
            Width = 900,
            Height = 500,
            Content = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("300,*"),
                Children =
                {
                    explorer,
                    SetColumn(editor, 1)
                }
            }
        };
        window.Show();
        try
        {
            FlushLayout(window);

            // Initiate drag from the dbo.Customers TreeViewItem in ObjectExplorerView.
            var tableItem = Assert.Single(
                explorer.Tree.GetVisualDescendants().OfType<TreeViewItem>(),
                item => ReferenceEquals(item.DataContext, table));
            var startPoint = tableItem.TranslatePoint(new Point(24, tableItem.Bounds.Height / 2), explorer.Tree)!.Value;
            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);

            var pressArgs = new PointerPressedEventArgs(
                tableItem,
                pointer,
                explorer.Tree,
                startPoint,
                timestamp: 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None,
                clickCount: 1);
            tableItem.RaiseEvent(pressArgs);

            var moveArgs = new PointerEventArgs(
                InputElement.PointerMovedEvent,
                tableItem,
                pointer,
                explorer.Tree,
                startPoint + new Point(16, 0),
                timestamp: 2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other),
                KeyModifiers.None);
            tableItem.RaiseEvent(moveArgs);
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(capturedTransfer);
            Assert.Equal("[dbo].[Customers]", capturedTransfer!.TryGetValue(ObjectExplorerDragDrop.NodeTextFormat));
            Assert.Equal("[dbo].[Customers]", capturedTransfer.TryGetText());

            // Drop at the space between "FROM " and " WHERE" (offset 14).
            var dropPoint = GetPointForOffset(editor, offset: 14);
            var dragOver = RaiseDragEvent(editor, DragDrop.DragOverEvent, capturedTransfer, dropPoint);
            Assert.True(dragOver.Handled);
            Assert.Equal(DragDropEffects.Copy, dragOver.DragEffects);
            Assert.Equal(14, editor.CaretOffset);

            var drop = RaiseDragEvent(editor, DragDrop.DropEvent, capturedTransfer, dropPoint);
            Assert.True(drop.Handled);
            Assert.Equal(DragDropEffects.Copy, drop.DragEffects);
            Assert.Equal("SELECT * FROM [dbo].[Customers] WHERE 1 = 1", editor.Text);
            Assert.Equal(14 + "[dbo].[Customers]".Length, editor.CaretOffset);

            // Single undo step removes the dropped object name.
            Assert.True(editor.CanUndo);
            editor.Undo();
            Assert.Equal("SELECT * FROM  WHERE 1 = 1", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE001_11_DraggingWithCustomOptions_RespectsPrependSchemaAndBracketsSettings()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        settings.Set(SettingsStore.ObjectExplorerDragPrependSchema, false);
        settings.Set(SettingsStore.ObjectExplorerDragSurroundBrackets, false);

        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection(tableName: "Order Details")).Node;
        var table = await ExpandToTableAsync(model, root);

        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT * FROM "
        };

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);

            // Spaces in "Order Details" still force brackets even when SurroundBrackets is false (OE-001 §7).
            var data = ObjectExplorerDragDrop.CreateDataTransfer(table, settings, out var token);
            Assert.NotNull(data);
            Assert.Null(token);

            var dropPoint = GetPointForOffset(editor, editor.Text.Length);
            RaiseDragEvent(editor, DragDrop.DropEvent, data!, dropPoint);
            Assert.Equal("SELECT * FROM [Order Details]", editor.Text);

            // Simple name with PrependSchema=true, SurroundBrackets=false -> dbo.Customers
            settings.Set(SettingsStore.ObjectExplorerDragPrependSchema, true);
            var simpleModel = new ObjectExplorerModel();
            var simpleRoot = simpleModel.ConnectServer(new StubDragConnection(tableName: "Customers")).Node;
            var simpleTable = await ExpandToTableAsync(simpleModel, simpleRoot);
            var simpleData = ObjectExplorerDragDrop.CreateDataTransfer(simpleTable, settings, out _);
            Assert.NotNull(simpleData);

            editor.Text = "SELECT * FROM ";
            FlushLayout(window);
            RaiseDragEvent(editor, DragDrop.DropEvent, simpleData!, GetPointForOffset(editor, editor.Text.Length));
            Assert.Equal("SELECT * FROM dbo.Customers", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DraggingIntoEditor_WorksWhenEditorDragDropEditingIsDisabled()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        settings.Set(SettingsStore.EditorDragDropEditing, false);

        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection()).Node;
        var table = await ExpandToTableAsync(model, root);

        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT * FROM "
        };
        Assert.False(editor.Options.EnableTextDragDrop);

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);
            var data = ObjectExplorerDragDrop.CreateDataTransfer(table, settings, out _);
            Assert.NotNull(data);

            var dropPoint = GetPointForOffset(editor, editor.Text.Length);
            var dragOver = RaiseDragEvent(editor, DragDrop.DragOverEvent, data!, dropPoint);
            Assert.Equal(DragDropEffects.Copy, dragOver.DragEffects);

            var drop = RaiseDragEvent(editor, DragDrop.DropEvent, data!, dropPoint);
            Assert.Equal(DragDropEffects.Copy, drop.DragEffects);
            Assert.Equal("SELECT * FROM [dbo].[Customers]", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DraggingColumnsFolder_InsertsCommaSeparatedColumnNames_LoadedAndUnloaded()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection()).Node;
        var table = await ExpandToTableAsync(model, root);
        await model.ExpandNodeAsync(table);

        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);

        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT "
        };

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);

            // 1. Unloaded Columns folder: resolves asynchronously on drop.
            var deferredData = ObjectExplorerDragDrop.CreateDataTransfer(columnsFolder, settings, out var token);
            Assert.NotNull(deferredData);
            Assert.NotNull(token);

            RaiseDragEvent(editor, DragDrop.DropEvent, deferredData!, GetPointForOffset(editor, editor.Text.Length));
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT [CustomerId], [Full Name]", editor.Text);

            // 2. Loaded Columns folder: resolves synchronously on drop.
            await model.ExpandNodeAsync(columnsFolder);
            editor.Text = "SELECT ";
            FlushLayout(window);
            var loadedData = ObjectExplorerDragDrop.CreateDataTransfer(columnsFolder, settings, out var loadedToken);
            Assert.NotNull(loadedData);
            Assert.Null(loadedToken);

            RaiseDragEvent(editor, DragDrop.DropEvent, loadedData!, GetPointForOffset(editor, editor.Text.Length));
            Assert.Equal("SELECT [CustomerId], [Full Name]", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DraggingUnloadedColumnsFolder_EditBeforeDropPointDuringLookup_InsertsAtTrackedDropPoint()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        var connection = new StubDragConnection();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        var table = await ExpandToTableAsync(model, root);
        await model.ExpandNodeAsync(table);
        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);

        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT  FROM t"
        };

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);

            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.ColumnsLoadGate = gate;
            var data = ObjectExplorerDragDrop.CreateDataTransfer(columnsFolder, settings, out var token);
            Assert.NotNull(data);
            Assert.NotNull(token);

            RaiseDragEvent(editor, DragDrop.DropEvent, data!, GetPointForOffset(editor, "SELECT ".Length));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT  FROM t", editor.Text);

            // Edit before the drop point while the metadata lookup is pending.
            editor.Document.Insert(0, "-- columns\n");

            gate.SetResult();
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("-- columns\nSELECT [CustomerId], [Full Name] FROM t", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DraggingIntoReadOnlyEditor_IsRejectedWithoutModifyingText()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection()).Node;
        var table = await ExpandToTableAsync(model, root);

        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT 1",
            IsReadOnly = true
        };

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);
            var data = ObjectExplorerDragDrop.CreateDataTransfer(table, settings, out _);
            Assert.NotNull(data);

            var dropPoint = GetPointForOffset(editor, editor.Text.Length);
            var dragOver = RaiseDragEvent(editor, DragDrop.DragOverEvent, data!, dropPoint);
            Assert.True(dragOver.Handled);
            Assert.Equal(DragDropEffects.None, dragOver.DragEffects);

            var drop = RaiseDragEvent(editor, DragDrop.DropEvent, data!, dropPoint);
            Assert.True(drop.Handled);
            Assert.Equal(DragDropEffects.None, drop.DragEffects);
            Assert.Equal("SELECT 1", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void NonObjectExplorerDrop_IsNotHandledByObjectExplorerDropHandler()
    {
        var language = CreateLocalizer();
        var settings = CreateSettings();
        var editor = new SqlEditor(language, settings)
        {
            Text = "SELECT 1"
        };

        var window = new Window { Width = 600, Height = 300, Content = editor };
        window.Show();
        try
        {
            FlushLayout(window);
            var nonOeData = new DataTransfer();
            nonOeData.Add(DataTransferItem.Create(DataFormat.CreateStringApplicationFormat("unrelated-format"), "ignored"));

            var dropPoint = GetPointForOffset(editor, editor.Text.Length);
            var dragOver = RaiseDragEvent(editor, DragDrop.DragOverEvent, nonOeData, dropPoint);
            Assert.False(dragOver.Handled);

            var drop = RaiseDragEvent(editor, DragDrop.DropEvent, nonOeData, dropPoint);
            Assert.False(drop.Handled);
            Assert.Equal("SELECT 1", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    private static Localizer CreateLocalizer() =>
        new(CultureInfo.InvariantCulture, null, DesktopApp.AppStrings);

    private static SettingsStore CreateSettings()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"tsdm-oe-drag-{Guid.NewGuid():N}");
        var paths = new AppPaths(dir, dir, dir, dir);
        return new SettingsStore(paths, _ => { });
    }

    private static Control SetColumn(Control control, int column)
    {
        Grid.SetColumn(control, column);
        return control;
    }

    private static void FlushLayout(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static Point GetPointForOffset(SqlEditor editor, int offset)
    {
        var textView = editor.TextArea.TextView;
        textView.EnsureVisualLines();
        var location = editor.Document.GetLocation(offset);
        var visualPos = textView.GetVisualPosition(new AvaloniaEdit.TextViewPosition(location), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle);
        var viewPoint = visualPos - textView.ScrollOffset;
        return textView.TranslatePoint(viewPoint, editor) ?? viewPoint;
    }

    private static DragEventArgs RaiseDragEvent(
        SqlEditor editor,
        Avalonia.Interactivity.RoutedEvent<DragEventArgs> routedEvent,
        IDataTransfer dataTransfer,
        Point editorPoint)
    {
        var textViewPoint = editor.TranslatePoint(editorPoint, editor.TextArea.TextView) ?? editorPoint;
        var args = new DragEventArgs(routedEvent, dataTransfer, editor.TextArea.TextView, textViewPoint, KeyModifiers.None);
        editor.TextArea.TextView.RaiseEvent(args);
        return args;
    }

    private static async Task<ObjectExplorerNode> ExpandToTableAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var dbs = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(dbs);
        var db = dbs.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Database);
        await model.ExpandNodeAsync(db);
        var tables = db.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        return tables.Children.Single(child => child.Kind == ObjectExplorerNodeKind.Table);
    }

    private sealed class StubDragConnection(string database = "Sales", string schema = "dbo", string tableName = "Customers")
        : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(Server: "srv01", Login: "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        /// <summary>When set, the next Columns load waits on this gate before emitting its columns.</summary>
        public TaskCompletionSource? ColumnsLoadGate { get; set; }

        public async Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    onChild(ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry(database, 5, "ONLINE", false, "MULTI_USER")));
                    break;
                case ObjectExplorerFolderKind.Database:
                    foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(database))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(ObjectExplorerTablesAndViews.CreateTableNode(
                        database,
                        new TableCatalogEntry(schema, tableName, ObjectId: 101, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.Table:
                    foreach (var folder in ObjectExplorerTablesAndViews.CreateTableChildFolders(database, schema, tableName, 101))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.Columns:
                    if (ColumnsLoadGate is { } gate)
                    {
                        ColumnsLoadGate = null;
                        await gate.Task.WaitAsync(cancellationToken);
                    }

                    foreach (var col in ObjectExplorerTableChildren.CreateColumns([
                        new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, true, false, false),
                        new ColumnCatalogEntry("Full Name", 2, "nvarchar", null, 200, 0, 0, false, true, false, false, false)
                    ]))
                        onChild(col);
                    break;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
