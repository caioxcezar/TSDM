using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>File ▸ New ▸ Project, File ▸ Open ▸ Project/Solution, File ▸ Close Solution and
/// View ▸ Solution Explorer (P2-005 §6, §7.1, §7.6).</summary>
internal sealed class SolutionCommands
{
    private readonly MainWindow _owner;
    private readonly ShellDockFactory _factory;
    private readonly Func<IRootDock> _layout;
    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private readonly Func<Predicate<Document>, IReadOnlyList<CloseDocumentEntry>> _closeEntries;

    public SolutionCommands(
        MainWindow owner,
        ShellDockFactory factory,
        Func<IRootDock> layout,
        Localizer language,
        SettingsStore? settings,
        Func<Predicate<Document>, IReadOnlyList<CloseDocumentEntry>> closeEntries)
    {
        _owner = owner;
        _factory = factory;
        _layout = layout;
        _language = language;
        _settings = settings;
        _closeEntries = closeEntries;
    }

    public SolutionWorkspace Workspace => _factory.Solutions;

    public void Register(CommandScope global)
    {
        global.Register("NewProject", async () => await NewProjectAsync());
        global.Register("OpenProject", async () => await OpenAsync());
        global.Register("CloseSolution", async () => await CloseAsync(), () => Workspace.Current != null);
        global.Register("SolutionExplorer", () => _factory.ShowSolutionExplorer(_layout()));
    }

    /// <summary>The unsaved-solution entry for the exit prompt, or null.</summary>
    public CloseDocumentEntry? UnsavedSolutionEntry() =>
        Workspace.Current is { IsDirty: true } solution
            ? new CloseDocumentEntry(_language.Format("ModifiedSolutionName", solution.Name), true, false, false,
                SaveAsync: () => SaveSolutionAsync(solution))
            : null;

    internal async Task<SqlSolution?> NewProjectAsync()
    {
        if (_owner.OwnedWindows.OfType<NewProjectDialog>().Any())
            return null;
        var location = _settings?.Get(SettingsStore.ProjectsLocation) is { Length: > 0 } saved
            ? saved
            : SqlSolutionFiles.DefaultProjectsLocation();
        var open = Workspace.Current;
        var dialog = new NewProjectDialog(_language, location, open);
        if (await dialog.ShowDialog<NewProjectRequest?>(_owner) is not { } request)
            return null;

        SqlSolution solution;
        try
        {
            solution = SqlSolutionFiles.CreateProject(request, open);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await new ErrorDialog(_language["NewProjectTitle"], _language.Format("SolutionCreateError", error.Message), [])
                .ShowDialog(_owner);
            return null;
        }

        if (open == null)
            Workspace.Open(solution);
        else
            Workspace.NotifyChanged();
        _factory.ShowSolutionExplorer(_layout(), focus: false);
        return solution;
    }

    internal async Task<SqlSolution?> OpenAsync(string? path = null)
    {
        if (path == null)
        {
            var files = await _owner.PickOpenFiles(new FilePickerOpenOptions
            {
                Title = _language["OpenSolutionTitle"],
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType(_language["SolutionFileFilter"])
                    {
                        Patterns = ["*" + SqlSolutionFiles.SolutionExtension, "*" + SqlSolutionFiles.ProjectExtension]
                    },
                    new FilePickerFileType(_language["AllFiles"]) { Patterns = ["*"] }
                ]
            });
            path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (path == null)
                return null;
        }

        SqlSolution solution;
        try
        {
            solution = SqlSolutionFiles.Open(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await new ErrorDialog(_language["OpenSolutionTitle"], _language.Format("SolutionOpenError", error.Message), [])
                .ShowDialog(_owner);
            return null;
        }

        // One solution at a time (P2-005 §7.1).
        if (!await CloseAsync())
            return null;
        Workspace.Open(solution);
        _factory.ShowSolutionExplorer(_layout(), focus: false);
        return solution;
    }

    /// <summary>Closes the open solution after prompting to save its modified items (P2-005 §7.6).
    /// Returns false when the user cancels.</summary>
    internal async Task<bool> CloseAsync()
    {
        if (Workspace.Current is not { } solution)
            return true;

        bool InSolution(Document document) =>
            document.GetValue(MainWindow.CanonicalPathProperty) is { Length: > 0 } path && solution.ContainsItem(path);

        var entries = _closeEntries(InSolution).ToList();
        if (UnsavedSolutionEntry() is { } unsaved)
            entries.Add(unsaved);
        if (ShellCloseCoordinator.NeedsConfirmation(entries))
        {
            var confirmed = await ShellCloseCoordinator.ConfirmCloseAsync(entries, async items =>
            {
                var choice = await new SaveChangesDialog(_language, items).ShowDialog<SaveChangesChoice>(_owner);
                return choice switch
                {
                    SaveChangesChoice.Save => SaveChangesDecision.Save,
                    SaveChangesChoice.Discard => SaveChangesDecision.Discard,
                    _ => SaveChangesDecision.Cancel
                };
            });
            if (!confirmed)
                return false;
        }

        foreach (var document in _factory.GetOpenDocuments(_layout()).Where(InSolution).ToArray())
            _factory.CloseWithoutPrompt(document);
        Workspace.Close();
        return true;
    }

    private async Task<bool> SaveSolutionAsync(SqlSolution solution)
    {
        var path = solution.FilePath;
        if (path == null)
        {
            if (_owner.PickSaveFile is not { } pick)
                return false;
            var directory = solution.Projects.FirstOrDefault()?.DirectoryPath;
            var file = await pick(new FilePickerSaveOptions
            {
                Title = _language["SaveSolutionTitle"],
                SuggestedFileName = solution.Name + SqlSolutionFiles.SolutionExtension,
                DefaultExtension = SqlSolutionFiles.SolutionExtension.TrimStart('.'),
                SuggestedStartLocation = directory == null ? null : await _owner.StorageProvider.TryGetFolderFromPathAsync(directory),
                FileTypeChoices =
                [
                    new FilePickerFileType(_language["SolutionFileFilter"]) { Patterns = ["*" + SqlSolutionFiles.SolutionExtension] }
                ]
            });
            path = file?.TryGetLocalPath();
            if (path == null)
                return false;
        }

        try
        {
            SqlSolutionFiles.SaveSolution(solution, path);
            Workspace.NotifyChanged();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(_language["SaveSolutionTitle"], _language.Format("SolutionSaveError", error.Message), [])
                .ShowDialog(_owner);
            return false;
        }
    }
}
