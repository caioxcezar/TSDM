using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class SqlEditorToolbarTests
{
    [AvaloniaFact]
    public void SH004_01_ToolbarAppearsOnQueryActivationAndLists20ControlsInOrder()
    {
        var window = new MainWindow { Width = 1400, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var host = FindToolbar(window);
            Assert.False(host.IsVisible);

            window.Commands["NewQuery"].Execute(null);
            Update(window);

            Assert.True(host.IsVisible);
            var strip = Assert.IsAssignableFrom<Panel>(host.Child);
            var sequence = strip.Children.Where(child => child.IsVisible).Select(child =>
                child.Classes.Contains("toolbarSeparator") ? "|" : child.Name ?? "grip").ToArray();
            Assert.Equal(
            [
                "grip",
                "ConnectQuery", "ChangeConnection", "|",
                "AvailableDatabases", "|",
                "ExecuteQuery", "CancelQuery", "ParseQuery", "EstimatedPlan", "QueryOptions", "IntelliSenseEnabled", "|",
                "ActualPlan", "LiveStatistics", "ClientStatistics", "|",
                "ResultsText", "ResultsGrid", "ResultsFile", "|",
                "CommentSelection", "UncommentSelection", "|",
                "DecreaseIndent", "IncreaseIndent", "|",
                "TemplateParameters",
                "SqlEditorToolbarOverflow"
            ], sequence);

            var controls = ToolbarControls(window);
            Assert.Equal(20, controls.Count);
            Assert.IsType<AvailableDatabasesSelector>(controls["AvailableDatabases"]);
            Assert.Contains(controls["ExecuteQuery"].GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Execute");
            Assert.All(controls.Values, control => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(control))));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH004_02_ManualShowWithNoEditorDisablesAllControls()
    {
        var window = new MainWindow { Width = 1400 };
        window.Show();
        try
        {
            var host = FindToolbar(window);
            Assert.False(host.IsVisible);

            // Show manually via View ▸ Toolbars ▸ SQL Editor (command "SqlEditorToolbar").
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var view = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ViewMenu");
            var toolbars = Assert.Single(view.Items.OfType<MenuItem>(), item => item.Name == "ToolbarsMenu");
            var sqlEditorItem = Assert.Single(toolbars.Items.Cast<MenuItem>(), item => item.Name == "SqlEditorToolbar");
            Assert.False(sqlEditorItem.IsChecked);

            sqlEditorItem.Command!.Execute(null);
            Update(window);

            Assert.True(host.IsVisible);
            Assert.True(sqlEditorItem.IsChecked);
            var controls = ToolbarControls(window);
            Assert.Equal(20, controls.Count);
            Assert.All(controls, pair => Assert.False(pair.Value.IsEffectivelyEnabled, pair.Key));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH004_04_DuringExecutionCancelIsOnlyEnabledExecutionControl()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new StubToolbarSession("srv01", "sa", "master", 61)
        {
            OnExecute = async (_, ct) =>
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
        };
        var window = new MainWindow { Width = 1400, ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var controls = ToolbarControls(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var queryDoc = tab.GetValue(QueryDocument.StateProperty)!;
            view.Editor.Text = "SELECT 1;";

            // Before execution: Execute & Parse enabled, Cancel disabled.
            Assert.True(controls["ExecuteQuery"].IsEffectivelyEnabled);
            Assert.True(controls["ParseQuery"].IsEffectivelyEnabled);
            Assert.False(controls["CancelQuery"].IsEffectivelyEnabled);

            Click(controls["ExecuteQuery"]);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Update(window);

            // During execution: Cancel is the only enabled execution control (SH-004 #4, §7.2).
            Assert.True(controls["CancelQuery"].IsEffectivelyEnabled);
            Assert.False(controls["ExecuteQuery"].IsEffectivelyEnabled);
            Assert.False(controls["ParseQuery"].IsEffectivelyEnabled);
            Assert.False(controls["EstimatedPlan"].IsEffectivelyEnabled);
            Assert.False(controls["ChangeConnection"].IsEffectivelyEnabled);
            Assert.False(controls["AvailableDatabases"].IsEffectivelyEnabled);
            Assert.False(controls["ResultsText"].IsEffectivelyEnabled);
            Assert.False(controls["ResultsGrid"].IsEffectivelyEnabled);
            Assert.False(controls["ResultsFile"].IsEffectivelyEnabled);

            release.SetResult();
            await WaitUntilAsync(() => !queryDoc.IsExecuting);
            Update(window);

            Assert.False(controls["CancelQuery"].IsEffectivelyEnabled);
            Assert.True(controls["ExecuteQuery"].IsEffectivelyEnabled);
            Assert.True(controls["ParseQuery"].IsEffectivelyEnabled);
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SH004_05_ExactlyOneResultDestinationActiveDefaultGrid()
    {
        var window = new MainWindow { Width = 1400, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var controls = ToolbarControls(window);
            var toText = Assert.IsType<ToggleButton>(controls["ResultsText"]);
            var toGrid = Assert.IsType<ToggleButton>(controls["ResultsGrid"]);
            var toFile = Assert.IsType<ToggleButton>(controls["ResultsFile"]);

            // Default is Grid.
            Assert.False(toText.IsChecked);
            Assert.True(toGrid.IsChecked);
            Assert.False(toFile.IsChecked);

            // Clicking Grid again keeps it checked (radio behavior).
            Click(toGrid);
            Update(window);
            Assert.False(toText.IsChecked);
            Assert.True(toGrid.IsChecked);
            Assert.False(toFile.IsChecked);

            // Switch to Text.
            Click(toText);
            Update(window);
            Assert.True(toText.IsChecked);
            Assert.False(toGrid.IsChecked);
            Assert.False(toFile.IsChecked);

            // Switch to File.
            Click(toFile);
            Update(window);
            Assert.False(toText.IsChecked);
            Assert.False(toGrid.IsChecked);
            Assert.True(toFile.IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH004_06_SwitchingEditorsUpdatesDatabasesAndDestinationsImmediately()
    {
        var session1 = new StubToolbarSession("srv01", "sa", "Sales", 71, ["master", "Billing", "Sales"]);
        var window = new MainWindow { Width = 1400, ServerConnection = _ => Task.FromResult<IQuerySession>(session1) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var tab1 = Assert.IsType<Document>(dock.ActiveDockable);
            var query1 = tab1.GetValue(QueryDocument.StateProperty)!;
            query1.Destination = ResultDestination.Text;

            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var tab2 = Assert.IsType<Document>(dock.ActiveDockable);
            var query2 = tab2.GetValue(QueryDocument.StateProperty)!;
            Assert.True(await query2.SelectDatabaseAsync("Billing"));
            query2.Destination = ResultDestination.File;
            Update(window);

            var controls = ToolbarControls(window);
            var selector = Assert.IsType<AvailableDatabasesSelector>(controls["AvailableDatabases"]);
            var toText = Assert.IsType<ToggleButton>(controls["ResultsText"]);
            var toGrid = Assert.IsType<ToggleButton>(controls["ResultsGrid"]);
            var toFile = Assert.IsType<ToggleButton>(controls["ResultsFile"]);

            // On tab2: Billing + File.
            Assert.Equal("Billing", selector.SelectedItem);
            Assert.False(toText.IsChecked);
            Assert.False(toGrid.IsChecked);
            Assert.True(toFile.IsChecked);

            // Switch to tab1: immediately Sales + Text.
            dock.ActiveDockable = tab1;
            Update(window);
            Assert.Equal("Sales", selector.SelectedItem);
            Assert.True(toText.IsChecked);
            Assert.False(toGrid.IsChecked);
            Assert.False(toFile.IsChecked);

            // Switch back to tab2: immediately Billing + File.
            dock.ActiveDockable = tab2;
            Update(window);
            Assert.Equal("Billing", selector.SelectedItem);
            Assert.False(toText.IsChecked);
            Assert.False(toGrid.IsChecked);
            Assert.True(toFile.IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH004_07_CommentAndUncommentButtonsAddAndRemoveLineComments()
    {
        var window = new MainWindow { Width = 1400, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var view = Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            view.Editor.Text = "SELECT 1;\nSELECT 2;";
            view.Editor.Select(0, view.Editor.Text.Length);
            Assert.True(view.Editor.TextArea.Focus());
            Update(window);

            var controls = ToolbarControls(window);
            Assert.True(controls["CommentSelection"].IsEffectivelyEnabled);
            Assert.True(controls["UncommentSelection"].IsEffectivelyEnabled);

            Click(controls["CommentSelection"]);
            Update(window);
            Assert.Equal("--SELECT 1;\n--SELECT 2;", view.Editor.Text);

            Click(controls["UncommentSelection"]);
            Update(window);
            Assert.Equal("SELECT 1;\nSELECT 2;", view.Editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH004_08_TooltipsShowDocumentedShortcuts()
    {
        var window = new MainWindow { Width = 1400, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var controls = ToolbarControls(window);
            Assert.Equal("Connect", ToolTip.GetTip(controls["ConnectQuery"]));
            Assert.Equal("Change Connection", ToolTip.GetTip(controls["ChangeConnection"]));
            Assert.Equal("Available Databases", ToolTip.GetTip(controls["AvailableDatabases"]));
            Assert.Equal("Execute (F5)", ToolTip.GetTip(controls["ExecuteQuery"]));
            Assert.Equal("Cancel Executing Query (Alt+Break)", ToolTip.GetTip(controls["CancelQuery"]));
            Assert.Equal("Parse (Ctrl+F5)", ToolTip.GetTip(controls["ParseQuery"]));
            Assert.Equal("Display Estimated Execution Plan (Ctrl+L)", ToolTip.GetTip(controls["EstimatedPlan"]));
            Assert.Equal("Query Options", ToolTip.GetTip(controls["QueryOptions"]));
            Assert.Equal("IntelliSense Enabled (Ctrl+B, Ctrl+I)", ToolTip.GetTip(controls["IntelliSenseEnabled"]));
            Assert.Equal("Include Actual Execution Plan (Ctrl+M)", ToolTip.GetTip(controls["ActualPlan"]));
            Assert.Equal("Include Live Query Statistics", ToolTip.GetTip(controls["LiveStatistics"]));
            Assert.Equal("Include Client Statistics (Shift+Alt+S)", ToolTip.GetTip(controls["ClientStatistics"]));
            Assert.Equal("Results to Text (Ctrl+T)", ToolTip.GetTip(controls["ResultsText"]));
            Assert.Equal("Results to Grid (Ctrl+D)", ToolTip.GetTip(controls["ResultsGrid"]));
            Assert.Equal("Results to File (Ctrl+Shift+F)", ToolTip.GetTip(controls["ResultsFile"]));
            Assert.Equal("Comment out the selected lines. (Ctrl+K, Ctrl+C)", ToolTip.GetTip(controls["CommentSelection"]));
            Assert.Equal("Uncomment the selected lines. (Ctrl+K, Ctrl+U)", ToolTip.GetTip(controls["UncommentSelection"]));
            Assert.Equal("Decrease Indent", ToolTip.GetTip(controls["DecreaseIndent"]));
            Assert.Equal("Increase Indent", ToolTip.GetTip(controls["IncreaseIndent"]));
            Assert.Equal("Specify Values for Template Parameters (Ctrl+Shift+M)", ToolTip.GetTip(controls["TemplateParameters"]));
            Assert.All(controls.Values, control => Assert.Equal(500, ToolTip.GetShowDelay(control)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH001_08_ToolbarAppearsForQueryAndDisablesWhenNoQueryActive()
    {
        var window = new MainWindow { Width = 1400, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var host = FindToolbar(window);
            Assert.False(host.IsVisible);

            // Opening a query editor shows the toolbar with active buttons enabled.
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            Assert.True(host.IsVisible);
            var controls = ToolbarControls(window);
            Assert.True(controls["ExecuteQuery"].IsEffectivelyEnabled);
            Assert.True(controls["ChangeConnection"].IsEffectivelyEnabled);

            // Opening a non-query document (Options) keeps the toolbar visible (SH-004 §7.6) with all buttons disabled.
            window.Commands["Options"].Execute(null);
            Update(window);
            Assert.True(host.IsVisible);
            Assert.All(controls, pair => Assert.False(pair.Value.IsEffectivelyEnabled, pair.Key));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureSqlEditorToolbarScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q15_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var session = new StubToolbarSession("srv01", "sa", "Sales", 57, ["master", "msdb", "Sales", "tempdb"]);
        var window = new MainWindow { Width = 1280, Height = 800, ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT TOP (10) CustomerId, Name\nFROM dbo.Customers\nORDER BY CustomerId;";
            view.Editor.TextArea.Focus();
            Update(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-15-{(dark ? "dark" : "light")}.png"),
                new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static Border FindToolbar(MainWindow window) =>
        Assert.Single(Assert.IsType<DockPanel>(window.Content).Children.OfType<Border>(),
            control => control.Name == "SqlEditorToolbarHost");

    private static Dictionary<string, Control> ToolbarControls(MainWindow window) =>
        Assert.IsAssignableFrom<Panel>(FindToolbar(window).Child).Children
            .Where(child => (child.Classes.Contains("standardToolButton") || child is AvailableDatabasesSelector)
                && child.Name != "SqlEditorToolbarOverflow")
            .ToDictionary(child => child.Name!);

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static void Click(Control control)
    {
        if (control is Button { Command: { } command } commandButton)
        {
            if (command.CanExecute(commandButton.CommandParameter))
                command.Execute(commandButton.CommandParameter);
            commandButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        else if (control is Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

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

    private sealed class StubToolbarSession(
        string server,
        string login,
        string database,
        int spid,
        IReadOnlyList<string>? databases = null) : IQuerySession
    {
        private readonly IReadOnlyList<string> _databases = databases ?? ["master", "tempdb", database];

        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database { get; private set; } = database;
        public Func<string, CancellationToken, Task>? OnExecute { get; init; }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new StubToolbarSession(server, login, Database, spid + 1, _databases));

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AvailableDatabaseList.Normalize(_databases, Database));

        public Task ChangeDatabaseAsync(string targetDatabase, CancellationToken cancellationToken = default)
        {
            Database = targetDatabase;
            return Task.CompletedTask;
        }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            if (OnExecute != null)
                await OnExecute(sql, cancellationToken);
            receive(new BatchEvent.BatchEnd(true));
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
