using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class PropertyGrid : UserControl
{
    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private readonly Setting<string[]> _collapsedSetting;
    private readonly HashSet<string> _collapsed;
    private readonly Border _nameColumnMeasure = new() { IsHitTestVisible = false };
    private readonly ListBox _rows = new();
    private readonly Border _description;
    private readonly TextBlock _descriptionTitle = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _descriptionText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly MenuItem _reset = new();
    private PropertyGridEntry[] _entries = [];
    private bool _categorized;

    public PropertyGrid(Localizer language, SettingsStore? settings = null, string settingsScope = "default")
    {
        _language = language;
        _settings = settings;
        _collapsedSetting = SettingsStore.CollapsedPropertyCategories(settingsScope);
        _collapsed = new HashSet<string>(settings?.Get(_collapsedSetting) ?? [], StringComparer.Ordinal);
        _categorized = settings?.Get(SettingsStore.PropertyGridCategorized) ?? true;

        var categorized = SortButton("PropertyGridCategorized", _categorized);
        var alphabetical = SortButton("PropertyGridAlphabetical", !_categorized);
        categorized.IsCheckedChanged += (_, _) =>
        {
            if (categorized.IsChecked == true)
                ChangeSort(true);
        };
        alphabetical.IsCheckedChanged += (_, _) =>
        {
            if (alphabetical.IsChecked == true)
                ChangeSort(false);
        };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { categorized, alphabetical } };

        var showDescription = settings?.Get(SettingsStore.PropertyGridDescription) ?? true;
        _description = new Border
        {
            Height = 60,
            Padding = new Thickness(8, 4),
            ClipToBounds = true,
            IsVisible = showDescription,
            Child = new StackPanel { Children = { _descriptionTitle, _descriptionText } }
        };
        _description.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        _reset.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "PropertyGridReset"));
        _reset.Click += (_, _) => SelectedProperty?.Reset();
        var description = new MenuItem { ToggleType = MenuItemToggleType.CheckBox, IsChecked = showDescription };
        description.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "PropertyGridDescription"));
        description.Click += (_, _) =>
        {
            _description.IsVisible = description.IsChecked;
            _settings?.Set(SettingsStore.PropertyGridDescription, description.IsChecked);
        };

        _rows.Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        _rows.ContextMenu = new ContextMenu { Items = { _reset, description } };
        _rows.ContextMenu.Opening += (_, _) => UpdateSelection();
        _rows.SelectionChanged += (_, _) => UpdateSelection();
        _rows.ItemTemplate = new FuncDataTemplate<object>((row, _) => row switch
        {
            PropertyGridEntry property => CreatePropertyRow(property),
            PropertyCategory category => CreateCategoryRow(category),
            _ => null
        });
        _rows.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(PaddingProperty, new Thickness(0)),
                new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
            }
        });
        ScrollViewer.SetHorizontalScrollBarVisibility(_rows, ScrollBarVisibility.Disabled);
        _rows.AddHandler(PointerPressedEvent, SelectPointerRow, RoutingStrategies.Tunnel);
        _rows.AddHandler(KeyDownEvent, HandleGridKey, RoutingStrategies.Tunnel);

        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        splitter.Bind(BackgroundProperty, new DynamicResourceExtension("BorderBrush"));
        splitter.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "PropertyGridColumns"));
        var body = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 65 },
                new ColumnDefinition(4, GridUnitType.Pixel),
                new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 65 }
            },
            Children = { _rows, _nameColumnMeasure, splitter }
        };
        Grid.SetColumnSpan(_rows, 3);
        Grid.SetColumn(splitter, 1);

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Children = { toolbar, body, _description } };
        Grid.SetRow(body, 1);
        Grid.SetRow(_description, 2);
        Content = layout;
        UpdateSelection();
    }

    public PropertyGridEntry? SelectedProperty => _rows.SelectedItem as PropertyGridEntry;

    /// <summary>The properties currently shown, in the order the host supplied them.</summary>
    internal IReadOnlyList<PropertyGridEntry> Properties => _entries;

    /// <summary>Opens the host's editor and returns a replacement value or null to cancel.</summary>
    public Func<PropertyGridEntry, Task<string?>>? EditInDialog { get; init; }

    /// <summary>When true, text editors write their value when they lose focus or on Enter instead of on
    /// every keystroke, so hosts can validate whole values.</summary>
    public bool CommitTextOnLostFocus { get; init; }

    public void SetProperties(IEnumerable<PropertyGridEntry> entries)
    {
        var selectedId = SelectedProperty?.Id;
        _entries = entries.ToArray();
        RefreshRows(_entries.FirstOrDefault(entry => string.Equals(entry.Id, selectedId, StringComparison.Ordinal)));
    }

    /// <summary>Moves keyboard focus into the property rows, selecting the first property if none is.</summary>
    public void FocusRows()
    {
        if (_rows.SelectedItem is null)
            _rows.SelectedItem = _rows.Items.OfType<PropertyGridEntry>().FirstOrDefault();
        if (_rows.SelectedIndex >= 0 && _rows.ContainerFromIndex(_rows.SelectedIndex) is { } row && row.Focus())
            return;
        _rows.Focus();
    }

    private RadioButton SortButton(string resource, bool selected)
    {
        var button = new RadioButton { IsChecked = selected };
        button.Bind(ContentProperty, LocExtension.Bind(_language, resource));
        return button;
    }

    private void ChangeSort(bool categorized)
    {
        _categorized = categorized;
        var selected = SelectedProperty;
        if (categorized && selected is not null && _collapsed.Remove(selected.Category.Id))
            SaveCollapsedCategories();

        RefreshRows(selected);
        _settings?.Set(SettingsStore.PropertyGridCategorized, categorized);
    }

    private void RefreshRows(object? selection)
    {
        var ids = _entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var ordered = _entries.OrderBy(entry => entry.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var children = ordered.Where(IsNested).ToLookup(entry => entry.ParentId!, StringComparer.Ordinal);
        IEnumerable<PropertyGridEntry> WithChildren(IEnumerable<PropertyGridEntry> parents) =>
            parents.SelectMany(parent => children[parent.Id].Prepend(parent));
        var topLevel = ordered.Where(entry => !IsNested(entry));
        _rows.ItemsSource = _categorized
            ? topLevel.GroupBy(entry => entry.Category)
                .OrderBy(group => group.Key.Label, StringComparer.CurrentCultureIgnoreCase)
                .SelectMany(group => _collapsed.Contains(group.Key.Id)
                    ? [group.Key]
                    : new object[] { group.Key }.Concat(WithChildren(group)))
                .ToArray()
            : WithChildren(topLevel).ToArray();

        bool IsNested(PropertyGridEntry entry) => entry.ParentId is { } parent && ids.Contains(parent);
        _rows.SelectedItem = selection;
        if (_rows.SelectedIndex >= 0)
            _rows.ScrollIntoView(_rows.SelectedIndex);
    }

    private Control CreateCategoryRow(PropertyCategory category)
    {
        var expanded = !_collapsed.Contains(category.Id);
        var button = new Button
        {
            Content = new TextBlock { Text = (expanded ? "−  " : "+  ") + category.Label, FontWeight = FontWeight.Bold },
            Padding = new Thickness(6, 2),
            CornerRadius = new CornerRadius(0),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        button.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        button.Bind(ForegroundProperty, new DynamicResourceExtension("TextBrush"));
        AutomationProperties.SetName(button, category.Label);
        button.Bind(AutomationProperties.ItemStatusProperty,
            LocExtension.Bind(_language, expanded ? "PropertyGridExpanded" : "PropertyGridCollapsed"));
        button.Click += (_, _) => SetCategoryExpanded(category, !expanded);
        return button;
    }

    private void SetCategoryExpanded(PropertyCategory category, bool expanded)
    {
        if (!(expanded ? _collapsed.Remove(category.Id) : _collapsed.Add(category.Id)))
            return;

        SaveCollapsedCategories();
        RefreshRows(category);
        _rows.ContainerFromItem(category)?.Focus();
    }

    private void SaveCollapsedCategories() =>
        _settings?.Set(_collapsedSetting, _collapsed.Order(StringComparer.Ordinal).ToArray());

    private Control CreatePropertyRow(PropertyGridEntry property)
    {
        var name = new TextBlock
        {
            Text = property.Label,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness((_categorized ? 16 : 6) + (property.ParentId is null ? 0 : 12), 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var editor = CreateEditor(property);
        AutomationProperties.SetName(editor, property.Label);
        if (editor is not ComboBox)
            editor.Bind(ToolTip.TipProperty, ValueBinding(property, BindingMode.OneWay));
        var labelCell = new Border { Child = name };
        labelCell.Bind(WidthProperty, new Binding("Bounds.Width") { Source = _nameColumnMeasure });
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,4,*"),
            Children = { labelCell, editor }
        };
        Grid.SetColumn(editor, 2);
        return row;
    }

    private Control CreateEditor(PropertyGridEntry property)
    {
        switch (property.Editor)
        {
            case PropertyEditorKind.Boolean:
            case PropertyEditorKind.Choice:
                var choices = new ComboBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    ItemsSource = property.Editor == PropertyEditorKind.Boolean
                        ? new[] { new PropertyChoice("True", "PropertyGridTrue"), new PropertyChoice("False", "PropertyGridFalse") }
                        : property.Choices,
                    SelectedValueBinding = new Binding(nameof(PropertyChoice.Value)),
                    ItemTemplate = new FuncDataTemplate<PropertyChoice>((choice, _) =>
                    {
                        var item = new TextBlock();
                        // Avalonia also builds the template for an empty selection box (null item).
                        if (choice is null)
                            return item;
                        if (property.Editor == PropertyEditorKind.Boolean)
                            item.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, choice.Label));
                        else
                            item.Text = choice.Label;
                        item.Bind(ToolTip.TipProperty, new Binding(nameof(TextBlock.Text)) { Source = item });
                        return item;
                    })
                };
                choices.Bind(SelectingItemsControl.SelectedValueProperty, ValueBinding(property, BindingMode.TwoWay));
                return choices;
            case PropertyEditorKind.Dialog:
                var dialog = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = EditInDialog is not null };
                dialog.Bind(ContentProperty, ValueBinding(property, BindingMode.OneWay, "{0} …"));
                dialog.Bind(AutomationProperties.HelpTextProperty, LocExtension.Bind(_language, "PropertyGridDialogHelp"));
                dialog.Click += async (_, _) =>
                {
                    if (EditInDialog is not null && await EditInDialog(property) is { } value)
                        property.Value = value;
                };
                return dialog;
            default:
                var readOnly = property.Editor == PropertyEditorKind.ReadOnly;
                var text = new TextBox { IsReadOnly = readOnly, ContextFlyout = null };
                var binding = ValueBinding(property, readOnly ? BindingMode.OneWay : BindingMode.TwoWay);
                if (CommitTextOnLostFocus && !readOnly)
                {
                    binding.UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
                    text.KeyDown += (_, e) =>
                    {
                        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
                        {
                            BindingOperations.GetBindingExpressionBase(text, TextBox.TextProperty)?.UpdateSource();
                            e.Handled = true;
                        }
                    };
                }

                text.Bind(TextBox.TextProperty, binding);
                if (readOnly)
                {
                    text.Background = null;
                    text.BorderThickness = new Thickness(0);
                    text.Bind(ForegroundProperty, new DynamicResourceExtension("PropertyGridReadOnlyBrush"));
                }
                return text;
        }
    }

    private static Binding ValueBinding(PropertyGridEntry property, BindingMode mode, string? format = null) =>
        new(nameof(property.Value)) { Source = property, Mode = mode, StringFormat = format };

    private void UpdateSelection()
    {
        var property = SelectedProperty;
        _descriptionTitle.Text = property?.Label;
        _descriptionText.Text = property?.Description;
        _reset.IsEnabled = property?.CanReset == true;
    }

    private void SelectPointerRow(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual visual && visual.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } row)
            _rows.SelectedIndex = _rows.IndexFromContainer(row);
    }

    private async void HandleGridKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control && SelectedProperty is { } property &&
            (property.Editor != PropertyEditorKind.Text || e.Source is not TextBox) &&
            TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            e.Handled = true;
            await clipboard.SetTextAsync(property.Value);
        }
        else if (_rows.SelectedItem is PropertyCategory category)
        {
            if (e.Key is Key.Left or Key.Subtract or Key.Right or Key.Add)
            {
                e.Handled = true;
                SetCategoryExpanded(category, e.Key is Key.Right or Key.Add);
            }
        }
    }
}
