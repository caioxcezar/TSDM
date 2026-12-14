using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

public class KeyboardOptionsTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH006_11_ReboundNavigatorWithoutCtrlPreviewsUntilEnter(bool multipleDocuments)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var keyboardView = OpenKeyboardOptions(window);
            keyboardView.CommandFilterBox.Text = "DocumentNavigatorForward";
            Update(window);
            keyboardView.CommandList.SelectedItem = "DocumentNavigatorForward";
            Assert.True(keyboardView.PressShortcutBox.Focus());
            Press(window, Key.F12, RawInputModifiers.None, PhysicalKey.F12, null);
            Assert.True(keyboardView.AssignButton.IsEnabled);
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Contains(window.KeyMap.Entries, entry => entry.Command == "DocumentNavigatorForward" &&
                entry.Chord == KeyChord.Parse("F12"));

            window.Commands["CloseDocument"].Execute(null);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var first = Assert.IsType<Document>(dock.ActiveDockable);
            if (multipleDocuments)
            {
                window.Commands["NewQuery"].Execute(null);
                Update(window);
            }
            var active = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.True(Assert.IsType<QueryDocumentView>(active.Content).Editor.TextArea.Focus());

            Press(window, Key.F12, RawInputModifiers.None, PhysicalKey.F12, null);
            window.KeyRelease(Key.F12, RawInputModifiers.None, PhysicalKey.F12, null);
            Update(window);
            var navigator = Assert.Single(window.GetVisualDescendants().OfType<DocumentNavigator>());
            Assert.True(navigator.IsEffectivelyVisible);
            Assert.Same(first, navigator.SelectedDocument);
            Assert.Same(active, dock.ActiveDockable);

            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.False(navigator.IsVisible);
            Assert.Same(first, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_08_QueryShortcutsShowsDefaultsAndEditingCtrl3TakesEffectInNewEditors()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var session = new RecordingQuerySession();

        var window = new MainWindow(settings: settings)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            // Open an editor BEFORE editing Ctrl+3.
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var firstTab = Assert.IsType<Document>(dock.ActiveDockable);
            var firstView = Assert.IsType<QueryDocumentView>(firstTab.Content);

            // Open Options -> Environment -> Keyboard.
            var keyboardView = OpenKeyboardOptions(window);

            // Defaults shown: Alt+F1 sp_help, Ctrl+1 sp_who, Ctrl+2 sp_lock, Ctrl+3 empty.
            Assert.Equal("sp_help", FindTextBlock(keyboardView, "QueryShortcutProc_Alt_F1").Text);
            Assert.Equal("sp_who", FindTextBlock(keyboardView, "QueryShortcutProc_Ctrl_1").Text);
            Assert.Equal("sp_lock", FindTextBlock(keyboardView, "QueryShortcutProc_Ctrl_2").Text);
            Assert.Equal(string.Empty, FindTextBlock(keyboardView, "QueryShortcutProc_Ctrl_3").Text);

            // Fixed row disables Edit button.
            keyboardView.SelectQueryShortcutRow("Alt+F1");
            Update(window);
            Assert.False(keyboardView.EditQueryShortcutButton.IsEnabled);

            // Select Ctrl+3, click Edit, enter sp_whoisactive, commit.
            keyboardView.SelectQueryShortcutRow("Ctrl+3");
            Update(window);
            Assert.True(keyboardView.EditQueryShortcutButton.IsEnabled);

            keyboardView.EditQueryShortcutButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            var editBox = keyboardView.GetVisualDescendants().OfType<TextBox>()
                .Single(box => box.Name == "QueryShortcutEdit_Ctrl_3");
            editBox.Text = "sp_whoisactive";
            keyboardView.CommitActiveInlineEdit();
            Update(window);

            Assert.Equal("sp_whoisactive", FindTextBlock(keyboardView, "QueryShortcutProc_Ctrl_3").Text);
            Assert.Equal("sp_whoisactive", settings.Get(SettingsStore.QueryShortcuts)["Ctrl+3"]);

            // Toggle "Execute stored procedure shortcuts without additional execution options".
            Assert.False(keyboardView.ExecuteWithoutAdditionalOptionsCheck.IsChecked);
            keyboardView.ExecuteWithoutAdditionalOptionsCheck.IsChecked = true;
            Update(window);
            Assert.True(settings.Get(SettingsStore.ExecuteQueryShortcutsWithoutAdditionalOptions));

            // Pressing Ctrl+3 in the ALREADY OPEN editor does NOT run sp_whoisactive.
            dock.ActiveDockable = firstTab;
            Update(window);
            firstView.Editor.Text = "dbo.Orders";
            firstView.Editor.SelectAll();
            Assert.True(firstView.Editor.TextArea.Focus());
            Update(window);

            Press(window, Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, null);
            Assert.Empty(session.Sent);

            // Alt+F1 in the existing editor runs default sp_help with selection.
            Press(window, Key.F1, RawInputModifiers.Alt, PhysicalKey.F1, null);
            Assert.Equal(["sp_help N'dbo.Orders'"], session.Sent);

            // Open a NEW editor: Ctrl+3 now runs sp_whoisactive with selection!
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var secondTab = Assert.IsType<Document>(dock.ActiveDockable);
            var secondView = Assert.IsType<QueryDocumentView>(secondTab.Content);
            secondView.Editor.Text = "dbo.Orders";
            secondView.Editor.SelectAll();
            Assert.True(secondView.Editor.TextArea.Focus());
            Update(window);

            Press(window, Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, null);
            Assert.Equal(["sp_help N'dbo.Orders'", "sp_whoisactive N'dbo.Orders'"], session.Sent);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void SH007_07_RebindingExecuteUpdatesQueryMenuContextMenuAndToolbarTooltip()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });

        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);

            var executeMenuItem = FindMenuItem(window, "ExecuteQuery");
            Assert.Equal(new KeyGesture(Key.F5), executeMenuItem.InputGesture);

            var keyboardView = OpenKeyboardOptions(window);

            // Linux desktop conflicts note is present (DLG-010 §10, SH-007 §10).
            Assert.Contains("Alt+F7", keyboardView.DesktopConflictsNote.Text, StringComparison.Ordinal);
            Assert.Contains("Ctrl+Alt+L", keyboardView.DesktopConflictsNote.Text, StringComparison.Ordinal);

            // Filter for ExecuteQuery and select it.
            keyboardView.CommandFilterBox.Text = "ExecuteQuery";
            Update(window);
            keyboardView.CommandList.SelectedItem = "ExecuteQuery";
            Update(window);

            // Choose Query Editor scope and capture F9 via real key press on the capture box.
            var queryScope = keyboardView.ScopeCombo.Items.Cast<object>()
                .Single(item => item.ToString() == "Query Editor");
            keyboardView.ScopeCombo.SelectedItem = queryScope;
            Assert.True(keyboardView.PressShortcutBox.Focus());
            Update(window);

            Press(window, Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
            Assert.Equal("F9", keyboardView.PressShortcutBox.Text);
            Assert.True(keyboardView.AssignButton.IsEnabled);

            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            // Query menu Execute shortcut updated immediately.
            Assert.Equal(new KeyGesture(Key.F9), executeMenuItem.InputGesture);

            // Editor context menu Execute shortcut updated when synced.
            var contextMenu = Assert.IsType<QueryEditorContextMenu>(queryView.Editor.ContextMenu);
            contextMenu.SyncState();
            var contextExecute = contextMenu.Items.OfType<MenuItem>().Single(item => item.Name == "ExecuteQuery");
            Assert.Equal(new KeyGesture(Key.F9), contextExecute.InputGesture);

            // Shared toolbar tooltip formatter reflects the rebound Execute shortcut (for Q-15).
            var language = ((DesktopApp)Application.Current!).Language;
            Assert.Equal("Execute (F9)", KeyStrokeAdapter.FormatToolbarTooltip(language, window.KeyMap, "Execute", "ExecuteQuery", "F5"));

            // Rebinding a Standard toolbar command (NewQuery) updates its live toolbar tooltip.
            var newQueryButton = window.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "NewQuery");
            Assert.Equal("New Query (Ctrl+N)", ToolTip.GetTip(newQueryButton));

            keyboardView.CommandFilterBox.Text = "NewQuery";
            Update(window);
            keyboardView.CommandList.SelectedItem = "NewQuery";
            keyboardView.ScopeCombo.SelectedIndex = 0; // Global
            keyboardView.SetCapturedChord(KeyChord.Parse("Ctrl+Shift+Q"));
            Update(window);
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal("New Query (Ctrl+Shift+Q)", ToolTip.GetTip(newQueryButton));
            Assert.Equal(new KeyGesture(Key.Q, KeyModifiers.Control | KeyModifiers.Shift), FindMenuItem(window, "NewQuery").InputGesture);
        }
        finally
        {
            window.Close();
        }

        // Verify rebound ExecuteQuery survives restart.
        var reloadedSettings = new SettingsStore(paths, _ => { });
        reloadedSettings.Reload();
        var restarted = new MainWindow(settings: reloadedSettings);
        restarted.Show();
        try
        {
            Update(restarted);
            Assert.Equal(new KeyGesture(Key.F9), FindMenuItem(restarted, "ExecuteQuery").InputGesture);
            var newQueryButton = restarted.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "NewQuery");
            Assert.Equal("New Query (Ctrl+Shift+Q)", ToolTip.GetTip(newQueryButton));
        }
        finally
        {
            restarted.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void SH007_12_ResetRestoresAllDefaultsAndUpdatesMenuAndToolbar()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });

        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var keyboardView = OpenKeyboardOptions(window);

            // Rebind ExecuteQuery -> F9 and NewQuery -> Ctrl+Shift+Q.
            keyboardView.CommandFilterBox.Text = "ExecuteQuery";
            Update(window);
            keyboardView.CommandList.SelectedItem = "ExecuteQuery";
            keyboardView.SetCapturedChord(KeyChord.Parse("F9"));
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            keyboardView.CommandFilterBox.Text = "NewQuery";
            Update(window);
            keyboardView.CommandList.SelectedItem = "NewQuery";
            keyboardView.SetCapturedChord(KeyChord.Parse("Ctrl+Shift+Q"));
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal(new KeyGesture(Key.F9), FindMenuItem(window, "ExecuteQuery").InputGesture);
            var newQueryButton = window.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "NewQuery");
            Assert.Equal("New Query (Ctrl+Shift+Q)", ToolTip.GetTip(newQueryButton));

            // Click Reset -> all defaults restored.
            keyboardView.ResetButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal(DefaultKeyBindings.Entries, window.KeyMap.Entries);
            Assert.Null(settings.Get(SettingsStore.KeyboardBindings));
            Assert.Equal(new KeyGesture(Key.F5), FindMenuItem(window, "ExecuteQuery").InputGesture);
            Assert.Equal("New Query (Ctrl+N)", ToolTip.GetTip(newQueryButton));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void SH007_07_ConflictPromptAsksBeforeReassigning()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });

        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var keyboardView = OpenKeyboardOptions(window);
            string? promptedMessage = null;
            var allowReassign = false;
            keyboardView.ConfirmReassignOverride = message =>
            {
                promptedMessage = message;
                return Task.FromResult(allowReassign);
            };

            // Try to assign Ctrl+N (currently Global NewQuery) to OpenFile in Global scope.
            keyboardView.CommandFilterBox.Text = "OpenFile";
            Update(window);
            keyboardView.CommandList.SelectedItem = "OpenFile";
            keyboardView.ScopeCombo.SelectedIndex = 0; // Global
            keyboardView.SetCapturedChord(KeyChord.Parse("Ctrl+N"));
            Update(window);

            // "Shortcut currently used by:" lists NewQuery.
            Assert.Contains(keyboardView.UsedByCombo.Items.Cast<object>().Select(i => i.ToString() ?? string.Empty),
                text => text.Contains("NewQuery", StringComparison.Ordinal));

            // Cancel reassignment: bindings unchanged.
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.NotNull(promptedMessage);
            Assert.Contains("NewQuery", promptedMessage, StringComparison.Ordinal);
            Assert.Equal("Ctrl+N", window.KeyMap.GetDisplayShortcut("NewQuery"));
            Assert.Equal("Ctrl+O", window.KeyMap.GetDisplayShortcut("OpenFile"));

            // Confirm reassignment: OpenFile takes Ctrl+N and NewQuery loses it.
            allowReassign = true;
            keyboardView.AssignButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal("Ctrl+N", window.KeyMap.GetDisplayShortcut("OpenFile"));
            Assert.Null(window.KeyMap.GetDisplayShortcut("NewQuery"));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void D21_KeyboardOptionsRendersInLightAndDarkThemes()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D21_SCREENSHOTS");
        foreach (var (variant, fileName) in new[] { (ThemeVariant.Light, "D-21-light.png"), (ThemeVariant.Dark, "D-21-dark.png") })
        {
            var directory = Directory.CreateTempSubdirectory();
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            QueryShortcutCatalog.SetProcedure(settings, "Ctrl+3", "sp_whoisactive");

            var window = new MainWindow(settings: settings)
            {
                Width = 1120,
                Height = 860,
                RequestedThemeVariant = variant
            };
            window.Show();
            try
            {
                var keyboardView = OpenKeyboardOptions(window);
                keyboardView.CommandFilterBox.Text = "Execute";
                Update(window);
                keyboardView.CommandList.SelectedItem = "ExecuteQuery";
                keyboardView.SelectQueryShortcutRow("Ctrl+3");
                Update(window);

                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 860), new Vector(96, 96));
                bitmap.Render(window);
                Assert.Equal(1120, bitmap.PixelSize.Width);
                Assert.Equal(860, bitmap.PixelSize.Height);

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                window.Close();
                directory.Delete(recursive: true);
            }
        }
    }

    private static KeyboardOptionsView OpenKeyboardOptions(MainWindow window)
    {
        window.Commands["Options"].Execute(null);
        Update(window);
        var dock = FindDock(window);
        var optionsTab = Assert.IsType<Document>(dock.ActiveDockable);
        var optionsView = Assert.IsType<OptionsDocumentView>(optionsTab.Content);
        optionsView.SelectCategory(OptionsCatalog.EnvironmentKeyboardId);
        Update(window);
        return optionsView.GetVisualDescendants().OfType<KeyboardOptionsView>().Single();
    }

    private static MenuItem FindMenuItem(MainWindow window, string name)
    {
        var menu = window.GetVisualDescendants().OfType<Menu>().Single(m => m.Classes.Contains("shell"));
        return EnumerateMenuItems(menu.Items).Single(item => item.Name == name);
    }

    private static IEnumerable<MenuItem> EnumerateMenuItems(ItemCollection items)
    {
        foreach (var item in items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in EnumerateMenuItems(item.Items))
                yield return child;
        }
    }

    private static TextBlock FindTextBlock(Control root, string name) =>
        root.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == name);

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().Single();
        return (DocumentDock)host.Factory!.FindDockable(host.Layout!, dockable => dockable.Id == "documents")!;
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers, PhysicalKey physicalKey, string? symbol)
    {
        window.KeyPress(key, modifiers, physicalKey, symbol);
        Update(window);
    }

    private static void Update(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private sealed class RecordingQuerySession : IQuerySession
    {
        public List<string> Sent { get; } = [];
        public string Server => "localhost";
        public string Database => "master";
        public string Login => "sa";
        public int Spid => 51;
        public ConnectionProfile? Profile => null;
        public string? CustomColor => null;
        public int? EngineMajorVersion => 16;

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            Sent.Add(sql);
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) => Task.FromResult<IQuerySession>(this);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
