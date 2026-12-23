using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Unified Options document tab (DLG-010 §4, §7, §8): category tree, scrolling settings
/// page, live search, immediate persistence, per-setting reset gear menu, and Edit user settings
/// as JSON.</summary>
internal sealed class OptionsDocumentView : UserControl
{
    private const string GearPathData =
        "M6.5,1 L7.5,1 L7.9,2.4 C8.4,2.5 8.8,2.7 9.2,3 L10.5,2.3 L11.2,3 L10.5,4.3 " +
        "C10.8,4.7 11,5.1 11.1,5.6 L12.5,6 L12.5,7 L11.1,7.4 C11,7.9 10.8,8.3 10.5,8.7 " +
        "L11.2,10 L10.5,10.7 L9.2,10 C8.8,10.3 8.4,10.5 7.9,10.6 L7.5,12 L6.5,12 L6.1,10.6 " +
        "C5.6,10.5 5.2,10.3 4.8,10 L3.5,10.7 L2.8,10 L3.5,8.7 C3.2,8.3 3,7.9 2.9,7.4 " +
        "L1.5,7 L1.5,6 L2.9,5.6 C3,5.1 3.2,4.7 3.5,4.3 L2.8,3 L3.5,2.3 L4.8,3 " +
        "C5.2,2.7 5.6,2.5 6.1,2.4 Z M7,4.5 A2,2 0 1 0 7,8.5 A2,2 0 1 0 7,4.5 Z";

    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly SettingsStore _settings;
    private readonly KeyBindingMap _keyMap;
    private readonly CommandRegistry _commands;
    private readonly OptionsCategory _catalog;
    private readonly Action _openJson;
    private readonly Action _openDocs;
    private readonly Action _returnToPreviousDocument;

    private readonly TextBox _searchBox;
    private readonly ComboBox _filterCombo;
    private readonly ComboBox _appliesToCombo;
    private readonly Button _editJsonButton;
    private readonly TreeView _categoryTree;
    private readonly TextBlock _breadcrumb;
    private readonly StackPanel _pageHost;
    private readonly ScrollViewer _pageScrollViewer;

    private readonly Dictionary<string, TreeViewItem> _treeItems = new(StringComparer.Ordinal);
    private readonly List<Action> _refreshRowBindings = [];
    private OptionsFilteredCategory _filteredRoot;
    private string _selectedCategoryId;
    private bool _rebuildingTree;
    private bool _updatingControls;
    private bool _disposed;

    public OptionsDocumentView(
        Window owner,
        Localizer language,
        SettingsStore settings,
        KeyBindingMap keyMap,
        CommandRegistry commands,
        string initialCategoryId,
        Action openJson,
        Action openDocs,
        Action returnToPreviousDocument)
    {
        _owner = owner;
        _language = language;
        _settings = settings;
        _keyMap = keyMap;
        _commands = commands;
        var availableThemes = (Application.Current as DesktopApp)?.Palettes.Select(p => p.Name).ToArray();
        _catalog = OptionsCatalog.BuildDefault(availableThemes, DesktopApp.ShowsUpdateSetting, ThemeCatalog.LabelKey);
        _selectedCategoryId = OptionsCatalog.FindCategory(_catalog, initialCategoryId)?.Id
            ?? OptionsCatalog.EnvironmentGeneralId;
        _openJson = openJson;
        _openDocs = openDocs;
        _returnToPreviousDocument = returnToPreviousDocument;
        _filteredRoot = OptionsCatalog.FilterTree(_catalog, string.Empty, OptionsFilterMode.AllSettings, _settings, key => _language[key]);

        Classes.Add("optionsDocument");

        _searchBox = new TextBox
        {
            Name = "OptionsSearchBox",
            Width = 260,
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchBox.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "OptionsSearchWatermark"));
        _searchBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsSearchWatermark"));
        _searchBox.TextChanged += (_, _) => RebuildTreeAndPage();

