using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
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
