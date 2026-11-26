using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Builds the Generate Scripts wizard (DLG-009 §4, §5, §7, §8).</summary>
internal static class GenerateScriptsWizard
{
    private static readonly Uri HelpUri =
        new("https://learn.microsoft.com/ssms/scripting/generate-and-publish-scripts-wizard");

    public static WizardWindow Create(
        Localizer language,
        SettingsStore settings,
        string serverName,
        string databaseName,
        IGenerateScriptsObjectCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(catalog);

        var model = new GenerateScriptsChooseObjectsModel(databaseName);
        var skipIntroduction = settings.Get(SettingsStore.GenerateScriptsSkipIntroduction);

        var introPage = new GenerateScriptsIntroductionPage(language, settings);
        var chooseObjectsPage = new GenerateScriptsChooseObjectsPage(language, model, catalog);
        var setOptionsPage = CreatePlaceholderPage(language, "GenerateScriptsSetOptionsPlaceholder");
        var summaryPage = new GenerateScriptsSummaryPage(language, serverName, model);

        var pages = new WizardPage[]
        {
            new(
                Title: language["GenerateScriptsStepIntroduction"],
                Content: introPage,
                IsValid: () => true,
                Instruction: language["GenerateScriptsIntroInstruction"],
                HelpUri: HelpUri),
            new(
                Title: language["GenerateScriptsStepChooseObjects"],
                Content: chooseObjectsPage,
                IsValid: () => model.CanProceed,
                Instruction: language["GenerateScriptsChooseObjectsInstruction"],
                HelpUri: HelpUri),
            new(
                Title: language["GenerateScriptsStepSetScriptingOptions"],
                Content: setOptionsPage,
                IsValid: () => true,
                Instruction: language["GenerateScriptsSetOptionsInstruction"],
                HelpUri: HelpUri),
            new(
                Title: language["GenerateScriptsStepSummary"],
                Content: summaryPage,
                IsValid: () => true,
                Instruction: language["GenerateScriptsSummaryInstruction"],
                HelpUri: HelpUri)
        };

        var wizard = new WizardWindow(
            title: language["GenerateScriptsTitle"],
            pages: pages,
            executionTitle: language["GenerateScriptsStepSaveScripts"],
            execute: (progress, _) =>
            {
                progress.Report(new WizardProgress(
                    100,
                    "generate-scripts-placeholder",
                    new WizardAction(language["GenerateScriptsSaveScriptsPlaceholder"], WizardActionStatus.Success)));
                return Task.CompletedTask;
            },
            executionHelp: HelpUri,
            initialStep: skipIntroduction ? 1 : 0);

        model.SelectionChanged += (_, _) => wizard.RefreshValidation();
        wizard.Closed += (_, _) => chooseObjectsPage.CancelPendingLoads();
        return wizard;
    }

    private static Control CreatePlaceholderPage(Localizer language, string messageKey)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, messageKey));
        return text;
    }
}

/// <summary>Introduction page for the Generate Scripts wizard (DLG-009 §4, §7 rule 2).</summary>
internal sealed class GenerateScriptsIntroductionPage : Grid
{
    public GenerateScriptsIntroductionPage(Localizer language, SettingsStore settings)
    {
        Name = "GenerateScriptsIntroductionPage";
        RowDefinitions = new RowDefinitions("*,Auto");
        Margin = new Thickness(0, 12, 0, 0);

        var description = new TextBlock { TextWrapping = TextWrapping.Wrap };
        description.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsIntroDescription"));

        var stepsHeader = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        stepsHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsIntroStepsHeader"));

        var stepsList = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(16, 4, 0, 0)
        };
        foreach (var stepKey in new[]
        {
            "GenerateScriptsIntroStep1",
            "GenerateScriptsIntroStep2",
            "GenerateScriptsIntroStep3",
            "GenerateScriptsIntroStep4"
        })
        {
            var stepText = new TextBlock { TextWrapping = TextWrapping.Wrap };
            stepText.Bind(TextBlock.TextProperty, LocExtension.Bind(language, stepKey));
            stepsList.Children.Add(stepText);
        }