        var filterLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        filterLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "OptionsFilterLabel"));

        _filterCombo = new ComboBox
        {
            Name = "OptionsFilterCombo",
            MinWidth = 130,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = new[]
            {
                new FilterItem(OptionsFilterMode.AllSettings, language["OptionsFilterAllSettings"]),
                new FilterItem(OptionsFilterMode.Modified, language["OptionsFilterModified"])
            },
            SelectedIndex = 0
        };
        _filterCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsFilterLabel"));
        _filterCombo.SelectionChanged += (_, _) => RebuildTreeAndPage();

        var appliesToLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        appliesToLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "OptionsAppliesToLabel"));

        _appliesToCombo = new ComboBox
        {
            Name = "OptionsAppliesToCombo",
            MinWidth = 90,
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = new[] { language["OptionsAppliesToUser"] },
            SelectedIndex = 0
        };
        _appliesToCombo.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsAppliesToLabel"));

        _editJsonButton = new Button
        {
            Name = "EditSettingsJsonButton",
            VerticalAlignment = VerticalAlignment.Center
        };
        _editJsonButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "OptionsEditJson"));
        _editJsonButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsEditJson"));
        _editJsonButton.Click += (_, _) => _openJson();

        var headerBar = new Border
        {
            Classes = { "optionsHeader" },
            Padding = new Thickness(12, 8),
            Child = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                ItemSpacing = 12,
                LineSpacing = 8,
                Children =
                {
                    _searchBox,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { filterLabel, _filterCombo }
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { appliesToLabel, _appliesToCombo }
                    },
                    _editJsonButton
                }
            }
        };

        _categoryTree = new TreeView
        {
            Name = "OptionsCategoryTree",
            Classes = { "optionsTree" },
            SelectionMode = SelectionMode.Single,
            Margin = new Thickness(4)
        };
        _categoryTree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsCategoriesName"));
        _categoryTree.SelectionChanged += OnTreeSelectionChanged;

        var docsButton = new Button
        {
            Name = "OpenSettingsDocsButton",
            Classes = { "optionsLinkButton" },
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(10, 8)
        };
        docsButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "OptionsOpenDocs"));
        docsButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "OptionsOpenDocs"));
        docsButton.Click += (_, _) => _openDocs();

        var leftPane = new Border
        {
            Classes = { "optionsSidebar" },
            Child = new DockPanel
            {
                Children =
                {
                    docsButton,
                    _categoryTree
                }
            }
        };
        DockPanel.SetDock(docsButton, Avalonia.Controls.Dock.Bottom);

        _breadcrumb = new TextBlock
        {
            Name = "OptionsBreadcrumb",
            Classes = { "optionsBreadcrumb" },
            TextWrapping = TextWrapping.Wrap
        };

        _pageHost = new StackPanel
        {
            Name = "OptionsPageHost",
            Margin = new Thickness(24, 16, 24, 24),
            Spacing = 16
        };

        var rightContent = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new Border
                {
                    Margin = new Thickness(24, 16, 24, 0),
                    Child = _breadcrumb
                },
                _pageHost
            }
        };

        _pageScrollViewer = new ScrollViewer
        {
            Name = "OptionsPageScrollViewer",
            Classes = { "optionsPage" },
            Content = rightContent
        };

        var splitter = new Border { Classes = { "optionsDivider" } };

        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("260, 1, *")
        };
        Grid.SetColumn(leftPane, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(_pageScrollViewer, 2);
        body.Children.Add(leftPane);
        body.Children.Add(splitter);
        body.Children.Add(_pageScrollViewer);

        var rootPanel = new DockPanel();
        DockPanel.SetDock(headerBar, Avalonia.Controls.Dock.Top);
        rootPanel.Children.Add(headerBar);
        rootPanel.Children.Add(body);
        Content = rootPanel;

        AddHandler(KeyDownEvent, OnOptionsKeyDown, RoutingStrategies.Tunnel);

        _settings.Changed += OnSettingsChanged;
        _language.PropertyChanged += OnLanguageChanged;

        RebuildTreeAndPage();
    }

    internal string SelectedCategoryId => _selectedCategoryId;

    internal void SearchForSetting(string label)
    {
        _filterCombo.SelectedIndex = 0;
        _selectedCategoryId = OptionsCatalog.AllSettingsId;
        _searchBox.Text = label;
        RebuildTreeAndPage();
    }

    internal TextBox SearchBox => _searchBox;

    internal TreeView CategoryTree => _categoryTree;

    internal ComboBox FilterCombo => _filterCombo;

    internal ComboBox AppliesToCombo => _appliesToCombo;

    internal Button EditJsonButton => _editJsonButton;

    internal string BreadcrumbText => _breadcrumb.Text ?? string.Empty;

    internal void Close()
    {
        if (_disposed)
            return;
        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _language.PropertyChanged -= OnLanguageChanged;
    }

    internal void SelectCategory(string categoryId)
    {
        if (_treeItems.TryGetValue(categoryId, out var item))
        {
            foreach (var (id, treeItem) in _treeItems)
            {
                if (categoryId.StartsWith(id + ".", StringComparison.Ordinal))
                    treeItem.IsExpanded = true;
            }
            _selectedCategoryId = categoryId;
            _categoryTree.SelectedItem = item;
            RenderPage();
        }
    }

    private OptionsFilterMode CurrentFilterMode =>
        _filterCombo.SelectedItem is FilterItem item ? item.Mode : OptionsFilterMode.AllSettings;

    private void OnOptionsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.E && e.KeyModifiers == KeyModifiers.Control)
        {
            _searchBox.Focus();
            _searchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            _returnToPreviousDocument();
            e.Handled = true;
        }
        else if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None)
        {
            _openDocs();
            e.Handled = true;
        }
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (_disposed || _updatingControls)
            return;

        if (Dispatcher.UIThread.CheckAccess())
            RefreshFromSettings();
        else
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed && !_updatingControls)
                    RefreshFromSettings();
            });
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_disposed || e.PropertyName != "Item[]")
            return;

        // Rebuilding replaces the page's controls; keep the keyboard on the setting being edited.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        var focusedName = focused != null && _pageHost.IsVisualAncestorOf(focused) ? focused.Name : null;

        var mode = CurrentFilterMode;
        _filterCombo.ItemsSource = new[]
        {
            new FilterItem(OptionsFilterMode.AllSettings, _language["OptionsFilterAllSettings"]),
            new FilterItem(OptionsFilterMode.Modified, _language["OptionsFilterModified"])
        };
        _filterCombo.SelectedIndex = mode == OptionsFilterMode.Modified ? 1 : 0;
        _appliesToCombo.ItemsSource = new[] { _language["OptionsAppliesToUser"] };
        _appliesToCombo.SelectedIndex = 0;
        RebuildTreeAndPage();
        if (focusedName != null)
            _pageHost.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == focusedName)?.Focus();
    }

    private void RefreshFromSettings()
    {
        if (CurrentFilterMode == OptionsFilterMode.Modified)
        {
            RebuildTreeAndPage();
            return;
        }

        _updatingControls = true;
        try
        {
            foreach (var refresh in _refreshRowBindings)
                refresh();
        }
        finally
        {
            _updatingControls = false;
        }
    }

    private void RebuildTreeAndPage()
    {
        var query = _searchBox.Text?.Trim() ?? string.Empty;
        var mode = CurrentFilterMode;
        _filteredRoot = OptionsCatalog.FilterTree(_catalog, query, mode, _settings, key => _language[key]);
        var expandAll = query.Length > 0 || mode == OptionsFilterMode.Modified;

        _rebuildingTree = true;
        try
        {
            _treeItems.Clear();
            var rootItem = BuildTreeItem(_filteredRoot, expandAll, isRoot: true);
            _categoryTree.ItemsSource = new[] { rootItem };

            var targetId = _selectedCategoryId;
            if (!_treeItems.ContainsKey(targetId))
                targetId = PickFirstVisibleCategory(_filteredRoot)?.Category.Id ?? OptionsCatalog.AllSettingsId;
            if (query.Length > 0 && _filteredRoot.Children.Count > 0 &&
                !_treeItems.ContainsKey(_selectedCategoryId))
                targetId = PickFirstLeaf(_filteredRoot)?.Category.Id ?? targetId;

            _selectedCategoryId = targetId;
            if (_treeItems.TryGetValue(targetId, out var selectedItem))
                _categoryTree.SelectedItem = selectedItem;
        }
        finally
        {
            _rebuildingTree = false;
        }

        RenderPage();
    }

    private TreeViewItem BuildTreeItem(OptionsFilteredCategory node, bool expandAll, bool isRoot)
    {
        var item = new TreeViewItem
        {
            Header = _language[node.Category.TitleKey],
            Tag = node.Category.Id,
            IsExpanded = isRoot || expandAll || string.Equals(node.Category.Id, "environment", StringComparison.Ordinal)
        };
        item.SetValue(AutomationProperties.NameProperty, _language[node.Category.TitleKey]);
        _treeItems[node.Category.Id] = item;

        if (node.Children.Count > 0)
        {
            var children = new List<TreeViewItem>(node.Children.Count);
            foreach (var child in node.Children)
                children.Add(BuildTreeItem(child, expandAll, isRoot: false));
            item.ItemsSource = children;
        }

        return item;
    }

    private static OptionsFilteredCategory? PickFirstVisibleCategory(OptionsFilteredCategory root) =>
        root.Children.Count > 0 ? root.Children[0] : root;

    private static OptionsFilteredCategory? PickFirstLeaf(OptionsFilteredCategory node)
    {
        if (node.Children.Count == 0)
            return node;
        return PickFirstLeaf(node.Children[0]);
    }

    private void OnTreeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rebuildingTree)
            return;

        if (_categoryTree.SelectedItem is TreeViewItem { Tag: string id })
        {
            _selectedCategoryId = id;
            RenderPage();
            _pageScrollViewer.Offset = new Vector(0, 0);
        }
    }

    private void RenderPage()
    {
        _pageHost.Children.Clear();
        _refreshRowBindings.Clear();

        var query = _searchBox.Text?.Trim() ?? string.Empty;
        var selectedNode = OptionsCatalog.FindFilteredCategory(_filteredRoot, _selectedCategoryId) ?? _filteredRoot;

        _breadcrumb.Text = query.Length > 0
            ? _language.Format("OptionsSearchResultsHeading", query)
            : OptionsCatalog.GetBreadcrumb(_catalog, selectedNode.Category.Id, key => _language[key]);

        var sections = OptionsCatalog.FlattenSections(_catalog, selectedNode, key => _language[key]);
        if (sections.Count == 0)
        {
            _pageHost.Children.Add(new TextBlock
            {
                Classes = { "optionsMuted" },
                Text = _language["OptionsNoMatchingSettings"],
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        var showSectionHeaders = sections.Count > 1 || query.Length > 0;
        foreach (var section in sections)
        {
            var sectionPanel = new StackPanel { Spacing = 10 };
            if (showSectionHeaders)
            {
                sectionPanel.Children.Add(new TextBlock
                {
                    Classes = { "optionsSectionHeader" },
                    Text = query.Length > 0 ? section.Breadcrumb : _language[section.Category.TitleKey],
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (section.Category.CaptionKey is { } captionKey && section.Settings.Count > 0)
            {
                sectionPanel.Children.Add(new TextBlock
                {
                    Name = $"Caption_{section.Category.Id}",
                    Classes = { "optionsCaption" },
                    Text = _language[captionKey],
                    Margin = new Thickness(32, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (string.Equals(section.Category.Id, OptionsCatalog.EnvironmentFontsAndColorsId, StringComparison.Ordinal))
            {
                var fontsView = new FontsAndColorsView(_language, _settings, ex => _ = ShowWriteErrorAsync(ex));
                _refreshRowBindings.Add(fontsView.RefreshFromSettings);
                sectionPanel.Children.Add(fontsView);
            }
            else if (string.Equals(section.Category.Id, OptionsCatalog.EnvironmentKeyboardId, StringComparison.Ordinal))
            {
                var keyboardView = new KeyboardOptionsView(_owner, _language, _settings, _keyMap, _commands, ex => _ = ShowWriteErrorAsync(ex));
                _refreshRowBindings.Add(keyboardView.RefreshFromSettings);
                sectionPanel.Children.Add(keyboardView);
            }
            else if (section.Settings.Count == 0)
            {
                sectionPanel.Children.Add(new TextBlock
                {
                    Classes = { "optionsMuted" },
                    Text = _language["OptionsNoSettingsOnPage"],
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                foreach (var descriptor in section.Settings)
                    sectionPanel.Children.Add(BuildSettingRow(descriptor));
            }

            if (string.Equals(section.Category.Id, OptionsCatalog.EnvironmentGeneralId, StringComparison.Ordinal) &&
                query.Length == 0 && CurrentFilterMode == OptionsFilterMode.AllSettings)
            {
                var resetAll = new Button
                {
                    Name = "ResetAllSettingsButton",
                    Margin = new Thickness(28, 8, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                resetAll.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "OptionsResetAllSettings"));
                resetAll.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "OptionsResetAllSettings"));
                resetAll.Click += async (_, _) => await ConfirmAndResetAllAsync();
                sectionPanel.Children.Add(resetAll);
            }

            _pageHost.Children.Add(sectionPanel);
        }
    }

    private Control BuildSettingRow(OptionsSettingDescriptor descriptor)
    {
        var label = _language[descriptor.LabelKey];
        var resetItem = new MenuItem
        {
            Name = $"Reset_{descriptor.Key}",
            Header = _language["OptionsResetPropertyToDefault"],
            IsEnabled = descriptor.IsModified(_settings)
        };
        resetItem.Click += (_, _) =>
        {
            try
            {
                descriptor.ResetToDefault(_settings);
                RefreshFromSettings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _ = ShowWriteErrorAsync(ex);
            }
        };

        var gearFlyout = new MenuFlyout { Items = { resetItem } };
        var gearButton = new Button
        {
            Name = $"Gear_{descriptor.Key}",
            Classes = { "optionsGearButton" },
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
            Content = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(GearPathData),
                Width = 14,
                Height = 14,
                Stretch = Stretch.Uniform,
                Classes = { "optionsGearIcon" }
            },
            Flyout = gearFlyout
        };
        gearButton.SetValue(AutomationProperties.NameProperty,
            _language.Format("OptionsSettingActions", label));
        ToolTip.SetTip(gearButton, _language["OptionsResetPropertyToDefault"]);

        var errorText = new TextBlock
        {
            Classes = { "optionsValidationError" },
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };

        var contentPanel = new StackPanel { Spacing = 4 };

        var isEnabled = descriptor.IsEnabled(_settings);

        switch (descriptor.Kind)
        {
            case OptionsEditorKind.Boolean:
                {
                    var check = new CheckBox
                    {
                        Name = $"Setting_{descriptor.Key}",
                        Content = label,
                        IsChecked = descriptor.ReadValue(_settings) as bool?,
                        IsEnabled = isEnabled
                    };
                    check.SetValue(AutomationProperties.NameProperty, label);
                    check.IsCheckedChanged += (_, _) =>
                    {
                        if (_updatingControls || check.IsChecked is not bool value)
                            return;
                        ApplySetting(descriptor, value, errorText, resetItem);
                    };
                    _refreshRowBindings.Add(() =>
                    {
                        check.IsChecked = descriptor.ReadValue(_settings) as bool?;
                        check.IsEnabled = descriptor.IsEnabled(_settings);
                        resetItem.IsEnabled = descriptor.IsModified(_settings);
                        errorText.IsVisible = false;
                    });
                    contentPanel.Children.Add(check);
                    break;
                }
            case OptionsEditorKind.Choice:
                {
                    contentPanel.Children.Add(new TextBlock
                    {
                        Classes = { "optionsSettingLabel" },
                        Text = label,
                        TextWrapping = TextWrapping.Wrap
                    });
                    var choiceItems = descriptor.Choices
                        .Select(choice => new ChoiceItem(choice.Value, choice.LabelKey != null ? _language[choice.LabelKey] : choice.DisplayValue))
                        .ToArray();
                    var combo = new ComboBox
                    {
                        Name = $"Setting_{descriptor.Key}",
                        Width = 290,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        ItemsSource = choiceItems,
                        IsEnabled = isEnabled
                    };
                    combo.SetValue(AutomationProperties.NameProperty, label);
                    SelectChoice(combo, choiceItems, descriptor.ReadValue(_settings)?.ToString());
                    combo.SelectionChanged += (_, _) =>
                    {
                        if (_updatingControls || combo.SelectedItem is not ChoiceItem selected)
                            return;
                        ApplySetting(descriptor, selected.Value, errorText, resetItem);
                    };
                    _refreshRowBindings.Add(() =>
                    {
                        SelectChoice(combo, choiceItems, descriptor.ReadValue(_settings)?.ToString());
                        combo.IsEnabled = descriptor.IsEnabled(_settings);
                        resetItem.IsEnabled = descriptor.IsModified(_settings);
                        errorText.IsVisible = false;
                    });
                    contentPanel.Children.Add(combo);
                    break;
                }
            case OptionsEditorKind.Integer:
            case OptionsEditorKind.Text:
            case OptionsEditorKind.Directory:
                {
                    contentPanel.Children.Add(new TextBlock
                    {
                        Classes = { "optionsSettingLabel" },
                        Text = label,
                        TextWrapping = TextWrapping.Wrap
                    });
                    var textBox = new TextBox
                    {
                        Name = $"Setting_{descriptor.Key}",
                        Width = 290,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Text = Convert.ToString(descriptor.ReadValue(_settings), CultureInfo.InvariantCulture) ?? string.Empty,
                        IsEnabled = isEnabled
                    };
                    textBox.SetValue(AutomationProperties.NameProperty, label);
                    textBox.TextChanged += (_, _) =>
                    {
                        if (_updatingControls)
                            return;
                        ApplySetting(descriptor, textBox.Text ?? string.Empty, errorText, resetItem);
                    };
                    _refreshRowBindings.Add(() =>
                    {
                        textBox.Text = Convert.ToString(descriptor.ReadValue(_settings), CultureInfo.InvariantCulture) ?? string.Empty;
                        textBox.IsEnabled = descriptor.IsEnabled(_settings);
                        resetItem.IsEnabled = descriptor.IsModified(_settings);
                        errorText.IsVisible = false;
                    });
                    if (descriptor.Kind == OptionsEditorKind.Directory)
                    {
                        var browse = new Button
                        {
                            Name = "BrowseQueryResultsDirectory",
                            Content = _language["OptionsQueryResultsDirectoryBrowse"],
                            IsEnabled = _owner.StorageProvider.CanPickFolder
                        };
                        browse.SetValue(AutomationProperties.NameProperty, _language["OptionsQueryResultsDirectoryBrowseName"]);
                        browse.Click += async (_, _) =>
                        {
                            try
                            {
                                var storage = _owner.StorageProvider;
                                using var start = System.IO.Path.IsPathFullyQualified(textBox.Text ?? string.Empty)
                                    ? await storage.TryGetFolderFromPathAsync(textBox.Text!)
                                    : null;
                                var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
                                {
                                    Title = label,
                                    SuggestedStartLocation = start
                                });
                                using var folder = folders.FirstOrDefault();
                                if (!_disposed && folder?.TryGetLocalPath() is { } path)
                                    ApplySetting(descriptor, path, errorText, resetItem);
                            }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                await ShowWriteErrorAsync(ex);
                            }
                        };
                        contentPanel.Children.Add(new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            Children = { textBox, browse }
                        });
                    }
                    else
                    {
                        contentPanel.Children.Add(textBox);
                    }
                    break;
                }
        }

        if (descriptor.DescriptionKey != null)
        {
            contentPanel.Children.Add(new TextBlock
            {
                Classes = { "optionsSettingDescription" },
                Text = _language[descriptor.DescriptionKey],
                TextWrapping = TextWrapping.Wrap
            });
        }

        contentPanel.Children.Add(errorText);

        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("28, *"),
            Children = { gearButton, contentPanel }
        };
        Grid.SetColumn(gearButton, 0);
        Grid.SetColumn(contentPanel, 1);

        return new Border
        {
            Classes = { "optionsSettingRow" },
            Margin = descriptor.IsIndented ? new Thickness(20, 0, 0, 0) : new Thickness(0),
            Padding = new Thickness(4, 6),
            Child = row
        };
    }

    private static void SelectChoice(ComboBox combo, ChoiceItem[] items, string? value)
    {
        var match = items.FirstOrDefault(item => string.Equals(item.Value, value, StringComparison.OrdinalIgnoreCase));
        combo.SelectedItem = match ?? items.FirstOrDefault();
    }

    private void ApplySetting(OptionsSettingDescriptor descriptor, object? value, TextBlock errorText, MenuItem resetItem)
    {
        _updatingControls = true;
        try
        {
            var errorKey = descriptor.WriteValue(_settings, value);
            if (errorKey != null)
            {
                errorText.Text = descriptor is { MinValue: int min, MaxValue: int max } && errorKey == "OptionsIntegerOutOfRange"
                    ? _language.Format(errorKey, min, max)
                    : _language[errorKey];
                errorText.IsVisible = true;
                return;
            }

            errorText.IsVisible = false;
            resetItem.IsEnabled = descriptor.IsModified(_settings);
            foreach (var refresh in _refreshRowBindings)
                refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errorText.Text = ex.Message;
            errorText.IsVisible = true;
        }
        finally
        {
            _updatingControls = false;
        }
    }

    private async Task ConfirmAndResetAllAsync()
    {
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "OptionsResetAllConfirm"));
        var yes = new Button { Name = "Yes", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        yes.Classes.Add("accent");
        yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutYes"));
        var no = new Button { Name = "No", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        no.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "ResetWindowLayoutNo"));

        var dialog = new Window
        {
            Name = "ResetAllSettingsDialog",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children =
                {
                    message,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { yes, no }
                    }
                }
            }
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(_language, "OptionsResetAllSettings"));
        yes.Click += (_, _) => dialog.Close(true);
        no.Click += (_, _) => dialog.Close(false);

        if (await dialog.ShowDialog<bool>(_owner))
        {
            try
            {
                _settings.ResetAll();
                RebuildTreeAndPage();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await ShowWriteErrorAsync(ex);
            }
        }
    }

    private async Task ShowWriteErrorAsync(Exception ex) =>
        await new ErrorDialog(_language["OptionsTabTitle"], _language["OptionsJsonSaveFailed"],
            [new OperationError(ex.Message)]).ShowDialog(_owner);

    private sealed record FilterItem(OptionsFilterMode Mode, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ChoiceItem(string Value, string Label)
    {
        public override string ToString() => Label;
    }
}
