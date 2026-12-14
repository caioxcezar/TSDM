using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Editable plain-text document tab for non-SQL files opened via File ▸ Open or
/// File ▸ New ▸ File (SH-002, QE-001 §7).</summary>
internal sealed class PlainTextDocument(Window owner, Localizer language, Document tab, SqlEditor editor, SettingsStore? settings = null)
{
    private readonly DocumentFileWatcher _fileWatcher = new();
    private string _savedText = string.Empty;
    private IStorageFile? _file;
    private string? _filePath;
    private TextFileFormat _format = TextFileDefaults.GetDefaultFormat(settings);
    private TextFileFormat _savedFormat = TextFileDefaults.GetDefaultFormat(settings);
    private int _number;
    private bool _closed;
    private Action _refreshCommands = () => { };

    internal static readonly AttachedProperty<PlainTextDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<PlainTextDocument, Document, PlainTextDocument?>("State");

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; } =
        owner.StorageProvider.SaveFilePickerAsync;

    internal Func<Task<IStorageFolder?>> GetInitialFolder { get; set; } =
        () => Task.FromResult<IStorageFolder?>(null);

    internal Action<string>? FileSaved { get; set; }

    /// <summary>DLG-010 Environment ▸ Documents preferences, read at each open and save.</summary>
    internal Func<DocumentFileOptions> DocumentOptions { get; set; } = () => DocumentFileOptions.FromSettings(settings);

    internal bool IsSaving { get; private set; }

    /// <summary>Whether Edit ▸ Advanced marks <paramref name="command"/> for this document (SH-002 §6).</summary>
    internal bool IsFormatChecked(string command) =>
        FileFormatCommands.IsChecked(command, _format, editor.UsesSpaceIndentation);
    internal TextFileFormat FileFormat => _format;
    internal string? FilePath => _filePath;
    internal ClosedEditorTab CaptureClosedTab() => new(_file, IsQuery: false, _number);
    internal string FileName => _file?.Name ?? language.Format("TextFileTab", _number);
    internal bool HasExternalFileChange => !_closed && !IsSaving && _fileWatcher.HasExternalChange();
    internal string ExternalFileDisplayPath => _filePath ?? FileName;

    internal void Initialize(int number, CommandScope commands, Action refreshCommands)
    {
        _number = number;
        _refreshCommands = refreshCommands;
        tab.SetValue(StateProperty, this);
        tab.SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.TextEditor);
        UpdateTitle();
        editor.TextChanged += (_, _) => UpdateModified();
        editor.RegisterCommands(new CommandScope(), commands, refreshCommands);
        commands.Register("SaveDocument", async () => await SaveAsync());
        commands.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
        commands.Register("AdvancedSaveOptions", async () => await ShowAdvancedSaveOptionsAsync(), () => !IsSaving && !_closed);
        commands.Register("CrLf", () => ApplyFormat(TextEncodingCatalog.Apply(_format, _format.Encoding, LineEndingOption.CrLf)));
        commands.Register("Lf", () => ApplyFormat(TextEncodingCatalog.Apply(_format, _format.Encoding, LineEndingOption.Lf)));
        commands.Register("Utf8Bom", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf8Bom }));
        commands.Register("Utf8", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf8 }));
        commands.Register("Utf16Le", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf16Le }));
        commands.Register("Utf16Be", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf16Be }));
        commands.Register("Windows1252", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Windows1252 }));
    }

    /// <summary>Loads an opened file. <paramref name="normalizeLineEndings"/> converts mixed line endings
    /// and leaves the document modified (DLG-010 Environment ▸ Documents).</summary>
    internal void LoadFile(IStorageFile file, DecodedTextFile decoded, LineEndingStyle? normalizeLineEndings = null)
    {
        _file = file;
        _filePath = file.TryGetLocalPath();
        _savedFormat = decoded.Format;
        _savedText = decoded.Text;
        _format = normalizeLineEndings is { } style
            ? new TextFileFormat(decoded.Format.Encoding, style)
            : decoded.Format;
        editor.Text = normalizeLineEndings is not null ? TextFileCodec.NormalizeLineEndings(decoded.Text, _format.LineEnding) : decoded.Text;
        if (normalizeLineEndings is null)
            _savedText = editor.Text;
        editor.IsReadOnly = DocumentOptions().ShouldOpenReadOnly(_filePath);
        editor.ChangeBar.Reset();
        editor.Document.UndoStack.ClearAll();
        _fileWatcher.Watch(_filePath);
        UpdateFileMetadata();
        UpdateTitle();
        UpdateModified();
    }

    internal async Task<bool> ShowAdvancedSaveOptionsAsync()
    {
        if (IsSaving || _closed)
            return false;
        var result = await new AdvancedSaveOptionsDialog(language, _format)
            .ShowDialog<AdvancedSaveOptionsResult?>(owner);
        if (result == null)
            return false;
        ApplyFormat(TextEncodingCatalog.Apply(_format, result.Encoding, result.LineEnding));
        return true;
    }

    internal void AcknowledgeExternalFileChange() => _fileWatcher.AcknowledgeCurrentDiskState();

    internal async Task<bool> ReloadFromDiskAsync()
    {
        if (_closed || (_filePath == null && _file == null))
            return false;

        try
        {
            DecodedTextFile decoded;
            if (!string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath))
            {
                await using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                decoded = await TextFileCodec.ReadAsync(stream, settings);
            }
            else if (_file != null)
            {
                await using var stream = await _file.OpenReadAsync();
                decoded = await TextFileCodec.ReadAsync(stream, settings);
            }
            else
            {
                return false;
            }

            _format = decoded.Format;
            _savedFormat = _format;
            editor.Text = decoded.Text;
            _savedText = editor.Text;
            editor.ChangeBar.Reset();
            _fileWatcher.AcknowledgeCurrentDiskState();
            UpdateTitle();
            UpdateModified();
            _refreshCommands();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["ProductName"], language["ExternalReloadFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
    }

    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        if (IsSaving)
            return false;
        IsSaving = true;
        var selfWriteStarted = false;
        string? writtenPath = _filePath;
        try
        {
            var file = _file;
            if (!saveAs && file != null)
            {
                switch (await DocumentSaveGuard.CheckReadOnlyAsync(owner, language, _filePath))
                {
                    case ReadOnlySaveOutcome.Cancel:
                        return false;
                    case ReadOnlySaveOutcome.SaveAs:
                        saveAs = true;
                        break;
                }
            }
            if (saveAs || file == null)
            {
                file = await PickFile(new FilePickerSaveOptions
                {
                    Title = language["SaveQueryAs"],
                    SuggestedFileName = FileName,
                    SuggestedStartLocation = await GetInitialFolder(),
                    FileTypeChoices =
                    [
                        new FilePickerFileType(language["TextFiles"]) { Patterns = ["*.txt"] },
                        new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
                    ]
                });
                if (file == null)
                    return false;
            }

            var text = editor.Text;
            if (await DocumentSaveGuard.ResolveFormatAsync(owner, language, DocumentOptions(), _format, text,
                    file.TryGetLocalPath() ?? file.Name) is not { } format)
                return false;
            var preserveLineEndings = format.HasMixedLineEndings
                && string.Equals(text, _savedText, StringComparison.Ordinal);
            _fileWatcher.BeginSelfWrite();
            selfWriteStarted = true;
            await using (var stream = await file.OpenWriteAsync())
                await TextFileCodec.WriteAsync(stream, text, format, preserveLineEndings);
            _format = format with { HasMixedLineEndings = preserveLineEndings };

            _file = file;
            _filePath = file.TryGetLocalPath();
            writtenPath = _filePath;
            if (_filePath != null)
                FileSaved?.Invoke(_filePath);
            _savedText = text;
            _savedFormat = _format;
            editor.ChangeBar.MarkSaved();
            UpdateFileMetadata();
            UpdateTitle();
            UpdateModified();
            (owner as MainWindow)?.Status.ShowItemsSaved();
            _refreshCommands();
            return !tab.IsModified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["SaveDocument"], language["SaveTextFileFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
        finally
        {
            if (selfWriteStarted)
                _fileWatcher.EndSelfWrite(writtenPath);
            IsSaving = false;
        }
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        var choice = await new SaveChangesDialog(language, [language.Format("ModifiedDocumentName", FileName)])
            .ShowDialog<SaveChangesChoice>(owner);
        return choice == SaveChangesChoice.Discard || choice == SaveChangesChoice.Save && await SaveAsync();
    }

    internal void Close()
    {
        if (_closed)
            return;
        _closed = true;
        _fileWatcher.Dispose();
    }

    private void ApplyFormat(TextFileFormat nextFormat)
    {
        _format = nextFormat;
        UpdateModified();
        _refreshCommands();
    }

    private void UpdateFileMetadata()
    {
        var canonical = !string.IsNullOrWhiteSpace(_filePath)
            ? CanonicalFilePath.Resolve(_filePath)
            : _file?.Path.AbsoluteUri;
        tab.SetValue(MainWindow.CanonicalPathProperty, canonical);
        tab.SetValue(MainWindow.DocumentTooltipProperty, _filePath);
    }

    private void UpdateTitle() => tab.Title = FileName;

    private void UpdateModified() =>
        tab.IsModified = !string.Equals(editor.Text, _savedText, StringComparison.Ordinal) || _format != _savedFormat;
}
