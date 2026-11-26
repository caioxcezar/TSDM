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
