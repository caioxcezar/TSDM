using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Tools ▸ Code Snippets Manager... (Ctrl+K, Ctrl+B; P2-007 §4, §5): the snippet folders as a tree, the
/// selected snippet's details, Add... / Remove for user folders and Import... into My Code Snippets.</summary>
internal sealed class CodeSnippetsManagerDialog : Window
{
    private readonly Localizer _language;
    private readonly string _userRoot;

    internal CodeSnippetsManagerDialog(Localizer language, string userRoot)
    {
        _language = language;
        _userRoot = userRoot;
        Name = "CodeSnippetsManagerDialog";
        Title = language["SnippetsManagerTitle"];
        Width = 720;
        Height = 480;
        MinWidth = 560;
        MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        LanguageChoice = new ComboBox { Name = "SnippetsManagerLanguage", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch };
        LanguageChoice.Items.Add(CodeSnippetFile.Language);
        LanguageChoice.SelectedIndex = 0;
        Location = new TextBox { Name = "SnippetsManagerLocation", IsReadOnly = true };

        Tree = new TreeView { Name = "SnippetsManagerTree", MinWidth = 260 };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SnippetsManagerTreeName"));
        Tree.SelectionChanged += (_, _) => ShowSelection();

        Details = new TextBlock { Name = "SnippetsManagerDetails", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0) };

