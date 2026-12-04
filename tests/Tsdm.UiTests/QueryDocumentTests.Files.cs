using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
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
    [AvaloniaFact]
    public async Task SH002_RecentFiles_RecordsOpensAndBothEditorSavesAndReopensAfterRestart()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s04-");
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var queryPath = Path.Combine(directory.FullName, "orders.sql");
        var textPath = Path.Combine(directory.FullName, "notes.txt");
        var copyPath = Path.Combine(directory.FullName, "notes-copy.txt");
        var window = new MainWindow(settings: settings);
        window.ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession());
        window.Show();
        try
        {
            await File.WriteAllTextAsync(queryPath, "SELECT 1;");
            await File.WriteAllTextAsync(textPath, "Notes");
            await File.WriteAllTextAsync(copyPath, "");
            window.PickOpenFiles = async _ =>
                [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(queryPath)),
                 Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(textPath))];
            window.PickSaveFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(copyPath));

            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => RecentFileHistory.Read(settings).Count == 2);
            Assert.Equal([textPath, queryPath], RecentFileHistory.Read(settings));

            var dock = FindDock(window);
            var textTab = Assert.IsType<Document>(dock.ActiveDockable);
            var text = Assert.IsType<PlainTextDocument>(textTab.GetValue(PlainTextDocument.StateProperty));
            Assert.True(await text.SaveAsync(saveAs: true));
            Assert.Equal([copyPath, textPath, queryPath], RecentFileHistory.Read(settings));

            var query = Assert.Single(dock.VisibleDockables!.OfType<Document>(), tab => tab != textTab);
            Assert.True(await State(query).SaveAsync());
            Assert.Equal([queryPath, copyPath, textPath], RecentFileHistory.Read(settings));
            window.Close();

            var restartedSettings = new SettingsStore(paths, _ => { });
            restartedSettings.Reload();
            var reopened = new MainWindow(settings: restartedSettings)
            {
                ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
            };
            reopened.Show();
            try
            {
                var menu = RecentFilesMenu(reopened);
                Assert.True(menu.IsVisible);
                var entry = Assert.IsType<MenuItem>(menu.Items[0]);
                Assert.Equal(queryPath, entry.CommandParameter);
                entry.Command!.Execute(entry.CommandParameter);
                var reopenedDock = FindDock(reopened);
                await WaitUntilAsync(reopened, () => reopenedDock.VisibleDockables?.Count == 1);
                var opened = Assert.IsType<Document>(reopenedDock.ActiveDockable);
                Assert.Equal(queryPath, MainWindow.GetDocumentTooltip(opened));

                var secondEntry = Assert.IsType<MenuItem>(menu.Items[1]);
                Assert.Equal(copyPath, secondEntry.CommandParameter);
                secondEntry.Command!.Execute(secondEntry.CommandParameter);
                await WaitUntilAsync(reopened, () => reopenedDock.VisibleDockables?.Count == 2);
                var secondTab = Assert.IsType<Document>(reopenedDock.ActiveDockable);
                Assert.Equal(copyPath, MainWindow.GetDocumentTooltip(secondTab));
                Assert.Equal([copyPath, queryPath, textPath], RecentFileHistory.Read(restartedSettings));

                entry = Assert.IsType<MenuItem>(menu.Items[1]);
                Assert.Equal(queryPath, entry.CommandParameter);
                entry.Command!.Execute(entry.CommandParameter);
                await WaitUntilAsync(reopened, () => ReferenceEquals(opened, reopenedDock.ActiveDockable));
                Assert.Equal(2, reopenedDock.VisibleDockables!.Count);
                Assert.Equal([queryPath, copyPath, textPath], RecentFileHistory.Read(restartedSettings));
                Assert.Equal(queryPath, Assert.IsType<MenuItem>(menu.Items[0]).CommandParameter);
            }
            finally
            {
                reopened.Close();
            }
        }
        finally
        {
            if (window.IsVisible)
                window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task SH002_RecentFiles_ReopensSqlSymlinkInQueryEditor()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s04-");
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var targetPath = Path.Combine(directory.FullName, "report.txt");
        var sqlPath = Path.Combine(directory.FullName, "report.sql");
        var window = new MainWindow(settings: settings);
        try
        {
            await File.WriteAllTextAsync(targetPath, "SELECT 1;");
            File.CreateSymbolicLink(sqlPath, targetPath);
            RecentFileHistory.Record(settings, targetPath);
            window.PickOpenFiles = async _ =>
                [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(sqlPath))];
            window.Show();
            var dock = FindDock(window);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 1);
            Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            window.Close();

            var restartedSettings = new SettingsStore(paths, _ => { });
            restartedSettings.Reload();
            var reopened = new MainWindow(settings: restartedSettings)
            {
                ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
            };
            reopened.Show();
            try
            {
                var entry = Assert.IsType<MenuItem>(Assert.Single(RecentFilesMenu(reopened).Items));
                entry.Command!.Execute(entry.CommandParameter);
                var reopenedDock = FindDock(reopened);
                await WaitUntilAsync(reopened, () => reopenedDock.VisibleDockables?.Count == 1);
                Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(reopenedDock.ActiveDockable).Content);
                Assert.Equal(sqlPath, entry.CommandParameter);
                Assert.Equal([sqlPath], RecentFileHistory.Read(restartedSettings));
            }
            finally
            {
                reopened.Close();
            }
        }
        finally
        {
            if (window.IsVisible)
                window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task SH002_OpenMissingRecentFilePromptUpdatesWhenLanguageChanges()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousLanguage = app.Language.Culture.Name;
        var directory = Directory.CreateTempSubdirectory("tsdm-s04-");
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var path = Path.Combine(directory.FullName, "archived_query.sql");
        RecentFileHistory.Record(settings, path);
        var window = new MainWindow(settings: settings);
        try
        {
            app.SelectLanguage("en");
            window.Show();
            var entry = Assert.IsType<MenuItem>(Assert.Single(RecentFilesMenu(window).Items));
            entry.Command!.Execute(entry.CommandParameter);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "MissingRecentFileDialog"));
            var dialog = Assert.Single(window.OwnedWindows, child => child.Name == "MissingRecentFileDialog");
            var message = Assert.Single(dialog.GetLogicalDescendants().OfType<TextBlock>(),
                block => block.Text == $"The file {path} could not be found. Remove it from the list?");

            app.SelectLanguage("pt-BR");
            Update(window);
            Assert.Equal($"Arquivo ausente: {path}. Remover da lista?", message.Text);
        }
        finally
        {
            window.Close();
            app.SelectLanguage(previousLanguage);
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SH002_MissingRecentFile_NoAndDismissalKeepEntryAndYesRemovesIt(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s04-");
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var path = Path.Combine(directory.FullName, "archived_query.sql");
        RecentFileHistory.Record(settings, path);
        var variant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow(settings: settings) { RequestedThemeVariant = variant };
        window.Show();
        try
        {
            var menu = RecentFilesMenu(window);
            var entry = Assert.IsType<MenuItem>(Assert.Single(menu.Items));
            entry.Command!.Execute(entry.CommandParameter);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "MissingRecentFileDialog"));
            var dialog = Assert.Single(window.OwnedWindows, child => child.Name == "MissingRecentFileDialog");
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(),
                block => block.Text == $"The file {path} could not be found. Remove it from the list?");

            var captureDir = Environment.GetEnvironmentVariable("TSDM_S04_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                // Use a stable example path in the screenshot.
                dialog.GetLogicalDescendants().OfType<TextBlock>().Single(block => block.Text?.Contains(path, StringComparison.Ordinal) == true)
                    .Text = "The file /home/analyst/Queries/archived_query.sql could not be found. Remove it from the list?";
                dialog.RequestedThemeVariant = variant;
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(captureDir, $"S-04-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            ClickDialogButton(dialog, "No");
            Assert.Equal([path], RecentFileHistory.Read(settings));
            Assert.True(menu.IsVisible);

            entry.Command.Execute(entry.CommandParameter);
            dialog = Assert.Single(window.OwnedWindows, child => child.Name == "MissingRecentFileDialog");
            dialog.Close();
            Update(window);
            Assert.Equal([path], RecentFileHistory.Read(settings));
            settings.Reload();
            Assert.Equal([path], RecentFileHistory.Read(settings));
            Assert.True(menu.IsVisible);
            entry = Assert.IsType<MenuItem>(Assert.Single(menu.Items));

            entry.Command!.Execute(entry.CommandParameter);
            dialog = Assert.Single(window.OwnedWindows, child => child.Name == "MissingRecentFileDialog");
            ClickDialogButton(dialog, "Yes");
            await WaitUntilAsync(window, () => !menu.IsVisible);
            settings.Reload();
            Assert.Empty(RecentFileHistory.Read(settings));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static MenuItem RecentFilesMenu(MainWindow window) =>
        window.GetLogicalDescendants().OfType<MenuItem>().Single(item => item.Name == "RecentFiles");

    [AvaloniaFact]
    public async Task QE001_03_TypingAddsModifiedMarkerAndSavingRemovesItAndReplacesFileName()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-03-");
        var targetPath = Path.Combine(tempDir.FullName, "orders.sql");
        File.WriteAllBytes(targetPath, []);
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { Spid = 57 })
        };
        window.PickSaveFile = async _ =>
            Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(targetPath));
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            Assert.False(tab.IsModified);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("SQLQuery1.sql - srv01.Sales - TSDM", window.Title);

            editor.TextArea.Focus();
            window.KeyTextInput("SELECT 1;");
            Update(window);

            Assert.True(tab.IsModified);
            Assert.Equal("SQLQuery1.sql - srv01.Sales* - TSDM", window.Title);

            Assert.True(await State(tab).SaveAsync());
            Update(window);

            Assert.False(tab.IsModified);
            Assert.Equal("orders.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("orders.sql - srv01.Sales - TSDM", window.Title);
            Assert.Equal(targetPath, MainWindow.GetDocumentTooltip(tab));

            var saveMenu = window.GetLogicalDescendants().OfType<MenuItem>().First(m => m.Name == "SaveDocument");
            Assert.Equal("Save orders.sql", saveMenu.Header);

            var savedBytes = await File.ReadAllBytesAsync(targetPath);
            Assert.Equal([0xEF, 0xBB, 0xBF], savedBytes[..3]);
            Assert.Equal("SELECT 1;", Encoding.UTF8.GetString(savedBytes[3..]));
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_08_OpeningUtf16LeFileAndSavingUnchangedLeavesItByteIdentical()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-08-");
        var filePath = Path.Combine(tempDir.FullName, "utf16.sql");
        var utf16Le = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        var sql = "SELECT N'café — 日本語';\r\nSELECT 2;\r\n";
        var originalBytes = utf16Le.GetPreamble().Concat(utf16Le.GetBytes(sql)).ToArray();
        await File.WriteAllBytesAsync(filePath, originalBytes);

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { Spid = 57 })
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            Press(window, Key.O, RawInputModifiers.Control, PhysicalKey.O, "o");
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);

            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var query = State(tab);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            Assert.Equal("utf16.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.False(tab.IsModified);
            Assert.Equal(TextFileEncoding.Utf16Le, query.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, query.FileFormat.LineEnding);
            Assert.Equal(sql, editor.Text);

            Assert.True(await query.SaveAsync());
            Update(window);

            var savedBytes = await File.ReadAllBytesAsync(filePath);
            Assert.Equal(originalBytes, savedBytes);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_12_OpeningSameFileTwiceOrViaSymlinkActivatesExistingTab()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-12-");
        var firstPath = Path.Combine(tempDir.FullName, "first.sql");
        var secondPath = Path.Combine(tempDir.FullName, "second.sql");
        var symlinkPath = Path.Combine(tempDir.FullName, "first-link.sql");
        await File.WriteAllTextAsync(firstPath, "SELECT 1;\n");
        await File.WriteAllTextAsync(secondPath, "SELECT 2;\n");
        File.CreateSymbolicLink(symlinkPath, firstPath);

        var nextPath = firstPath;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(nextPath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 1);
            var firstTab = Assert.IsType<Document>(dock.ActiveDockable);

            nextPath = secondPath;
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 2);
            var secondTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.NotSame(firstTab, secondTab);
            Assert.Equal(2, dock.VisibleDockables!.Count);

            // Opening the same path again activates firstTab instead of adding a third tab.
            nextPath = firstPath;
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => ReferenceEquals(dock.ActiveDockable, firstTab));
            Assert.Same(firstTab, dock.ActiveDockable);
            Assert.Equal(2, dock.VisibleDockables!.Count);

            // Switch back to secondTab and open via symlink -> still activates firstTab.
            dock.ActiveDockable = secondTab;
            Update(window);
            nextPath = symlinkPath;
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => ReferenceEquals(dock.ActiveDockable, firstTab));
            Assert.Same(firstTab, dock.ActiveDockable);
            Assert.Equal(2, dock.VisibleDockables!.Count);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_OpenFileDisconnected_PreservesWindows1252AndCrLf()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-1252-");
        var filePath = Path.Combine(tempDir.FullName, "legacy.sql");
        var originalBytes = Encoding.GetEncoding(1252).GetBytes("SELECT 'café €';\r\nSELECT 1;\r\n");
        await File.WriteAllBytesAsync(filePath, originalBytes);

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);

            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var query = State(tab);
            Assert.Null(query.Session);
            Assert.Equal("legacy.sql - not connected", tab.Title);
            Assert.Equal(TextFileEncoding.Windows1252, query.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, query.FileFormat.LineEnding);
            Assert.Equal("SELECT 'café €';\r\nSELECT 1;\r\n", Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text);

            Assert.True(await query.SaveAsync());
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(filePath));
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_OpenFile_CanceledConnectDialogOpensDisconnected()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-cancel-");
        var filePath = Path.Combine(tempDir.FullName, "offline.sql");
        await File.WriteAllTextAsync(filePath, "SELECT 1;\n");

        var window = new MainWindow { OpenDisconnectedNewQuery = false };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());

            var connectDialog = Assert.Single(window.OwnedWindows.OfType<ConnectDialog>());
            connectDialog.Close(false);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);

            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Null(State(tab).Session);
            Assert.Equal("offline.sql - not connected", tab.Title);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_OpenNonSqlFile_OpensPlainTextTabPreservesFormatAndReusesTab()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-txt-");
        var filePath = Path.Combine(tempDir.FullName, "notes.txt");
        var originalBytes = Encoding.UTF8.GetBytes("hello\nworld\n");
        await File.WriteAllBytesAsync(filePath, originalBytes);

        var window = new MainWindow();
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);

            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Null(tab.GetValue(QueryDocument.StateProperty));
            var textDoc = Assert.IsType<PlainTextDocument>(tab.GetValue(PlainTextDocument.StateProperty));
            var editor = Assert.IsType<SqlEditor>(tab.Content);
            Assert.Null(editor.SyntaxHighlighting);
            Assert.Equal("notes.txt", tab.Title);
            Assert.Equal(TextFileEncoding.Utf8, textDoc.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.Lf, textDoc.FileFormat.LineEnding);
            Assert.True(await textDoc.SaveAsync());
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(filePath));

            // Opening again reuses the same tab.
            window.Commands["OpenFile"].Execute(null);
            await Task.Delay(50);
            Update(window);
            Assert.Single(dock.VisibleDockables!);
            Assert.Same(tab, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_09_AdvancedSaveOptionsSavesUtf8WithoutSignatureAndLfEndings()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-09-");
        var filePath = Path.Combine(tempDir.FullName, "script.sql");
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var initialSql = "SELECT 1;\r\nSELECT N'café';\r\n";
        await File.WriteAllBytesAsync(filePath, utf8Bom.GetPreamble().Concat(utf8Bom.GetBytes(initialSql)).ToArray());

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);

            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var query = State(tab);
            Assert.Equal(TextFileEncoding.Utf8Bom, query.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.CrLf, query.FileFormat.LineEnding);
            Assert.False(tab.IsModified);

            var menuItem = window.GetLogicalDescendants().OfType<MenuItem>()
                .First(m => m.Name == "AdvancedSaveOptions");
            Assert.True(menuItem.IsVisible);
            Assert.True(menuItem.Command!.CanExecute(null));

            var optionsTask = query.ShowAdvancedSaveOptionsAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AdvancedSaveOptionsDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<AdvancedSaveOptionsDialog>());

            var encodingBox = Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>(),
                c => c.Name == "EncodingComboBox");
            var lineEndingsBox = Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>(),
                c => c.Name == "LineEndingsComboBox");

            // Select UTF-8 without signature (index 1) and Unix (LF) (index 3).
            encodingBox.SelectedIndex = 1;
            lineEndingsBox.SelectedIndex = 3;
            var okButton = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(),
                b => b.Name == "OkButton");
            okButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

            Assert.True(await optionsTask);
            Update(window);

            Assert.Equal(TextFileEncoding.Utf8, query.FileFormat.Encoding);
            Assert.Equal(LineEndingStyle.Lf, query.FileFormat.LineEnding);
            Assert.True(tab.IsModified);

            Assert.True(await query.SaveAsync());
            Update(window);
            Assert.False(tab.IsModified);

            var bytes = await File.ReadAllBytesAsync(filePath);
            var expected = Encoding.UTF8.GetBytes("SELECT 1;\nSELECT N'café';\n");
            Assert.Equal(expected, bytes);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            Assert.DoesNotContain((byte)0x0D, bytes);
            Assert.Contains((byte)0x0A, bytes);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_10_ClosingModifiedEditorShowsSavePromptAndCancelKeepsItOpen()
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
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.TextArea.Focus();
            window.KeyTextInput("SELECT 1;");
            Update(window);
            Assert.True(tab.IsModified);

            // Closing shows SaveChangesDialog; clicking Cancel keeps the tab open and modified.
            dock.Factory!.CloseDockable(tab);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var heading = Assert.Single(dialog.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Name == "SaveChangesHeading");
            Assert.Equal("Save changes to the following items?", heading.Text);
            var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(),
                l => l.Name == "ModifiedDocumentsList");
            Assert.Equal(["SQLQuery1.sql*"], list.ItemsSource!.Cast<string>().ToArray());

            ClickDialogButton(dialog, "Cancel");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            Assert.Contains(tab, dock.VisibleDockables!);
            Assert.True(tab.IsModified);

            // Closing again and clicking Don't Save closes the tab without saving.
            dock.Factory!.CloseDockable(tab);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var secondDialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            ClickDialogButton(secondDialog, "DontSave");
            await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(tab));
            Assert.Empty(dock.VisibleDockables!);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE001_PromptToSaveUnsavedQueriesOff_SkipsPromptForUnsavedButPromptsForSavedFile()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-promptopt-");
        var filePath = Path.Combine(tempDir.FullName, "saved.sql");
        await File.WriteAllTextAsync(filePath, "SELECT 1;\n");
        var settings = new SettingsStore(AppPaths.Resolve(tempDir.FullName, _ => null), _ => { });
        settings.Set(SettingsStore.PromptToSaveUnsavedQueries, false);

        var window = new MainWindow(settings: settings)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            var unsavedTab = OpenQuery(window, dock);
            var unsavedEditor = Assert.IsType<QueryDocumentView>(unsavedTab.Content).Editor;
            unsavedEditor.Text = "SELECT 42;";
            Update(window);
            Assert.True(unsavedTab.IsModified);

            // Never-saved query closes immediately without prompt when the option is off.
            dock.Factory!.CloseDockable(unsavedTab);
            Update(window);
            Assert.Empty(window.OwnedWindows.OfType<SaveChangesDialog>());
            Assert.DoesNotContain(unsavedTab, dock.VisibleDockables!);

            // File-backed query still prompts even when the option is off.
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.ActiveDockable is Document);
            var savedTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.IsType<QueryDocumentView>(savedTab.Content).Editor.Text = "SELECT 99;";
            Update(window);
            Assert.True(savedTab.IsModified);

            dock.Factory!.CloseDockable(savedTab);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            ClickDialogButton(dialog, "DontSave");
            await WaitUntilAsync(window, () => !dock.VisibleDockables!.Contains(savedTab));
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_ExternalFileChange_SupportsYesNoYesToAllAndNoToAll()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-ext-");
        var firstPath = Path.Combine(tempDir.FullName, "first.sql");
        var secondPath = Path.Combine(tempDir.FullName, "second.sql");
        await File.WriteAllTextAsync(firstPath, "SELECT 1;\n");
        await File.WriteAllTextAsync(secondPath, "SELECT 2;\n");

        var nextPath = firstPath;
        // DLG-010 Environment ▸ Documents: with silent reload of unmodified files off, every change prompts.
        var settings = new SettingsStore(new AppPaths(tempDir.FullName, tempDir.FullName, tempDir.FullName, tempDir.FullName), _ => { });
        settings.Set(SettingsStore.DocumentsAutoReloadUnmodified, false);
        var window = new MainWindow(settings: settings)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(nextPath))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 1);
            var firstTab = Assert.IsType<Document>(dock.ActiveDockable);
            var firstEditor = Assert.IsType<QueryDocumentView>(firstTab.Content).Editor;

            nextPath = secondPath;
            window.Commands["OpenFile"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 2);
            var secondTab = Assert.IsType<Document>(dock.ActiveDockable);
            var secondEditor = Assert.IsType<QueryDocumentView>(secondTab.Content).Editor;

            // External edit on first.sql -> choose No: buffer stays unchanged and is acknowledged.
            File.WriteAllText(firstPath, "SELECT 10;\n");
            var checkNo = window.CheckExternalFileChangesAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExternalFileReloadDialog>().Any());
            var noDialog = Assert.Single(window.OwnedWindows.OfType<ExternalFileReloadDialog>());
            ClickDialogButton(noDialog, "NoButton");
            await checkNo;
            Assert.Equal("SELECT 1;\n", firstEditor.Text);

            // Re-checking without another disk edit does not prompt again.
            await window.CheckExternalFileChangesAsync();
            Assert.Empty(window.OwnedWindows.OfType<ExternalFileReloadDialog>());

            // External edit on both files -> choose Yes to All: both reload after one prompt.
            File.WriteAllText(firstPath, "SELECT 100;\n");
            File.WriteAllText(secondPath, "SELECT 200;\n");
            var checkYesAll = window.CheckExternalFileChangesAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExternalFileReloadDialog>().Any());
            var yesAllDialog = Assert.Single(window.OwnedWindows.OfType<ExternalFileReloadDialog>());
            ClickDialogButton(yesAllDialog, "YesToAllButton");
            await checkYesAll;
            Assert.Equal("SELECT 100;\n", firstEditor.Text);
            Assert.Equal("SELECT 200;\n", secondEditor.Text);
            Assert.False(firstTab.IsModified);
            Assert.False(secondTab.IsModified);

            // External edit on both files -> choose No to All: neither reloads after one prompt.
            File.WriteAllText(firstPath, "SELECT 300;\n");
            File.WriteAllText(secondPath, "SELECT 400;\n");
            var checkNoAll = window.CheckExternalFileChangesAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExternalFileReloadDialog>().Any());
            var noAllDialog = Assert.Single(window.OwnedWindows.OfType<ExternalFileReloadDialog>());
            ClickDialogButton(noAllDialog, "NoToAllButton");
            await checkNoAll;
            Assert.Equal("SELECT 100;\n", firstEditor.Text);
            Assert.Equal("SELECT 200;\n", secondEditor.Text);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void QE001_RendersAdvancedSaveOptionsDialogInLightAndDarkThemes()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q05_CAPTURE_DIR");
        var language = new Localizer(System.Globalization.CultureInfo.InvariantCulture, null,
            new System.Resources.ResourceManager("Tsdm.App.Strings", typeof(MainWindow).Assembly));
        foreach (var (variant, fileName) in new[]
                 {
                     (ThemeVariant.Light, "Q-05-light.png"),
                     (ThemeVariant.Dark, "Q-05-dark.png")
                 })
        {
            var dialog = new AdvancedSaveOptionsDialog(language, TextFileFormat.Default)
            {
                RequestedThemeVariant = variant
            };
            dialog.Show();
            try
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                var width = Math.Max(1, (int)Math.Ceiling(dialog.Bounds.Width));
                var height = Math.Max(1, (int)Math.Ceiling(dialog.Bounds.Height));
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(dialog);
                Assert.True(bitmap.PixelSize.Width > 0 && bitmap.PixelSize.Height > 0);

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                dialog.Close();
            }
        }
    }

    private static void ClickDialogButton(Window dialog, string buttonName)
    {
        var button = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(),
            b => b.Name == buttonName);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 200; i++)
        {
            Update(window);
            if (condition())
                return;
            await Task.Delay(10);
        }
        Update(window);
    }
}
