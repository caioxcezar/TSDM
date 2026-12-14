using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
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

public class TextEditorOptionsTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void D23_TextEditorGeneralAndDisplayOptionsApplyImmediatelyToOpenEditor(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings)
        {
            Width = 1150,
            Height = 720,
            OpenDisconnectedNewQuery = true,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var editor = queryView.Editor;

            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.TextEditorGeneralId);
            Update(window);

            if (Environment.GetEnvironmentVariable("TSDM_D23_CAPTURE_DIR") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                Capture(window, Path.Combine(captureDir, $"D-23-general-{(dark ? "dark" : "light")}.png"));
            }

            // General settings update the open editor immediately.
            FindControl<CheckBox>(optionsView, SettingsStore.EditorDragDropEditing.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorCutCopyWholeLine.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorAutomaticDelimiterHighlighting.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorTrackChanges.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorShowWhitespace.Key).IsChecked = true;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorHighlightCurrentLine.Key).IsChecked = false;
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorLineSpacing.Key), "1.5");
            Update(window);

            Assert.False(editor.Options.EnableTextDragDrop);
            Assert.False(editor.Options.CutCopyWholeLine);
            Assert.False(editor.EditorOptions.AutomaticDelimiterHighlighting);
            Assert.False(editor.ChangeBar.IsTracking);
            Assert.True(editor.Options.ShowSpaces);
            Assert.True(editor.Options.ShowTabs);
            Assert.False(editor.Options.HighlightCurrentLine);
            Assert.Equal(1.5, editor.Options.LineHeightFactor, precision: 3);

            // Editing context cells in EditorMarginBar follow Display settings.
            var marginZoom = queryView.MarginBar.GetVisualDescendants().OfType<DropDownButton>().Single(c => c.Name == "MarginZoom");
            var marginLineEnding = queryView.MarginBar.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "MarginLineEnding");
            Assert.True(marginZoom.IsVisible);
            Assert.True(marginLineEnding.IsVisible);

            FindControl<CheckBox>(optionsView, SettingsStore.EditorShowZoomControl.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorShowLineEndings.Key).IsChecked = false;
            Update(window);
            Assert.False(marginZoom.IsVisible);
            Assert.False(marginLineEnding.IsVisible);

            FindControl<CheckBox>(optionsView, SettingsStore.EditorShowEditingContext.Key).IsChecked = false;
            Update(window);
            Assert.False(FindControl<CheckBox>(optionsView, SettingsStore.EditorShowZoomControl.Key).IsEnabled);
            Assert.False(FindControl<CheckBox>(optionsView, SettingsStore.EditorShowEncoding.Key).IsEnabled);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void D23_TransactSqlGeneralScrollBarsTabsAndIntelliSenseApplyImmediately(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings)
        {
            Width = 1150,
            Height = 720,
            OpenDisconnectedNewQuery = true,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var editor = queryView.Editor;

            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.TextEditorTransactSqlGeneralId);
            Update(window);

            var wrapGlyphs = FindControl<CheckBox>(optionsView, SettingsStore.EditorWordWrapGlyphs.Key);
            Assert.False(wrapGlyphs.IsEnabled);

            FindControl<CheckBox>(optionsView, SettingsStore.EditorVirtualSpace.Key).IsChecked = true;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorWordWrap.Key).IsChecked = true;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorLineNumbers.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorSingleClickUrlNavigation.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorAutoListMembers.Key).IsChecked = false;
            Update(window);

            Assert.True(wrapGlyphs.IsEnabled);
            Assert.True(editor.Options.EnableVirtualSpace);
            Assert.True(editor.WordWrap);
            Assert.False(editor.ShowLineNumbers);
            Assert.False(editor.Options.EnableHyperlinks);
            Assert.False(editor.EditorOptions.AutoListMembers);

            // Scroll Bars page.
            optionsView.SelectCategory(OptionsCatalog.TextEditorTransactSqlScrollBarsId);
            Update(window);

            Assert.False(FindControl<CheckBox>(optionsView, SettingsStore.EditorShowScrollBarPreviewTooltip.Key).IsEnabled);
            FindControl<CheckBox>(optionsView, SettingsStore.EditorShowVerticalScrollBar.Key).IsChecked = false;
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorVerticalScrollBarMode.Key), "Map mode");
            Update(window);

            Assert.Equal(ScrollBarVisibility.Hidden, editor.VerticalScrollBarVisibility);
            Assert.True(FindControl<CheckBox>(optionsView, SettingsStore.EditorShowScrollBarPreviewTooltip.Key).IsEnabled);
            Assert.True(FindControl<ComboBox>(optionsView, SettingsStore.EditorSourceOverviewWidth.Key).IsEnabled);

            // Tabs page.
            optionsView.SelectCategory(OptionsCatalog.TextEditorTransactSqlTabsId);
            Update(window);

            if (Environment.GetEnvironmentVariable("TSDM_D23_CAPTURE_DIR") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                Capture(window, Path.Combine(captureDir, $"D-23-tabs-{(dark ? "dark" : "light")}.png"));
            }

            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorIndenting.Key), "Smart");
            Update(window);
            FindControl<TextBox>(optionsView, SettingsStore.EditorTabSize.Key).Text = "2";
            Update(window);
            FindControl<TextBox>(optionsView, SettingsStore.EditorIndentSize.Key).Text = "2";
            Update(window);
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorTabCharacter.Key), "Insert spaces");
            Update(window);

            Assert.Equal(EditorIndentingOption.Smart, editor.EditorOptions.Indenting);
            Assert.Equal(2, editor.Options.IndentationSize);
            Assert.Equal(2, editor.EditorOptions.IndentSize);
            Assert.True(editor.Options.ConvertTabsToSpaces);
            var marginIndent = queryView.MarginBar.GetVisualDescendants().OfType<TextBlock>().Single(c => c.Name == "MarginIndentation");
            Assert.Equal("SPC", marginIndent.Text);

            // IntelliSense page.
            optionsView.SelectCategory(OptionsCatalog.TextEditorTransactSqlIntelliSenseId);
            Update(window);

            Assert.True(editor.CompletionPolicy.UpperCaseBuiltInFunctions);
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.IntelliSenseBuiltInFunctionCasing.Key), "Lower case");
            Update(window);
            Assert.False(editor.CompletionPolicy.UpperCaseBuiltInFunctions);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void D23_EditorTabAndStatusBarOptionsUpdateOpenQueryTabAndStatusBarImmediately(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var session = new FakeEditorSession("srv01", "sa", 57, "Sales");
        var window = new MainWindow(settings: settings)
        {
            Width = 1150,
            Height = 720,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", queryTab.Title);
            Assert.True(queryView.ServerStatus.IsVisible);
            Assert.True(queryView.LoginStatus.IsVisible);
            Assert.True(queryView.DatabaseStatus.IsVisible);
            Assert.True(queryView.GridPositionStatus.IsVisible);
            Assert.True(queryView.RowsStatus.IsVisible);
            Assert.Equal(3, Grid.GetRow(queryView.StatusBar));

            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.TextEditorTabAndStatusBarId);
            Update(window);

            if (Environment.GetEnvironmentVariable("TSDM_D23_CAPTURE_DIR") is { Length: > 0 } captureDir)
            {
                Directory.CreateDirectory(captureDir);
                Capture(window, Path.Combine(captureDir, $"D-23-tab-status-{(dark ? "dark" : "light")}.png"));
            }

            // Status Bar Content toggles update open query status bar immediately.
            FindControl<CheckBox>(optionsView, SettingsStore.EditorStatusBarIncludeServerName.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorStatusBarIncludeLoginName.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorStatusBarIncludeDatabaseName.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorStatusBarIncludeSelectedRowAndColumn.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorStatusBarIncludeRowCount.Key).IsChecked = false;
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorStatusBarLocation.Key), "Top");
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorStatusBarSingleServerColor.Key), "Light Blue");
            Update(window);

            Assert.False(queryView.ServerStatus.IsVisible);
            Assert.False(queryView.LoginStatus.IsVisible);
            Assert.False(queryView.DatabaseStatus.IsVisible);
            Assert.False(queryView.GridPositionStatus.IsVisible);
            Assert.False(queryView.RowsStatus.IsVisible);
            Assert.Equal(0, Grid.GetRow(queryView.StatusBar));
            Assert.Equal("#ADD8E6", queryView.ActiveCustomColor);

            // Tab Text toggles update open query tab title immediately.
            FindControl<CheckBox>(optionsView, SettingsStore.EditorTabIncludeServerName.Key).IsChecked = false;
            FindControl<CheckBox>(optionsView, SettingsStore.EditorTabIncludeLoginName.Key).IsChecked = false;
            Update(window);
            Assert.Equal("SQLQuery1.sql - Sales", queryTab.Title);

            FindControl<CheckBox>(optionsView, SettingsStore.EditorTabIncludeFileName.Key).IsChecked = false;
            Update(window);
            Assert.Equal("Sales", queryTab.Title);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void D23_FileDefaultsApplyToNewlyOpenedQueryEditors()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings)
        {
            OpenDisconnectedNewQuery = true
        };
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.TextEditorFileDefaultsId);
            Update(window);

            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorDefaultFileEncoding.Key), "UTF-8 without signature");
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorDefaultLineEndings.Key), "Windows (CR LF)");
            SelectComboByDisplay(FindControl<ComboBox>(optionsView, SettingsStore.EditorFallbackFileEncoding.Key), "ISO-8859-1");
            Update(window);

            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var doc = queryTab.GetValue(QueryDocument.StateProperty);
            Assert.NotNull(doc);
            Assert.Equal(TextFileEncoding.Utf8, doc.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, doc.FileFormat.LineEnding);

            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var lineEndingButton = queryView.MarginBar.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "MarginLineEnding");
            var encodingButton = queryView.MarginBar.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "MarginEncoding");
            Assert.Equal("CRLF", lineEndingButton.Content);
            Assert.Equal("UTF-8", encodingButton.Content);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static T FindControl<T>(Control root, string settingKey) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == $"Setting_{settingKey}");

    private static void SelectComboByDisplay(ComboBox combo, string displayText)
    {
        var items = combo.Items.Cast<object>().ToArray();
        var match = items.Single(item => string.Equals(item.ToString(), displayText, StringComparison.Ordinal));
        combo.SelectedItem = match;
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var dockControl = window.GetVisualDescendants().OfType<DockControl>().Single();
        return (DocumentDock)((ShellDockFactory)dockControl.Factory!)
            .FindDockable(dockControl.Layout!, d => d.Id == "documents")!;
    }

    private static void Capture(Window window, string path)
    {
        Update(window);
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static void Update(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private sealed class FakeEditorSession(string server, string login, int spid, string database) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database => database;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeEditorSession(server, login, spid + 1, database));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
