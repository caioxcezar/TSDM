using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Read-only Object Dependencies dialog (OE-004 §6.12, DLG-011 §5).</summary>
internal sealed class ObjectDependenciesDialog : Window
{
    private static readonly Uri HelpUri =
        new("https://learn.microsoft.com/ssms/object/object-dependencies");

    private readonly Localizer _language;
    private readonly DeleteObjectTarget _target;
    private readonly Func<ObjectDependencyDirection, CancellationToken, Task<ObjectDependencyItem>> _loadDependencies;
    private readonly RadioButton _dependentsRadio;
    private readonly RadioButton _dependenciesRadio;
    private readonly TreeView _tree;
    private readonly TextBlock _statusText;
    private readonly TextBlock _selectedName;
    private readonly TextBlock _selectedType;
    private readonly TextBlock _selectedDependencyType;
    private CancellationTokenSource? _loadCts;
    private bool _closed;

    public ObjectDependenciesDialog(
        Localizer language,
        DeleteObjectTarget target,
        Func<ObjectDependencyDirection, CancellationToken, Task<ObjectDependencyItem>> loadDependencies)
    {
        _language = language ?? throw new ArgumentNullException(nameof(language));
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _loadDependencies = loadDependencies ?? throw new ArgumentNullException(nameof(loadDependencies));

        Name = "ObjectDependenciesDialog";
        Title = _language.Format("ObjectDependenciesTitleFormat", _target.DisplayQualifiedName);
        Width = 560;
        Height = 460;
        MinWidth = 440;
        MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _dependentsRadio = new RadioButton
        {
            Name = "ObjectDependenciesDependentsRadio",
            GroupName = "DependencyDirection",
            Content = _language.Format("ObjectDependenciesDependentsRadio", _target.Name),
            IsChecked = true
        };
        _dependentsRadio.Bind(AutomationProperties.NameProperty,
            new Avalonia.Data.Binding { Source = _dependentsRadio.Content });

        _dependenciesRadio = new RadioButton
        {
            Name = "ObjectDependenciesDependenciesRadio",
            GroupName = "DependencyDirection",
            Content = _language.Format("ObjectDependenciesDependenciesRadio", _target.Name),
            IsChecked = false
        };
        _dependenciesRadio.Bind(AutomationProperties.NameProperty,
            new Avalonia.Data.Binding { Source = _dependenciesRadio.Content });

        _dependentsRadio.IsCheckedChanged += (_, _) =>
        {
            if (_dependentsRadio.IsChecked == true && !_closed)
                _ = LoadDirectionAsync(ObjectDependencyDirection.Dependents);
        };
        _dependenciesRadio.IsCheckedChanged += (_, _) =>
        {
            if (_dependenciesRadio.IsChecked == true && !_closed)
                _ = LoadDirectionAsync(ObjectDependencyDirection.Dependencies);
        };

        var directionPanel = new StackPanel
        {
            Spacing = 4,
            Children = { _dependentsRadio, _dependenciesRadio }
        };

        var treeCaption = new TextBlock { FontWeight = FontWeight.SemiBold };
        treeCaption.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ObjectDependenciesTreeLabel"));

        _statusText = new TextBlock
        {
            Name = "ObjectDependenciesStatus",
            IsVisible = false,
            Margin = new Thickness(4, 2)
        };
        _statusText.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ObjectDependenciesLoading"));

        _tree = new TreeView
        {
            Name = "ObjectDependenciesTree",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncTreeDataTemplate<ObjectDependencyItem>(
                (item, _) => BuildTreeRow(item),
                item => item.ChildItems)
        };
        _tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ObjectDependenciesTreeLabel"));
        _tree.ContainerPrepared += (_, args) =>
        {
            // The root container can be realized after the load has already completed.
            if (args.Container is TreeViewItem rootContainer)
                rootContainer.IsExpanded = true;
        };
        _tree.SelectionChanged += (_, _) => UpdateSelectedDetails(_tree.SelectedItem as ObjectDependencyItem);

        var treeBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Child = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*"),
                Children =
                {
                    _statusText,
                    SetRow(_tree, 1)
                }
            }
        };
        treeBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        var selectedCaption = new TextBlock { FontWeight = FontWeight.SemiBold };
        selectedCaption.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "ObjectDependenciesSelectedObjectLabel"));

        _selectedName = new TextBlock { Name = "ObjectDependenciesSelectedName", TextWrapping = TextWrapping.Wrap };
        _selectedType = new TextBlock { Name = "ObjectDependenciesSelectedType", TextWrapping = TextWrapping.Wrap };
        _selectedDependencyType = new TextBlock { Name = "ObjectDependenciesSelectedDependencyType", TextWrapping = TextWrapping.Wrap };

        var detailsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 4,
            Margin = new Thickness(8, 4, 0, 0)
        };
        AddDetailRow(detailsGrid, 0, "ObjectDependenciesNameLabel", _selectedName);
        AddDetailRow(detailsGrid, 1, "ObjectDependenciesTypeLabel", _selectedType);
        AddDetailRow(detailsGrid, 2, "ObjectDependenciesDependencyTypeLabel", _selectedDependencyType);

        var okButton = new Button
        {
            Name = "ObjectDependenciesOK",
            MinWidth = 80,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = true,
            IsCancel = true
        };
        okButton.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorOk"));
        okButton.Click += (_, _) => Close();

        var helpLink = new HyperlinkButton
        {
            Name = "ObjectDependenciesHelp",
            NavigateUri = HelpUri,
            VerticalAlignment = VerticalAlignment.Center
        };
        helpLink.Bind(ContentProperty, LocExtension.Bind(_language, "ErrorHelp"));

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { okButton, helpLink }
        };

        var root = new Grid
        {
            Margin = new Thickness(12),
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto,Auto"),
            RowSpacing = 8
        };
        AddGridRow(root, directionPanel, 0);
        AddGridRow(root, treeCaption, 1);
        AddGridRow(root, treeBorder, 2);
        AddGridRow(root, selectedCaption, 3);
        AddGridRow(root, detailsGrid, 4);
        AddGridRow(root, footer, 5);

        Content = root;

        Opened += (_, _) => _ = LoadDirectionAsync(ObjectDependencyDirection.Dependents);
        Closed += (_, _) =>
        {
            _closed = true;
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = null;
        };
    }

    public ObjectDependencyDirection CurrentDirection =>
        _dependenciesRadio.IsChecked == true
            ? ObjectDependencyDirection.Dependencies
            : ObjectDependencyDirection.Dependents;

    public ObjectDependencyItem? RootItem { get; private set; }

    private async Task LoadDirectionAsync(ObjectDependencyDirection direction)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        _statusText.IsVisible = true;
        RootItem = null;
        _tree.ItemsSource = Array.Empty<ObjectDependencyItem>();
        UpdateSelectedDetails(null);

        try
        {
            var root = await _loadDependencies(direction, cts.Token);
            if (cts.IsCancellationRequested || _closed)
                return;

            RootItem = root;
            _tree.ItemsSource = new[] { root };
            _tree.SelectedItem = root;
            UpdateSelectedDetails(root);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!cts.IsCancellationRequested && !_closed)
            {
                await new ErrorDialog(Title, _language["TaskError"], OperationErrors.Capture(ex)).ShowDialog(this);
            }
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts))
                _statusText.IsVisible = false;
        }
    }

    private void UpdateSelectedDetails(ObjectDependencyItem? item)
    {
        if (item is null)
        {
            _selectedName.Text = string.Empty;
            _selectedType.Text = string.Empty;
            _selectedDependencyType.Text = string.Empty;
            return;
        }

        _selectedName.Text = item.FormattedName;
        _selectedType.Text = item.TypeDescription;
        _selectedDependencyType.Text = item.DependencyType;
    }

    private static Control BuildTreeRow(ObjectDependencyItem item)
    {
        var icon = new ObjectExplorerIconImage { IconKey = ObjectExplorerIcons.KeyFor(item.NodeKind) };
        var text = new TextBlock
        {
            Text = item.DisplayName,
            VerticalAlignment = VerticalAlignment.Center
        };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, text }
        };
    }

    private void AddDetailRow(Grid grid, int row, string labelKey, TextBlock valueControl)
    {
        var label = new TextBlock { FontWeight = FontWeight.Medium };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        Grid.SetRow(label, row);
        Grid.SetColumn(label, 0);
        grid.Children.Add(label);

        Grid.SetRow(valueControl, row);
        Grid.SetColumn(valueControl, 1);
        grid.Children.Add(valueControl);
    }

    private static Control SetRow(Control control, int row)
    {
        Grid.SetRow(control, row);
        return control;
    }

    private static void AddGridRow(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
