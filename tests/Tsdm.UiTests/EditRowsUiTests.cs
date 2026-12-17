using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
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

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OE007_05_EscBeforeLeavingRowRestoresOriginalValuesAndSendsNothing(bool editLocation)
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
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            if (editLocation)
                editor.Text = "Temp Location";
            PressKey(editor, Key.Escape);
            Update(window);
            Assert.Null(view.ActiveCellEditor);
            if (editLocation)
            {
                // Esc cancels the live Location change and keeps Name pending.
                Assert.Equal("Australia", view.EditState!.GetDisplayRow(0)[2]);
                Assert.Equal("Temp Name", view.EditState.GetDisplayRow(0)[1]);
                Assert.True(view.HasPendingRowEdit);

                PressKey(grid.Surface, Key.Escape);
                Update(window);
            }

            Assert.Equal("Orlando", view.EditState!.GetDisplayRow(0)[1]);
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

            // Ctrl+0 supersedes queued text in a nullable cell.
            grid.Surface.MoveCurrentCell(1, 3);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "other@example.com";
            PressKey(editor, Key.D0, KeyModifiers.Control);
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
    public async Task OE007_10_CtrlZeroInNonNullableEditorPreservesQueuedText()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "Still editing";
            PressKey(editor, Key.D0, KeyModifiers.Control);
            Assert.Same(editor, view.ActiveCellEditor);

            PressKey(editor, Key.Down);
            await WaitUntilAsync(window, () => session.UpdateCalls.Count == 1 && !view.HasPendingRowEdit);
            Assert.Equal("Still editing", Assert.Single(session.UpdateCalls[0].Changes).Value);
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
    [InlineData("EditRowsPromptCancel", false, 0, false)]
    [InlineData("EditRowsPromptNo", true, 0, false)]
    [InlineData("EditRowsPromptYes", true, 1, false)]
    [InlineData("EditRowsPromptCancel", false, 0, true)]
    [InlineData("EditRowsPromptNo", true, 0, true)]
    [InlineData("EditRowsPromptYes", true, 1, true)]
    public async Task OE007_15_ClosingTabWithPendingRowEditPromptsToSave(
        string buttonName, bool shouldClose, int expectedCommits, bool closeAll)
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

            // Close before Avalonia delivers TextChanged.
            if (closeAll)
                window.Commands["CloseAllTabs"].Execute(null);
            else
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
                Assert.Equal("Pending Close Edit", view.EditState!.GetCellDisplayText(0, 1));
            }

            Assert.Equal(expectedCommits, fakeSession.UpdateCalls.Count);
            if (expectedCommits == 1)
                Assert.Equal("Pending Close Edit", Assert.Single(fakeSession.UpdateCalls[0].Changes).Value);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_15_ExitingWithQueuedCellEditIncludesItInTheSavePrompt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            Assert.IsType<TextBox>(view.ActiveCellEditor).Text = "Pending Exit Edit";

            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "Save");
            await WaitUntilAsync(window, () => !window.IsVisible);

            var update = Assert.Single(session.UpdateCalls);
            Assert.Equal("Pending Exit Edit", Assert.Single(update.Changes).Value);
        }
        finally
        {
            if (window.IsVisible)
                window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_15_ClosingAfterRevertingCellTextNeedsNoSavePrompt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var dock = FindDock(window);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "Temporary";
            Update(window);
            Assert.True(tab.IsModified);
            editor.Text = "Orlando";

            tab.Factory!.CloseDockable(tab);
            Assert.DoesNotContain(tab, dock.VisibleDockables!);
            Assert.Empty(window.OwnedWindows.OfType<EditRowSavePromptDialog>());
            Assert.Empty(session.UpdateCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_13_ConcurrentDeletionAllowsRefreshToRemoveRowFromGrid()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var fakeSession = new FakeEditRowsSession
            {
                RowsProvider = () => Enumerable.Range(1, 129)
                    .Select(id => new EditRowSnapshot([id.ToString(System.Globalization.CultureInfo.InvariantCulture), "Name", null, null, "Name"], [id, "Name", null, null, "Name"]))
                    .ToArray(),
                OnUpdate = (_, _, _, _) =>
                    Task.FromResult(EditRowCommitResult.ConcurrencyConflict(currentServerRow: null, rowDeletedOnServer: true))
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 129);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Stale Edit";
            Update(window);

            PressKey(view.ActiveCellEditor, Key.Down);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>());
            var overwriteButton = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "EditRowsConflictOverwrite");
            var refreshButton = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), b => b.Name == "EditRowsConflictRefresh");
            Assert.False(overwriteButton.IsEnabled);
            Assert.True(refreshButton.IsEnabled);

            var autoFit = grid.AutoFitColumnAsync(1);
            Assert.False(autoFit.IsCompleted);
            ClickDialogButton(dialog, "EditRowsConflictRefresh");
            await autoFit;
            await WaitUntilAsync(window, () => !view.HasPendingRowEdit && grid.RowCount == 128);
            Assert.Equal(128, view.EditState!.RowCount);
            Assert.Equal("2", view.EditState.GetDisplayRow(0)[0]);
            Assert.Equal(128, grid.Surface.PlaceholderRow);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task OE007_04_CommitReloadReplaysNavigationOnlyForTheOriginalDestination(bool doubleClick, bool destinationRemains)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            int loadCount = 0;
            bool returnNullRefreshedRow = true;
            var fakeSession = new FakeEditRowsSession
            {
                RowsProvider = () =>
                {
                    loadCount++;
                    int otherId = loadCount == 1 || destinationRemains ? 2 : 3;
                    var other = new EditRowSnapshot(
                        [FormattableString.Invariant($"{otherId}"), "Keith", "India", "keith@example.com", "Keith (India)"],
                        [otherId, "Keith", "India", "keith@example.com", "Keith (India)"]);
                    return loadCount == 1
                        ? [
                            new EditRowSnapshot(["1", "Orlando", "Australia", null, "Orlando (Australia)"], [1, "Orlando", "Australia", null, "Orlando (Australia)"]),
                            other
                        ]
                        : [
                            other,
                            new EditRowSnapshot(["100", "Orlando Moved", "Australia", null, "Orlando Moved (Australia)"], [100, "Orlando Moved", "Australia", null, "Orlando Moved (Australia)"])
                        ];
                },
                OnUpdate = (_, orig, changes, _) => Task.FromResult(
                    returnNullRefreshedRow
                        ? EditRowCommitResult.Committed(refreshedRow: null)
                        : EditRowCommitResult.Committed(FakeEditRowsSession.ApplyChanges(orig, changes)))
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 2);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Orlando Moved";
            Update(window);

            if (doubleClick)
            {
                var surface = grid.Surface;
                var bounds = Assert.IsType<Rect>(surface.GetCellBounds(1, 1));
                var position = Assert.IsType<Point>(surface.TranslatePoint(bounds.Center, window));
                var pointer = new Pointer(1, PointerType.Mouse, isPrimary: true);
                var properties = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
                surface.RaiseEvent(new PointerPressedEventArgs(surface, pointer, window, position, 0,
                    properties, KeyModifiers.None, clickCount: 2));
            }
            else
            {
                PressKey(view.ActiveCellEditor, Key.Down);
            }
            await WaitUntilAsync(window, () => view.Rows is { } loaded && loaded != grid && loaded.Surface.PlaceholderRow == 2);
            Assert.Equal(2, loadCount);
            Assert.False(view.HasPendingRowEdit);
            Assert.Equal("100", view.EditState!.GetDisplayRow(1)[0]);
            Assert.Equal("Orlando Moved", view.EditState.GetDisplayRow(1)[1]);
            if (!destinationRemains)
            {
                Assert.Null(view.ActiveCellEditor);
                return;
            }

            // Inline editor re-attaches cleanly to the replacement grid after automatic reload and commits a second edit.
            returnNullRefreshedRow = false;
            var reloadedGrid = Assert.IsType<ResultGrid>(view.Rows);
            Assert.NotSame(grid, reloadedGrid);
            var destination = Assert.IsType<GridCell>(reloadedGrid.Surface.CurrentCell);
            Assert.Equal("2", view.EditState.GetDisplayRow(destination.Row)[0]);
            Assert.Equal(1, destination.Column);

            if (!doubleClick)
                PressKey(reloadedGrid.Surface, Key.F2);
            Update(window);
            var secondEditor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            Assert.Same(reloadedGrid.EditorOverlay, secondEditor.Parent);
            Assert.True(secondEditor.IsFocused);
            Assert.Equal("Keith", secondEditor.Text);
            secondEditor.Text = "Keith Reloaded";
            Update(window);

            PressKey(secondEditor, Key.Down);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 2 && !view.HasPendingRowEdit);
            Assert.Equal("Keith Reloaded", view.EditState!.GetDisplayRow(0)[1]);

            // Ctrl+R reload also re-attaches the inline editor on the new grid.
            PressKey(reloadedGrid.Surface, Key.R, KeyModifiers.Control);
            await WaitUntilAsync(window, () => view.Rows is { } loaded && loaded != reloadedGrid && loaded.Surface.PlaceholderRow == 2);
            Assert.Equal(3, loadCount);
            var manualReloadGrid = Assert.IsType<ResultGrid>(view.Rows);
            manualReloadGrid.Surface.MoveCurrentCell(0, 1);
            manualReloadGrid.Surface.Focus();
            Update(window);
            PressKey(manualReloadGrid.Surface, Key.F2);
            Update(window);
            var thirdEditor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            Assert.Same(manualReloadGrid.EditorOverlay, thirdEditor.Parent);
            Assert.True(thirdEditor.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_04_SelectionPathsCommitPendingRowEditBeforeLeavingRow()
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
            // 1. Same-row selection (Ctrl+Space / SelectCurrentColumn) on row 1 sends NO UPDATE and keeps row 1 focused with full column selected.
            grid.Surface.MoveCurrentCell(1, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Keith Extended";
            Update(window);
            grid.Surface.SelectCurrentColumn();
            Update(window);
            Assert.Empty(fakeSession.UpdateCalls);
            Assert.True(view.HasPendingRowEdit);
            Assert.Equal(new GridCell(1, 1), grid.Selection.FocusCell);
            Assert.Equal([new GridCellRange(0, 1, 2, 1)], grid.Selection.Ranges);

            // 2. Keyboard range extension (Shift+Down) from row 1 to row 2 commits AND preserves the extended range selection.
            grid.Surface.MoveCurrentCell(1, 1);
            grid.Surface.MoveSelectionBy(1, 0, extend: true);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 1 && !view.HasPendingRowEdit);
            Assert.Equal(new GridCell(1, 1), grid.Selection.FocusCell);
            Assert.Equal(new GridCell(2, 1), grid.Selection.ActiveCell);
            Assert.Equal([new GridCellRange(1, 1, 2, 1)], grid.Selection.Ranges);

            // 3. SelectAll from row 2 commits AND preserves the full all-cells selection.
            grid.Surface.MoveCurrentCell(2, 1);
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Donna SelectAll";
            Update(window);
            grid.Surface.SelectAll();
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 2 && !view.HasPendingRowEdit);
            Assert.Equal(new GridCell(0, 0), grid.Selection.FocusCell);
            Assert.Equal([new GridCellRange(0, 0, 2, 4)], grid.Selection.Ranges);

            // 4. Right-clicking an unselected cell in row 2 while editing row 1 commits before selecting row 2.
            grid.Surface.MoveCurrentCell(1, 1);
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Keith RightClick";
            Update(window);
            var row2Cell = grid.Surface.GetCellBounds(2, 1);
            Assert.NotNull(row2Cell);
            var row2Point = grid.Surface.TranslatePoint(row2Cell.Value.Center, window);
            Assert.NotNull(row2Point);
            window.MouseDown(row2Point.Value, MouseButton.Right);
            window.MouseUp(row2Point.Value, MouseButton.Right);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 3 && !view.HasPendingRowEdit && grid.Surface.CurrentCell?.Row == 2);

            // 5. Clicking a column header while editing row 2 commits AND preserves the full column selection.
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Donna HeaderClick";
            Update(window);
            var headerPoint = grid.Surface.TranslatePoint(new Point(row2Cell.Value.Center.X, 5), window);
            Assert.NotNull(headerPoint);
            window.MouseDown(headerPoint.Value, MouseButton.Left);
            window.MouseUp(headerPoint.Value, MouseButton.Left);
            await WaitUntilAsync(window, () => fakeSession.UpdateCalls.Count == 4 && !view.HasPendingRowEdit);
            Assert.Equal([new GridCellRange(0, 1, 2, 1)], grid.Selection.Ranges);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_04_KeyboardEditsUseActiveEndOfRange()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var surface = Assert.IsType<ResultGrid>(view.Rows).Surface;

            ExtendToKeith(1);
            PressKey(surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            Assert.Equal("Keith", editor.Text);
            editor.Text = "Updated with F2";
            Update(window);
            PressKey(editor, Key.Down);
            await CheckUpdateAsync(1, 1, false);

            ExtendToKeith(1);
            surface.RaiseEvent(new TextInputEventArgs { Text = "Typed", RoutedEvent = InputElement.TextInputEvent });
            editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            Assert.Equal("Typed", editor.Text);
            Update(window);
            PressKey(editor, Key.Down);
            await CheckUpdateAsync(2, 1, false);

            ExtendToKeith(2);
            PressKey(surface, Key.D0, KeyModifiers.Control);
            PressKey(surface, Key.Down);
            await CheckUpdateAsync(3, 2, true);

            void ExtendToKeith(int column)
            {
                surface.MoveCurrentCell(0, column);
                surface.Focus();
                PressKey(surface, Key.Down, KeyModifiers.Shift);
                Assert.Equal(new GridCell(1, column), surface.Selection.ActiveCell);
            }

            async Task CheckUpdateAsync(int count, int column, bool isNull)
            {
                await WaitUntilAsync(window, () => session.UpdateCalls.Count == count && !view.HasPendingRowEdit);
                var call = session.UpdateCalls[^1];
                Assert.Equal(2, call.OriginalRow.OriginalValues[0]);
                var change = Assert.Single(call.Changes);
                Assert.Equal(column, change.ColumnIndex);
                Assert.Equal(isNull, change.IsNull);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(KeyModifiers.Control, false)]
    [InlineData(KeyModifiers.Shift, false)]
    [InlineData(KeyModifiers.Shift, true)]
    public async Task OE007_04_WholeRowAndColumnSelectionsCommitBeforeReturningToRangeAnchor(
        KeyModifiers modifiers, bool useHeader)
    {
        var window = new MainWindow();
        window.Show();
        var releaseUpdate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var session = new FakeEditRowsSession
            {
                OnUpdate = async (_, original, changes, _) =>
                {
                    await releaseUpdate.Task;
                    return EditRowCommitResult.Committed(FakeEditRowsSession.ApplyChanges(original, changes));
                }
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var surface = Assert.IsType<ResultGrid>(view.Rows).Surface;

            surface.MoveCurrentCell(0, 1);
            surface.Focus();
            PressKey(surface, Key.Down, KeyModifiers.Shift);
            PressKey(surface, Key.F2);
            Assert.IsType<TextBox>(view.ActiveCellEditor).Text = "Keith Edited";
            Update(window);

            if (useHeader)
            {
                var bounds = Assert.IsType<Rect>(surface.GetCellBounds(0, 2));
                var header = Assert.IsType<Point>(surface.TranslatePoint(new Point(bounds.Center.X, 5), window));
                window.MouseDown(header, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseUp(header, MouseButton.Left, RawInputModifiers.Shift);
            }
            else
            {
                PressKey(surface, Key.Space, modifiers);
            }

            var update = Assert.Single(session.UpdateCalls);
            Assert.Equal(2, update.OriginalRow.OriginalValues[0]);
            Assert.Equal("Keith Edited", Assert.Single(update.Changes).Value);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);

            releaseUpdate.SetResult();
            await WaitUntilAsync(window, () => !view.HasPendingRowEdit && surface.CurrentCell?.Row == 0);
            var expectedRange = (modifiers, useHeader) switch
            {
                (_, true) => new GridCellRange(0, 1, 2, 2),
                (KeyModifiers.Control, _) => new GridCellRange(0, 1, 2, 1),
                _ => new GridCellRange(0, 0, 0, 4)
            };
            Assert.Equal(expectedRange, Assert.Single(surface.Selection.Ranges));
        }
        finally
        {
            releaseUpdate.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("1.00:00:00")]
    [InlineData("-00:00:00.0000001")]
    public async Task OE007_08_InvalidTimeShowsErrorAndKeepsTheEditPending(string input)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession
            {
                NameColumn = new EditRowsColumn("StartTime", "time", IsNullable: false, Scale: 7)
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var surface = Assert.IsType<ResultGrid>(view.Rows).Surface;
            surface.MoveCurrentCell(0, 1);
            surface.Focus();
            PressKey(surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = input;
            Update(window);
            Assert.True(view.HasPendingRowEdit);
            PressKey(editor, Key.Down);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            var detail = FindControl<TextBlock>(dialog, "HeadingDetail");
            Assert.Contains("StartTime", detail.Text, StringComparison.Ordinal);
            ClickDialogButton(dialog, "ErrorOk");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<ErrorDialog>().Any());

            Assert.Empty(session.UpdateCalls);
            Assert.True(view.HasPendingRowEdit);
            Assert.Equal(input, view.EditState!.GetDisplayRow(0)[1]);
            Assert.Equal(new GridCell(0, 1), surface.CurrentCell);
            using var bitmap = Render(window);
            Assert.Contains(surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, -1) && entry.Text == "!");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_06_ReloadPromptsToDiscardAndNeverSavesPendingEdit()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 1);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "Pending name";
            Update(window);
            PressKey(editor, Key.Tab);
            Assert.Equal(new GridCell(0, 2), grid.Surface.CurrentCell);

            PressKey(grid.Surface, Key.R, KeyModifiers.Control);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowSavePromptDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<EditRowSavePromptDialog>());
            Assert.Equal("EditRowReloadPromptDialog", dialog.Name);
            ClickDialogButton(dialog, "EditRowsPromptCancel");
            await WaitUntilAsync(window, () => grid.Surface.IsFocused);
            Assert.True(view.HasPendingRowEdit);
            Assert.Equal("Pending name", view.EditState!.GetCellDisplayText(0, 1));
            Assert.Empty(session.UpdateCalls);

            PressKey(grid.Surface, Key.F2);
            PressKey(Assert.IsType<TextBox>(view.ActiveCellEditor), Key.R, KeyModifiers.Control);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowSavePromptDialog>().Any());
            dialog = Assert.Single(window.OwnedWindows.OfType<EditRowSavePromptDialog>());
            PressKey(FindControl<Button>(dialog, "EditRowsPromptYes"), Key.Enter);
            await WaitUntilAsync(window, () => view.Rows is { } loaded && loaded != grid && loaded.RowCount == 3);
            Assert.False(view.HasPendingRowEdit);
            Assert.Equal("Orlando", view.EditState!.GetCellDisplayText(0, 1));
            Assert.Empty(session.UpdateCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_08_10_LongTextPopupOpensOnTypingAndSupportsCtrl0ForNull()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var longText = new string('x', EditRowValueParser.PopupEditorLengthThreshold + 1);
            var fakeSession = new FakeEditRowsSession
            {
                RowsProvider = () =>
                [
                    new EditRowSnapshot(["1", "Orlando", longText, null, "Orlando"], [1, "Orlando", longText, null, "Orlando"]),
                    new EditRowSnapshot(["2", "Keith", "India", "keith@example.com", "Keith (India)"], [2, "Keith", "India", "keith@example.com", "Keith (India)"])
                ]
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 2);

            var grid = Assert.IsType<ResultGrid>(view.Rows);
            grid.Surface.MoveCurrentCell(0, 2);
            grid.Surface.Focus();

            // Typing on a >256-char cell opens the popup editor with the typed text.
            grid.Surface.RaiseEvent(new TextInputEventArgs { Text = "Z", RoutedEvent = InputElement.TextInputEvent });
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            var typedDialog = Assert.Single(window.OwnedWindows.OfType<EditCellTextDialog>());
            var editor = FindControl<TextBox>(typedDialog, "EditRowsLongTextEditor");
            Assert.Equal("Z", editor.Text);
            ClickDialogButton(typedDialog, "EditRowsLongTextCancel");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            Assert.False(view.HasPendingRowEdit);

            // Opening with F2 and pressing Ctrl+0 inside the popup sets the nullable cell to NULL.
            PressKey(grid.Surface, Key.F2);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            var f2Dialog = Assert.Single(window.OwnedWindows.OfType<EditCellTextDialog>());
            PressKey(f2Dialog, Key.D0, KeyModifiers.Control);
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            Assert.True(view.HasPendingRowEdit);
            Assert.Null(view.EditState!.GetDisplayRow(0)[2]);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_05_08_ShortEditorPromotesToPopupPastThresholdAndPopupEscCancelsUnchangedRow()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var existingLong = new string('L', EditRowValueParser.PopupEditorLengthThreshold + 1);
            var pastedLong = new string('P', EditRowValueParser.PopupEditorLengthThreshold + 1);
            var fakeSession = new FakeEditRowsSession
            {
                RowsProvider = () =>
                [
                    new EditRowSnapshot(["1", "Orlando", "Australia", existingLong, "Orlando (Australia)"], [1, "Orlando", "Australia", existingLong, "Orlando (Australia)"]),
                    new EditRowSnapshot(["2", "Keith", "India", "keith@example.com", "Keith (India)"], [2, "Keith", "India", "keith@example.com", "Keith (India)"])
                ]
            };
            var server = new FakeEditRowsServerSession(fakeSession);
            var tab = await OpenEditRowsAsync(window, server);
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 2);

            var grid = Assert.IsType<ResultGrid>(view.Rows);

            // 1. Pasting >256 chars into a short cell's inline editor promotes to the multiline popup editor.
            grid.Surface.MoveCurrentCell(0, 2);
            grid.Surface.Focus();
            PressKey(grid.Surface, Key.F2);
            Update(window);
            var inlineEditor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            inlineEditor.Text = pastedLong;
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            Assert.Null(view.ActiveCellEditor);

            var promotedDialog = Assert.Single(window.OwnedWindows.OfType<EditCellTextDialog>());
            var popupEditor = FindControl<TextBox>(promotedDialog, "EditRowsLongTextEditor");
            Assert.Equal(pastedLong, popupEditor.Text);
            ClickDialogButton(promotedDialog, "EditRowsLongTextOk");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            Assert.Equal(pastedLong, view.EditState!.GetDisplayRow(0)[2]);

            // Reset row 0 before testing Esc in an unchanged long-text cell.
            PressKey(grid.Surface, Key.Escape);
            Update(window);
            Assert.False(view.HasPendingRowEdit);

            // 2. Edit short cell (Name), move to unchanged long cell (Email), open with F2, press Esc -> cancels whole row.
            grid.Surface.MoveCurrentCell(0, 1);
            PressKey(grid.Surface, Key.F2);
            Update(window);
            view.ActiveCellEditor!.Text = "Pending Short Edit";
            PressKey(view.ActiveCellEditor, Key.Tab);
            Update(window);
            grid.Surface.MoveCurrentCell(0, 3);
            Assert.True(view.HasPendingRowEdit);

            PressKey(grid.Surface, Key.F2);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditCellTextDialog>().Any());
            var unchangedLongDialog = Assert.Single(window.OwnedWindows.OfType<EditCellTextDialog>());
            PressKey(unchangedLongDialog, Key.Escape);
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<EditCellTextDialog>().Any());

            Assert.False(view.HasPendingRowEdit);
            Assert.Equal("Orlando", view.EditState.GetDisplayRow(0)[1]);
            Assert.Equal(existingLong, view.EditState.GetDisplayRow(0)[3]);

            // Moving to row 1 sends no UPDATE because Esc cancelled the entire row.
            grid.Surface.MoveCurrentCell(1, 1);
            Update(window);
            Assert.Empty(fakeSession.UpdateCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_08_EscWhileUpdateIsInFlightDoesNotDiscardPendingEditBeforeServerRejectsIt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var updateStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pendingUpdate = new TaskCompletionSource<EditRowCommitResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var fakeSession = new FakeEditRowsSession
            {
                OnUpdate = (_, _, _, _) =>
                {
                    updateStarted.TrySetResult();
                    return pendingUpdate.Task;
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
            view.ActiveCellEditor!.Text = "DelayedCheckViolation";
            PressKey(view.ActiveCellEditor, Key.Down);

            await updateStarted.Task;
            Assert.True(view.IsCommitting);

            // Pressing Esc while awaiting the server response must NOT discard the pending row edit.
            PressKey(grid.Surface, Key.Escape);
            Update(window);
            Assert.True(view.HasPendingRowEdit);
            Assert.Equal("DelayedCheckViolation", view.EditState!.GetDisplayRow(0)[1]);

            pendingUpdate.SetResult(EditRowCommitResult.ServerError(
                "The UPDATE statement conflicted with the CHECK constraint \"CK_Customers_Name\".",
                [new OperationError("The UPDATE statement conflicted with the CHECK constraint \"CK_Customers_Name\".", 0, new ServerError(547, 16, 0, null, 1))]));

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<ErrorDialog>()), "ErrorOk");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<ErrorDialog>().Any() && !view.IsCommitting);

            Assert.True(view.HasPendingRowEdit);
            Assert.True(view.EditState.HasCommitError);
            Assert.Equal(0, grid.Surface.CurrentCell?.Row);
            Assert.Equal("DelayedCheckViolation", view.EditState.GetDisplayRow(0)[1]);
            using (var bitmap = Render(window))
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, -1) && entry.Text == "!");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_06_LeavingNewRowInsertsAndDisplaysGeneratedIdentity()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = view.Rows!;
            ClickDialogButton(view, "EditRowsNewRow");
            Assert.Equal(new GridCell(3, 1), grid.Surface.CurrentCell);
            grid.Surface.RaiseEvent(new TextInputEventArgs
            {
                Text = "New customer",
                RoutedEvent = InputElement.TextInputEvent
            });
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            PressKey(editor, Key.Up);
            await WaitUntilAsync(window, () => grid.RowCount == 4 && !view.HasPendingRowEdit);

            Assert.Equal("New customer", Assert.Single(Assert.Single(session.InsertCalls)).Value);
            Assert.Equal("4", view.EditState!.GetCellDisplayText(3, 0));
            Assert.Equal(new GridCell(2, 1), grid.Surface.CurrentCell);
            Assert.Equal(4, grid.Surface.PlaceholderRow);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_O37_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = theme;
                    Update(window);
                    using var bitmap = Render(window);
                    bitmap.Save(Path.Combine(screenshots, $"O-37-edit-rows-{name}.png"), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OE007_07_12_DeleteConfirmsWholeRowsAndReportsFailingRowWithoutRemovingAny(bool fails)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession { DeleteFails = fails };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var grid = view.Rows!;

            // A cell selection in a grid must not delete its row.
            grid.Surface.MoveCurrentCell(0, 1);
            PressKey(grid.Surface, Key.Delete);
            Assert.Empty(window.OwnedWindows);
            SelectRowHeader(grid, 0);
            SelectRowHeader(grid, fails ? 2 : 1, RawInputModifiers.Shift);
            PressKey(grid.Surface, Key.Delete);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowsDeleteDialog>().Any());
            Assert.Empty(session.DeleteCalls);
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowsDeleteDialog>()), "EditRowsDeleteNo");
            await WaitUntilAsync(window, () => !view.IsCommitting);
            Assert.Empty(session.DeleteCalls);

            PressKey(grid.Surface, Key.Delete);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowsDeleteDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowsDeleteDialog>()), "EditRowsDeleteYes");
            if (fails)
            {
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
                var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), block =>
                    block.Text?.Contains("Row 2: Foreign key constraint", StringComparison.Ordinal) == true);
                Assert.Equal(3, grid.RowCount);
                ClickDialogButton(dialog, "ErrorOk");
            }
            await WaitUntilAsync(window, () => !view.IsCommitting);
            Assert.Equal(fails ? new object?[] { 1, 2, 3 } : [1, 2],
                Assert.Single(session.DeleteCalls).Select(row => row.OriginalValues[0]));
            Assert.Equal(fails ? 3 : 1, grid.RowCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OE007_11_PastingSpreadsheetRowsInsertsEachValidRowAndReportsFailures(bool invalidThirdRow)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = view.Rows!;
            SelectRowHeader(grid, 3);
            await window.Clipboard!.SetTextAsync("\tNew One\tIndia\tNULL\t\r\n\t\"New\tTwo\"\tGermany\tNULL\t\r\n" +
                (invalidThirdRow ? "wrong width\r\n" : ""));
            if (invalidThirdRow)
            {
                var menu = grid.Surface.ContextMenu!;
                menu.Open(grid.Surface);
                Update(window);
                var paste = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "EditRowsPaste");
                Assert.True(paste.IsEnabled);
                paste.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                menu.Close();
            }
            else
                PressKey(grid.Surface, Key.V, KeyModifiers.Control);
            if (invalidThirdRow)
            {
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
                var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), block =>
                    block.Text?.Contains("Row 3:", StringComparison.Ordinal) == true);
                ClickDialogButton(dialog, "ErrorOk");
            }
            await WaitUntilAsync(window, () => grid.RowCount == 5 && !view.IsCommitting);

            Assert.Equal(2, session.InsertCalls.Count);
            Assert.Equal("New One", view.EditState!.GetCellDisplayText(3, 1));
            Assert.Equal("New\tTwo", view.EditState.GetCellDisplayText(4, 1));
            Assert.Equal(5, grid.Surface.PlaceholderRow);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_11_PastingIntoDisjointWholeRowsUsesTheSelectedRowsInGridOrder()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new FakeEditRowsSession();
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);

            var grid = view.Rows!;
            SelectRowHeader(grid, 2);
            SelectRowHeader(grid, 0, RawInputModifiers.Control);
            await window.Clipboard!.SetTextAsync("1\tFirst\tAustralia\tNULL\t\r\n3\tLast\tGermany\tdonna@example.com\t");
            PressKey(grid.Surface, Key.V, KeyModifiers.Control);
            await WaitUntilAsync(window, () => session.UpdateCalls.Count == 2 && !view.IsCommitting);

            Assert.Equal(new object?[] { 1, 3 }, session.UpdateCalls.Select(call => call.OriginalRow.OriginalValues[0]));
            Assert.Equal("Keith", view.EditState!.GetCellDisplayText(1, 1));
            Assert.Equal("Last", view.EditState.GetCellDisplayText(2, 1));
            Assert.Empty(session.InsertCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_11_PasteIntoKeylessPlaceholderContinuesAfterDraftReloadsTheGrid()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var persisted = new List<EditRowSnapshot>();
            var session = new FakeEditRowsSession
            {
                Metadata = new("dbo", "Customers", [new("Name", "nvarchar", IsNullable: true, MaxLength: 100)], []),
                RowsProvider = () => persisted.ToArray(),
                OnInsert = values =>
                {
                    var value = Assert.IsType<string>(Assert.Single(values).Value);
                    persisted.Add(new([value], [value]));
                    return EditRowCommitResult.Committed(null);
                }
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 0);
            var grid = view.Rows!;
            grid.Surface.MoveCurrentCell(0, 0);
            PressKey(grid.Surface, Key.F2);
            Assert.IsType<TextBox>(view.ActiveCellEditor).Text = "Draft";
            SelectRowHeader(grid, 0);
            Assert.True(view.HasPendingRowEdit);
            Assert.Empty(session.InsertCalls);

            await window.Clipboard!.SetTextAsync("First\r\nSecond");
            PressKey(grid.Surface, Key.V, KeyModifiers.Control);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3 && !view.IsCommitting);

            Assert.NotSame(grid, view.Rows);
            Assert.Equal(new[] { "Draft", "First", "Second" },
                Enumerable.Range(0, 3).Select(row => view.EditState!.GetCellDisplayText(row, 0)));
            Assert.Equal(3, session.InsertCalls.Count);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("EditRowsConflictOverwrite")]
    [InlineData("EditRowsConflictRefresh")]
    [InlineData("EditRowsConflictKeepEditing")]
    public async Task OE007_07_DeleteConflictCanRetryTheWholeSelectionOrLeaveItIntact(string choice)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var serverRow = new EditRowSnapshot(
                ["2", "Changed on server", "India", null, null], [2, "Changed on server", "India", null, null]);
            var session = new FakeEditRowsSession
            {
                OnDelete = overwrite => overwrite.Contains(1)
                    ? new(EditRowCommitResult.Committed(null))
                    : new(EditRowCommitResult.ConcurrencyConflict(serverRow, rowDeletedOnServer: false), 1)
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 3);
            var grid = view.Rows!;
            SelectRowHeader(grid, 0);
            SelectRowHeader(grid, 1, RawInputModifiers.Shift);
            PressKey(grid.Surface, Key.Delete);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowsDeleteDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<EditRowsDeleteDialog>()), "EditRowsDeleteYes");
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            Assert.Equal(3, grid.RowCount);
            var dialog = Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>());
            Assert.Contains("Grid row 2", FindControl<TextBlock>(dialog, "EditRowsConflictMessage").Text, StringComparison.Ordinal);
            ClickDialogButton(dialog, choice);
            await WaitUntilAsync(window, () => !view.IsCommitting);

            if (choice == "EditRowsConflictOverwrite")
            {
                Assert.Equal(2, session.DeleteCalls.Count);
                Assert.Equal(new object?[] { 1, 2 }, session.DeleteCalls[1].Select(row => row.OriginalValues[0]));
                Assert.Equal(1, Assert.Single(session.DeleteOverwriteCalls[1]));
                Assert.Equal(1, grid.RowCount);
                Assert.Equal("Donna", view.EditState!.GetCellDisplayText(0, 1));
            }
            else
            {
                Assert.Single(session.DeleteCalls);
                Assert.Equal(3, grid.RowCount);
                Assert.Equal(choice == "EditRowsConflictRefresh" ? "Changed on server" : "Keith",
                    view.EditState!.GetCellDisplayText(1, 1));
                Assert.Equal(new[] { 0, 1 }, grid.Selection.SelectedWholeRows());
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("EditRowsConflictOverwrite", false)]
    [InlineData("EditRowsConflictRefresh", false)]
    [InlineData("EditRowsConflictRefresh", true)]
    [InlineData("EditRowsConflictKeepEditing", false)]
    public async Task OE007_11_PasteResolvesConflictingRowAndContinuesToTheNextRow(string choice, bool deleted)
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var serverRow = new EditRowSnapshot(
                ["1", "Changed on server", "Australia", null, null], [1, "Changed on server", "Australia", null, null]);
            var secondRow = new EditRowSnapshot(["2", "Keith", "India", null, null], [2, "Keith", "India", null, null]);
            var rows = new List<EditRowSnapshot>
            {
                new(["1", "Orlando", "Australia", null, null], [1, "Orlando", "Australia", null, null]),
                secondRow
            };
            var session = new FakeEditRowsSession
            {
                RowsProvider = () => rows.ToArray(),
                OnUpdate = (_, original, changes, overwrite) =>
                {
                    if (!overwrite && Equals(original.OriginalValues[0], 1))
                    {
                        if (deleted)
                            rows.RemoveAt(0);
                        return Task.FromResult(EditRowCommitResult.ConcurrencyConflict(deleted ? null : serverRow, deleted));
                    }
                    var updated = FakeEditRowsSession.ApplyChanges(original, changes);
                    int index = rows.FindIndex(row => Equals(row.OriginalValues[0], original.OriginalValues[0]));
                    rows[index] = updated;
                    return Task.FromResult(EditRowCommitResult.Committed(updated));
                }
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 2);
            var grid = view.Rows!;
            SelectRowHeader(grid, 0);
            await window.Clipboard!.SetTextAsync("1\tFirst Pasted\tAustralia\tNULL\t\r\n2\tSecond Pasted\tIndia\tNULL\t");
            PressKey(grid.Surface, Key.V, KeyModifiers.Control);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<EditRowConflictDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<EditRowConflictDialog>());
            Assert.Contains("clipboard row 1", FindControl<TextBlock>(dialog, "EditRowsConflictMessage").Text, StringComparison.Ordinal);
            Assert.Equal(!deleted, FindControl<Button>(dialog, "EditRowsConflictOverwrite").IsEnabled);
            ClickDialogButton(dialog, choice);

            bool overwrite = choice == "EditRowsConflictOverwrite";
            if (!overwrite)
            {
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
                var summary = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
                Assert.Contains(summary.GetVisualDescendants().OfType<TextBlock>(), block =>
                    block.Text?.Contains("Row 1:", StringComparison.Ordinal) == true);
                ClickDialogButton(summary, "ErrorOk");
            }
            await WaitUntilAsync(window, () => !view.IsCommitting && view.Rows?.Surface.PlaceholderRow == (deleted ? 1 : 2));

            Assert.Equal(overwrite ? new[] { false, true, false } : new[] { false, false },
                session.UpdateCalls.Select(call => call.Overwrite));
            Assert.Equal(2, session.UpdateCalls[^1].OriginalRow.OriginalValues[0]);
            Assert.Equal("Second Pasted", view.EditState!.GetCellDisplayText(deleted ? 0 : 1, 1));
            if (!deleted)
            {
                string firstName = choice switch
                {
                    "EditRowsConflictOverwrite" => "First Pasted",
                    "EditRowsConflictRefresh" => "Changed on server",
                    _ => "Orlando"
                };
                Assert.Equal(firstName, view.EditState.GetCellDisplayText(0, 1));
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE007_14_LeavingADuplicateKeylessRowShowsTheMultiRowRefusal()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var duplicate = new EditRowSnapshot(["Duplicate"], ["Duplicate"]);
            var session = new FakeEditRowsSession
            {
                Metadata = new("dbo", "Customers", [new("Name", "nvarchar", IsNullable: true, MaxLength: 100)], []),
                RowsProvider = () => [duplicate, duplicate],
                OnUpdate = (_, _, _, _) => Task.FromResult(EditRowCommitResult.MultipleRowsMatched())
            };
            var tab = await OpenEditRowsAsync(window, new FakeEditRowsServerSession(session));
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 2);
            var grid = view.Rows!;
            grid.Surface.MoveCurrentCell(0, 0);
            PressKey(grid.Surface, Key.F2);
            var editor = Assert.IsType<TextBox>(view.ActiveCellEditor);
            editor.Text = "Proposed edit";
            PressKey(editor, Key.Down);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), block =>
                block.Text == "The change was rolled back because the row is not unique and would affect more than one row.");
            ClickDialogButton(dialog, "ErrorOk");
            await WaitUntilAsync(window, () => !view.IsCommitting);

            Assert.True(view.HasPendingRowEdit);
            Assert.Equal(0, grid.Surface.CurrentCell?.Row);
            Assert.Equal("Proposed edit", Assert.Single(Assert.Single(session.UpdateCalls).Changes).Value);
            Assert.Equal("Duplicate", view.EditState!.GetCellDisplayText(1, 0));
        }
        finally
        {
            window.Close();
        }
    }

    private static void SelectRowHeader(ResultGrid grid, int row, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var surface = grid.Surface;
        var point = new Point(8, surface.Layout.RowHeight * (row + 1.5));
        var window = (Window)TopLevel.GetTopLevel(grid)!;
        var translated = surface.TranslatePoint(point, window)!.Value;
        window.MouseDown(translated, MouseButton.Left, modifiers);
        window.MouseUp(translated, MouseButton.Left, modifiers);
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

    private static void ClickDialogButton(Control dialog, string buttonName)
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
        public EditRowsTableMetadata? Metadata { get; init; }
        public EditRowsColumn NameColumn { get; init; } = new("Name", "nvarchar", IsNullable: false, MaxLength: 100);
        public Func<IReadOnlyList<EditRowSnapshot>>? RowsProvider { get; init; }
        public Func<EditRowsTableMetadata, EditRowSnapshot, IReadOnlyList<EditRowCellUpdate>, bool, Task<EditRowCommitResult>>? OnUpdate { get; init; }

        public Task<EditRowsTableMetadata> LoadMetadataAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Metadata ?? new EditRowsTableMetadata(
                "dbo",
                "Customers",
                [
                    new EditRowsColumn("CustomerId", "int", IsNullable: false, IsIdentity: true),
                    NameColumn,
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
            if (RowsProvider != null)
            {
                foreach (var row in RowsProvider())
                    onRow(row);
                return Task.CompletedTask;
            }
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

        public List<IReadOnlyList<EditRowCellUpdate>> InsertCalls { get; } = [];
        public List<IReadOnlyList<EditRowSnapshot>> DeleteCalls { get; } = [];
        public List<int[]> DeleteOverwriteCalls { get; } = [];
        public Func<IReadOnlyList<EditRowCellUpdate>, EditRowCommitResult>? OnInsert { get; init; }
        public Func<IReadOnlySet<int>, EditRowsDeleteResult>? OnDelete { get; init; }
        public bool DeleteFails { get; init; }

        public Task<EditRowCommitResult> InsertRowAsync(EditRowsTableMetadata metadata,
            IReadOnlyList<EditRowCellUpdate> values, CancellationToken cancellationToken = default)
        {
            InsertCalls.Add(values);
            if (OnInsert != null)
                return Task.FromResult(OnInsert(values));
            int id = 3 + InsertCalls.Count;
            var original = new EditRowSnapshot(
                [id.ToString(System.Globalization.CultureInfo.InvariantCulture), null, null, null, null],
                [id, null, null, null, null]);
            return Task.FromResult(EditRowCommitResult.Committed(ApplyChanges(original, values)));
        }

        public Task<EditRowsDeleteResult> DeleteRowsAsync(EditRowsTableMetadata metadata,
            IReadOnlyList<EditRowSnapshot> rows, CancellationToken cancellationToken = default,
            IReadOnlySet<int>? overwriteRowIndices = null)
        {
            DeleteCalls.Add(rows);
            DeleteOverwriteCalls.Add(overwriteRowIndices?.ToArray() ?? []);
            if (OnDelete != null)
                return Task.FromResult(OnDelete(overwriteRowIndices ?? new HashSet<int>()));
            return Task.FromResult(DeleteFails
                ? new EditRowsDeleteResult(EditRowCommitResult.ServerError("Foreign key constraint"), 1)
                : new EditRowsDeleteResult(EditRowCommitResult.Committed(null)));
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
