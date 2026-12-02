using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Kind of a Solution Explorer tree node (P2-005 §4).</summary>
internal enum SolutionNodeKind
{
    Solution,
    Project,
    ConnectionsFolder,
    QueriesFolder,
    MiscellaneousFolder,
    Connection,
    Query,
    MiscellaneousFile
}

/// <summary>Identifies what a Solution Explorer tree item shows.</summary>
internal sealed record SolutionNode(SolutionNodeKind Kind, SqlProject? Project = null, string? Path = null, string? Name = null);

/// <summary>Solution Explorer tool window (P2-005 §4): toolbar and the solution ▸ project ▸
/// Connections / Queries / Miscellaneous tree.</summary>
internal sealed class SolutionExplorerView : DockPanel
{
    // Original 16×16 stroke icons.
    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["Home"] = "M2,8 L8,2.5 L14,8 M4,6.5 V13.5 H12 V6.5 M6.8,13.5 V10 H9.2 V13.5",
        ["Refresh"] = "M13,8 A5,5 0 1 1 11.5,4.5 M13,2.5 V5.5 H10",
        ["Solution"] = "M2,3 H7 V8 H2 Z M9,3 H14 V8 H9 Z M5.5,8 V11 H11.5 V8 M8.5,11 V13.5",
        ["Project"] = "M2,4.5 L8,2 L14,4.5 V11.5 L8,14 L2,11.5 Z M2,4.5 L8,7 L14,4.5 M8,7 V14",
        ["Folder"] = "M1.5,4 H6 L7.5,5.5 H14.5 V12.5 H1.5 Z",
        ["Connection"] = "M5,2 V5 M11,2 V5 M3.5,5 H12.5 V8 A4.5,4.5 0 0 1 3.5,8 Z M8,12.5 V14.5",
        ["File"] = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5"
    };

    private readonly Localizer _language;
    private readonly SolutionWorkspace _workspace;

    public SolutionExplorerView(Localizer language, SolutionWorkspace workspace)
    {
        _language = language;
        _workspace = workspace;

        Name = "SolutionExplorerView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SolutionExplorer"));

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(4, 2),
            Children =
            {
                CreateButton("Home", "SolutionExplorerHomeTooltip", CollapseToSolution),
                CreateButton("Refresh", "SolutionExplorerRefreshTooltip", Refresh)
            }
        };
        var toolbarBorder = new Border { Classes = { "toolbar" }, Child = toolbar };
        DockPanel.SetDock(toolbarBorder, Avalonia.Controls.Dock.Top);
        Children.Add(toolbarBorder);

        Tree = new TreeView { Name = "SolutionExplorerTree", SelectionMode = SelectionMode.Single };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SolutionExplorer"));
        Children.Add(Tree);

        _workspace.Changed += WorkspaceChanged;
        AttachedToVisualTree += (_, _) => _language.PropertyChanged += LanguageChanged;
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= LanguageChanged;
        Rebuild();
    }

    internal TreeView Tree { get; }

    /// <summary>Top-level tree item, or null when no solution is open.</summary>
    internal TreeViewItem? SolutionItem => Tree.Items.OfType<TreeViewItem>().FirstOrDefault();

    /// <summary>Re-reads the open solution's project files from disk and rebuilds the tree.</summary>
    internal void Refresh()
    {
        if (_workspace.Current is { } solution)
        {
            for (var i = 0; i < solution.Projects.Count; i++)
            {
                try
                {
                    if (File.Exists(solution.Projects[i].FilePath))
                        solution.Projects[i] = SqlSolutionFiles.LoadProject(solution.Projects[i].FilePath);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // Keep the in-memory project when its file cannot be read.
                }
            }
        }
        Rebuild();
    }

    private void CollapseToSolution()
    {
        if (SolutionItem is not { } root)
            return;
        foreach (var item in root.Items.OfType<TreeViewItem>())
            item.IsExpanded = false;
        root.IsExpanded = true;
        Tree.SelectedItem = root;
    }

    private void WorkspaceChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Rebuild();
        else
            Dispatcher.UIThread.Post(Rebuild);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        Tree.Items.Clear();
        if (_workspace.Current is not { } solution)
            return;

        var countKey = solution.Projects.Count == 1 ? "SolutionExplorerSolutionOneProject" : "SolutionExplorerSolutionProjects";
        var root = CreateItem("Solution", _language.Format(countKey, solution.Name, solution.Projects.Count),
            new SolutionNode(SolutionNodeKind.Solution));
        foreach (var project in solution.Projects)
        {
            var projectItem = CreateItem("Project", project.Name, new SolutionNode(SolutionNodeKind.Project, project, project.FilePath));

            var connections = CreateFolder("SolutionExplorerConnections", SolutionNodeKind.ConnectionsFolder, project);
            foreach (var connection in project.Connections)
                connections.Items.Add(CreateItem("Connection", connection.Name,
                    new SolutionNode(SolutionNodeKind.Connection, project, Name: connection.Name)));

            var queries = CreateFolder("SolutionExplorerQueries", SolutionNodeKind.QueriesFolder, project);
            foreach (var query in project.Queries)
                queries.Items.Add(CreateItem("File", Path.GetFileName(query.Path),
                    new SolutionNode(SolutionNodeKind.Query, project, query.Path)));

            var misc = CreateFolder("SolutionExplorerMiscellaneous", SolutionNodeKind.MiscellaneousFolder, project);
            foreach (var file in project.Miscellaneous)
                misc.Items.Add(CreateItem("File", Path.GetFileName(file),
                    new SolutionNode(SolutionNodeKind.MiscellaneousFile, project, file)));

            projectItem.Items.Add(connections);
            projectItem.Items.Add(queries);
            projectItem.Items.Add(misc);
            projectItem.IsExpanded = true;
            root.Items.Add(projectItem);
        }
        root.IsExpanded = true;
        Tree.Items.Add(root);
    }

    private TreeViewItem CreateFolder(string key, SolutionNodeKind kind, SqlProject project)
    {
        var folder = CreateItem("Folder", _language[key], new SolutionNode(kind, project));
        folder.IsExpanded = true;
        return folder;
    }

    private static TreeViewItem CreateItem(string icon, string text, SolutionNode node)
    {
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { CreateIcon(icon), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } }
        };
        var item = new TreeViewItem { Header = header, Tag = node };
        AutomationProperties.SetName(item, text);
        return item;
    }

    private Button CreateButton(string icon, string tooltipKey, Action action)
    {
        var button = new Button
        {
            Name = $"SolutionExplorerToolbar_{icon}",
            Content = CreateIcon(icon),
            Classes = { "standardToolButton" }
        };
        button.Click += (_, _) => action();
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        return button;
    }

    private static Control CreateIcon(string key)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(IconGeometry[key]),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }
}
