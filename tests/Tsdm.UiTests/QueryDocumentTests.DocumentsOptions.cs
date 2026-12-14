using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>DLG-010 Environment ▸ Documents applied while opening, watching and saving files (D-44).</summary>
public partial class QueryDocumentTests
{
    private sealed class DocumentsFixture : IAsyncDisposable
    {
        public DirectoryInfo Directory { get; } = System.IO.Directory.CreateTempSubdirectory("tsdm-d44-");
        public SettingsStore Settings { get; }
        public MainWindow Window { get; }
        public List<FilePickerOpenOptions> OpenRequests { get; } = [];
        public string? NextOpenPath { get; set; }

        public DocumentsFixture(Action<SettingsStore>? configure = null)
        {
            var root = Directory.FullName;
            Settings = new SettingsStore(new AppPaths(root, root, root, root), _ => { });
            configure?.Invoke(Settings);
            Window = new MainWindow(settings: Settings)
            {
                ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
            };
            Window.PickOpenFiles = async options =>
            {
                OpenRequests.Add(options);
                return NextOpenPath == null
                    ? []
                    : [Assert.IsAssignableFrom<IStorageFile>(await Window.StorageProvider.TryGetFileFromPathAsync(NextOpenPath))];
            };
            Window.Show();
        }

        public string PathOf(string name) => System.IO.Path.Combine(Directory.FullName, name);

        public async Task<Document> OpenAsync(string path, Func<bool>? until = null)
        {
            var dock = FindDock(Window);
            var before = dock.VisibleDockables?.Count ?? 0;
            NextOpenPath = path;
            Window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(Window, until ?? (() => (dock.VisibleDockables?.Count ?? 0) > before));
            return Assert.IsType<Document>(dock.ActiveDockable);
        }

        public ValueTask DisposeAsync()
        {
            Window.Close();
            if (OperatingSystem.IsLinux())
            {
                foreach (var file in Directory.EnumerateFiles())
                    File.SetUnixFileMode(file.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            Directory.Delete(recursive: true);
            return ValueTask.CompletedTask;
        }
    }

    [AvaloniaFact]
    public async Task D44_ExternalChange_ReloadsUnmodifiedSilentlyAndPromptsWhenUnsaved()
    {
        await using var fixture = new DocumentsFixture();
        var path = fixture.PathOf("watched.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;\n");
        var tab = await fixture.OpenAsync(path);
        var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;

        File.WriteAllText(path, "SELECT 2;\n");
        await fixture.Window.CheckExternalFileChangesAsync();
        Assert.Empty(fixture.Window.OwnedWindows.OfType<ExternalFileReloadDialog>());
        Assert.Equal("SELECT 2;\n", editor.Text);
        Assert.False(tab.IsModified);

        editor.Text = "SELECT 'unsaved';\n";
        File.WriteAllText(path, "SELECT 3;\n");
        var check = fixture.Window.CheckExternalFileChangesAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<ExternalFileReloadDialog>().Any());
        ClickDialogButton(Assert.Single(fixture.Window.OwnedWindows.OfType<ExternalFileReloadDialog>()), "NoButton");
        await check;
        Assert.Equal("SELECT 'unsaved';\n", editor.Text);
    }

    [AvaloniaFact]
    public async Task D44_ExternalChange_DetectionOffLeavesDocumentAlone()
    {
        await using var fixture = new DocumentsFixture(settings =>
            settings.Set(SettingsStore.DocumentsDetectExternalChanges, false));
        var path = fixture.PathOf("notes.txt");
        await File.WriteAllTextAsync(path, "before");
        var tab = await fixture.OpenAsync(path);
        var editor = Assert.IsType<SqlEditor>(tab.Content);

        File.WriteAllText(path, "after");
        await fixture.Window.CheckExternalFileChangesAsync();

        Assert.Empty(fixture.Window.OwnedWindows.OfType<ExternalFileReloadDialog>());
        Assert.Equal("before", editor.Text);
    }

    [AvaloniaFact]
    public async Task D44_OpenFile_StartsInActiveDocumentFolder()
    {
        await using var fixture = new DocumentsFixture();
        var nested = fixture.Directory.CreateSubdirectory("nested");
        var path = Path.Combine(nested.FullName, "a.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;");
        await fixture.OpenAsync(path);

        fixture.NextOpenPath = null;
        fixture.Window.Commands["OpenFileDisconnected"].Execute(null);
        await WaitUntilAsync(fixture.Window, () => fixture.OpenRequests.Count == 2);

        Assert.Equal(nested.FullName, fixture.OpenRequests[1].SuggestedStartLocation?.TryGetLocalPath()?.TrimEnd('/'));
    }