        AddButton = Button("SnippetsManagerAdd", () => _ = AddFolderAsync());
        RemoveButton = Button("SnippetsManagerRemove", RemoveFolder);
        ImportButton = Button("SnippetsManagerImport", () => _ = ImportAsync());
        var ok = Button("DialogOk", () => Close(true));
        ok.Name = "Ok";
        ok.IsDefault = true;
        ok.MinWidth = 80;
        var cancel = Button("ConnectionCancel", () => Close(false));
        cancel.Name = "Cancel";
        cancel.IsCancel = true;
        cancel.MinWidth = 80;

        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("90,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 6 };
        fields.Children.Add(LoginDialog.Label(language, "SnippetsManagerLanguageLabel"));
        Grid.SetColumn(LanguageChoice, 1);
        fields.Children.Add(LanguageChoice);
        var locationLabel = LoginDialog.Label(language, "SnippetsManagerLocationLabel");
        Grid.SetRow(locationLabel, 1);
        fields.Children.Add(locationLabel);
        Grid.SetRow(Location, 1);
        Grid.SetColumn(Location, 1);
        fields.Children.Add(Location);
        LanguageChoice.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SnippetsManagerLanguageLabel"));
        Location.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SnippetsManagerLocationLabel"));

        var middle = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 10) };
        middle.Children.Add(new Border { BorderThickness = new Thickness(1), [!Border.BorderBrushProperty] = new DynamicResourceExtension("BorderBrush"), Child = Tree });
        Grid.SetColumn(Details, 1);
        middle.Children.Add(Details);

        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        buttons.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { AddButton, RemoveButton, ImportButton } });
        var close = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, cancel } };
        Grid.SetColumn(close, 2);
        buttons.Children.Add(close);

        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(fields, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(fields);
        root.Children.Add(buttons);
        root.Children.Add(middle);
        Content = root;
        Reload();
    }

    internal ComboBox LanguageChoice { get; }
    internal TextBox Location { get; }
    internal TreeView Tree { get; }
    internal TextBlock Details { get; }
    internal Button AddButton { get; }
    internal Button RemoveButton { get; }
    internal Button ImportButton { get; }
    internal CodeSnippetLibrary Library { get; private set; } = null!;

    /// <summary>Picks the folder Add... registers; replaceable in tests.</summary>
    internal Func<Task<string?>>? PickFolder { get; set; }

    /// <summary>Picks the files Import... copies; replaceable in tests.</summary>
    internal Func<Task<IReadOnlyList<string>>>? PickFiles { get; set; }

    /// <summary>Shows Import's rejection message; replaceable in tests.</summary>
    internal Func<string, Task>? ShowMessage { get; set; }

    internal CodeSnippetFolder? SelectedFolder => (Tree.SelectedItem as TreeViewItem)?.Tag switch
    {
        CodeSnippetFolder folder => folder,
        CodeSnippet snippet => Library.Folders.FirstOrDefault(folder => folder.Snippets.Contains(snippet)),
        _ => null
    };

    internal CodeSnippet? SelectedSnippet => (Tree.SelectedItem as TreeViewItem)?.Tag as CodeSnippet;

    /// <summary>Selects the tree item of <paramref name="folderName"/> (and <paramref name="snippetTitle"/> in it).</summary>
    internal bool Select(string folderName, string? snippetTitle = null)
    {
        var folder = Tree.Items.OfType<TreeViewItem>().FirstOrDefault(item => ((CodeSnippetFolder)item.Tag!).Name == folderName);
        if (folder is null)
            return false;
        if (snippetTitle is null)
        {
            Tree.SelectedItem = folder;
            return true;
        }
        folder.IsExpanded = true;
        var snippet = folder.Items.OfType<TreeViewItem>().FirstOrDefault(item => ((CodeSnippet)item.Tag!).Title == snippetTitle);
        Tree.SelectedItem = snippet;
        return snippet is not null;
    }

    /// <summary>Import...: copies valid files into the selected user folder, or My Code Snippets; reports the rest.</summary>
    internal async Task ImportFilesAsync(IReadOnlyList<string> files)
    {
        var target = SelectedFolder is { IsShipped: false, Path: { } path } ? path
            : Path.Combine(_userRoot, CodeSnippetLibrary.MyCodeSnippets);
        var results = CodeSnippetLibrary.Import(files, target);
        var expanded = SelectedFolder?.Name;
        Reload();
        if (expanded is not null)
            Select(expanded);
        var rejected = results.Where(result => !result.IsImported).ToList();
        if (rejected.Count == 0)
            return;
        var lines = rejected.Select(result => _language.Format("SnippetsManagerRejectedFile", result.File.FileName, Reason(result.File)));
        var message = _language["SnippetsManagerImportRejected"] + Environment.NewLine + string.Join(Environment.NewLine, lines);
        if (ShowMessage is { } show)
            await show(message);
        else
            await new ErrorDialog(_language["SnippetsManagerTitle"], message, []).ShowDialog(this);
    }

    /// <summary>The reason a file is not a snippet, as the import message words it.</summary>
    internal string Reason(CodeSnippetFileResult file)
    {
        var reason = _language["SnippetError" + file.Error];
        return string.IsNullOrWhiteSpace(file.Detail) ? reason : reason + " " + file.Detail;
    }

    internal void AddFolder(string folder)
    {
        CodeSnippetLibrary.Register(_userRoot, folder);
        Reload();
        Select(Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))));
    }

    internal void RemoveFolder()
    {
        if (SelectedFolder is not { IsRemovable: true, Path: { } path })
            return;
        CodeSnippetLibrary.Unregister(_userRoot, path);
        Reload();
    }

    private async Task AddFolderAsync()
    {
        string? folder;
        if (PickFolder is { } pick)
        {
            folder = await pick();
        }
        else
        {
            var chosen = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = _language["SnippetsManagerAddTitle"],
                AllowMultiple = false
            });
            folder = chosen.Count == 0 ? null : chosen[0].TryGetLocalPath();
        }
        if (!string.IsNullOrEmpty(folder))
            AddFolder(folder);
    }

    private async Task ImportAsync()
    {
        IReadOnlyList<string> files;
        if (PickFiles is { } pick)
        {
            files = await pick();
        }
        else
        {
            var chosen = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = _language["SnippetsManagerImportTitle"],
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType(_language["SnippetsManagerFileType"]) { Patterns = ["*" + CodeSnippetFile.Extension] }
                ]
            });
            files = chosen.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
        }
        if (files.Count > 0)
            await ImportFilesAsync(files);
    }

    private void Reload()
    {
        Library = CodeSnippetLibrary.Load(_userRoot);
        Tree.Items.Clear();
        foreach (var folder in Library.Folders)
        {
            var item = new TreeViewItem { Header = folder.Name, Tag = folder };
            AutomationProperties.SetName(item, folder.Name);
            foreach (var snippet in folder.Snippets)
            {
                var child = new TreeViewItem { Header = snippet.Title, Tag = snippet };
                AutomationProperties.SetName(child, snippet.Title);
                item.Items.Add(child);
            }
            Tree.Items.Add(item);
        }
        ShowSelection();
    }

    private void ShowSelection()
    {
        var folder = SelectedFolder;
        Location.Text = folder is null ? string.Empty : folder.Path ?? _language["SnippetsManagerBuiltIn"];
        RemoveButton.IsEnabled = folder is { IsRemovable: true };
        if (SelectedSnippet is not { } snippet)
        {
            Details.Text = string.Empty;
            return;
        }
        var types = string.Join(", ", new[] { (CodeSnippetTypes.Expansion, "Expansion"), (CodeSnippetTypes.SurroundsWith, "SurroundsWith") }
            .Where(type => snippet.Types.HasFlag(type.Item1)).Select(type => type.Item2));
        Details.Text = string.Join(Environment.NewLine,
            _language.Format("SnippetsManagerDescription", snippet.Description),
            _language.Format("SnippetsManagerShortcut", snippet.Shortcut),
            _language.Format("SnippetsManagerTypes", types),
            _language.Format("SnippetsManagerAuthor", snippet.Author));
    }

    private Button Button(string key, Action click)
    {
        var button = new Button { Name = key };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => click();
        return button;
    }
}