        // Original vector illustration: [database] -> [script] (DLG-009 §4).
        var diagram = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 18, 0, 18),
            Padding = new Thickness(24, 14),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 18,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new PathIcon
                    {
                        Width = 34,
                        Height = 34,
                        Data = Geometry.Parse("M12 3C7.03 3 3 4.79 3 7v10c0 2.21 4.03 4 9 4s9-1.79 9-4V7c0-2.21-4.03-4-9-4zm0 2c3.87 0 7 1.12 7 2s-3.13 2-7 2-7-1.12-7-2 3.13-2 7-2zm0 14c-3.87 0-7-1.12-7-2v-2.23c1.61.78 4.18 1.23 7 1.23s5.39-.45 7-1.23V17c0 .88-3.13 2-7 2zm0-5c-3.87 0-7-1.12-7-2V9.77c1.61.78 4.18 1.23 7 1.23s5.39-.45 7-1.23V12c0 .88-3.13 2-7 2z")
                    },
                    new PathIcon
                    {
                        Width = 22,
                        Height = 22,
                        Data = Geometry.Parse("M4 11h12.17l-4.58-4.59L13 5l7 7-7 7-1.41-1.41L16.17 13H4v-2z")
                    },
                    new PathIcon
                    {
                        Width = 34,
                        Height = 34,
                        Data = Geometry.Parse("M6 2h9l5 5v15a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1zm8 1.5V8h4.5L14 3.5zM8 11h8v1.5H8V11zm0 3.5h8V16H8v-1.5zm0 3.5h5v1.5H8V18z")
                    }
                }
            }
        };
        diagram.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        diagram.Bind(Border.BackgroundProperty, new DynamicResourceExtension("SystemControlBackgroundAltMediumLowBrush"));

        var beginText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        beginText.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsIntroClickNext"));

        var body = new StackPanel
        {
            Spacing = 6,
            Children = { description, stepsHeader, stepsList, diagram, beginText }
        };

        var skipCheck = new CheckBox
        {
            Name = "GenerateScriptsSkipIntroduction",
            IsChecked = settings.Get(SettingsStore.GenerateScriptsSkipIntroduction),
            Margin = new Thickness(0, 12, 0, 0)
        };
        skipCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsIntroDoNotShowAgain"));
        skipCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsIntroDoNotShowAgain"));
        skipCheck.IsCheckedChanged += (_, _) =>
            settings.Set(SettingsStore.GenerateScriptsSkipIntroduction, skipCheck.IsChecked == true);

        Children.Add(new ScrollViewer { Content = body });
        Children.Add(skipCheck);
        SetRow(skipCheck, 1);
    }
}

/// <summary>Choose Objects page for the Generate Scripts wizard (DLG-009 §4, §5, §7, §8).</summary>
internal sealed class GenerateScriptsChooseObjectsPage : Grid
{
    private readonly Localizer _language;
    private readonly GenerateScriptsChooseObjectsModel _model;
    private readonly IGenerateScriptsObjectCatalog _catalog;
    private readonly RadioButton _entireDatabaseRadio;
    private readonly RadioButton _specificObjectsRadio;
    private readonly TreeView _tree;
    private readonly Button _selectAllButton;
    private readonly Button _deselectAllButton;
    private readonly TextBlock _statusText;
    private readonly Dictionary<GenerateScriptsObjectCategory, TreeViewItem> _categoryItems = [];
    private readonly Dictionary<GenerateScriptsObjectNode, CheckBox> _nodeCheckBoxes = [];
    private readonly CancellationTokenSource _lifetime = new();
    private bool _syncingCheckBoxes;
    private bool _loadStarted;

