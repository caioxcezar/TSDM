using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Document opened from a results-grid hyperlink cell (RS-001 §5): the complete XML or
/// JSON value, indented, colored and foldable, in a read-only editor. Save writes it to a file
/// chosen by the user; the tab then shows that file's name.</summary>
internal sealed class ValueViewer : TextEditor
{
    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Document _tab;
    private readonly FoldingManager _foldings;
    private IStorageFile? _file;
    private string? _filePath;
    private bool _saving;

    internal string? FilePath => _filePath;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public ValueViewer(Window owner, Localizer language, Document tab, CellLinkKind kind, string value)
    {
        _owner = owner;
        _language = language;
        _tab = tab;
        Kind = kind;
        PickFile = owner.StorageProvider.SaveFilePickerAsync;
        Classes.Add("valueViewer");
        SetValue(MainWindow.IsTextEditorProperty, true);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.TextEditor);
        Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(language, kind == CellLinkKind.Json ? "JsonViewerName" : "XmlViewerName"));
        IsReadOnly = true;
        ShowLineNumbers = true;
        WordWrap = false;
        EditorRectangularSelection.InstallClipboardHandlers(this);
        Text = CellLink.Format(kind, value);
        _foldings = FoldingManager.Install(TextArea);
        _foldings.UpdateFoldings(
            CellLink.Folds(kind, Text).Select(fold => new NewFolding(fold.Start, fold.End)), firstErrorOffset: -1);
        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
        RefreshHighlighting();
    }

    public CellLinkKind Kind { get; }

    /// <summary>Folds the viewer offers, as character ranges of <see cref="TextEditor.Text"/>.</summary>
    public IReadOnlyList<FoldRange> Folds => [.. _foldings.AllFoldings.Select(fold => new FoldRange(fold.StartOffset, fold.EndOffset))];

    /// <summary>Chooses the file Save writes to. Replaceable so tests can save without a picker.</summary>
    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; }

    /// <summary>Registers Copy and Select All on the viewer's focus scope and Save / Save As on
    /// its document scope.</summary>
    public void RegisterCommands(CommandScope document, Action refresh)
    {
        var focus = new CommandScope();
        SetValue(MainWindow.CommandScopeProperty, focus);
        focus.Register("Copy", Copy, () => CanCopy);
        focus.Register("SelectAll", SelectAll, () => CanSelectAll);
        EditorRectangularSelection.RegisterBoxSelectCommands(this, focus);
        document.Register("SaveDocument", async () => await SaveAsync());
        document.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
        TextArea.SelectionChanged += (_, _) => refresh();
    }

    /// <summary>Writes the viewer text to its file, asking for one the first time or with
    /// <paramref name="saveAs"/>: UTF-8 with signature and LF line ends (QE-001 §10).</summary>
    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        if (_saving)
            return false;
        _saving = true;
        try
        {
            var file = _file;
            if (saveAs || file == null)
            {
                var json = Kind == CellLinkKind.Json;
                file = await PickFile(new FilePickerSaveOptions
                {
                    Title = _language["SaveQueryAs"],
                    SuggestedFileName = _file?.Name ?? _tab.Title,
                    DefaultExtension = json ? "json" : "xml",
                    FileTypeChoices =
                    [
                        new FilePickerFileType(_language[json ? "JsonFiles" : "XmlFiles"]) { Patterns = [json ? "*.json" : "*.xml"] },
                        new FilePickerFileType(_language["AllFiles"]) { Patterns = ["*"] }
                    ]
                });
                if (file == null)
                    return false;
            }
            await using (var stream = await file.OpenWriteAsync())
            {
                if (stream.CanSeek)
                    stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
                await writer.WriteAsync(Text.ReplaceLineEndings("\n"));
            }
            _file = file;
            _filePath = file.TryGetLocalPath();
            _tab.Title = file.Name;
            var canonical = !string.IsNullOrWhiteSpace(_filePath)
                ? CanonicalFilePath.Resolve(_filePath)
                : file.Path.AbsoluteUri;
            _tab.SetValue(MainWindow.CanonicalPathProperty, canonical);
            _tab.SetValue(MainWindow.DocumentTooltipProperty, _filePath);
            if (_owner is MainWindow shell)
            {
                shell.Status.ShowItemsSaved();
                shell.Commands.Refresh();
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(_language["SaveDocument"], _language["SaveValueFailed"],
                [new OperationError(ex.Message)]).ShowDialog(_owner);
            return false;
        }
        finally
        {
            _saving = false;
        }
    }

    private void RefreshHighlighting() =>
        SyntaxHighlighting = EditorHighlighting.Load(Kind == CellLinkKind.Json ? "Json.xshd" : "Xml.xshd", ActualThemeVariant);
}
