using Avalonia;
using Avalonia.Controls;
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
