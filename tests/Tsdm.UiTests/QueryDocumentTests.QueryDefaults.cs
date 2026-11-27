using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DLG010_9_QueryExecutionGeneralShowsFieldsAndGlobalDefaults(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow(settings: paths.Store) { Width = 1220, Height = 1060 };
        window.Show();
        try
        {
            var options = OpenQueryDefaultsPage(window, "queryExecution.general");
            Assert.Equal("0", QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionRowCount).Text);
            Assert.Equal("2147483647", QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionTextSize).Text);
            Assert.Equal("0", QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionTimeoutSeconds).Text);
            Assert.Equal("GO", QueryDefault<TextBox, string>(options, SettingsStore.QueryExecutionBatchSeparator).Text);

            var checkboxes = options.GetVisualDescendants().OfType<CheckBox>()
                .Where(check => check.Name?.StartsWith("Setting_", StringComparison.Ordinal) == true).ToArray();
            Assert.Equal([
                "Open new queries in SQLCMD mode by default",
                "Include actual execution plan by default",
                "Include client statistics by default",
                "Include live query statistics by default",
                "Prompt to save unsaved T-SQL query windows on close",
                "Check for open transactions before closing T-SQL query windows"
            ], checkboxes.Select(check => check.Content));
            Assert.Equal([false, false, false, false, true, true], checkboxes.Select(check => check.IsChecked));
            CaptureQueryDefaults(window, "execution-general", dark);

            var separator = QueryDefault<TextBox, string>(options, SettingsStore.QueryExecutionBatchSeparator);
            separator.Text = "invalid separator";
            Update(window);
            Assert.Equal("GO", paths.Store.Get(SettingsStore.QueryExecutionBatchSeparator));
            Assert.Contains(options.GetVisualDescendants().OfType<TextBlock>(), text =>
                text.IsVisible && text.Text == "Batch separator cannot contain spaces.");

            options.SelectCategory("queryResults.general");
            Update(window);
            var destination = QueryDefault<ComboBox, ResultDestination>(options, SettingsStore.QueryResultsDestination);
            Assert.Equal("Results to grids", destination.SelectedItem?.ToString());
            Assert.Equal(SettingsStore.QueryResultsDirectory.DefaultValue,
                QueryDefault<TextBox, string>(options, SettingsStore.QueryResultsDirectory).Text);
            var browse = Assert.Single(options.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "BrowseQueryResultsDirectory");
            Assert.Equal("Browse for query results directory", browse.GetValue(AutomationProperties.NameProperty));
            CaptureQueryDefaults(window, "results-general", dark);

            options.SelectCategory("queryResults.grid");
            Update(window);
            Assert.False(QueryDefault<CheckBox, bool>(options, SettingsStore.GridExportIncludeHeaders).IsChecked);
            Assert.True(QueryDefault<CheckBox, bool>(options, SettingsStore.DisplayJsonAsHyperlink).IsChecked);
            Assert.Equal("2 MB", QueryDefault<ComboBox, GridXmlSize>(options, SettingsStore.QueryResultsGridMaxXmlSize)
                .SelectedItem?.ToString());
            CaptureQueryDefaults(window, "results-grid", dark);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE008_9_OptionsChangesSeedNewEditorsAndPreserveExistingOverrides()
    {
        using var paths = new TemporaryMessageSettings();
        var firstSession = new FakeQuerySession();
        var nextSession = new FakeQuerySession();
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(firstSession)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = State(OpenQuery(window, dock));
            Assert.True(await first.ApplyQueryOptionsAsync(first.QueryOptions with { RowCount = 2 }));
            first.Destination = ResultDestination.File;

            var options = OpenQueryDefaultsPage(window, "queryExecution.general");
            QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionRowCount).Text = "5";
            Update(window);
            QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionTextSize).Text = "2048";
            Update(window);
            QueryDefault<TextBox, int>(options, SettingsStore.QueryExecutionTimeoutSeconds).Text = "45";
            Update(window);
            QueryDefault<TextBox, string>(options, SettingsStore.QueryExecutionBatchSeparator).Text = "RUN";
            Update(window);
            QueryDefault<CheckBox, bool>(options, SettingsStore.CheckOpenTransactionsOnClose).IsChecked = false;
            QueryDefault<CheckBox, bool>(options, SettingsStore.PromptToSaveUnsavedQueries).IsChecked = false;

            options.SelectCategory("queryExecution.advanced");
            Update(window);
            QueryDefault<CheckBox, bool>(options, SettingsStore.QuerySetNoCount).IsChecked = true;

            options.SelectCategory("queryExecution.ansi");
            Update(window);
            var ansiDefaults = Assert.Single(options.GetVisualDescendants().OfType<CheckBox>(),
                check => check.Name == "Setting_queryExecution.ansi.defaults");
            Assert.Null(ansiDefaults.IsChecked);
            ansiDefaults.IsChecked = true;
            Update(window);
            Assert.True(QueryDefault<CheckBox, bool>(options, SettingsStore.QuerySetImplicitTransactions).IsChecked);
            Assert.True(QueryDefault<CheckBox, bool>(options, SettingsStore.QuerySetCursorCloseOnCommit).IsChecked);

            options.SelectCategory("queryResults.general");
            Update(window);
            QueryDefault<ComboBox, ResultDestination>(options, SettingsStore.QueryResultsDestination).SelectedIndex = 1;
            Update(window);

            Assert.Equal(2, first.QueryOptions.RowCount);
            Assert.Equal("GO", first.QueryOptions.BatchSeparator);
            Assert.True(first.QueryOptions.CheckOpenTransactionsOnClose);
            Assert.False(first.QueryOptions.SetNoCount);
            Assert.False(first.QueryOptions.SetImplicitTransactions);
            Assert.Equal(ResultDestination.File, first.Destination);

            window.ServerConnection = _ => Task.FromResult<IQuerySession>(nextSession);
            var nextTab = OpenQuery(window, dock);
            var next = State(nextTab);
            Assert.Equal(5, next.QueryOptions.RowCount);
            Assert.Equal(2048, next.QueryOptions.TextSize);
            Assert.Equal(45, next.QueryOptions.ExecutionTimeoutSeconds);
            Assert.Equal("RUN", next.QueryOptions.BatchSeparator);
            Assert.False(next.QueryOptions.CheckOpenTransactionsOnClose);
            Assert.True(next.QueryOptions.SetNoCount);
            Assert.True(next.QueryOptions.SetImplicitTransactions);
            Assert.True(next.QueryOptions.SetCursorCloseOnCommit);
            Assert.Equal(ResultDestination.Text, next.Destination);

            var editor = Assert.IsType<QueryDocumentView>(nextTab.Content).Editor;
            editor.Text = "SELECT 1;\nRUN\nSELECT 2;";
            Assert.False(next.RequiresSavePrompt);
            await next.ExecuteAsync();
            Assert.Equal(["SELECT 1;\n", "SELECT 2;"], nextSession.Sent);
            Assert.Contains(nextSession.AppliedOptionsSql, sql => sql.Contains("SET ROWCOUNT 5;", StringComparison.Ordinal));
            Assert.Contains(nextSession.AppliedOptionsSql, sql => sql.Contains("SET NOCOUNT ON;", StringComparison.Ordinal));
            Assert.Equal(45, nextSession.CommandTimeoutSeconds);

            var reloaded = new SettingsStore(paths.Paths, _ => { });
            reloaded.Reload();
            Assert.Equal(next.QueryOptions, QueryExecutionOptions.FromDefaults(reloaded));
            Assert.Equal(ResultDestination.Text, reloaded.Get(SettingsStore.QueryResultsDestination));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE008_10_GlobalOnlyCheckboxesStayOutOfQueryOptionsAndOpenTransactionsAppearsInBoth()
    {
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store);
        window.Show();
        try
        {
            var options = OpenQueryDefaultsPage(window, "queryExecution.general");
            var globalOnly = new[]
            {
                SettingsStore.QueryOpenSqlCmdMode,
                SettingsStore.QueryIncludeActualExecutionPlan,
                SettingsStore.QueryIncludeClientStatistics,
                SettingsStore.QueryIncludeLiveQueryStatistics,
                SettingsStore.PromptToSaveUnsavedQueries
            }.Select(setting => QueryDefault<CheckBox, bool>(options, setting).Content).ToArray();
            var checkTransactions = QueryDefault<CheckBox, bool>(options, SettingsStore.CheckOpenTransactionsOnClose).Content;

            var defaults = QueryExecutionOptions.FromDefaults(paths.Store);
            var language = new Localizer(CultureInfo.GetCultureInfo("en-US"), viewResources: DesktopApp.AppStrings);
            var dialog = new QueryOptionsDialog(language, defaults, defaults);
            dialog.Show();
            try
            {
                Assert.Equal(checkTransactions, CheckBoxText(Find<CheckBox>(dialog, "CheckOpenTransactions")));
                var tree = Find<TreeView>(dialog, "QueryOptionsTree");
                var nodes = tree.GetLogicalDescendants().OfType<TreeViewItem>().ToArray();
                foreach (var node in nodes)
                {
                    tree.SelectedItem = node;
                    var modalLabels = dialog.GetLogicalDescendants().OfType<CheckBox>().Select(CheckBoxText);
                    Assert.DoesNotContain(modalLabels, text => globalOnly.Contains(text));
                }
            }
            finally { dialog.Close(); }
        }
        finally { window.Close(); }
    }

    private static OptionsDocumentView OpenQueryDefaultsPage(MainWindow window, string category)
    {
        window.Commands["Options"].Execute(null);
        Update(window);
        var tab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
        var options = Assert.IsType<OptionsDocumentView>(tab.Content);
        options.SelectCategory(category);
        Update(window);
        return options;
    }

    private static TControl QueryDefault<TControl, TValue>(OptionsDocumentView options, Setting<TValue> setting)
        where TControl : Control =>
        Assert.Single(options.GetVisualDescendants().OfType<TControl>(), control => control.Name == $"Setting_{setting.Key}");

    private static void CaptureQueryDefaults(Window window, string page, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_D24_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"D-24-{page}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
    }
}
