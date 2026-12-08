using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>File ▸ New ▸ Project, File ▸ Open ▸ Project/Solution, File ▸ Close Solution and
/// View ▸ Solution Explorer (P2-005 §6, §7.1, §7.6).</summary>
internal sealed class SolutionCommands : ISolutionExplorerHost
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
        factory.SolutionHost = this;
    }

    /// <summary>Confirms deleting a file (P2-005 §7.4); replaceable in tests.</summary>
    internal Func<string, Task<bool>>? ConfirmDelete { get; set; }

    public SolutionWorkspace Workspace => _factory.Solutions;

    public void Register(CommandScope global)
    {
        global.Register("NewProject", async () => await NewProjectAsync());
        global.Register("OpenProject", async () => await OpenAsync());
        global.Register("CloseSolution", async () => await CloseAsync(), () => Workspace.Current != null);
        global.Register("SolutionExplorer", () => _factory.ShowSolutionExplorer(_layout()));
        global.Register("AddNewItem", async () => await AddNewItemAsync(TargetProject!), () => TargetProject != null);
        global.Register("AddExistingItem", async () => await AddExistingItemAsync(TargetProject!), () => TargetProject != null);
    }

    /// <summary>The project selected in Solution Explorer, or the solution's first project.</summary>
    private SqlProject? TargetProject =>
        _factory.SolutionExplorerView?.SelectedNode?.Project ?? Workspace.Current?.Projects.FirstOrDefault();

    public async Task OpenItemAsync(SqlProject project, string path)
    {
        if (!File.Exists(path))
        {
            await ShowErrorAsync("SolutionExplorerOpen", Localizer.CoreText("SolutionItemMissing", path));
            return;
        }
        if (_owner.OpenProjectFile is { } open)
            await open(path, SqlSolutionItems.ProfileFor(project, path));
    }

    public async Task AddNewItemAsync(SqlProject project)
    {
        if (_owner.OwnedWindows.OfType<AddNewItemDialog>().Any())
            return;
        var dialog = new AddNewItemDialog(_language, project, SqlSolutionItems.NextQueryName(project));
        if (await dialog.ShowDialog<AddNewItemChoice?>(_owner) is not { } choice)
            return;
        if (await RunAsync("AddNewItemTitle", () => SqlSolutionItems.AddNewQuery(project, choice.Connection, choice.FileName)) is { } path)
            await OpenItemAsync(project, path);
    }

    public async Task AddExistingItemAsync(SqlProject project)
    {
        var files = await _owner.PickOpenFiles(new FilePickerOpenOptions
        {
            Title = _language["SolutionExplorerExistingItem"],
            AllowMultiple = true,
            SuggestedStartLocation = await _owner.StorageProvider.TryGetFolderFromPathAsync(project.DirectoryPath),
            FileTypeFilter =
            [
                new FilePickerFileType(_language["SqlFiles"]) { Patterns = ["*.sql"] },
                new FilePickerFileType(_language["AllFiles"]) { Patterns = ["*"] }
            ]
        });
        foreach (var file in files)
        {
            if (file.TryGetLocalPath() is { } path)
                await RunAsync("SolutionExplorerExistingItem", () => SqlSolutionItems.AddExistingItem(project, path));
        }
    }

    public async Task AddNewProjectAsync() => await NewProjectAsync();

    public async Task AddExistingProjectAsync()
    {
        if (Workspace.Current is not { } solution)
            return;
        var files = await _owner.PickOpenFiles(new FilePickerOpenOptions
        {
            Title = _language["SolutionExplorerExistingProject"],
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(_language["SolutionFileFilter"]) { Patterns = ["*" + SqlSolutionFiles.ProjectExtension] }
            ]
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
            return;
        await RunAsync("SolutionExplorerExistingProject", () =>
        {
            var full = Path.GetFullPath(path);
            if (solution.Projects.Any(project => CanonicalFilePath.Equals(project.FilePath, full)))
                return full;
            solution.Projects.Add(SqlSolutionFiles.LoadProject(full));
            SaveStructure(solution);
            return full;
        });
    }

    public async Task RemoveProjectAsync(SqlProject project)
    {
        if (Workspace.Current is not { } solution)
            return;
        await RunAsync("SolutionExplorerRemove", () =>
        {
            solution.Projects.Remove(project);
            SaveStructure(solution);
            return project.FilePath;
        });
    }

    public async Task NewConnectionAsync(SqlProject project)
    {
        if (_owner.DefineConnection is not { } define || await define() is not { } profile)
            return;
        await RunAsync("SolutionExplorerNewConnection", () => SqlSolutionItems.AddConnection(project, profile, DateTimeOffset.Now));
    }

    public async Task NewQueryAsync(SqlProject project, string connection)
    {
        if (await RunAsync("SolutionExplorerNewQuery", () => SqlSolutionItems.AddNewQuery(project, connection)) is { } path)
            await OpenItemAsync(project, path);
    }

    public async Task RemoveConnectionAsync(SqlProject project, string connection) =>
        await RunAsync("SolutionExplorerRemove", () =>
        {
            SqlSolutionItems.RemoveConnection(project, connection);
            return connection;
        });

    public async Task RenameItemAsync(SqlProject project, string path)
    {
        if (await RefuseOpenItemAsync(path))
            return;
        var dialog = new ChooseNameDialog(_language, Path.GetFileName(path), "SolutionExplorerRenameTitle",
            "SolutionExplorerRenamePrompt", 255);
        if (await dialog.ShowDialog<string?>(_owner) is not { } name)
            return;
        await RunAsync("SolutionExplorerRename", () => SqlSolutionItems.Rename(project, path, name));
    }

    public async Task RemoveItemAsync(SqlProject project, string path, bool deleteFile)
    {
        if (deleteFile)
        {
            if (await RefuseOpenItemAsync(path))
                return;
            var confirm = ConfirmDelete ?? ConfirmDeleteAsync;
            if (!await confirm(Path.GetFileName(path)))
                return;
        }
        await RunAsync(deleteFile ? "SolutionExplorerDelete" : "SolutionExplorerRemove", () =>
        {
            if (deleteFile)
                SqlSolutionItems.Delete(project, path);
            else
                SqlSolutionItems.Remove(project, path);
            return path;
        });
    }

    public async Task TransferAsync(SqlProject source, string path, SqlProject target, bool copy)
    {
        if (!copy && await RefuseOpenItemAsync(path))
            return;
        await RunAsync(copy ? "SolutionExplorerCopy" : "SolutionExplorerCut",
            () => SqlSolutionItems.Transfer(source, path, target, copy));
    }

    /// <summary>Runs a project change, refreshes Solution Explorer and reports file errors.</summary>
    private async Task<string?> RunAsync(string titleKey, Func<string> action)
    {
        try
        {
            var result = action();
            Workspace.NotifyChanged();
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException)
        {
            Workspace.NotifyChanged();
            await ShowErrorAsync(titleKey, error.Message);
            return null;
        }
    }

    private void SaveStructure(SqlSolution solution)
    {
        if (solution.FilePath != null)
            SqlSolutionFiles.SaveSolution(solution);
        else
            solution.IsDirty = true;
    }

    /// <summary>An open file is renamed, moved or deleted only after its editor is closed.</summary>
    private async Task<bool> RefuseOpenItemAsync(string path)
    {
        var open = _factory.GetOpenDocuments(_layout()).Any(document =>
            CanonicalFilePath.Equals(document.GetValue(MainWindow.CanonicalPathProperty), CanonicalFilePath.Resolve(path)));
        if (!open)
            return false;
        await ShowErrorAsync("SolutionExplorer", _language.Format("SolutionItemOpen", Path.GetFileName(path)));
        return true;
    }

    private async Task<bool> ConfirmDeleteAsync(string name)
    {
        var message = new TextBlock { Text = _language.Format("SolutionExplorerDeleteConfirm", name), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var dialog = LoginDialog.CreatePicker(_language, "SolutionExplorerDelete", message, "DialogOk", "ConnectionCancel",
            "ConfirmDelete", out var accept);
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(_owner);
    }

    /// <summary>The remembered projects folder, or <c>~/Documents/TSDM/Projects</c> (P2-005 §7.8).</summary>
    private string ProjectsLocation => SqlSolutionFiles.ResolveProjectsLocation(_settings?.Get(SettingsStore.ProjectsLocation));

    /// <summary>Remembers the folder of a created, opened or saved solution or project (P2-005 §7.8).</summary>
    private void RememberProjectsFolder(string filePath) =>
        _settings?.Set(SettingsStore.ProjectsLocation, SqlSolutionFiles.ProjectsFolderFor(filePath));

    /// <summary>The chooser start folder; the default folder is created so the chooser can open in it.</summary>
    private async Task<IStorageFolder?> ProjectsStartFolderAsync()
    {
        var location = ProjectsLocation;
        try
        {
            Directory.CreateDirectory(location);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return await _owner.StorageProvider.TryGetFolderFromPathAsync(location);
    }

    private Task ShowErrorAsync(string titleKey, string message) =>
        new ErrorDialog(_language[titleKey], message, []).ShowDialog(_owner);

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
        var location = ProjectsLocation;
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

        RememberProjectsFolder(solution.FilePath ?? solution.Projects[^1].FilePath);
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
                SuggestedStartLocation = await ProjectsStartFolderAsync(),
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
        RememberProjectsFolder(path);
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
            var file = await pick(new FilePickerSaveOptions
            {
                Title = _language["SaveSolutionTitle"],
                SuggestedFileName = solution.Name + SqlSolutionFiles.SolutionExtension,
                DefaultExtension = SqlSolutionFiles.SolutionExtension.TrimStart('.'),
                SuggestedStartLocation = await ProjectsStartFolderAsync(),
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
            RememberProjectsFolder(path);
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
