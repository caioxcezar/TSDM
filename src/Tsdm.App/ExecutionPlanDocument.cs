using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Controller for a standalone <c>.sqlplan</c> document tab (P2-001 §4, §7.5–§7.6), plus
/// shared <c>.sqlplan</c> save logic reused by query results-pane execution plans.</summary>
internal sealed class ExecutionPlanDocument
{
    internal static readonly AttachedProperty<ExecutionPlanDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<ExecutionPlanDocument, Document, ExecutionPlanDocument?>("State");

    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly Document _tab;
    private readonly Action<string?>? _onSavedPath;
    private IStorageFile? _file;
    private string? _filePath;
    private bool _saving;

    public ExecutionPlanDocument(Window owner, Localizer language, Document tab, ExecutionPlanView view,
        ExecutionPlan plan, IStorageFile? file = null, Action<string?>? onSavedPath = null)
    {
        _owner = owner;
        _language = language;
        _tab = tab;
        View = view;
        Plan = plan;
        _file = file;
        _filePath = file?.TryGetLocalPath();
        _onSavedPath = onSavedPath;
        PickSaveFile = owner.StorageProvider.SaveFilePickerAsync;
        GetSuggestedFolder = () => Task.FromResult<IStorageFolder?>(null);
    }

    public ExecutionPlanView View { get; }

    public ExecutionPlan Plan { get; }

    public IStorageFile? File => _file;

    public string? FilePath => _filePath;

    public string? FileName => _file?.Name ?? (_filePath != null ? Path.GetFileName(_filePath) : null);

    /// <summary>Chooses the file Save As writes to. Replaceable so tests can save without a picker.</summary>
    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickSaveFile { get; set; }

    /// <summary>Optional suggested folder for the Save As picker.</summary>
    internal Func<Task<IStorageFolder?>> GetSuggestedFolder { get; set; }

    /// <summary>Builds Properties window entries for the currently selected operator, or empty when none is selected.</summary>
    public IReadOnlyList<PropertyGridEntry> GetProperties(Func<string, string> localize, CultureInfo culture) =>
        View.SelectedOperator is { } selected
            ? ExecutionPlanOperatorProperties.Build(selected, localize, culture)
            : [];

    /// <summary>Registers Save / Save As on the document command scope.</summary>
    public void RegisterCommands(CommandScope document, Action refresh)
    {
        document.Register("SaveDocument", async () => await SaveAsync(saveAs: false));
        document.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
        View.SelectedOperatorChanged += (_, _) => refresh();
    }

    /// <summary>Writes the plan XML to its file, prompting for a path on first save or with <paramref name="saveAs"/>.</summary>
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
                var suggestedName = _file?.Name ?? EnsureSqlPlanExtension(_tab.Title ?? "ExecutionPlan");
                file = await PickSqlPlanFileAsync(_language, PickSaveFile, suggestedName, await GetSuggestedFolder());
                if (file == null)
                    return false;
            }

            if (!await WritePlanXmlAsync(_owner, _language, file, Plan))
                return false;

            _file = file;
            _filePath = file.TryGetLocalPath();
            _tab.Title = file.Name;
            var canonical = !string.IsNullOrWhiteSpace(_filePath)
                ? CanonicalFilePath.Resolve(_filePath)
                : file.Path.AbsoluteUri;
            _tab.SetValue(MainWindow.CanonicalPathProperty, canonical);
            _tab.SetValue(MainWindow.DocumentTooltipProperty, _filePath);
            _onSavedPath?.Invoke(_filePath);
            if (_owner is MainWindow shell)
            {
                shell.Status.ShowItemsSaved();
                shell.Commands.Refresh();
            }
            return true;
        }
        finally
        {
            _saving = false;
        }
    }

    /// <summary>Prompts for a <c>.sqlplan</c> path and writes <paramref name="plan"/> to disk (P2-001 §7.5).
    /// Returns the saved file, or null when canceled or failed.</summary>
    internal static async Task<IStorageFile?> SavePlanAsAsync(Window owner, Localizer language, ExecutionPlan plan,
        Func<FilePickerSaveOptions, Task<IStorageFile?>> pickSaveFile, string suggestedStem,
        IStorageFolder? suggestedStartLocation = null, Action<string?>? onSavedPath = null)
    {
        var file = await PickSqlPlanFileAsync(language, pickSaveFile, EnsureSqlPlanExtension(suggestedStem),
            suggestedStartLocation);
        if (file == null)
            return null;

        if (!await WritePlanXmlAsync(owner, language, file, plan))
            return null;

        onSavedPath?.Invoke(file.TryGetLocalPath());
        if (owner is MainWindow shell)
            shell.Status.ShowItemsSaved();
        return file;
    }

    internal static string EnsureSqlPlanExtension(string name)
    {
        var stem = string.IsNullOrWhiteSpace(name) ? "ExecutionPlan" : Path.GetFileNameWithoutExtension(name);
        if (string.IsNullOrWhiteSpace(stem))
            stem = "ExecutionPlan";
        return stem + ".sqlplan";
    }

    private static Task<IStorageFile?> PickSqlPlanFileAsync(Localizer language,
        Func<FilePickerSaveOptions, Task<IStorageFile?>> pickSaveFile, string suggestedFileName,
        IStorageFolder? suggestedStartLocation) =>
        pickSaveFile(new FilePickerSaveOptions
        {
            Title = language["ExecutionPlanSaveAsTitle"],
            SuggestedFileName = suggestedFileName,
            SuggestedStartLocation = suggestedStartLocation,
            DefaultExtension = "sqlplan",
            FileTypeChoices =
            [
                new FilePickerFileType(language["ExecutionPlanFiles"]) { Patterns = ["*.sqlplan"] },
                new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
            ]
        });

    private static async Task<bool> WritePlanXmlAsync(Window owner, Localizer language, IStorageFile file,
        ExecutionPlan plan)
    {
        try
        {
            var xml = plan.ToXml().ReplaceLineEndings("\n");
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek)
                stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
            await writer.WriteAsync(xml);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["ExecutionPlanSaveAsTitle"], language["ExecutionPlanSaveFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
    }
}