    [AvaloniaFact]
    public async Task D44_MixedLineEndings_PromptNormalizesToChosenStyle()
    {
        await using var fixture = new DocumentsFixture();
        var path = fixture.PathOf("mixed.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;\r\nSELECT 2;\nGO\r\n");

        var dock = FindDock(fixture.Window);
        fixture.NextOpenPath = path;
        fixture.Window.Commands["OpenFileDisconnected"].Execute(null);
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        var dialog = Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>());
        Assert.Equal("InconsistentLineEndingsDialog", dialog.Name);
        var combo = Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>());
        Assert.Equal(0, combo.SelectedIndex); // the first ending found (CR LF)
        combo.SelectedIndex = 2; // Unix (LF)
        ClickDialogButton(dialog, "Yes");
        await WaitUntilAsync(fixture.Window, () => dock.ActiveDockable is Document);

        var tab = Assert.IsType<Document>(dock.ActiveDockable);
        var query = State(tab);
        Assert.Equal("SELECT 1;\nSELECT 2;\nGO\n", Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text);
        Assert.Equal(new TextFileFormat(TextFileEncoding.Utf8, LineEndingStyle.Lf), query.FileFormat);
        Assert.True(tab.IsModified);

        Assert.True(await query.SaveAsync());
        Assert.Equal("SELECT 1;\nSELECT 2;\nGO\n", await File.ReadAllTextAsync(path));
    }

    [AvaloniaFact]
    public async Task D44_MixedLineEndings_NoPromptWhenCheckIsOff()
    {
        await using var fixture = new DocumentsFixture(settings =>
            settings.Set(SettingsStore.DocumentsCheckLineEndings, false));
        var path = fixture.PathOf("mixed.txt");
        await File.WriteAllTextAsync(path, "a\r\nb\n");

        var tab = await fixture.OpenAsync(path);

        Assert.Empty(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>());
        Assert.False(tab.IsModified);
        Assert.Equal("a\r\nb\n", Assert.IsType<SqlEditor>(tab.Content).Text);
    }

    [AvaloniaFact]
    public async Task D44_SaveWithSpecificEncoding_WritesChosenEncoding()
    {
        await using var fixture = new DocumentsFixture(settings =>
        {
            settings.Set(SettingsStore.DocumentsSaveWithSpecificEncoding, true);
            settings.Set(SettingsStore.DocumentsSaveEncoding, "1200");
        });
        var path = fixture.PathOf("utf16.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;", new UTF8Encoding(false));
        var tab = await fixture.OpenAsync(path);

        Assert.True(await State(tab).SaveAsync());

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        Assert.Equal("SELECT 1;", Encoding.Unicode.GetString(bytes[2..]));
        Assert.Equal(TextFileEncoding.Utf16Le, State(tab).FileFormat.Encoding);
        Assert.False(tab.IsModified);
    }

    [AvaloniaFact]
    public async Task D44_UnencodableText_PromptsForUnicodeAndYesSavesUtf8WithSignature()
    {
        await using var fixture = new DocumentsFixture();
        var path = fixture.PathOf("latin.sql");
        await File.WriteAllBytesAsync(path, [.. "SELECT '"u8, 0xE9, .. "';"u8]); // é in Windows-1252
        var tab = await fixture.OpenAsync(path);
        Assert.Equal(TextFileEncoding.Windows1252, State(tab).FileFormat.Encoding);
        var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
        editor.Text = "SELECT N'日本';";

        var cancel = State(tab).SaveAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        var dialog = Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>());
        Assert.Equal("UnicodeSaveDialog", dialog.Name);
        ClickDialogButton(dialog, "Cancel");
        Assert.False(await cancel);
        Assert.True(tab.IsModified);

        var save = State(tab).SaveAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        ClickDialogButton(Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>()), "Yes");
        Assert.True(await save);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("SELECT N'日本';", Encoding.UTF8.GetString(bytes[3..]));
        Assert.Equal(TextFileEncoding.Utf8Bom, State(tab).FileFormat.Encoding);
    }

    [AvaloniaFact]
    public async Task D44_UnencodableText_SavesAsUnicodeWithoutPromptWhenEnabled()
    {
        await using var fixture = new DocumentsFixture(settings =>
            settings.Set(SettingsStore.DocumentsSaveAsUnicodeWhenNeeded, true));
        var path = fixture.PathOf("latin.txt");
        await File.WriteAllBytesAsync(path, [0x63, 0x61, 0x66, 0xE9]);
        var tab = await fixture.OpenAsync(path);
        var text = Assert.IsType<PlainTextDocument>(tab.GetValue(PlainTextDocument.StateProperty));
        Assert.IsType<SqlEditor>(tab.Content).Text = "café ☕";

        Assert.True(await text.SaveAsync());

        Assert.Empty(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>());
        Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("café ☕")], await File.ReadAllBytesAsync(path));
        Assert.Equal(TextFileEncoding.Utf8Bom, text.FileFormat.Encoding);
    }

    [AvaloniaFact]
    public async Task D44_ReadOnlyFile_EditableByDefaultAndSaveWarnsThenOverwrites()
    {
        if (!OperatingSystem.IsLinux())
            return;
        await using var fixture = new DocumentsFixture();
        var path = fixture.PathOf("locked.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;");
        File.SetUnixFileMode(path, UnixFileMode.UserRead);
        var tab = await fixture.OpenAsync(path);
        var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
        Assert.False(editor.IsReadOnly);
        editor.Text = "SELECT 2;";

        var cancel = State(tab).SaveAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        var dialog = Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>());
        Assert.Equal("ReadOnlySaveDialog", dialog.Name);
        ClickDialogButton(dialog, "Cancel");
        Assert.False(await cancel);
        Assert.Equal("SELECT 1;", await File.ReadAllTextAsync(path));

        var overwrite = State(tab).SaveAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        ClickDialogButton(Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>()), "Overwrite");
        Assert.True(await overwrite);
        Assert.Equal("SELECT 2;", await File.ReadAllTextAsync(path, Encoding.UTF8));
        Assert.False(DocumentFileOptions.IsReadOnlyFile(path));
    }

    [AvaloniaFact]
    public async Task D44_ReadOnlyFile_SaveAsChoiceOpensTheChooser()
    {
        if (!OperatingSystem.IsLinux())
            return;
        await using var fixture = new DocumentsFixture();
        var path = fixture.PathOf("locked.txt");
        var copy = fixture.PathOf("copy.txt");
        await File.WriteAllTextAsync(path, "x");
        await File.WriteAllTextAsync(copy, "");
        File.SetUnixFileMode(path, UnixFileMode.UserRead);
        fixture.Window.PickSaveFile = async _ =>
            Assert.IsAssignableFrom<IStorageFile>(await fixture.Window.StorageProvider.TryGetFileFromPathAsync(copy));
        var tab = await fixture.OpenAsync(path);
        var text = Assert.IsType<PlainTextDocument>(tab.GetValue(PlainTextDocument.StateProperty));
        Assert.IsType<SqlEditor>(tab.Content).Text = "y";

        var save = text.SaveAsync();
        await WaitUntilAsync(fixture.Window, () => fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
        ClickDialogButton(Assert.Single(fixture.Window.OwnedWindows.OfType<DocumentFilePromptDialog>()), "SaveAs");
        Assert.True(await save);

        Assert.Equal("x", await File.ReadAllTextAsync(path));
        Assert.Equal("y", await File.ReadAllTextAsync(copy));
        Assert.Equal(copy, text.FilePath);
    }

    [AvaloniaFact]
    public async Task D44_ReadOnlyFile_OpensReadOnlyWhenEditingIsNotAllowed()
    {
        if (!OperatingSystem.IsLinux())
            return;
        await using var fixture = new DocumentsFixture(settings =>
            settings.Set(SettingsStore.DocumentsAllowEditingReadOnly, false));
        var path = fixture.PathOf("locked.sql");
        var writable = fixture.PathOf("open.sql");
        await File.WriteAllTextAsync(path, "SELECT 1;");
        await File.WriteAllTextAsync(writable, "SELECT 2;");
        File.SetUnixFileMode(path, UnixFileMode.UserRead);

        var locked = await fixture.OpenAsync(path);
        var open = await fixture.OpenAsync(writable);

        Assert.True(Assert.IsType<QueryDocumentView>(locked.Content).Editor.IsReadOnly);
        Assert.False(Assert.IsType<QueryDocumentView>(open.Content).Editor.IsReadOnly);
    }
}
