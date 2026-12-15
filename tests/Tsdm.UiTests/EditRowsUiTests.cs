using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class EditRowsUiTests
{
    [AvaloniaFact]
    public async Task OE007_04_ChangingCellAndMovingToAnotherRowCommitsUpdateAndRefreshesRow()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession();
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            // Move to row 0, col 1 (Name) and edit via F2.
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            Update(window);

            PressKey(grid.Surface, Key.F2);
            Update(window);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "Orlando Updated";
            Update(window);

            Assert.True(view.HasPendingRowEdit);
            Assert.True(tab.IsModified);
            Assert.Equal("Cell is Modified.", FindControl<TextBlock>(view, "EditRowsStatus").Text);
            using (var bitmap = Render(window))
            {
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, -1) && entry.Text == "✎");
            }

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_O36_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = theme;
                    Update(window);
                    using var bitmap = Render(window);
                    bitmap.Save(Path.Combine(screenshots, $"O-36-edit-rows-{name}.png"), new PngBitmapEncoderOptions());
                }
            }

            // Leave row 0 by pressing Down -> commits exactly row 0 and moves to row 1.
            PressKey(editor, Key.Down);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 1 && !view.HasPendingRowEdit);
            await WaitUntilAsync(window, () => grid.Surface.CurrentCell?.Row == 1);

            var call = Assert.Single(fakeSession.UpdateCalls);
            Assert.Equal(1, call.OriginalRow.OriginalValues[0]);
            Assert.False(call.Overwrite);
            var change = Assert.Single(call.Changes);
            Assert.Equal(1, change.ColumnIndex);
            Assert.False(change.IsNull);
            Assert.Equal("Orlando Updated", change.Value);

            Assert.False(tab.IsModified);
            Assert.Equal("Row committed.", FindControl<TextBlock>(view, "EditRowsStatus").Text);
            // Re-read computed column reflects the server-side update.
            Assert.Equal("Orlando Updated (Australia)", view.EditState!.GetDisplayRow(0)[4]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_05_EscBeforeLeavingRowRestoresOriginalValuesAndSendsNothing()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession();
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            // Edit Name (col 1) then Tab to Location (col 2) and edit it too.
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Temp Name";
            PressKey(view.ActiveCellEditor, Key.Tab);
            Update(window);

            Assert.Equal(new GridCell(0, 2), grid.Surface.CurrentCell);
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Temp Location";
            Update(window);

            // First Esc cancels Location (current modified cell), keeping Name modified.
            PressKey(view.ActiveCellEditor, Key.Escape);
            Update(window);
            Assert.Null(view.ActiveCellEditor);
            Assert.Equal("Australia", view.EditState!.GetDisplayRow(0)[2]);
            Assert.Equal("Temp Name", view.EditState.GetDisplayRow(0)[1]);
            Assert.True(view.HasPendingRowEdit);

            // Second Esc on unmodified Location cancels the entire row and sends nothing.
            PressKey(grid.Surface, Key.Escape);
            Update(window);
            Assert.Equal("Orlando", view.EditState.GetDisplayRow(0)[1]);
            Assert.Equal("Australia", view.EditState.GetDisplayRow(0)[2]);
            Assert.False(view.HasPendingRowEdit);
            Assert.False(tab.IsModified);
            Assert.Empty(fakeSession.UpdateCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_08_ConstraintViolationShowsServerErrorAndKeepsRowInEditMode()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession
            {
                OnUpdate = (_, _, _, _) => Task.FromResult(EditRowCommitResult.ServerError(
                    "The UPDATE statement conflicted with the CHECK constraint \"CK_Customers_Name\".",
                    [new OperationError("The UPDATE statement conflicted with the CHECK constraint \"CK_Customers_Name\".", 0, new ServerError(547, 16, 0, null, 1))]))
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Invalid!";
            PressKey(view.ActiveCellEditor, Key.Down);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            var detail = errorDialog.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(tb => tb.Name == "HeadingDetail");
            Assert.NotNull(detail);
            Assert.Contains("CK_Customers_Name", detail.Text, StringComparison.Ordinal);

            ClickDialogButton(errorDialog, "ErrorOk");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<ErrorDialog>().Any());

            // Row remains in edit mode with red '!' badge and pending value preserved.
            Assert.True(view.HasPendingRowEdit);
            Assert.True(view.EditState!.HasCommitError);
            Assert.Equal(0, grid.Surface.CurrentCell?.Row);
            Assert.Equal("Invalid!", view.EditState.GetDisplayRow(0)[1]);
            using (var bitmap = Render(window))
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, -1) && entry.Text == "!");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_09_IdentityAndComputedColumnsCannotBeEdited()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession();
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            // Identity column (col 0)
            grid.Surface.MoveCurrentCell(0, 0);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            Assert.Null(view.ActiveCellEditor);
            Assert.Equal("Cell is Read Only.", FindControl<TextBlock>(view, "EditRowsStatus").Text);
            Assert.False(view.HasPendingRowEdit);

            // Computed column (col 4) via text input and Ctrl+0
            grid.Surface.MoveCurrentCell(0, 4);
            grid.Surface.RaiseEvent(new TextInputEventArgs { Text = "x", RoutedEvent = InputElement.TextInputEvent });
            Update(window);
            Assert.Null(view.ActiveCellEditor);
            Assert.Equal("Cell is Read Only.", FindControl<TextBlock>(view, "EditRowsStatus").Text);

            PressKey(grid.Surface, Key.D0, KeyModifiers.Control);
            Update(window);
            Assert.False(view.HasPendingRowEdit);
            Assert.Equal("Orlando (Australia)", view.EditState!.GetDisplayRow(0)[4]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_10_NullCellsDisplayItalicAndTypingNullOrCtrl0SetsNullWhileMixedCaseStoresString()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession();
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            // Row 0, col 3 (Email) starts as NULL and renders as NULL.
            Update(window);
            using (var bitmap = Render(window))
            {
                Assert.Contains(grid.Surface.LastFrameTexts, entry =>
                    entry.Cell == new GridCell(0, 3) && entry.IsNull && entry.Text == "NULL");
            }

            // Typing uppercase NULL into nullable Location (col 2) sets SQL NULL.
            grid.Surface.MoveCurrentCell(0, 2);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "NULL";
            PressKey(view.ActiveCellEditor, Key.Down);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 1 && !view.HasPendingRowEdit);

            var nullCall = fakeSession.UpdateCalls[0];
            Assert.True(Assert.Single(nullCall.Changes).IsNull);
            Assert.Null(view.EditState!.GetDisplayRow(0)[2]);

            // Pressing Ctrl+0 on row 1, col 3 (Email = keith@example.com) sets SQL NULL.
            grid.Surface.MoveCurrentCell(1, 3);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.D0, KeyModifiers.Control);
            Update(window);
            Assert.Null(view.EditState.GetDisplayRow(1)[3]);
            Assert.True(view.HasPendingRowEdit);
            PressKey(grid.Surface, Key.Down);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 2 && !view.HasPendingRowEdit);
            Assert.True(Assert.Single(fakeSession.UpdateCalls[1].Changes).IsNull);

            // Typing mixed-case "Null" into row 2, col 2 (Location) stores the literal string "Null".
            grid.Surface.MoveCurrentCell(2, 2);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Null";
            PressKey(view.ActiveCellEditor, Key.Up);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 3 && !view.HasPendingRowEdit);

            var mixedCall = fakeSession.UpdateCalls[2];
            var mixedChange = Assert.Single(mixedCall.Changes);
            Assert.False(mixedChange.IsNull);
            Assert.Equal("Null", mixedChange.Value);
            Assert.Equal("Null", view.EditState.GetDisplayRow(2)[2]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_13_ConcurrencyConflictOffersKeepEditingRefreshAndOverwrite()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var serverRow = new EditRowSnapshot(
                ["1", "Other Session Name", "Canada", null, "Other Session Name (Canada)"],
                [1, "Other Session Name", "Canada", null, "Other Session Name (Canada)"]);
            var fakeSession = new FakeEditRowsSession
            {
                OnUpdate = (_, orig, changes, overwrite) =>
                {
                    if (!overwrite)
                        return Task.FromResult(EditRowCommitResult.ConcurrencyConflict(serverRow, rowDeletedOnServer: false));
                    return Task.FromResult(EditRowCommitResult.Committed(FakeEditRowsSession.ApplyChanges(orig, changes)));
                }
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "My Edit";
            PressKey(view.ActiveCellEditor, Key.Down);

            // 1. Keep Editing keeps pending edits on row 0.
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>()), "EditRowsConflictKeepEditing");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            Assert.True(view.HasPendingRowEdit);
            Assert.Equal(0, grid.Surface.CurrentCell?.Row);
            Assert.Equal("My Edit", view.EditState!.GetDisplayRow(0)[1]);

            // 2. Overwrite retries with overwrite=true and commits.
            PressKey(grid.Surface, Key.Down);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>()), "EditRowsConflictOverwrite");
            await WaitUntilAsync(window, () => !view.HasPendingRowEdit && grid.Surface.CurrentCell?.Row == 1);
            Assert.True(fakeSession.UpdateCalls[^1].Overwrite);
            Assert.Equal("My Edit", view.EditState.GetDisplayRow(0)[1]);

            // 3. Refresh replaces row with the other session's values.
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            Update(window);
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Another Edit";
            Update(window);
            Assert.True(view.HasPendingRowEdit);
            PressKey(view.ActiveCellEditor, Key.Down);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>()), "EditRowsConflictRefresh");
            await WaitUntilAsync(window, () => !view.HasPendingRowEdit && grid.Surface.CurrentCell?.Row == 1);
            Assert.Equal("Other Session Name", view.EditState.GetDisplayRow(0)[1]);
            Assert.Equal("Canada", view.EditState.GetDisplayRow(0)[2]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("EditRowsPromptCancel", false, 0)]
    [InlineData("EditRowsPromptNo", true, 0)]
    [InlineData("EditRowsPromptYes", true, 1)]
    public async Task OE007_15_ClosingTabWithPendingRowEditPromptsToSave(
        string buttonName, bool shouldClose, int expectedCommits)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession();
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Pending Close Edit";
            Update(window);
            Assert.True(view.HasPendingRowEdit);

            // Trigger tab close via factory (same path as clicking X or Ctrl+F4).
            tab.Factory!.CloseDockable(tab);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowSavePromptDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowSavePromptDialog>()), buttonName);
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditRowSavePromptDialog>().Any());

            var dock = FindDock(window);
            if (shouldClose)
            {
                await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(tab));
                Assert.DoesNotContain(tab, dock.VisibleDockables!);
            }
            else
            {
                Update(window);
                Assert.Contains(tab, dock.VisibleDockables!);
                Assert.True(view.HasPendingRowEdit);
            }

            Assert.Equal(expectedCommits, fakeSession.UpdateCalls.Count);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<Document> OpenEditRowsAsync(MainWindow window, FakeEditRowsServerSession server)
    {
        var (root, _) = window.Explorer.ConnectServer(server);
        var databases = root.Children[0];
        await window.Explorer.RefreshNodeAsync(databases);
        var database = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
        await window.Explorer.RefreshNodeAsync(database);
        var tables = Assert.Single(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.RefreshNodeAsync(tables);
        var table = Assert.Single(tables.Children);
        window.Explorer.SelectedNode = table;
        Update(window);
        window.Commands["EditTopRows"].Execute(null);
        Update(window);
        return Assert.IsType<Document>(FindDock(window).ActiveDockable);
    }

    private static void PressKey(InputElement target, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        target.RaiseEvent(new KeyEventArgs { Key = key, KeyModifiers = modifiers, RoutedEvent = InputElement.KeyDownEvent });

    private static void ClickDialogButton(Window dialog, string buttonName)
    {
        var button = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == buttonName);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static T FindControl<T>(Control root, string name) where T : Control =>
        Assert.Single(root.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static DocumentDock FindDock(MainWindow window) =>
        Assert.IsType<DocumentDock>(window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<DocumentDock>().First());

    private static RenderTargetBitmap Render(Window window)
    {
        var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        return bitmap;
    }

    private static void Update(MainWindow window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++)
        {
            Update(window);
            await Task.Delay(10);
        }
        Update(window);
        Assert.True(condition());
    }

    private sealed record UpdateCall(
        EditRowSnapshot OriginalRow,
        IReadOnlyList<EditRowCellUpdate> Changes,
        bool Overwrite);

    private sealed class FakeEditRowsSession : IEditRowsSession
    {
        public int? CommandTimeoutSeconds { get; set; }
        public List<UpdateCall> UpdateCalls { get; } = [];
        public Func<EditRowsTableMetadata, EditRowSnapshot, IReadOnlyList<EditRowCellUpdate>, bool, Task<EditRowCommitResult>>? OnUpdate { get; init; }

        public Task<EditRowsTableMetadata> LoadMetadataAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new EditRowsTableMetadata(
                "dbo",
                "Customers",
                [
                    new EditRowsColumn("CustomerId", "int", IsNullable: false, IsIdentity: true),
                    new EditRowsColumn("Name", "nvarchar", IsNullable: false, MaxLength: 100),
                    new EditRowsColumn("Location", "nvarchar", IsNullable: true, MaxLength: 100),
                    new EditRowsColumn("Email", "nvarchar", IsNullable: true, MaxLength: 200),
                    new EditRowsColumn("FullLabel", "nvarchar", IsNullable: true, IsComputed: true)
                ],
                [0]));

        public Task LoadRowsAsync(
            EditRowsTableMetadata metadata,
            int rowLimit,
            Action<EditRowSnapshot> onRow,
            CancellationToken cancellationToken = default)
        {
            onRow(new EditRowSnapshot(
                ["1", "Orlando", "Australia", null, "Orlando (Australia)"],
                [1, "Orlando", "Australia", null, "Orlando (Australia)"]));
            onRow(new EditRowSnapshot(
                ["2", "Keith", "India", "keith@example.com", "Keith (India)"],
                [2, "Keith", "India", "keith@example.com", "Keith (India)"]));
            onRow(new EditRowSnapshot(
                ["3", "Donna", "Germany", "donna@example.com", "Donna (Germany)"],
                [3, "Donna", "Germany", "donna@example.com", "Donna (Germany)"]));
            return Task.CompletedTask;
        }

        public async Task<EditRowCommitResult> UpdateRowAsync(
            EditRowsTableMetadata metadata,
            EditRowSnapshot originalRow,
            IReadOnlyList<EditRowCellUpdate> changes,
            bool overwriteConcurrencyConflict = false,
            CancellationToken cancellationToken = default)
        {
            UpdateCalls.Add(new UpdateCall(originalRow, changes, overwriteConcurrencyConflict));
            if (OnUpdate != null)
                return await OnUpdate(metadata, originalRow, changes, overwriteConcurrencyConflict);
            return EditRowCommitResult.Committed(ApplyChanges(originalRow, changes));
        }

        public static EditRowSnapshot ApplyChanges(EditRowSnapshot original, IReadOnlyList<EditRowCellUpdate> changes)
        {
            var display = original.DisplayValues.ToArray();
            var values = original.OriginalValues.ToArray();
            foreach (var change in changes)
            {
                display[change.ColumnIndex] = change.IsNull ? null : change.RawText;
                values[change.ColumnIndex] = change.IsNull ? null : change.Value;
            }
            var computed = $"{display[1]} ({display[2] ?? "none"})";
            display[4] = computed;
            values[4] = computed;
            return new EditRowSnapshot(display, values);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeEditRowsServerSession(FakeEditRowsSession editSession) : IServerSession
    {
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
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Db:Sales", "Sales", ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database,
                        HasLazyChildren: true, DatabaseName: "Sales"));
                    break;
                case ObjectExplorerFolderKind.Database:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Folder:Tables", "Tables", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true, DatabaseName: node.DatabaseName));
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(ObjectExplorerTablesAndViews.CreateTableNode(
                        node.DatabaseName!,
                        new TableCatalogEntry("dbo", "Customers", 101, IsMsShipped: false)));
                    break;
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IEditRowsSession?> OpenEditRowsSessionAsync(
            string databaseName,
            string schemaName,
            string tableName,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IEditRowsSession?>(editSession);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
