using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE008_1_DialogShowsExecutionAndResultsTreeAndOpensOnGeneral()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            Assert.Equal("Query Options", dialog.Title);
            Assert.Equal(760, dialog.Width);
            Assert.Equal(460, dialog.Height);
            Assert.Equal(QueryOptionsDialog.PageIdExecutionGeneral, dialog.ActivePageId);

            var tree = Find<TreeView>(dialog, "QueryOptionsTree");
            var roots = tree.ItemsSource!.Cast<TreeViewItem>().ToArray();
            Assert.Equal(["Execution", "Results"], roots.Select(r => r.Header?.ToString()));
            Assert.Equal(["General", "Advanced", "ANSI"],
                roots[0].ItemsSource!.Cast<TreeViewItem>().Select(c => c.Header?.ToString()));
            Assert.Equal(["Grid", "Text"],
                roots[1].ItemsSource!.Cast<TreeViewItem>().Select(c => c.Header?.ToString()));

            var selected = Assert.IsType<TreeViewItem>(tree.SelectedItem);
            Assert.Equal("General", selected.Header?.ToString());

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
            Assert.Empty(window.OwnedWindows);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_2_GeneralShowsDefaults()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            Assert.Equal(0m, Find<NumericUpDown>(dialog, "SetRowCount").Value);
            Assert.Equal(2147483647m, Find<NumericUpDown>(dialog, "SetTextSize").Value);
            Assert.Equal(0m, Find<NumericUpDown>(dialog, "ExecutionTimeout").Value);
            Assert.Equal("GO", Find<TextBox>(dialog, "BatchSeparator").Text);
            Assert.True(Find<CheckBox>(dialog, "CheckOpenTransactions").IsChecked);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_3_SettingRowCountSendsChangedSetToActiveSessionOnly()
    {
        var firstSession = new FakeQuerySession { Spid = 51 };
        var secondSession = new FakeQuerySession { Spid = 52 };
        firstSession.Sibling = secondSession;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            var secondTab = OpenQuery(window, dock);

            // Switch back to the first editor and run once so initial session options are applied.
            dock.ActiveDockable = firstTab;
            Update(window);
            Assert.IsType<QueryDocumentView>(firstTab.Content).Editor.Text = "SELECT 1;";
            await State(firstTab).ExecuteAsync();
            Update(window);
            firstSession.AppliedOptionsSql.Clear();

            // Open Query Options on the first editor and set SET ROWCOUNT to 5.
            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
            var rowCount = Find<NumericUpDown>(dialog, "SetRowCount");
            rowCount.Value = 5;
            rowCount.Text = "5";
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Equal(["SET ROWCOUNT 5;"], firstSession.AppliedOptionsSql);
            Assert.Equal(5, State(firstTab).QueryOptions.RowCount);
            Assert.Empty(secondSession.AppliedOptionsSql);
            Assert.Equal(0, State(secondTab).QueryOptions.RowCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_4_ChangingBatchSeparatorToRunSplitsOnRunAndNotGo()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
            Find<TextBox>(dialog, "BatchSeparator").Text = "RUN";
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Equal("RUN", State(tab).QueryOptions.BatchSeparator);
            Assert.Equal("RUN", view.Editor.BatchSeparator);

            view.Editor.Text = "SELECT 1;\nGO\nRUN\nSELECT 2;";
            await State(tab).ExecuteAsync();
            Update(window);

            Assert.Equal(2, session.Sent.Count);
            Assert.Equal("SELECT 1;\nGO\n", session.Sent[0]);
            Assert.Equal("SELECT 2;", session.Sent[1]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_7_ResetToDefaultRestoresGeneralPageDefaults()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            var rowCount = Find<NumericUpDown>(dialog, "SetRowCount");
            var textSize = Find<NumericUpDown>(dialog, "SetTextSize");
            var timeout = Find<NumericUpDown>(dialog, "ExecutionTimeout");
            var separator = Find<TextBox>(dialog, "BatchSeparator");
            var checkTran = Find<CheckBox>(dialog, "CheckOpenTransactions");

            rowCount.Value = 5;
            rowCount.Text = "5";
            textSize.Value = 4096;
            textSize.Text = "4096";
            timeout.Value = 30;
            timeout.Text = "30";
            separator.Text = "RUN";
            checkTran.IsChecked = false;

            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);

            Assert.Equal(0m, rowCount.Value);
            Assert.Equal(2147483647m, textSize.Value);
            Assert.Equal(0m, timeout.Value);
            Assert.Equal("GO", separator.Text);
            Assert.True(checkTran.IsChecked);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_8_OptionsChangedDoNotAffectOtherOpenOrNewEditors()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var editor1 = OpenQuery(window, dock);
            var editor2 = OpenQuery(window, dock);

            dock.ActiveDockable = editor1;
            Update(window);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            var rowCount = Find<NumericUpDown>(dialog, "SetRowCount");
            rowCount.Value = 5;
            rowCount.Text = "5";
            var timeout = Find<NumericUpDown>(dialog, "ExecutionTimeout");
            timeout.Value = 12;
            timeout.Text = "12";
            Find<TextBox>(dialog, "BatchSeparator").Text = "RUN";
            Find<CheckBox>(dialog, "CheckOpenTransactions").IsChecked = false;

            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            var editor3 = OpenQuery(window, dock);

            Assert.Equal(5, State(editor1).QueryOptions.RowCount);
            Assert.Equal(12, State(editor1).QueryOptions.ExecutionTimeoutSeconds);
            Assert.Equal("RUN", State(editor1).QueryOptions.BatchSeparator);
            Assert.False(State(editor1).QueryOptions.CheckOpenTransactionsOnClose);

            Assert.Equal(QueryExecutionOptions.Default, State(editor2).QueryOptions);
            Assert.Equal(QueryExecutionOptions.Default, State(editor3).QueryOptions);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_ValidationRejectsEmptyBatchSeparatorAndCancelDiscards()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            Find<TextBox>(dialog, "BatchSeparator").Text = "   ";
            Click(Find<Button>(dialog, "OkButton"));
            Update(window);

            // Dialog stays open and shows the validation message.
            Assert.Contains(dialog, window.OwnedWindows);
            var error = Find<TextBlock>(dialog, "BatchSeparatorError");
            Assert.True(error.IsVisible);
            Assert.Equal("Batch separator cannot be empty.", error.Text);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal("GO", State(tab).QueryOptions.BatchSeparator);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_DisabledWhileExecuting()
    {
        var release = new TaskCompletionSource();
        var session = new FakeQuerySession
        {
            OnExecute = _ => release.Task
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT 1;";

            Assert.True(window.Commands["QueryOptions"].CanExecute(null));
            window.Commands["ExecuteQuery"].Execute(null);
            Update(window);

            Assert.True(State(tab).IsExecuting);
            Assert.False(window.Commands["QueryOptions"].CanExecute(null));

            release.SetResult();
            await WaitUntilAsync(window, () => !State(tab).IsExecuting);
            Assert.True(window.Commands["QueryOptions"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE008_DialogRendersInLightAndDarkThemes(bool dark)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));
            Update(window);

            CaptureQ19(dialog, dark);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE008_11_AdvancedShowsXactAbortAndSuppressAndAlwaysEncryptedRows()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAdvancedNode");
            Update(window);
            Assert.Equal(QueryOptionsDialog.PageIdExecutionAdvanced, dialog.ActivePageId);

            Assert.Equal("SET NOCOUNT", CheckBoxText(Find<CheckBox>(dialog, "SetNoCount")));
            Assert.False(Find<CheckBox>(dialog, "SetNoCount").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetNoExec").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetParseOnly").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetConcatNullYieldsNull").IsChecked);
            var xactAbort = Find<CheckBox>(dialog, "SetXactAbort");
            Assert.Equal("SET XACT_ABORT ON", CheckBoxText(xactAbort));
            Assert.False(xactAbort.IsChecked);

            Assert.True(Find<CheckBox>(dialog, "SetArithAbort").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetShowplanText").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetStatisticsTime").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetStatisticsIo").IsChecked);

            var isolation = Find<ComboBox>(dialog, "TransactionIsolationLevel");
            Assert.Equal("READ COMMITTED", isolation.SelectedItem?.ToString());
            Assert.Equal(["READ UNCOMMITTED", "READ COMMITTED", "REPEATABLE READ", "SERIALIZABLE", "SNAPSHOT"],
                isolation.ItemsSource!.Cast<object>().Select(item => item.ToString()));

            var deadlock = Find<ComboBox>(dialog, "DeadlockPriority");
            Assert.Equal("NORMAL", deadlock.SelectedItem?.ToString());
            Assert.Equal(["LOW", "NORMAL"], deadlock.ItemsSource!.Cast<object>().Select(item => item.ToString()));

            Assert.Equal(-1m, Find<NumericUpDown>(dialog, "LockTimeout").Value);
            Assert.Equal(0m, Find<NumericUpDown>(dialog, "QueryGovernorCostLimit").Value);

            Assert.True(Find<CheckBox>(dialog, "SuppressProviderMessageHeaders").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "DisconnectAfterExecution").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "ShowCompletionTime").IsChecked);

            var suppressUnsupported = Find<CheckBox>(dialog, "SuppressUnsupportedSettingErrors");
            Assert.Equal("Suppress error messages from unsupported settings", CheckBoxText(suppressUnsupported));
            Assert.False(suppressUnsupported.IsChecked);
            Assert.True(suppressUnsupported.IsEnabled);

            var alwaysEncrypted = Find<CheckBox>(dialog, "EnableAlwaysEncryptedParameterization");
            Assert.Equal("Enable Parameterization for Always Encrypted", CheckBoxText(alwaysEncrypted));
            Assert.False(alwaysEncrypted.IsChecked);
            Assert.False(alwaysEncrypted.IsEnabled);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_5_6_AdvancedSetNoCountAndStatisticsIoSendChangedSql()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT 1;";
            await State(tab).ExecuteAsync();
            Update(window);
            session.AppliedOptionsSql.Clear();

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAdvancedNode");
            Update(window);
            Find<CheckBox>(dialog, "SetNoCount").IsChecked = true;
            Find<CheckBox>(dialog, "SetStatisticsIo").IsChecked = true;
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Equal(["SET NOCOUNT ON;\nSET STATISTICS IO ON;"], session.AppliedOptionsSql);
            Assert.True(State(tab).QueryOptions.SetNoCount);
            Assert.True(State(tab).QueryOptions.SetStatisticsIo);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_AnsiMasterCheckBoxControlsChildrenAndSendsChangedSql()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT 1;";
            await State(tab).ExecuteAsync();
            Update(window);
            session.AppliedOptionsSql.Clear();

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAnsiNode");
            Update(window);
            Assert.Equal(QueryOptionsDialog.PageIdExecutionAnsi, dialog.ActivePageId);

            var master = Find<CheckBox>(dialog, "SetAnsiDefaults");
            Assert.Null(master.IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetQuotedIdentifier").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetAnsiNullDfltOn").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetImplicitTransactions").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetCursorCloseOnCommit").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetAnsiPadding").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetAnsiWarnings").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetAnsiNulls").IsChecked);

            // Clicking master from indeterminate unchecks all 7 children.
            PressControl(dialog, master);
            Update(window);
            Assert.False(master.IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetQuotedIdentifier").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetAnsiNulls").IsChecked);

            // Clicking master again checks all 7 children.
            PressControl(dialog, master);
            Update(window);
            Assert.True(master.IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetImplicitTransactions").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "SetCursorCloseOnCommit").IsChecked);

            // Unchecking one child returns master to indeterminate.
            Find<CheckBox>(dialog, "SetAnsiNulls").IsChecked = false;
            Update(window);
            Assert.Null(master.IsChecked);

            // Click master twice (indeterminate -> off -> on) to enable all 7 and accept.
            PressControl(dialog, master);
            Update(window);
            PressControl(dialog, master);
            Update(window);
            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Equal(["SET CURSOR_CLOSE_ON_COMMIT ON;\nSET IMPLICIT_TRANSACTIONS ON;"], session.AppliedOptionsSql);
            Assert.True(State(tab).QueryOptions.AnsiDefaultsState);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_7_ResetToDefaultRestoresAdvancedAndAnsiPagesIndependently()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            // Edit General
            Find<TextBox>(dialog, "BatchSeparator").Text = "RUN";

            // Edit Advanced
            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAdvancedNode");
            Update(window);
            Find<CheckBox>(dialog, "SetNoCount").IsChecked = true;
            Find<CheckBox>(dialog, "SetXactAbort").IsChecked = true;
            Find<CheckBox>(dialog, "ShowCompletionTime").IsChecked = false;

            // Edit ANSI
            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAnsiNode");
            Update(window);
            Find<CheckBox>(dialog, "SetImplicitTransactions").IsChecked = true;

            // Reset ANSI only
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.False(Find<CheckBox>(dialog, "SetImplicitTransactions").IsChecked);
            Assert.Null(Find<CheckBox>(dialog, "SetAnsiDefaults").IsChecked);

            // Advanced edits still intact until Advanced is reset
            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAdvancedNode");
            Update(window);
            Assert.True(Find<CheckBox>(dialog, "SetNoCount").IsChecked);
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.False(Find<CheckBox>(dialog, "SetNoCount").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "SetXactAbort").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "ShowCompletionTime").IsChecked);

            // General edit still intact
            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionGeneralNode");
            Update(window);
            Assert.Equal("RUN", Find<TextBox>(dialog, "BatchSeparator").Text);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_DisconnectAfterExecutionAndPerEditorMessageOptionsWork()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "hello"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "PRINT 'hello';";

            await State(tab).ApplyQueryOptionsAsync(State(tab).QueryOptions with
            {
                ShowCompletionTime = false,
                SuppressProviderMessageHeaders = false,
                DisconnectAfterExecution = true
            });

            await State(tab).ExecuteAsync();
            Update(window);

            Assert.Null(State(tab).Session);
            Assert.Contains("Microsoft.Data.SqlClient: hello", Pane(tab).Messages.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("Completion time:", Pane(tab).Messages.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE008_AdvancedAndAnsiPagesRenderInLightAndDarkThemes(bool dark)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAdvancedNode");
            Update(window);
            CaptureQ20(dialog, "advanced", dark);

            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionAnsiNode");
            Update(window);
            CaptureQ20(dialog, "ansi", dark);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE008_11_ResultsGridPageShowsSpecControlsDefaultsAndParentChildEnablement()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Assert.Equal(QueryOptionsDialog.PageIdResultsGrid, dialog.ActivePageId);

            Assert.Equal("Include the query in the result set", CheckBoxText(Find<CheckBox>(dialog, "GridIncludeQuery")));
            Assert.False(Find<CheckBox>(dialog, "GridIncludeQuery").IsChecked);

            Assert.Equal("Include column headers when dragging result sets",
                CheckBoxText(Find<CheckBox>(dialog, "GridIncludeHeadersWhenDragging")));
            Assert.False(Find<CheckBox>(dialog, "GridIncludeHeadersWhenDragging").IsChecked);

            var retainCrLf = Find<CheckBox>(dialog, "GridRetainCrLf");
            Assert.Equal("Retain CR/LF on copy or save", CheckBoxText(retainCrLf));
            Assert.False(retainCrLf.IsChecked);

            Assert.Equal("Discard results after execution", CheckBoxText(Find<CheckBox>(dialog, "GridDiscardResults")));
            Assert.False(Find<CheckBox>(dialog, "GridDiscardResults").IsChecked);

            var separateTab = Find<CheckBox>(dialog, "GridSeparateTab");
            var switchTab = Find<CheckBox>(dialog, "GridSwitchToResultsTab");
            Assert.Equal("Display results in a separate tab", CheckBoxText(separateTab));
            Assert.Equal("Switch to results tab after the query executes", CheckBoxText(switchTab));
            Assert.False(separateTab.IsChecked);
            Assert.False(switchTab.IsChecked);
            Assert.False(switchTab.IsEnabled);

            separateTab.IsChecked = true;
            Update(window);
            Assert.True(switchTab.IsEnabled);

            var jsonLink = Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink");
            Assert.Equal("Display JSON in text columns as Hyperlink", CheckBoxText(jsonLink));
            Assert.True(jsonLink.IsChecked);

            var quoteCsv = Find<CheckBox>(dialog, "GridQuoteCsv");
            Assert.Equal("Quote strings containing list separators when saving .csv results", CheckBoxText(quoteCsv));
            Assert.True(quoteCsv.IsChecked);

            // QE-008 §5: "Include column headers when saving the results grid" exists only in Tools ▸ Options.
            var labels = dialog.GetLogicalDescendants().OfType<CheckBox>().Select(CheckBoxText).ToArray();
            Assert.DoesNotContain("Include column headers when saving the results grid", labels);

            Assert.Equal(65535m, Find<NumericUpDown>(dialog, "GridMaxNonXmlChars").Value);
            var xmlSize = Find<ComboBox>(dialog, "GridMaxXmlSize");
            Assert.Equal("2 MB", xmlSize.SelectedItem?.ToString());
            Assert.Equal(["1 MB", "2 MB", "5 MB", "Unlimited"],
                xmlSize.ItemsSource!.Cast<object>().Select(item => item.ToString()));

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_ResultsTextPageShowsSpecControlsDefaultsEnablementAndValidation()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Assert.Equal(QueryOptionsDialog.PageIdResultsText, dialog.ActivePageId);

            var format = Find<ComboBox>(dialog, "TextOutputFormat");
            Assert.Equal("Column aligned", format.SelectedItem?.ToString());
            Assert.Equal(["Column aligned", "Comma delimited", "Tab delimited", "Space delimited", "Custom delimiter"],
                format.ItemsSource!.Cast<object>().Select(item => item.ToString()));

            var delimiter = Find<TextBox>(dialog, "TextCustomDelimiter");
            Assert.Equal(string.Empty, delimiter.Text);
            Assert.False(delimiter.IsEnabled);

            format.SelectedIndex = 4; // Custom delimiter
            Update(window);
            Assert.True(delimiter.IsEnabled);

            // Programmatic > 1 char value is rejected on OK with validation message.
            delimiter.Text = "||";
            Click(Find<Button>(dialog, "OkButton"));
            Update(window);
            Assert.Contains(dialog, window.OwnedWindows);
            var delimiterError = Find<TextBlock>(dialog, "TextCustomDelimiterError");
            Assert.True(delimiterError.IsVisible);
            Assert.Equal("Enter at most one character.", delimiterError.Text);

            delimiter.Text = "|";
            Update(window);
            Assert.False(delimiterError.IsVisible);

            Assert.Equal("Include column headers in the result set", CheckBoxText(Find<CheckBox>(dialog, "TextIncludeHeaders")));
            Assert.True(Find<CheckBox>(dialog, "TextIncludeHeaders").IsChecked);
            Assert.Equal("Include the query in the result set", CheckBoxText(Find<CheckBox>(dialog, "TextIncludeQuery")));
            Assert.False(Find<CheckBox>(dialog, "TextIncludeQuery").IsChecked);
            Assert.Equal("Scroll as results are received", CheckBoxText(Find<CheckBox>(dialog, "TextScrollAsReceived")));
            Assert.True(Find<CheckBox>(dialog, "TextScrollAsReceived").IsChecked);
            Assert.Equal("Right align numeric values", CheckBoxText(Find<CheckBox>(dialog, "TextRightAlignNumeric")));
            Assert.False(Find<CheckBox>(dialog, "TextRightAlignNumeric").IsChecked);
            Assert.Equal("Discard results after query executes", CheckBoxText(Find<CheckBox>(dialog, "TextDiscardResults")));
            Assert.False(Find<CheckBox>(dialog, "TextDiscardResults").IsChecked);
            Assert.Equal("Display status messages in a separate tab", CheckBoxText(Find<CheckBox>(dialog, "TextSeparateMessagesTab")));
            Assert.False(Find<CheckBox>(dialog, "TextSeparateMessagesTab").IsChecked);

            var separateTab = Find<CheckBox>(dialog, "TextSeparateTab");
            var switchTab = Find<CheckBox>(dialog, "TextSwitchToResultsTab");
            Assert.Equal("Display results in a separate tab", CheckBoxText(separateTab));
            Assert.Equal("Switch to results tab after the query executes", CheckBoxText(switchTab));
            Assert.False(separateTab.IsChecked);
            Assert.False(switchTab.IsChecked);
            Assert.False(switchTab.IsEnabled);
            separateTab.IsChecked = true;
            Update(window);
            Assert.True(switchTab.IsEnabled);

            Assert.Equal(256m, Find<NumericUpDown>(dialog, "TextMaxCharsPerColumn").Value);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_7_ResetToDefaultRestoresResultsGridAndTextPagesIndependently()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            // Edit General
            Find<TextBox>(dialog, "BatchSeparator").Text = "RUN";

            // Edit Results ▸ Grid
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Find<CheckBox>(dialog, "GridRetainCrLf").IsChecked = true;
            Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink").IsChecked = false;
            Find<CheckBox>(dialog, "GridQuoteCsv").IsChecked = false;
            var nonXml = Find<NumericUpDown>(dialog, "GridMaxNonXmlChars");
            nonXml.Value = 100;
            nonXml.Text = "100";

            // Edit Results ▸ Text
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Find<ComboBox>(dialog, "TextOutputFormat").SelectedIndex = 4;
            Update(window);
            Find<TextBox>(dialog, "TextCustomDelimiter").Text = ";";
            Find<CheckBox>(dialog, "TextIncludeHeaders").IsChecked = false;
            var maxChars = Find<NumericUpDown>(dialog, "TextMaxCharsPerColumn");
            maxChars.Value = 128;
            maxChars.Text = "128";

            // Reset Results ▸ Text only
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.Equal("Column aligned", Find<ComboBox>(dialog, "TextOutputFormat").SelectedItem?.ToString());
            Assert.False(Find<TextBox>(dialog, "TextCustomDelimiter").IsEnabled);
            Assert.Equal(string.Empty, Find<TextBox>(dialog, "TextCustomDelimiter").Text);
            Assert.True(Find<CheckBox>(dialog, "TextIncludeHeaders").IsChecked);
            Assert.Equal(256m, maxChars.Value);

            // Results ▸ Grid edits still intact until Grid is reset
            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Assert.True(Find<CheckBox>(dialog, "GridRetainCrLf").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink").IsChecked);
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.False(Find<CheckBox>(dialog, "GridRetainCrLf").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink").IsChecked);
            Assert.True(Find<CheckBox>(dialog, "GridQuoteCsv").IsChecked);
            Assert.Equal(65535m, nonXml.Value);

            // General edit still intact
            SelectQueryOptionsNode(dialog, "QueryOptionsExecutionGeneralNode");
            Update(window);
            Assert.Equal("RUN", Find<TextBox>(dialog, "BatchSeparator").Text);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_ResultsGridOptionsCarryIntoSubsequentExecutionForActiveEditorOnly()
    {
        var firstSession = new FakeQuerySession
        {
            Spid = 61,
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0,
                [
                    new ResultColumn("TextCol", "nvarchar", true, ColumnSize: 100),
                    new ResultColumn("JsonCol", "nvarchar", true, ColumnSize: 100),
                    new ResultColumn("XmlCol", "xml", true)
                ]));
                receive(new BatchEvent.Row(0, ["0123456789ABCDEF", "{\"a\":1}", "<root/>"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var secondSession = new FakeQuerySession { Spid = 62 };
        firstSession.Sibling = secondSession;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var editor1 = OpenQuery(window, dock);
            var editor2 = OpenQuery(window, dock);

            dock.ActiveDockable = editor1;
            Update(window);
            var view1 = Assert.IsType<QueryDocumentView>(editor1.Content);
            view1.Editor.Text = "SELECT TextCol, JsonCol, XmlCol FROM Sample;";

            // Initial run to apply session SETs, then clear AppliedOptionsSql to verify Grid changes send no SQL.
            await State(editor1).ExecuteAsync();
            Update(window);
            firstSession.AppliedOptionsSql.Clear();
            Assert.Equal("0123456789ABCDEF", Assert.Single(Pane(editor1).Grids).Store.Read(0)[0]);
            Assert.Equal(CellLinkKind.Json, Assert.Single(Pane(editor1).Grids).LinkKind(1, "{\"a\":1}"));

            // Change Results ▸ Grid options via Query Options dialog.
            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Find<CheckBox>(dialog, "GridIncludeQuery").IsChecked = true;
            Find<CheckBox>(dialog, "GridRetainCrLf").IsChecked = true;
            Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink").IsChecked = false;
            Find<CheckBox>(dialog, "GridQuoteCsv").IsChecked = false;
            Find<CheckBox>(dialog, "GridSeparateTab").IsChecked = true;
            Update(window);
            Find<CheckBox>(dialog, "GridSwitchToResultsTab").IsChecked = true;
            var nonXml = Find<NumericUpDown>(dialog, "GridMaxNonXmlChars");
            nonXml.Value = 10;
            nonXml.Text = "10";

            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Empty(firstSession.AppliedOptionsSql);
            Assert.Equal(QueryExecutionOptions.Default, State(editor2).QueryOptions);

            // Subsequent run carries all Grid options into output.
            await State(editor1).ExecuteAsync();
            Update(window);

            Assert.True(view1.ResultsInSeparateTab);
            Assert.Same(view1.SeparateResultsTab, view1.SeparateTabs!.SelectedItem);
            var grid = Assert.Single(Pane(editor1).Grids);
            Assert.Equal("0123456789", grid.Store.Read(0)[0]);
            Assert.Equal(CellLinkKind.None, grid.LinkKind(1, "{\"a\":1}"));
            Assert.Equal(CellLinkKind.Xml, grid.LinkKind(2, "<root/>"));
            Assert.True(grid.RetainLineBreaksOnCopy);
            Assert.False(grid.QuoteCsvOnSave);
            Assert.Contains("SELECT TextCol, JsonCol, XmlCol FROM Sample;", Pane(editor1).MessagesText, StringComparison.Ordinal);

            // Discard results after execution produces no grids and shows only Messages,
            // and with SwitchToResultsTab off, running from Query tab stays on Query tab.
            view1.SelectQueryTab();
            await State(editor1).ApplyQueryOptionsAsync(State(editor1).QueryOptions with
            {
                Grid = State(editor1).QueryOptions.Grid with
                {
                    DiscardResultsAfterExecution = true,
                    SwitchToResultsTabAfterExecution = false
                }
            });
            await State(editor1).ExecuteAsync();
            Update(window);

            Assert.Empty(Pane(editor1).Grids);
            Assert.False(Pane(editor1).ResultsTab.IsVisible);
            Assert.True(Pane(editor1).MessagesTab.IsVisible);
            Assert.Same(view1.SeparateQueryTab, view1.SeparateTabs.SelectedItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_ResultsTextOptionsCarryIntoSubsequentExecution()
    {
        var longText = new string('X', 120);
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Payload", "varchar", true, IsLong: true)]));
                receive(new BatchEvent.Row(0, [longText]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "status line"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT Payload FROM Docs;";
            State(tab).Destination = ResultDestination.Text;

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Find<ComboBox>(dialog, "TextOutputFormat").SelectedIndex = 1; // Comma delimited (stored for R-12)
            Find<CheckBox>(dialog, "TextIncludeQuery").IsChecked = true;
            Find<CheckBox>(dialog, "TextScrollAsReceived").IsChecked = false;
            Find<CheckBox>(dialog, "TextSeparateMessagesTab").IsChecked = true;
            Find<CheckBox>(dialog, "TextSeparateTab").IsChecked = true;
            Update(window);
            Find<CheckBox>(dialog, "TextSwitchToResultsTab").IsChecked = true;
            var maxChars = Find<NumericUpDown>(dialog, "TextMaxCharsPerColumn");
            maxChars.Value = 40;
            maxChars.Text = "40";

            Click(Find<Button>(dialog, "OkButton"));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Equal(QueryTextOutputFormat.CommaDelimited, State(tab).QueryOptions.Text.OutputFormat);

            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.True(view.ResultsInSeparateTab);
            Assert.Same(view.SeparateResultsTab, view.SeparateTabs!.SelectedItem);
            Assert.False(pane.ScrollTextAsReceived);
            Assert.False(pane.IsFollowingTextOutput);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Contains("SELECT Payload FROM Docs;", pane.ResultsText, StringComparison.Ordinal);
            Assert.Contains(new string('X', 40), pane.ResultsText, StringComparison.Ordinal);
            Assert.DoesNotContain(new string('X', 41), pane.ResultsText, StringComparison.Ordinal);
            Assert.DoesNotContain("status line", pane.ResultsText, StringComparison.Ordinal);
            Assert.DoesNotContain("(1 row affected)", pane.ResultsText, StringComparison.Ordinal);
            Assert.Contains("status line", pane.MessagesText, StringComparison.Ordinal);
            Assert.Contains("(1 row affected)", pane.MessagesText, StringComparison.Ordinal);

            // Discard results after query executes suppresses result rows in text mode.
            await State(tab).ApplyQueryOptionsAsync(State(tab).QueryOptions with
            {
                Text = State(tab).QueryOptions.Text with
                {
                    DiscardResultsAfterExecution = true,
                    IncludeQuery = false,
                    DisplayResultsInSeparateTab = false
                }
            });
            await State(tab).ExecuteAsync();
            Update(window);

            Assert.False(view.ResultsInSeparateTab);
            Assert.True(view.ResultsPane.IsVisible);
            Assert.True(view.Splitter.IsVisible);
            Assert.True(view.ResultsPane.Bounds.Height > 0);
            Assert.True(view.RowDefinitions[Grid.GetRow(view.ResultsPane)].Height.IsStar);
            Assert.Equal(string.Empty, pane.ResultsText);
            Assert.Contains("(1 row affected)", pane.MessagesText, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(StatusBarLocationOption.Bottom)]
    [InlineData(StatusBarLocationOption.Top)]
    public async Task QE008_TurningOffSeparateResultsTabRestoresResultsPaneHeight(StatusBarLocationOption statusBarLocation)
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.EditorStatusBarLocation, statusBarLocation);
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Value", "int", false)]));
                receive(new BatchEvent.Row(0, ["1"]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 1 AS Value;";

            // Run directly in separate-tab mode first (results pane has never been shown in split mode).
            await State(tab).ApplyQueryOptionsAsync(State(tab).QueryOptions with
            {
                Grid = State(tab).QueryOptions.Grid with
                {
                    DisplayResultsInSeparateTab = true,
                    SwitchToResultsTabAfterExecution = true
                }
            });
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.True(view.ResultsInSeparateTab);
            Assert.Same(view.SeparateResultsTab, view.SeparateTabs!.SelectedItem);

            // Turn off separate-tab mode and execute again: results pane must restore non-zero height.
            await State(tab).ApplyQueryOptionsAsync(State(tab).QueryOptions with
            {
                Grid = State(tab).QueryOptions.Grid with
                {
                    DisplayResultsInSeparateTab = false,
                    SwitchToResultsTabAfterExecution = false
                }
            });
            await State(tab).ExecuteAsync();
            Update(window);

            var expectedEditorRow = statusBarLocation == StatusBarLocationOption.Top ? 1 : 0;
            var expectedResultsRow = statusBarLocation == StatusBarLocationOption.Top ? 3 : 2;
            Assert.False(view.ResultsInSeparateTab);
            Assert.True(view.ResultsPane.IsVisible);
            Assert.True(view.Splitter.IsVisible);
            Assert.Equal(expectedEditorRow, Grid.GetRow(view.EditorThemeScope));
            Assert.Equal(expectedResultsRow, Grid.GetRow(view.ResultsPane));
            Assert.Equal(new GridLength(45, GridUnitType.Star), view.RowDefinitions[expectedEditorRow].Height);
            Assert.Equal(new GridLength(55, GridUnitType.Star), view.RowDefinitions[expectedResultsRow].Height);
            Assert.True(view.ResultsPane.Bounds.Height > 0);
            Assert.True(view.EditorThemeScope.Bounds.Height > 0);

            // Custom split heights are preserved across a separate-tab round-trip.
            view.RowDefinitions[expectedEditorRow].Height = new GridLength(30, GridUnitType.Star);
            view.RowDefinitions[expectedResultsRow].Height = new GridLength(70, GridUnitType.Star);
            Update(window);

            view.SetResultsPresentation(true);
            Update(window);
            Assert.True(view.ResultsInSeparateTab);

            view.SetResultsPresentation(false);
            Update(window);
            Assert.False(view.ResultsInSeparateTab);
            Assert.Equal(new GridLength(30, GridUnitType.Star), view.RowDefinitions[expectedEditorRow].Height);
            Assert.Equal(new GridLength(70, GridUnitType.Star), view.RowDefinitions[expectedResultsRow].Height);
            Assert.True(view.ResultsPane.Bounds.Height > 0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE008_9_OptionsQueryResultsDefaultsSeedNewEditorsAndResetToDefault()
    {
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var existing = OpenQuery(window, dock);

            paths.Store.Set(SettingsStore.GridExportRetainLineBreaks, true);
            paths.Store.Set(SettingsStore.DisplayJsonAsHyperlink, false);
            paths.Store.Set(SettingsStore.GridExportQuoteCsv, false);
            paths.Store.Set(SettingsStore.QueryResultsGridMaxNonXmlCharacters, 200);
            paths.Store.Set(SettingsStore.QueryResultsGridMaxXmlSize, GridXmlSize.FiveMegabytes);
            paths.Store.Set(SettingsStore.QueryResultsTextOutputFormat, QueryTextOutputFormat.TabDelimited);
            paths.Store.Set(SettingsStore.QueryResultsTextIncludeHeaders, false);
            paths.Store.Set(SettingsStore.ResultsToTextMaxCharsPerColumn, 512);

            var openedAfter = OpenQuery(window, dock);

            // Existing editor keeps its snapshot from before Options changed.
            Assert.False(State(existing).QueryOptions.Grid.RetainLineBreaksOnCopyOrSave);
            Assert.True(State(existing).QueryOptions.Grid.DisplayJsonAsHyperlink);
            Assert.True(State(existing).QueryOptions.Grid.QuoteCsvStrings);
            Assert.Equal(65535, State(existing).QueryOptions.Grid.MaxNonXmlCharacters);
            Assert.Equal(256, State(existing).QueryOptions.Text.MaxCharsPerColumn);

            // Newly opened editor snapshots the updated Tools ▸ Options defaults.
            Assert.True(State(openedAfter).QueryOptions.Grid.RetainLineBreaksOnCopyOrSave);
            Assert.False(State(openedAfter).QueryOptions.Grid.DisplayJsonAsHyperlink);
            Assert.False(State(openedAfter).QueryOptions.Grid.QuoteCsvStrings);
            Assert.Equal(200, State(openedAfter).QueryOptions.Grid.MaxNonXmlCharacters);
            Assert.Equal(GridXmlSize.FiveMegabytes, State(openedAfter).QueryOptions.Grid.MaxXmlSize);
            Assert.Equal(QueryTextOutputFormat.TabDelimited, State(openedAfter).QueryOptions.Text.OutputFormat);
            Assert.False(State(openedAfter).QueryOptions.Text.IncludeHeaders);
            Assert.Equal(512, State(openedAfter).QueryOptions.Text.MaxCharsPerColumn);

            // Reset to Default in Query Options restores the Tools ▸ Options defaults.
            dock.ActiveDockable = existing;
            Update(window);
            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.True(Find<CheckBox>(dialog, "GridRetainCrLf").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "GridDisplayJsonAsHyperlink").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "GridQuoteCsv").IsChecked);
            Assert.Equal(200m, Find<NumericUpDown>(dialog, "GridMaxNonXmlChars").Value);
            Assert.Equal("5 MB", Find<ComboBox>(dialog, "GridMaxXmlSize").SelectedItem?.ToString());

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            Click(Find<Button>(dialog, "ResetToDefault"));
            Update(window);
            Assert.Equal("Tab delimited", Find<ComboBox>(dialog, "TextOutputFormat").SelectedItem?.ToString());
            Assert.False(Find<CheckBox>(dialog, "TextIncludeHeaders").IsChecked);
            Assert.Equal(512m, Find<NumericUpDown>(dialog, "TextMaxCharsPerColumn").Value);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE008_ResultsGridAndTextPagesRenderInLightAndDarkThemes(bool dark)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);

            window.Commands["QueryOptions"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child is QueryOptionsDialog));
            var dialog = Assert.IsType<QueryOptionsDialog>(Assert.Single(window.OwnedWindows, child => child is QueryOptionsDialog));

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsGridNode");
            Update(window);
            CaptureQ21(dialog, "grid", dark);

            SelectQueryOptionsNode(dialog, "QueryOptionsResultsTextNode");
            Update(window);
            CaptureQ21(dialog, "text", dark);

            Click(Find<Button>(dialog, "CancelButton"));
            Update(window);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static void CaptureQ21(Window window, string page, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_Q21_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"Q-21-{page}-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }

    private static string? CheckBoxText(CheckBox checkBox) =>
        checkBox.Content is TextBlock textBlock ? textBlock.Text : checkBox.Content?.ToString();

    private static void PressControl(Window window, Control control)
    {
        window.UpdateLayout();
        var center = control.TranslatePoint(new Point(Math.Min(12, control.Bounds.Width / 2), control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, Avalonia.Input.MouseButton.Left);
        window.MouseUp(center, Avalonia.Input.MouseButton.Left);
    }

    private static void SelectQueryOptionsNode(QueryOptionsDialog dialog, string nodeName)
    {
        var tree = Find<TreeView>(dialog, "QueryOptionsTree");
        var node = Find<TreeViewItem>(dialog, nodeName);
        tree.SelectedItem = node;
    }

    private static void CaptureQ20(Window window, string page, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_Q20_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"Q-20-{page}-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }

    private static void CaptureQ19(Window window, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_Q19_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"Q-19-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }
}
