using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Editable plain-text document tab for non-SQL files opened via File ▸ Open or
/// File ▸ New ▸ File (SH-002, QE-001 §7).</summary>
internal sealed class PlainTextDocument(Window owner, Localizer language, Document tab, SqlEditor editor)
{
    private string _savedText = string.Empty;
    private IStorageFile? _file;
    private string? _filePath;
    private TextFileFormat _format = TextFileFormat.Default;
    private int _number;
    private Action _refreshCommands = () => { };

    internal static readonly AttachedProperty<PlainTextDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<PlainTextDocument, Document, PlainTextDocument?>("State");

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; } =
        owner.StorageProvider.SaveFilePickerAsync;

    internal Func<Task<IStorageFolder?>> GetInitialFolder { get; set; } =
        () => Task.FromResult<IStorageFolder?>(null);

    internal Action<string>? FileSaved { get; set; }

    internal bool IsSaving { get; private set; }
    internal TextFileFormat FileFormat => _format;
    internal string? FilePath => _filePath;
    internal string FileName => _file?.Name ?? language.Format("TextFileTab", _number);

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
    }

    internal void LoadFile(IStorageFile file, DecodedTextFile decoded)
    {
        _file = file;
        _filePath = file.TryGetLocalPath();
        _format = decoded.Format;
        editor.Text = decoded.Text;
        _savedText = editor.Text;
        editor.ChangeBar.Reset();
        editor.Document.UndoStack.ClearAll();
        UpdateFileMetadata();
        UpdateTitle();
        UpdateModified();
    }

    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        if (IsSaving)
            return false;
        IsSaving = true;
        try
        {
            var file = _file;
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
            var preserveLineEndings = _format.HasMixedLineEndings
                && string.Equals(text, _savedText, StringComparison.Ordinal);
            await using (var stream = await file.OpenWriteAsync())
                await TextFileCodec.WriteAsync(stream, text, _format, preserveLineEndings);

            _file = file;
            _filePath = file.TryGetLocalPath();
            if (_filePath != null)
                FileSaved?.Invoke(_filePath);
            _savedText = text;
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
            IsSaving = false;
        }
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        var dialog = new Window
        {
            Title = string.Empty,
            Width = 427,
            Height = 314,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var content = new DockPanel { Margin = new Thickness(16) };
        var heading = new TextBlock { Margin = new Thickness(0, 0, 0, 8) };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "SaveChangesPrompt"));
        DockPanel.SetDock(heading, Avalonia.Controls.Dock.Top);
        content.Children.Add(heading);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        DockPanel.SetDock(actions, Avalonia.Controls.Dock.Bottom);
        content.Children.Add(actions);
        content.Children.Add(new ListBox { Items = { language.Format("ModifiedDocumentName", FileName) } });
        var save = AddButton("SaveDocument", CloseChoice.Save);
        save.IsDefault = true;
        save.Classes.Add("accent");
        AddButton("DontSave", CloseChoice.Discard);
        AddButton("ConnectionCancel", CloseChoice.Cancel).IsCancel = true;
        dialog.Content = content;
        var choice = await dialog.ShowDialog<CloseChoice>(owner);
        return choice == CloseChoice.Discard || choice == CloseChoice.Save && await SaveAsync();

        Button AddButton(string key, CloseChoice choice)
        {
            var button = new Button();
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => dialog.Close(choice);
            actions.Children.Add(button);
            return button;
        }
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

    private void UpdateModified() => tab.IsModified = !string.Equals(editor.Text, _savedText, StringComparison.Ordinal);

    private enum CloseChoice { Cancel, Save, Discard }
}
