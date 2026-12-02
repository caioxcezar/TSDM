using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal New Project dialog (P2-005 §4): template list with <c>SQL Scripts</c>,
/// <c>Name:</c>, <c>Location:</c> + <c>Browse...</c>, <c>Solution name:</c> and
/// <c>Create directory for solution</c>. Closes with a <see cref="NewProjectRequest"/>.</summary>
internal sealed class NewProjectDialog : Window
{
    private readonly Localizer _language;
    private readonly SqlSolution? _openSolution;
    private string _previousName = string.Empty;

    public NewProjectDialog(Localizer language, string location, SqlSolution? openSolution = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        _language = language;
        _openSolution = openSolution;

        Name = "NewProjectDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "NewProjectTitle"));
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var template = new ListBoxItem { Name = "SqlScriptsTemplate", Tag = SqlSolutionFiles.SqlScriptsTemplate };
        template.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewProjectSqlScripts"));
        template.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewProjectSqlScripts"));
        TemplateList = new ListBox
        {
            Name = "NewProjectTemplateList",
            SelectionMode = SelectionMode.Single,
            Items = { template },
            SelectedIndex = 0,
            MinHeight = 64
        };
        TemplateList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewProjectTemplates"));

        var initialName = SqlSolutionFiles.NextProjectName(location, language["NewProjectDefaultName"]);
        NameBox = new TextBox { Name = "NewProjectName", Text = initialName };
        LocationBox = new TextBox { Name = "NewProjectLocation", Text = location };
        SolutionNameBox = new TextBox { Name = "NewProjectSolutionName", Text = initialName };
        CreateDirectoryBox = new CheckBox { Name = "NewProjectCreateDirectory", IsChecked = true };
        CreateDirectoryBox.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewProjectCreateDirectory"));

        BrowseButton = new Button { Name = "NewProjectBrowse" };
        BrowseButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewProjectBrowse"));
        BrowseButton.Click += async (_, _) => await BrowseAsync();

        _previousName = initialName;
        // The solution name follows the project name until the user types a different one.
        NameBox.TextChanged += (_, _) =>
        {
            if (string.Equals(SolutionNameBox.Text, _previousName, StringComparison.Ordinal))
                SolutionNameBox.Text = NameBox.Text;
            _previousName = NameBox.Text ?? string.Empty;
            Validate();
        };
        SolutionNameBox.TextChanged += (_, _) => Validate();
        LocationBox.TextChanged += (_, _) => Validate();
        CreateDirectoryBox.IsCheckedChanged += (_, _) => Validate();

        ErrorText = new TextBlock { Name = "NewProjectError", TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
        ErrorText.Classes.Add("optionsValidationError");

        OkButton = new Button
        {
            Name = "OK",
            MinWidth = 75,
            IsDefault = true,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Classes = { "accent" }
        };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        OkButton.Click += (_, _) => Submit();

        CancelButton = new Button
        {
            Name = "Cancel",
            MinWidth = 75,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        CancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        CancelButton.Click += (_, _) => Close(null);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        AddRow(grid, 0, "NewProjectNameLabel", NameBox);
        AddRow(grid, 1, "NewProjectLocationLabel", LocationBox);
        Grid.SetRow(BrowseButton, 1);
        Grid.SetColumn(BrowseButton, 2);
        grid.Children.Add(BrowseButton);
        var solutionLabel = AddRow(grid, 2, "NewProjectSolutionNameLabel", SolutionNameBox);
        Grid.SetRow(CreateDirectoryBox, 3);
        Grid.SetColumn(CreateDirectoryBox, 1);
        grid.Children.Add(CreateDirectoryBox);

        // With a solution open the project joins it (P2-005 §7.1), so the solution fields do not apply.
        if (openSolution != null)
        {
            solutionLabel.IsVisible = SolutionNameBox.IsVisible = CreateDirectoryBox.IsVisible = false;
            if (openSolution.FilePath is { } solutionFile)
            {
                LocationBox.Text = Path.GetDirectoryName(solutionFile);
                LocationBox.IsEnabled = BrowseButton.IsEnabled = false;
            }
        }

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                TemplateList,
                grid,
                ErrorText,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { OkButton, CancelButton }
                }
            }
        };

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(null);
            }
        }, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
        Validate();
    }

    public ListBox TemplateList { get; }

    public TextBox NameBox { get; }

    public TextBox LocationBox { get; }

    public TextBox SolutionNameBox { get; }

    public CheckBox CreateDirectoryBox { get; }

    public Button BrowseButton { get; }

    public TextBlock ErrorText { get; }

    public Button OkButton { get; }

    public Button CancelButton { get; }

    /// <summary>Folder picker used by Browse...; returns the chosen folder or null.</summary>
    internal Func<Task<string?>>? PickFolder { get; set; }

    public NewProjectRequest Request => new(
        NameBox.Text?.Trim() ?? string.Empty,
        LocationBox.Text?.Trim() ?? string.Empty,
        SolutionNameBox.Text?.Trim() ?? string.Empty,
        CreateDirectoryBox.IsChecked == true);

    private TextBlock AddRow(Grid grid, int row, string labelKey, Control field)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        Grid.SetRow(label, row);
        grid.Children.Add(label);
        field.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        Grid.SetRow(field, row);
        Grid.SetColumn(field, 1);
        grid.Children.Add(field);
        return label;
    }

    private bool Validate()
    {
        var error = SqlSolutionFiles.Validate(Request, _openSolution);
        ErrorText.Text = error == null ? null : Localizer.CoreText(error);
        ErrorText.IsVisible = error != null;
        OkButton.IsEnabled = error == null;
        return error == null;
    }

    private async Task BrowseAsync()
    {
        var picker = PickFolder ?? DefaultPickFolderAsync;
        if (await picker() is { Length: > 0 } folder)
            LocationBox.Text = folder;
    }

    private async Task<string?> DefaultPickFolderAsync()
    {
        IStorageFolder? start = null;
        if (LocationBox.Text is { Length: > 0 } current && Directory.Exists(current))
            start = await StorageProvider.TryGetFolderFromPathAsync(current);
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = _language["NewProjectLocationLabel"],
            AllowMultiple = false,
            SuggestedStartLocation = start
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private void Submit()
    {
        if (Validate())
            Close(Request);
    }
}
