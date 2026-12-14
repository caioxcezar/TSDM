using System.Data.Common;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class AvailableDatabasesSelectorTests
{
    [AvaloniaFact]
    public async Task QE005_3_ChoosingDatabaseInSelectorSwitchesSessionAndUpdatesTitleAndStatusBar()
    {
        var session = new FakeDatabaseSession(["master", "msdb", "Sales", "tempdb"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "master",
            Spid = 55
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var selector = FindSelector(window);

            Assert.True(selector.IsEnabled);
            Assert.Equal("Available Databases", AutomationProperties.GetName(selector));
            Assert.Equal("master", selector.SelectedItem);

            // Opening the drop-down fetches the available databases from the server.
            selector.IsDropDownOpen = true;
            await WaitUntilAsync(() => queryDoc.AvailableDatabases.Count == 4);
            Update(window);
            Assert.Equal(["master", "msdb", "Sales", "tempdb"], queryDoc.AvailableDatabases);

            // Choosing another database switches the session and updates title and status bar.
            selector.SelectedItem = "Sales";
            await WaitUntilAsync(() => session.Database == "Sales");
            Update(window);

            Assert.Equal(["Sales"], session.ChangeRequests);
            Assert.Equal("Sales", selector.SelectedItem);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (55))", tab.Title);
            Assert.Equal("Sales", view.DatabaseStatus.Text);

            // SELECT DB_NAME() confirms the switched session database.
            view.Editor.Text = "SELECT DB_NAME();";
            await queryDoc.ExecuteAsync();
            Update(window);
            var grid = Assert.Single(view.ResultsPane.GetVisualDescendants().OfType<ResultGrid>());
            Assert.Equal("Sales", grid.Store.Read(0)[0]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_4_ExecutingUseMsdbUpdatesSelectorTitleAndStatusBar()
    {
        var session = new FakeDatabaseSession(["master", "msdb", "tempdb"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "master",
            Spid = 61
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var selector = FindSelector(window);

            Assert.Equal("master", selector.SelectedItem);

            view.Editor.Text = "USE msdb;";
            await queryDoc.ExecuteAsync();
            Update(window);

            Assert.Equal("msdb", session.Database);
            Assert.Equal("msdb", selector.SelectedItem);
            Assert.Equal("SQLQuery1.sql - srv01.msdb (sa (61))", tab.Title);
            Assert.Equal("msdb", view.DatabaseStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_5_SelectingInaccessibleDatabaseShowsServerErrorAndRevertsSelector()
    {
        const string serverError = "The server principal \"app_reader\" is not able to access the database \"RestrictedDb\" under the current security context.";
        var session = new FakeDatabaseSession(["master", "msdb", "RestrictedDb"])
        {
            Server = "srv01",
            Login = "app_reader",
            Database = "master",
            Spid = 62,
            DenyDatabase = "RestrictedDb",
            DenyErrorMessage = serverError
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var selector = FindSelector(window);

            selector.IsDropDownOpen = true;
            await WaitUntilAsync(() => queryDoc.AvailableDatabases.Count == 3);
            selector.IsDropDownOpen = false;
            Update(window);

            // Selecting an inaccessible database shows ErrorDialog with the server error and reverts.
            selector.SelectedItem = "RestrictedDb";
            var dialog = await WaitForDialogAsync<ErrorDialog>(window);
            var details = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>(), box => box.Name == "TechnicalDetails");
            Assert.Contains(serverError, details.Text ?? string.Empty, StringComparison.Ordinal);
            ClickButton(dialog, "ErrorOk");
            await WaitUntilAsync(() => !dialog.IsVisible);
            Update(window);

            Assert.Equal("master", session.Database);
            Assert.Equal("master", selector.SelectedItem);
            Assert.Equal("SQLQuery1.sql - srv01.master (app_reader (62))", tab.Title);
            Assert.Equal("master", view.DatabaseStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH004_3_DatabaseListShowsCurrentDatabaseCachesListAndUpdatesAfterUseOtherDb()
    {
        var session = new FakeDatabaseSession(["master", "otherdb", "tempdb"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "master",
            Spid = 63
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var selector = FindSelector(window);

            Assert.Equal("master", selector.SelectedItem);

            // Opening the drop-down twice within 30 s only queries the server once.
            selector.IsDropDownOpen = true;
            await WaitUntilAsync(() => session.ListCallCount == 1);
            selector.IsDropDownOpen = false;
            Update(window);

            selector.IsDropDownOpen = true;
            Update(window);
            selector.IsDropDownOpen = false;
            Assert.Equal(1, session.ListCallCount);

            // Executing USE otherdb updates the selector.
            view.Editor.Text = "USE otherdb;";
            await queryDoc.ExecuteAsync();
            Update(window);

            Assert.Equal("otherdb", selector.SelectedItem);
            Assert.Equal("otherdb", view.DatabaseStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_13_AfterUseTempdbExecutesDatabaseSelectorShowsTempdb()
    {
        var session = new FakeDatabaseSession(["master", "msdb", "tempdb"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "master",
            Spid = 64
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var selector = FindSelector(window);

            view.Editor.Text = "USE tempdb;";
            await queryDoc.ExecuteAsync();
            Update(window);

            Assert.Equal("tempdb", selector.SelectedItem);
            Assert.Equal("SQLQuery1.sql - srv01.tempdb (sa (64))", tab.Title);
            Assert.Equal("tempdb", view.DatabaseStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_SelectorDisablesWhileExecutingClearsOnDisconnectAndFollowsActiveTab()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session1 = new FakeDatabaseSession(["master", "Billing", "Sales"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "Sales",
            Spid = 70,
            OnExecute = async (_, ct) =>
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session1) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var selector = FindSelector(window);
            var host = FindToolbarHost(window);
            Assert.False(host.IsVisible);

            var tab1 = OpenQuery(window, dock);
            var query1 = State(tab1);
            var view1 = Assert.IsType<QueryDocumentView>(tab1.Content);
            Assert.True(host.IsVisible);
            Assert.True(selector.IsEnabled);
            Assert.Equal("Sales", selector.SelectedItem);

            // Selector disables while executing.
            view1.Editor.Text = "SELECT 1;";
            window.Commands["ExecuteQuery"].Execute(null);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Update(window);
            Assert.False(selector.IsEnabled);

            release.SetResult();
            await WaitUntilAsync(() => !query1.IsExecuting);
            Update(window);
            Assert.True(selector.IsEnabled);

            // Second tab switched to a different database updates the selector when switching tabs.
            var tab2 = OpenQuery(window, dock);
            var query2 = State(tab2);
            Assert.True(await query2.SelectDatabaseAsync("Billing"));
            Update(window);
            Assert.Equal("Billing", selector.SelectedItem);

            dock.ActiveDockable = tab1;
            Update(window);
            Assert.Equal("Sales", selector.SelectedItem);

            // Disconnect empties and disables the selector.
            Assert.True(await query1.DisconnectAsync());
            Update(window);
            Assert.False(selector.IsEnabled);
            Assert.Null(selector.SelectedItem);
            Assert.Empty(query1.AvailableDatabases);

            // Switching back to connected tab2 restores Billing and enables the selector.
            dock.ActiveDockable = tab2;
            Update(window);
            Assert.True(selector.IsEnabled);
            Assert.Equal("Billing", selector.SelectedItem);
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE005_ReopeningDropDownDuringRefreshSharesTheInFlightListRequest()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeDatabaseSession(["master", "msdb", "tempdb"])
        {
            Server = "srv01",
            Login = "sa",
            Database = "master",
            Spid = 76,
            ListGate = gate
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var selector = FindSelector(window);

            // Open, close and reopen before the first list request returns. A non-MARS
            // connection rejects a second concurrent command, so only one may be sent.
            selector.IsDropDownOpen = true;
            selector.IsDropDownOpen = false;
            selector.IsDropDownOpen = true;
            Update(window);
            Assert.Equal(1, session.ListCallCount);

            gate.SetResult();
            await WaitUntilAsync(() => queryDoc.AvailableDatabases.Count == 3);
            Assert.Equal(1, session.ListCallCount);
            Assert.Empty(window.OwnedWindows.OfType<ErrorDialog>());
        }
        finally
        {
            gate.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE005_InlineCompletionHighlightsSuffixAndBackspaceEditsPrefix()
    {
        var session = new FakeDatabaseSession(["master", "dbdirector", "dbdiagram"]);
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var editor = Assert.IsType<QueryDocumentView>(OpenQuery(window, FindDock(window)).Content).Editor;
            var selector = FindSelector(window);
            var input = FindInput(selector);
            editor.TextArea.Focus();
            Click(window, input, new Point(16, input.Bounds.Height / 2));
            Assert.True(input.IsFocused);
            Assert.False(selector.IsDropDownOpen);
            Assert.Equal("master", input.SelectedText);
            Assert.Equal(1, session.ListCallCount);

            window.KeyTextInput("DBDI");
            Update(window);
            Assert.Equal("DBDIagram", input.Text);
            Assert.Equal("agram", input.SelectedText);
            window.KeyTextInput("r");
            Update(window);
            Assert.Equal("DBDIrector", input.Text);
            Assert.Equal("ector", input.SelectedText);

            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            Update(window);
            Assert.Equal("DBDIagram", input.Text);
            Assert.Equal("agram", input.SelectedText);
            window.KeyTextInput("z");
            Update(window);
            Assert.Equal("DBDIz", input.Text);
            Assert.Empty(input.SelectedText);
            Assert.Empty(session.ChangeRequests);

            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            Update(window);
            Assert.Equal("agram", input.SelectedText);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Update(window);
            Assert.Equal(["dbdiagram"], session.ChangeRequests);
            Assert.Equal("dbdiagram", input.Text);
            Assert.True(editor.TextArea.IsFocused);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE005_EscapeUnmatchedEnterAndFocusLossRestoreSessionDatabase()
    {
        var session = new FakeDatabaseSession(["master", "msdb"]);
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var editor = Assert.IsType<QueryDocumentView>(OpenQuery(window, FindDock(window)).Content).Editor;
            var selector = FindSelector(window);
            var input = FindInput(selector);
            selector.FocusInput();
            window.KeyTextInput("msdb");
            Update(window);
            Assert.Equal("msdb", input.Text);
            Assert.Empty(session.ChangeRequests);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal("master", input.Text);
            Assert.True(editor.TextArea.IsFocused);

            selector.FocusInput();
            window.KeyTextInput("unknown");
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal("master", input.Text);
            Assert.True(editor.TextArea.IsFocused);

            selector.FocusInput();
            window.KeyTextInput("ms");
            Update(window);
            Assert.Equal("db", input.SelectedText);
            editor.TextArea.Focus();
            Assert.Equal("master", input.Text);
            Assert.Empty(session.ChangeRequests);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_CtrlUFocusesAndRefreshesWithoutLosingAnInProgressPrefix()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeDatabaseSession(["master", "dbdirector"]) { ListGate = gate };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            var selector = FindSelector(window);
            var input = FindInput(selector);
            editor.TextArea.Focus();

            window.KeyPress(Key.U, RawInputModifiers.Control, PhysicalKey.U, "u");
            Assert.True(input.IsFocused);
            Assert.Equal("master", input.SelectedText);
            Assert.True(selector.LoadingBar.IsVisible);
            Assert.Equal(1, session.ListCallCount);

            window.KeyTextInput("dbdi");
            Update(window);
            Assert.Equal("dbdi", input.Text);
            gate.SetResult();
            await WaitUntilAsync(() => !selector.LoadingBar.IsVisible);
            Assert.Equal("dbdirector", input.Text);
            Assert.Equal("rector", input.SelectedText);
            Assert.Empty(session.ChangeRequests);

            editor.TextArea.Focus();
            window.KeyPress(Key.U, RawInputModifiers.Control, PhysicalKey.U, "u");
            Assert.Equal(1, session.ListCallCount);
            editor.TextArea.Focus();
            State(tab).SetAvailableDatabases(["master"]); // Seed a stale cache.
            window.KeyPress(Key.U, RawInputModifiers.Control, PhysicalKey.U, "u");
            Assert.Equal(2, session.ListCallCount);
            Assert.Equal("master", input.SelectedText);
        }
        finally
        {
            gate.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE005_DropDownButtonAltDownAndF4OpenSortedListAndSelectionCommits()
    {
        var session = new FakeDatabaseSession(["tempdb", "master", "Analytics"]);
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            OpenQuery(window, FindDock(window));
            var selector = FindSelector(window);
            Click(window, selector, new Point(selector.Bounds.Width - 10, selector.Bounds.Height / 2));
            Assert.True(selector.IsDropDownOpen);
            Assert.Equal(["Analytics", "master", "tempdb"], selector.Items.Cast<string>());
            Click(window, Assert.IsType<ComboBoxItem>(selector.ContainerFromItem("Analytics")), new Point(12, 8));
            Assert.Equal(["Analytics"], session.ChangeRequests);
            Assert.False(selector.IsDropDownOpen);

            selector.FocusInput();
            window.KeyPress(Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null);
            Update(window);
            Assert.True(selector.IsDropDownOpen);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(selector.IsDropDownOpen);
            selector.FocusInput();
            window.KeyPress(Key.F4, RawInputModifiers.None, PhysicalKey.F4, null);
            Update(window);
            Assert.True(selector.IsDropDownOpen);
            var current = Assert.IsType<ComboBoxItem>(selector.ContainerFromItem("Analytics"));
            Assert.True(current.IsFocused);
            var popup = Assert.IsAssignableFrom<TopLevel>(TopLevel.GetTopLevel(current));
            popup.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Assert.True(Assert.IsType<ComboBoxItem>(selector.ContainerFromItem("master")).IsFocused);
            popup.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal(["Analytics", "master"], session.ChangeRequests);
            Assert.False(selector.IsDropDownOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_1_LoadingBarIsShownWhileTheDatabaseListIsFetchedAndHiddenAfterwards()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeDatabaseSession(["master", "msdb", "tempdb"]) { Spid = 77, ListGate = gate };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var queryDoc = State(OpenQuery(window, FindDock(window)));
            var selector = FindSelector(window);
            var bar = selector.LoadingBar;
            Update(window);

            Assert.False(bar.IsVisible);
            Assert.True(bar.IsIndeterminate);
            Assert.Same(selector, bar.FindAncestorOfType<AvailableDatabasesSelector>());

            selector.IsDropDownOpen = true;
            Update(window);
            Assert.True(queryDoc.IsLoadingDatabases);
            Assert.True(bar.IsEffectivelyVisible);
            Assert.Equal(VerticalAlignment.Bottom, bar.VerticalAlignment);

            gate.SetResult();
            await WaitUntilAsync(() => queryDoc.AvailableDatabases.Count == 3);
            Update(window);
            Assert.False(queryDoc.IsLoadingDatabases);
            Assert.False(bar.IsVisible);

            // A reopen within the 30 s cache window sends no request and shows no bar.
            selector.IsDropDownOpen = false;
            selector.IsDropDownOpen = true;
            Update(window);
            Assert.Equal(1, session.ListCallCount);
            Assert.False(bar.IsVisible);
        }
        finally
        {
            gate.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE005_1_LoadingBarIsHiddenWhenTheDatabaseListRequestFails(bool refreshOnFocus)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeDatabaseSession(["master"])
        {
            Spid = 78,
            ListGate = gate,
            ListError = new FakeDatabaseException("Login timeout expired.")
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var queryDoc = State(OpenQuery(window, FindDock(window)));
            var selector = FindSelector(window);

            if (refreshOnFocus)
                selector.FocusInput();
            else
                selector.IsDropDownOpen = true;
            Update(window);
            Assert.True(selector.LoadingBar.IsVisible);

            gate.SetResult();
            var dialog = await WaitForDialogAsync<ErrorDialog>(window);
            // The loading state ends before the error dialog is shown.
            Assert.False(queryDoc.IsLoadingDatabases);
            Assert.False(selector.LoadingBar.IsVisible);
            ClickButton(dialog, "ErrorOk");
            await WaitUntilAsync(() => !dialog.IsVisible);
            Update(window);
            Assert.Equal(1, session.ListCallCount);
        }
        finally
        {
            gate.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE005_1_LoadingBarIsNotFocusableIgnoresPointerAndHasAnAccessibleName()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var bar = FindSelector(window).LoadingBar;
            Assert.False(bar.Focusable);
            Assert.False(bar.IsHitTestVisible);
            Assert.Equal("Loading databases", AutomationProperties.GetName(bar));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureLoadingBarScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q14_LOADING_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeDatabaseSession(["master", "msdb", "tempdb"]) { Spid = 79, ListGate = gate };
        var window = new MainWindow { Width = 1100, Height = 300, ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var queryDoc = State(OpenQuery(window, FindDock(window)));
            var refresh = queryDoc.RefreshAvailableDatabasesAsync();
            Update(window);
            await Task.Delay(400);
            Update(window);
            Assert.True(FindSelector(window).LoadingBar.IsVisible);
            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-14-loading-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            gate.SetResult();
            await refresh;
        }
        finally
        {
            gate.TrySetResult();
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureInlineCompletionScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q14_INLINE_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new FakeDatabaseSession(["master", "dbdirector", "msdb", "tempdb"]);
        var window = new MainWindow { Width = 1100, Height = 300, ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            OpenQuery(window, FindDock(window));
            var selector = FindSelector(window);
            selector.FocusInput();
            window.KeyTextInput("dbdi");
            Update(window);
            Assert.Equal("rector", FindInput(selector).SelectedText);
            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-14-inline-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE005_ConnectOnDisconnectedEditor_EnablesSelectorWithConnectedDatabase()
    {
        var initial = new FakeDatabaseSession(["master"]) { Database = "master" };
        var connected = new FakeDatabaseSession(["master", "Sales", "tempdb"])
        {
            Server = "srv02",
            Database = "Sales",
            Spid = 61
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(initial),
            OpenQuerySession = (_, _, _, _) => Task.FromResult<IQuerySession>(connected)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var selector = FindSelector(window);

            // A script opened from a project or a file starts like a disconnected editor.
            Assert.True(await queryDoc.DisconnectAsync());
            Update(window);
            Assert.False(selector.IsEnabled);

            var connect = queryDoc.ConnectFromMenuAsync();
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            FindControl<TextBox>(dialog, "ServerName").Text = "srv02";
            ClickButton(dialog, "Connect");
            Assert.True(await connect);
            Update(window);

            Assert.Same(connected, queryDoc.Session);
            Assert.True(queryDoc.CanSelectDatabase);
            Assert.True(selector.IsEnabled);
            Assert.Equal("Sales", selector.SelectedItem);

            selector.IsDropDownOpen = true;
            await WaitUntilAsync(() => queryDoc.AvailableDatabases.Count == 3);
            Update(window);
            Assert.Equal(1, connected.ListCallCount);
            Assert.Equal(["master", "Sales", "tempdb"], selector.ItemsSource!.Cast<string>());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_ChangeConnection_EnablesSelectorWithReplacementDatabase()
    {
        var original = new FakeDatabaseSession(["master", "Sales"]) { Database = "Sales" };
        var replacement = new FakeDatabaseSession(["master", "Billing"])
        {
            Server = "srv02",
            Database = "Billing",
            Spid = 91
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(original),
            OpenQuerySession = (_, _, _, _) => Task.FromResult<IQuerySession>(replacement)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var queryDoc = State(tab);
            var selector = FindSelector(window);
            Assert.True(selector.IsEnabled);
            Assert.Equal("Sales", selector.SelectedItem);

            var change = queryDoc.ChangeConnectionAsync();
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            FindControl<TextBox>(dialog, "ServerName").Text = "srv02";
            ClickButton(dialog, "Connect");
            Assert.True(await change);
            Update(window);

            Assert.Same(replacement, queryDoc.Session);
            Assert.True(selector.IsEnabled);
            Assert.Equal("Billing", selector.SelectedItem);
        }
        finally { window.Close(); }
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        return Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, dockable => dockable.Id == "documents"));
    }

    private static Document OpenQuery(MainWindow window, DocumentDock dock)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        return Assert.IsType<Document>(dock.ActiveDockable);
    }

    private static QueryDocument State(Document tab)
    {
        var state = tab.GetValue(QueryDocument.StateProperty);
        Assert.NotNull(state);
        return state;
    }

    private static AvailableDatabasesSelector FindSelector(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<AvailableDatabasesSelector>());

    private static TextBox FindInput(AvailableDatabasesSelector selector) =>
        Assert.Single(selector.GetVisualDescendants().OfType<TextBox>(), input => input.Name == "PART_EditableTextBox");

    private static void Click(MainWindow window, Control control, Point point)
    {
        var target = Assert.IsAssignableFrom<TopLevel>(TopLevel.GetTopLevel(control));
        var position = control.TranslatePoint(point, target)!.Value;
        target.MouseDown(position, MouseButton.Left);
        target.MouseUp(position, MouseButton.Left);
        Update(window);
    }

    private static Border FindToolbarHost(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "SqlEditorToolbarHost");

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for condition.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(15);
        }
    }

    private static async Task<TDialog> WaitForDialogAsync<TDialog>(MainWindow owner) where TDialog : Window
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            var dialog = owner.OwnedWindows.OfType<TDialog>().FirstOrDefault(window => window.IsVisible);
            if (dialog != null)
            {
                dialog.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                return dialog;
            }
            Assert.True(DateTime.UtcNow < deadline, $"Timed out waiting for {typeof(TDialog).Name}.");
            await Task.Delay(15);
        }
    }

    private static T FindControl<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void ClickButton(Window window, string name)
    {
        var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.Name == name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeDatabaseException(string message) : DbException(message);

    private sealed class FakeDatabaseSession(IReadOnlyList<string> serverDatabases) : IQuerySession
    {
        public string Server { get; init; } = "srv01";
        public string Login { get; init; } = "sa";
        public int Spid { get; init; } = 51;
        public string Database { get; set; } = "master";
        public string? DenyDatabase { get; init; }
        public string DenyErrorMessage { get; init; } = "Access denied.";
        public Func<string, CancellationToken, Task>? OnExecute { get; init; }
        public int ListCallCount { get; private set; }
        public TaskCompletionSource? ListGate { get; init; }
        public Exception? ListError { get; init; }
        public List<string> ChangeRequests { get; } = [];

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeDatabaseSession(serverDatabases)
            {
                Server = Server,
                Login = Login,
                Database = Database,
                Spid = Spid + 1
            });

        public async Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
        {
            ListCallCount++;
            var result = AvailableDatabaseList.Normalize(serverDatabases, Database);
            if (ListGate is { } gate)
                await gate.Task.ConfigureAwait(false);
            if (ListError is { } error)
                throw error;
            return result;
        }

        public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default)
        {
            ChangeRequests.Add(database);
            if (string.Equals(database, DenyDatabase, StringComparison.OrdinalIgnoreCase))
                throw new FakeDatabaseException(DenyErrorMessage);
            Database = database;
            return Task.CompletedTask;
        }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            if (OnExecute != null)
                await OnExecute(sql, cancellationToken);

            var trimmed = sql.Trim().TrimEnd(';').Trim();
            if (trimmed.StartsWith("USE ", StringComparison.OrdinalIgnoreCase))
            {
                var target = trimmed[4..].Trim().Trim('[', ']');
                Database = target;
                receive(new BatchEvent.DatabaseChanged(target));
            }
            else if (string.Equals(trimmed, "SELECT DB_NAME()", StringComparison.OrdinalIgnoreCase))
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("", "nvarchar", true)]));
                receive(new BatchEvent.Row(0, [Database]));
                receive(new BatchEvent.SetEnd(0));
            }
            receive(new BatchEvent.BatchEnd(true));
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
