using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Result of <see cref="AddNewItemDialog"/>: the file name and the associated connection.</summary>
internal sealed record AddNewItemChoice(string FileName, string? Connection);

/// <summary>Project ▸ Add ▸ New Item... (P2-005 §6, §7.2): a <c>SQL Query</c> named
/// <c>SQLQuery&lt;n&gt;.sql</c> by default, associated with the connection picked here.</summary>
internal sealed class AddNewItemDialog : Window
{
    private readonly SqlProject _project;

    public AddNewItemDialog(Localizer language, SqlProject project, string defaultName, string? preferredConnection = null)
    {
        ArgumentNullException.ThrowIfNull(language);
        _project = project;
        Name = "AddNewItemDialog";
        Bind(TitleProperty, LocExtension.Bind(language, "AddNewItemTitle"));
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var template = new ListBoxItem { Name = "SqlQueryTemplate" };
        template.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "NewFileSqlQuery"));
        template.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewFileSqlQuery"));
        var templates = new ListBox { Name = "AddNewItemTemplates", Items = { template }, SelectedIndex = 0 };
        templates.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewProjectTemplates"));

        NameBox = new TextBox { Name = "AddNewItemName", Text = defaultName };
        NameBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "NewProjectNameLabel"));
        var nameLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        nameLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "NewProjectNameLabel"));

        // First entry: no connection.
        var connections = new List<string> { language["AddNewItemNoConnection"] };
        connections.AddRange(project.Connections.Select(connection => connection.Name));
        ConnectionBox = new ComboBox
        {
            Name = "AddNewItemConnection",
            ItemsSource = connections,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var preferred = preferredConnection == null ? -1 : connections.FindIndex(name => string.Equals(name, preferredConnection, StringComparison.OrdinalIgnoreCase));
        ConnectionBox.SelectedIndex = preferred > 0 ? preferred : connections.Count == 2 ? 1 : 0;
        ConnectionBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "AddNewItemConnectionLabel"));
        var connectionLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        connectionLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "AddNewItemConnectionLabel"));

        ErrorText = new TextBlock { Name = "AddNewItemError", IsVisible = false, Classes = { "optionsValidationError" } };

        OkButton = new Button { Name = "Add", MinWidth = 75, IsDefault = true, Classes = { "accent" } };
        OkButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AddNewItemAdd"));
        OkButton.Click += (_, _) => Submit();
        var cancel = new Button { Name = "Cancel", MinWidth = 75, IsCancel = true };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        NameBox.TextChanged += (_, _) => Validate();

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8,
            Children = { nameLabel, NameBox, connectionLabel, ConnectionBox }
        };
        Grid.SetColumn(NameBox, 1);
        Grid.SetRow(connectionLabel, 1);
        Grid.SetRow(ConnectionBox, 1);
        Grid.SetColumn(ConnectionBox, 1);

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                templates,
                grid,
                ErrorText,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { OkButton, cancel }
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

    public TextBox NameBox { get; }

    public ComboBox ConnectionBox { get; }

    public TextBlock ErrorText { get; }

    public Button OkButton { get; }

    public AddNewItemChoice Choice
    {
        get
        {
            var name = NameBox.Text?.Trim() ?? string.Empty;
            if (!Path.HasExtension(name))
                name += SqlSolutionItems.QueryExtension;
            var connection = ConnectionBox.SelectedIndex > 0 ? ConnectionBox.SelectedItem as string : null;
            return new AddNewItemChoice(name, connection);
        }
    }

    private bool Validate()
    {
        var error = SqlSolutionItems.ValidateName(NameBox.Text);
        if (error == null && File.Exists(Path.Combine(_project.DirectoryPath, Choice.FileName)))
            error = "SolutionItemExists";
        ErrorText.Text = error == null ? null : Localizer.CoreText(error, Choice.FileName);
        ErrorText.IsVisible = error != null;
        OkButton.IsEnabled = error == null;
        return error == null;
    }

    private void Submit()
    {
        if (Validate())
            Close(Choice);
    }
}
