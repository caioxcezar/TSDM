using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-005 Solution Explorer, New Project dialog and Close Solution (issue #101).</summary>
public sealed class SolutionExplorerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-solution-ui-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [AvaloniaFact]
    public async Task P2005_01_FileNewProject_CreatesSolutionWithConnectionsQueriesAndMiscellaneous()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Flush(window);
            window.KeyPress(Key.N, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.N, "N");
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            Assert.Equal("New Project", dialog.Title);
            Assert.Equal(["SQL Scripts"], dialog.TemplateList.Items.OfType<ListBoxItem>().Select(item => item.Content));
            Assert.StartsWith("SQL Scripts", dialog.NameBox.Text, StringComparison.Ordinal);
            Assert.Equal(dialog.NameBox.Text, dialog.SolutionNameBox.Text);
            Assert.True(dialog.CreateDirectoryBox.IsChecked);

            dialog.LocationBox.Text = _root;
            dialog.NameBox.Text = "BillingScripts";
            Flush(window);
            Assert.Equal("BillingScripts", dialog.SolutionNameBox.Text);
            dialog.SolutionNameBox.Text = "Billing";
            Click(dialog.OkButton);
            await WaitUntilAsync(window, () => window.Solutions!.Workspace.Current != null);

            var solutionFile = Path.Combine(_root, "Billing", "Billing.tsdmsln");
            var projectFile = Path.Combine(_root, "Billing", "BillingScripts", "BillingScripts.tsdmproj");
            Assert.True(File.Exists(solutionFile));
            Assert.True(File.Exists(projectFile));

            var view = Assert.IsType<SolutionExplorerView>(GetFactory(window).SolutionExplorerView);
            Assert.True(view.IsAttachedToVisualTree());
            var root = Assert.IsType<TreeViewItem>(view.SolutionItem);
            Assert.Equal("Solution 'Billing' (1 project)", AutomationProperties.GetName(root));
            var project = Assert.Single(root.Items.OfType<TreeViewItem>());
            Assert.Equal("BillingScripts", AutomationProperties.GetName(project));
            Assert.Equal(["Connections", "Queries", "Miscellaneous"],
                project.Items.OfType<TreeViewItem>().Select(AutomationProperties.GetName));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_NewProjectDialog_ShowsValidationErrorAndDisablesOk()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewProject"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            dialog.LocationBox.Text = _root;
            dialog.NameBox.Text = "";
            Flush(window);

            Assert.False(dialog.OkButton.IsEnabled);
            Assert.True(dialog.ErrorText.IsVisible);
            Assert.Equal("Enter a project name.", dialog.ErrorText.Text);

            dialog.NameBox.Text = "Scripts";
            Flush(window);
            Assert.True(dialog.OkButton.IsEnabled);
            Assert.False(dialog.ErrorText.IsVisible);

            dialog.PickFolder = () => Task.FromResult<string?>(Path.Combine(_root, "picked"));
            Click(dialog.BrowseButton);
            await WaitUntilAsync(window, () => dialog.LocationBox.Text == Path.Combine(_root, "picked"));

            Click(dialog.CancelButton);
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<NewProjectDialog>().Any());
            Assert.Null(window.Solutions!.Workspace.Current);
            Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_CtrlAltL_ShowsSolutionExplorerAndOpenSolutionReloadsProjects()
    {
        var created = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        SqlSolutionFiles.CreateProject(new NewProjectRequest("Reports", _root, "", false), created);

        var window = new MainWindow();
        window.Show();
        try
        {
            Flush(window);
            window.KeyPress(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.L, "l");
            Flush(window);
            var view = Assert.IsType<SolutionExplorerView>(GetFactory(window).SolutionExplorerView);
            Assert.True(view.IsAttachedToVisualTree());
            Assert.Null(view.SolutionItem);

            var file = await window.StorageProvider.TryGetFileFromPathAsync(created.FilePath!);
            window.PickOpenFiles = _ => Task.FromResult<IReadOnlyList<IStorageFile>>([file!]);
            window.KeyPress(Key.O, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.O, "O");
            await WaitUntilAsync(window, () => view.SolutionItem != null);

            var root = view.SolutionItem!;
            Assert.Equal("Solution 'Billing' (2 projects)", AutomationProperties.GetName(root));
            Assert.Equal(["BillingScripts", "Reports"],
                root.Items.OfType<TreeViewItem>().Select(AutomationProperties.GetName));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH001_Exit_RemembersOpenSolutionAndSqlFilesForTheNextStartup()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        var query = Path.Combine(solution.Projects[0].DirectoryPath, "monthly_close.sql");
        await File.WriteAllTextAsync(query, "SELECT 1;");
        var notes = Path.Combine(_root, "notes.txt");
        await File.WriteAllTextAsync(notes, "notes");
        var config = Directory.CreateDirectory(Path.Combine(_root, "config")).FullName;
        var settings = new SettingsStore(new AppPaths(config, config, config, config), _ => { });

        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            await OpenFileAsync(window, query);
            await OpenFileAsync(window, notes);
        }
        finally { window.Close(); }

        Assert.Equal(solution.FilePath, settings.Get(SettingsStore.LastSessionSolution));
        Assert.Equal([CanonicalFilePath.Resolve(query)], settings.Get(SettingsStore.LastSessionFiles));
    }

    [AvaloniaFact]
    public async Task P2005_06_CloseSolution_PromptsForModifiedItemsAndClosesThem()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        var project = solution.Projects[0];
        var queryPath = Path.Combine(project.DirectoryPath, "monthly_close.sql");
        await File.WriteAllTextAsync(queryPath, "SELECT 1;");
        project.Queries.Add(new ProjectQuery(queryPath, null));
        SqlSolutionFiles.SaveProject(project);
        var otherPath = Path.Combine(_root, "outside.sql");
        await File.WriteAllTextAsync(otherPath, "SELECT 2;");

        var window = new MainWindow();
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            await OpenFileAsync(window, queryPath);
            await OpenFileAsync(window, otherPath);
            foreach (var view in OpenDocuments(window).Select(document => Assert.IsType<QueryDocumentView>(document.Content)))
                view.Editor.Text += "\n-- edited";
            Flush(window);

            window.Commands["CloseSolution"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), box => box.Name == "ModifiedDocumentsList");
            var items = Assert.IsAssignableFrom<IEnumerable<string>>(list.ItemsSource).ToArray();
            Assert.Equal(["monthly_close.sql*"], items);

            // Cancel keeps the solution and its document open.
            ClickDialogButton(dialog, "Cancel");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            Assert.NotNull(window.Solutions.Workspace.Current);
            Assert.Equal(2, OpenDocuments(window).Count);

            window.Commands["CloseSolution"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "DontSave");
            await WaitUntilAsync(window, () => window.Solutions.Workspace.Current == null);

            var remaining = Assert.Single(OpenDocuments(window));
            Assert.Equal(CanonicalFilePath.Resolve(otherPath), remaining.GetValue(MainWindow.CanonicalPathProperty));
            Assert.Equal("SELECT 1;", await File.ReadAllTextAsync(queryPath));
            Assert.Null(GetFactory(window).SolutionExplorerView!.SolutionItem);
            Assert.False(window.Commands["CloseSolution"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_OpenProjectFile_PromptsToSaveSolutionOnClose()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));

        var window = new MainWindow();
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.Projects[0].FilePath);
            Assert.True(window.Solutions.Workspace.Current!.IsDirty);

            window.Commands["CloseSolution"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>(), box => box.Name == "ModifiedDocumentsList");
            Assert.Equal(["Solution 'BillingScripts'"], Assert.IsAssignableFrom<IEnumerable<string>>(list.ItemsSource));

            var target = Path.Combine(_root, "Saved.tsdmsln");
            await File.WriteAllTextAsync(target, "");
            var storage = await window.StorageProvider.TryGetFileFromPathAsync(target);
            window.PickSaveFile = _ => Task.FromResult(storage);
            ClickDialogButton(dialog, "Save");
            await WaitUntilAsync(window, () => window.Solutions.Workspace.Current == null);

            Assert.Single(SqlSolutionFiles.Open(target).Projects);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_08_NewOpenAndSaveSolution_RememberTheLastProjectsFolderAcrossRestarts()
    {
        var config = Directory.CreateDirectory(Path.Combine(_root, "config")).FullName;
        var paths = new AppPaths(config, config, config, config);
        var first = Directory.CreateDirectory(Path.Combine(_root, "first")).FullName;
        var second = Directory.CreateDirectory(Path.Combine(_root, "second")).FullName;
        var other = SqlSolutionFiles.CreateProject(new NewProjectRequest("Reports", second, "Reports", true));
        var standalone = SqlSolutionFiles.CreateProject(new NewProjectRequest("Loose", first, "Loose", true)).Projects[0];

        var window = new MainWindow(settings: new SettingsStore(paths, _ => { }));
        window.Show();
        try
        {
            // New Project starts in ~/Documents/TSDM/Projects while nothing is stored, then stores its Location.
            window.Commands["NewProject"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            Assert.Equal(SqlSolutionFiles.DefaultProjectsLocation(), dialog.LocationBox.Text);
            dialog.LocationBox.Text = first;
            dialog.NameBox.Text = "Billing";
            Flush(window);
            Click(dialog.OkButton);
            await WaitUntilAsync(window, () => window.Solutions!.Workspace.Current != null);

            // Open Project/Solution starts there and stores the opened solution's folder.
            string? openStart = null;
            var file = await window.StorageProvider.TryGetFileFromPathAsync(other.FilePath!);
            window.PickOpenFiles = options =>
            {
                openStart = options.SuggestedStartLocation?.TryGetLocalPath();
                return Task.FromResult<IReadOnlyList<IStorageFile>>([file!]);
            };
            await window.Solutions!.OpenAsync();
            Assert.Equal(first, Path.TrimEndingDirectorySeparator(openStart!));
            Assert.Equal("Reports", window.Solutions.Workspace.Current!.Name);
        }
        finally { window.Close(); }

        // After a restart the stored folder is still used; saving a solution stores its folder.
        var restarted = new SettingsStore(paths, _ => { });
        restarted.Reload();
        window = new MainWindow(settings: restarted);
        window.Show();
        try
        {
            window.Commands["NewProject"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            Assert.Equal(second, dialog.LocationBox.Text);
            dialog.Close();
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<NewProjectDialog>().Any());

            await window.Solutions!.OpenAsync(standalone.FilePath);
            var savedFolder = Directory.CreateDirectory(Path.Combine(_root, "saved", "Loose")).FullName;
            var target = Path.Combine(savedFolder, "Loose.tsdmsln");
            await File.WriteAllTextAsync(target, "");
            var storage = await window.StorageProvider.TryGetFileFromPathAsync(target);
            string? saveStart = null;
            window.PickSaveFile = options =>
            {
                saveStart = options.SuggestedStartLocation?.TryGetLocalPath();
                return Task.FromResult(storage);
            };
            window.Commands["CloseSolution"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "Save");
            await WaitUntilAsync(window, () => window.Solutions.Workspace.Current == null);

            // Opening the standalone project stored its folder holding the project's own folder.
            Assert.Equal(Path.Combine(first, "Loose"), Path.TrimEndingDirectorySeparator(saveStart!));
            var reread = new SettingsStore(paths, _ => { });
            reread.Reload();
            Assert.Equal(Path.Combine(_root, "saved"), reread.Get(SettingsStore.ProjectsLocation));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureSolutionExplorerScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P16_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        var project = solution.Projects[0];
        project.Connections.Add(new ProjectConnection("srv01:sa", new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch));
        project.Queries.Add(new ProjectQuery(Path.Combine(project.DirectoryPath, "monthly_close.sql"), "srv01:sa"));
        project.Queries.Add(new ProjectQuery(Path.Combine(project.DirectoryPath, "fix_rounding.sql"), "srv01:sa"));
        project.Miscellaneous.Add(Path.Combine(project.DirectoryPath, "notes.txt"));
        SqlSolutionFiles.SaveProject(project);

        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1280, Height = 800 };
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            window.Commands["NewProject"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            Flush(window);
            Directory.CreateDirectory(directory);
            Save(window, Path.Combine(directory, dark ? "P-16-dark.png" : "P-16-light.png"));
            dialog.Close();
            Flush(window);

            // The dialog for a new solution (no solution open) shows every field.
            await window.Solutions.CloseAsync();
            window.Commands["NewProject"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<NewProjectDialog>().Any());
            var fresh = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
            fresh.RequestedThemeVariant = window.ActualThemeVariant;
            fresh.LocationBox.Text = "/home/user/Documents/TSDM/Projects";
            Flush(window);
            fresh.UpdateLayout();
            Save(fresh, Path.Combine(directory, dark ? "P-16-dialog-dark.png" : "P-16-dialog-light.png"));
            fresh.Close();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private static void Save(TopLevel target, string path)
    {
        Dispatcher.UIThread.RunJobs();
        target.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(target.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(target);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static async Task OpenFileAsync(MainWindow window, string path)
    {
        var before = OpenDocuments(window).Count;
        var file = await window.StorageProvider.TryGetFileFromPathAsync(path);
        window.PickOpenFiles = _ => Task.FromResult<IReadOnlyList<IStorageFile>>([file!]);
        window.Commands["OpenFileDisconnected"].Execute(null);
        await WaitUntilAsync(window, () => OpenDocuments(window).Count == before + 1);
    }

    private static ShellDockFactory GetFactory(MainWindow window) =>
        (ShellDockFactory)window.GetVisualDescendants().OfType<DockControl>().Single().Factory!;

    private static IReadOnlyList<Dock.Model.Avalonia.Controls.Document> OpenDocuments(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().Single();
        return ((ShellDockFactory)host.Factory!).GetOpenDocuments((IRootDock)host.Layout!);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void ClickDialogButton(Window dialog, string name) =>
        Click(Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == name));

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 80 && !condition(); i++)
        {
            Flush(window);
            await Task.Delay(25);
        }
        Flush(window);
        Assert.True(condition());
    }
}