    public GenerateScriptsChooseObjectsPage(
        Localizer language,
        GenerateScriptsChooseObjectsModel model,
        IGenerateScriptsObjectCatalog catalog)
    {
        _language = language;
        _model = model;
        _catalog = catalog;

        Name = "GenerateScriptsChooseObjectsPage";
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto");
        Margin = new Thickness(0, 10, 0, 0);

        _entireDatabaseRadio = new RadioButton
        {
            Name = "GenerateScriptsEntireDatabase",
            GroupName = "GenerateScriptsScope",
            IsChecked = model.Mode == GenerateScriptsSelectionMode.EntireDatabase,
            Margin = new Thickness(0, 0, 0, 4)
        };
        _entireDatabaseRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsEntireDatabase"));
        _entireDatabaseRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsEntireDatabase"));
        _entireDatabaseRadio.IsCheckedChanged += (_, _) =>
        {
            if (_entireDatabaseRadio.IsChecked == true)
                _model.Mode = GenerateScriptsSelectionMode.EntireDatabase;
        };

        _specificObjectsRadio = new RadioButton
        {
            Name = "GenerateScriptsSpecificObjects",
            GroupName = "GenerateScriptsScope",
            IsChecked = model.Mode == GenerateScriptsSelectionMode.SpecificObjects,
            Margin = new Thickness(0, 0, 0, 8)
        };
        _specificObjectsRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsSpecificObjects"));
        _specificObjectsRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsSpecificObjects"));
        _specificObjectsRadio.IsCheckedChanged += (_, _) =>
        {
            if (_specificObjectsRadio.IsChecked == true)
                _model.Mode = GenerateScriptsSelectionMode.SpecificObjects;
        };

        _tree = new TreeView
        {
            Name = "GenerateScriptsObjectTree",
            MinHeight = 180
        };
        _tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsObjectTreeLabel"));
        _tree.KeyDown += OnTreeKeyDown;

        var treeBorder = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Child = _tree
        };
        treeBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        _selectAllButton = new Button
        {
            Name = "GenerateScriptsSelectAll",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _selectAllButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsSelectAll"));
        _selectAllButton.Click += (_, _) =>
        {
            _model.SelectAll();
            SyncAllCheckBoxes();
        };

        _deselectAllButton = new Button
        {
            Name = "GenerateScriptsDeselectAll",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _deselectAllButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsDeselectAll"));
        _deselectAllButton.Click += (_, _) =>
        {
            _model.DeselectAll();
            SyncAllCheckBoxes();
        };

        var actionsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { _selectAllButton, _deselectAllButton }
        };

        _statusText = new TextBlock
        {
            Name = "GenerateScriptsChooseObjectsStatus",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            IsVisible = false
        };

        Children.Add(_entireDatabaseRadio);
        Children.Add(_specificObjectsRadio);
        Children.Add(treeBorder);
        Children.Add(actionsRow);
        Children.Add(_statusText);

        SetRow(_entireDatabaseRadio, 0);
        SetRow(_specificObjectsRadio, 1);
        SetRow(treeBorder, 2);
        SetRow(actionsRow, 3);
        SetRow(_statusText, 4);

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(GenerateScriptsChooseObjectsModel.Mode)
                or nameof(GenerateScriptsChooseObjectsModel.IsSpecificObjectsMode))
            {
                UpdateEnabledState();
            }
            else if (args.PropertyName == nameof(GenerateScriptsChooseObjectsModel.LoadError))
            {
                UpdateStatusText();
            }
        };

        AttachedToVisualTree += (_, _) =>
        {
            if (!_loadStarted)
            {
                _loadStarted = true;
                _ = LoadCategoriesAsync();
            }
        };

        UpdateEnabledState();
    }

    internal GenerateScriptsChooseObjectsModel Model => _model;

    public void CancelPendingLoads()
    {
        if (!_lifetime.IsCancellationRequested)
            _lifetime.Cancel();
    }

    private void UpdateEnabledState()
    {
        var specific = _model.IsSpecificObjectsMode;
        _tree.IsEnabled = specific;
        _selectAllButton.IsEnabled = specific && _model.Categories.Count > 0;
        _deselectAllButton.IsEnabled = specific && _model.Categories.Count > 0;
    }

    private void UpdateStatusText()
    {
        if (!string.IsNullOrWhiteSpace(_model.LoadError))
        {
            _statusText.Text = _model.LoadError;
            _statusText.IsVisible = true;
        }
        else if (_model.IsLoadingCategories)
        {
            _statusText.Text = _language["GenerateScriptsLoadingObjects"];
            _statusText.IsVisible = true;
        }
        else
        {
            _statusText.Text = string.Empty;
            _statusText.IsVisible = false;
        }
    }

    private async Task LoadCategoriesAsync()
    {
        UpdateStatusText();
        try
        {
            await _model.LoadCategoriesAsync(_catalog, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        RebuildCategoryTree();
        UpdateEnabledState();
        UpdateStatusText();
    }

    private void RebuildCategoryTree()
    {
        _tree.Items.Clear();
        _categoryItems.Clear();
        _nodeCheckBoxes.Clear();

        foreach (var categoryNode in _model.Categories)
        {
            var categoryItem = CreateCategoryTreeItem(categoryNode);
            _categoryItems[categoryNode.Category] = categoryItem;
            _tree.Items.Add(categoryItem);
        }
    }

    private TreeViewItem CreateCategoryTreeItem(GenerateScriptsObjectNode categoryNode)
    {
        var label = _language[GenerateScriptsObjectCategories.GetLabelKey(categoryNode.Category)];
        var checkBox = new TriStateCheckBox
        {
            Name = $"GenerateScriptsCategoryCheck_{categoryNode.Category}",
            Content = label,
            IsChecked = categoryNode.IsChecked
        };
        AutomationProperties.SetName(checkBox, label);
        checkBox.UserToggled += (_, newState) =>
        {
            if (_syncingCheckBoxes)
                return;
            _model.SetChecked(categoryNode, newState);
            SyncAllCheckBoxes();
        };
        _nodeCheckBoxes[categoryNode] = checkBox;

        var item = new TreeViewItem
        {
            Name = $"GenerateScriptsCategory_{categoryNode.Category}",
            Header = checkBox,
            Tag = categoryNode
        };

        // Placeholder child so the expander chevron is shown before lazy load (DLG-009 §7 rule 3).
        var loadingItem = new TreeViewItem
        {
            Header = new TextBlock { Text = _language["GenerateScriptsLoadingObjects"] },
            IsEnabled = false
        };
        item.Items.Add(loadingItem);

        item.PropertyChanged += (_, args) =>
        {
            if (args.Property == TreeViewItem.IsExpandedProperty && item.IsExpanded)
            {
                categoryNode.IsExpanded = true;
                if (!categoryNode.ChildrenLoaded && !categoryNode.IsLoading)
                    _ = LoadCategoryChildrenAsync(categoryNode, item);
            }
            else if (args.Property == TreeViewItem.IsExpandedProperty && !item.IsExpanded)
            {
                categoryNode.IsExpanded = false;
            }
        };

        return item;
    }

    private async Task LoadCategoryChildrenAsync(GenerateScriptsObjectNode categoryNode, TreeViewItem categoryItem)
    {
        try
        {
            await _model.LoadCategoryChildrenAsync(categoryNode, _catalog, _lifetime.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        categoryItem.Items.Clear();
        foreach (var childNode in categoryNode.Children)
        {
            var checkBox = new CheckBox
            {
                Name = $"GenerateScriptsObjectCheck_{childNode.DisplayName}",
                Content = childNode.DisplayName,
                IsChecked = childNode.IsChecked == true
            };
            AutomationProperties.SetName(checkBox, childNode.DisplayName);
            checkBox.IsCheckedChanged += (_, _) =>
            {
                if (_syncingCheckBoxes)
                    return;
                _model.SetChecked(childNode, checkBox.IsChecked == true);
                SyncAllCheckBoxes();
            };
            _nodeCheckBoxes[childNode] = checkBox;

            var childItem = new TreeViewItem
            {
                Name = $"GenerateScriptsObject_{childNode.DisplayName}",
                Header = checkBox,
                Tag = childNode
            };
            categoryItem.Items.Add(childItem);
        }

        SyncAllCheckBoxes();
        UpdateStatusText();
    }

    private void SyncAllCheckBoxes()
    {
        _syncingCheckBoxes = true;
        try
        {
            foreach (var (node, checkBox) in _nodeCheckBoxes)
                checkBox.IsChecked = node.IsChecked;
        }
        finally
        {
            _syncingCheckBoxes = false;
        }
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_model.IsSpecificObjectsMode || _tree.SelectedItem is not TreeViewItem { Tag: GenerateScriptsObjectNode node } item)
            return;

        if (e.Key == Key.Space)
        {
            _model.ToggleChecked(node);
            SyncAllCheckBoxes();
            e.Handled = true;
        }
        else if (e.Key == Key.Multiply || (e.Key == Key.D8 && e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
        {
            if (node.IsCategory)
            {
                item.IsExpanded = true;
                e.Handled = true;
            }
        }
    }

    /// <summary>Tri-state CheckBox whose user click toggles strictly between checked and unchecked
    /// (indeterminate is reserved for partial child selection).</summary>
    private sealed class TriStateCheckBox : CheckBox
    {
        public TriStateCheckBox()
        {
            IsThreeState = true;
        }

        protected override Type StyleKeyOverride => typeof(CheckBox);

        public event EventHandler<bool>? UserToggled;

        protected override void Toggle()
        {
            var next = IsChecked != true;
            IsChecked = next;
            UserToggled?.Invoke(this, next);
        }
    }
}

/// <summary>Summary preview page showing source database and selected objects (DLG-009 §4).</summary>
internal sealed class GenerateScriptsSummaryPage : Border
{
    private readonly Localizer _language;
    private readonly string _serverName;
    private readonly GenerateScriptsChooseObjectsModel _model;
    private readonly TreeView _summaryTree;

    public GenerateScriptsSummaryPage(
        Localizer language,
        string serverName,
        GenerateScriptsChooseObjectsModel model)
    {
        _language = language;
        _serverName = serverName;
        _model = model;

        Name = "GenerateScriptsSummaryPage";
        BorderThickness = new Thickness(1);
        Margin = new Thickness(0, 10, 0, 0);
        Padding = new Thickness(6);
        this.Bind(BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        _summaryTree = new TreeView { Name = "GenerateScriptsSummaryTree" };
        _summaryTree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsStepSummary"));
        Child = _summaryTree;

        AttachedToVisualTree += (_, _) => RebuildSummary();
        model.SelectionChanged += (_, _) => RebuildSummary();
        RebuildSummary();
    }

    private void RebuildSummary()
    {
        _summaryTree.Items.Clear();

        var snapshot = _model.CreateSnapshot();
        var selectedObjectsText = snapshot.Mode == GenerateScriptsSelectionMode.EntireDatabase
            ? _language["GenerateScriptsSummaryEntireDatabase"]
            : BuildSpecificObjectsSummary(snapshot);

        var sourceItem = new TreeViewItem
        {
            Header = _language["GenerateScriptsSummarySource"],
            IsExpanded = true
        };
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryServer"], _serverName)
        });
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryDatabase"], snapshot.DatabaseName)
        });
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummarySelectedObjects"], selectedObjectsText)
        });

        _summaryTree.Items.Add(sourceItem);
    }

    private string BuildSpecificObjectsSummary(GenerateScriptsSelectionSnapshot snapshot)
    {
        var parts = new List<string>();
        foreach (var category in snapshot.UnloadedCheckedCategories)
            parts.Add(_language[GenerateScriptsObjectCategories.GetLabelKey(category)]);
        foreach (var item in snapshot.CheckedObjects)
            parts.Add(item.DisplayName);

        return parts.Count == 0
            ? _language["GenerateScriptsSummaryNone"]
            : string.Join(", ", parts);
    }
}
