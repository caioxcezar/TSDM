using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Holds the live models for a Generate Scripts wizard instance so Summary, execution
/// (D-36/D-37), and tests can read the preserved object selection and scripting options.</summary>
internal sealed record GenerateScriptsWizardContext(
    GenerateScriptsChooseObjectsModel ChooseObjects,
    GenerateScriptsOptionsModel Options);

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
        IGenerateScriptsObjectCatalog catalog,
        ServerFacts? serverFacts = null,
        IGenerateScriptsGenerator? generator = null,
        Func<string, CancellationToken, Task>? openInQueryWindow = null,
        Func<string, Task>? copyToClipboard = null,
        long maxInMemoryScriptBytes = GenerateScriptsScriptSizeLimitException.DefaultLimitBytes)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(catalog);

        var model = new GenerateScriptsChooseObjectsModel(databaseName);
        var sourceTarget = GenerateScriptsSourceTargetInfo.FromServerFacts(serverFacts);
        var optionsModel = new GenerateScriptsOptionsModel(model.Mode, sourceTarget);
        var skipIntroduction = settings.Get(SettingsStore.GenerateScriptsSkipIntroduction);

        WizardWindow? wizard = null;
        var introPage = new GenerateScriptsIntroductionPage(language, settings);
        var chooseObjectsPage = new GenerateScriptsChooseObjectsPage(language, model, catalog);
        var setOptionsPage = new GenerateScriptsSetOptionsPage(language, optionsModel, () => wizard!);
        var summaryPage = new GenerateScriptsSummaryPage(language, serverName, model, optionsModel);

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
                IsValid: () => optionsModel.CanProceed,
                Instruction: language["GenerateScriptsSetOptionsInstruction"],
                HelpUri: HelpUri),
            new(
                Title: language["GenerateScriptsStepSummary"],
                Content: summaryPage,
                IsValid: () => model.CanProceed && optionsModel.CanProceed,
                Instruction: language["GenerateScriptsSummaryInstruction"],
                HelpUri: HelpUri)
        };

        wizard = new WizardWindow(
            title: language["GenerateScriptsTitle"],
            pages: pages,
            executionTitle: language["GenerateScriptsStepSaveScripts"],
            // DLG-009 §7 rule 4: Next from Summary starts generation on the Save Scripts page.
            execute: (progress, token) => GenerateScriptsExecution.RunAsync(
                language,
                generator,
                model.CreateSnapshot(),
                optionsModel.CreateSnapshot(),
                openInQueryWindow,
                copyToClipboard ?? (Func<string, Task>)(text => wizard!.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask),
                progress,
                token,
                maxInMemoryScriptBytes),
            executionHelp: HelpUri,
            initialStep: skipIntroduction ? 1 : 0)
        {
            Tag = new GenerateScriptsWizardContext(model, optionsModel)
        };

        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(GenerateScriptsChooseObjectsModel.Mode))
                optionsModel.UpdateSelectionMode(model.Mode);
        };
        model.SelectionChanged += (_, _) => wizard.RefreshValidation();
        optionsModel.OptionsChanged += (_, _) => wizard.RefreshValidation();
        wizard.Closed += (_, _) => chooseObjectsPage.CancelPendingLoads();
        return wizard;
    }
}

/// <summary>Runs Generate Scripts generation and delivers the script on the Save Scripts page
/// (DLG-009 §4 Save Scripts, §7 rules 4–10).</summary>
internal static class GenerateScriptsExecution
{
    private const string ListActionId = "generate-scripts-list";
    private const string TargetActionId = "generate-scripts-target";
    private const int ListPercent = 5;
    private const int ObjectsPercent = 90;

    public static async Task RunAsync(
        Localizer language,
        IGenerateScriptsGenerator? generator,
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        Func<string, CancellationToken, Task>? openInQueryWindow,
        Func<string, Task> copyToClipboard,
        IProgress<WizardProgress> progress,
        CancellationToken cancellationToken,
        long maxInMemoryScriptBytes = GenerateScriptsScriptSizeLimitException.DefaultLimitBytes)
    {
        ArgumentNullException.ThrowIfNull(generator);

        string listName = string.Format(
            CultureInfo.CurrentCulture,
            language["GenerateScriptsActionGettingObjects"],
            selection.DatabaseName);
        progress.Report(new WizardProgress(0, ListActionId, new WizardAction(listName, WizardActionStatus.InProgress)));

        string targetKey = options.Target switch
        {
            GenerateScriptsTargetKind.NewQueryWindow => "GenerateScriptsActionSaveToNewQueryWindow",
            GenerateScriptsTargetKind.Clipboard => "GenerateScriptsActionSaveToClipboard",
            _ => "GenerateScriptsActionSaveToFile"
        };
        string targetName = language[targetKey];

        var reporter = new GenerationReporter(language, progress, listName);
        using IGenerateScriptsSink sink = options.Target == GenerateScriptsTargetKind.ScriptFile
            ? new GenerateScriptsFileSink(options)
            : new GenerateScriptsInMemorySink(maxInMemoryScriptBytes);

        try
        {
            await generator.GenerateToSinkAsync(selection, options, sink, reporter, cancellationToken);
        }
        catch (GenerateScriptsException exception)
        {
            // DLG-009 §7 rule 8: the run stops at the first failing object, which shows Error,
            // and nothing is delivered to the target.
            sink.Abort();
            reporter.Fail(exception);
            return;
        }
        catch (OperationCanceledException)
        {
            // DLG-009 §7 rule 9: partial files remain on cancel.
            await sink.CommitPartialAsync();
            throw;
        }
        catch (Exception exception) when (exception is GenerateScriptsScriptSizeLimitException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            // DLG-009 §7 rules 7, 10: target failures (such as the 50 MB in-memory limit or
            // existing file with Overwrite off) abort delivery and report Error on the target row.
            sink.Abort();
            reporter.FinishList();
            reporter.FailInProgressObject(exception.Message);
            progress.Report(new WizardProgress(100, TargetActionId, new WizardAction(
                targetName,
                WizardActionStatus.Error,
                [new OperationError(exception.Message)])));
            return;
        }

        reporter.FinishList();

        progress.Report(new WizardProgress(ObjectsPercent, TargetActionId,
            new WizardAction(targetName, WizardActionStatus.InProgress)));
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (options.Target)
            {
                case GenerateScriptsTargetKind.NewQueryWindow:
                    ArgumentNullException.ThrowIfNull(openInQueryWindow);
                    await openInQueryWindow(((GenerateScriptsInMemorySink)sink).GetText(), cancellationToken);
                    break;
                case GenerateScriptsTargetKind.Clipboard:
                    await copyToClipboard(((GenerateScriptsInMemorySink)sink).GetText());
                    break;
                default:
                    await sink.CompleteAsync(cancellationToken);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            await sink.CommitPartialAsync();
            throw;
        }
        catch (Exception exception) when (exception is GenerateScriptsScriptSizeLimitException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            // DLG-009 §4 Save Scripts: a failed delivery shows Error on its row.
            sink.Abort();
            progress.Report(new WizardProgress(100, TargetActionId, new WizardAction(
                targetName,
                WizardActionStatus.Error,
                [new OperationError(exception.Message)])));
            return;
        }
        progress.Report(new WizardProgress(100, TargetActionId, new WizardAction(targetName, WizardActionStatus.Success)));
    }

    /// <summary>Maps generation progress to Save Scripts rows: one Getting the list row, then one
    /// Preparing row per object (DLG-009 §4).</summary>
    private sealed class GenerationReporter(Localizer language, IProgress<WizardProgress> progress, string listName)
        : IProgress<GenerateScriptsGenerationProgress>
    {
        private int _currentIndex = -1;
        private int _total;
        private string? _currentName;
        private bool _objectInProgress;
        private bool _listDone;

        public void Report(GenerateScriptsGenerationProgress value)
        {
            if (value.Stage != GenerateScriptsGenerationStage.PreparingObject)
                return;

            FinishList();
            _currentIndex = value.Index;
            _total = value.Total;
            _currentName = value.DisplayName;
            var unit = value.Unit;
            _objectInProgress = unit is null;
            var status = unit is null
                ? WizardActionStatus.InProgress
                : unit.Failed ? WizardActionStatus.Error : WizardActionStatus.Success;
            IReadOnlyList<OperationError>? errors = unit?.Error is { } error ? [new OperationError(error)] : null;
            progress.Report(new WizardProgress(
                Percent(unit is null ? value.Index : value.Index + 1),
                ObjectActionId(value.Index),
                new WizardAction(PreparingName(value.DisplayName), status, errors)));
        }

        public void FinishList()
        {
            if (_listDone)
                return;
            _listDone = true;
            progress.Report(new WizardProgress(ListPercent, ListActionId,
                new WizardAction(listName, WizardActionStatus.Success)));
        }

        public void Fail(GenerateScriptsException exception)
        {
            var errors = new[] { new OperationError(exception.Message) };
            _objectInProgress = false;
            if (_currentIndex < 0)
            {
                progress.Report(new WizardProgress(100, ListActionId,
                    new WizardAction(listName, WizardActionStatus.Error, errors)));
                return;
            }
            progress.Report(new WizardProgress(
                Percent(_currentIndex + 1),
                ObjectActionId(_currentIndex),
                new WizardAction(PreparingName(_currentName ?? exception.ObjectName), WizardActionStatus.Error, errors)));
        }

        public void FailInProgressObject(string message)
        {
            if (!_objectInProgress || _currentIndex < 0)
                return;
            _objectInProgress = false;
            progress.Report(new WizardProgress(
                Percent(_currentIndex + 1),
                ObjectActionId(_currentIndex),
                new WizardAction(PreparingName(_currentName), WizardActionStatus.Error, [new OperationError(message)])));
        }

        private int Percent(int done) =>
            _total <= 0 ? ListPercent : ListPercent + (ObjectsPercent - ListPercent) * done / _total;

        private static string ObjectActionId(int index) =>
            string.Create(CultureInfo.InvariantCulture, $"generate-scripts-object-{index}");

        private string PreparingName(string? displayName) =>
            string.Format(CultureInfo.CurrentCulture, language["GenerateScriptsActionPreparing"], displayName);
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

/// <summary>Set Scripting Options page for the Generate Scripts wizard (DLG-009 §4, §5, §10).
/// Omits "Save as notebook" per DLG-009 #13 / OQ-039.</summary>
internal sealed class GenerateScriptsSetOptionsPage : Border
{
    private readonly Localizer _language;
    private readonly GenerateScriptsOptionsModel _model;
    private readonly Func<Window> _ownerProvider;
    private readonly RadioButton _saveAsFileRadio;
    private readonly RadioButton _singleFileRadio;
    private readonly RadioButton _oneFilePerObjectRadio;
    private readonly TextBlock _pathLabel;
    private readonly TextBox _pathBox;
    private readonly Button _browseButton;
    private readonly CheckBox _overwriteCheck;
    private readonly RadioButton _utf8Radio;
    private readonly RadioButton _unicodeRadio;
    private readonly RadioButton _ansiRadio;
    private readonly RadioButton _clipboardRadio;
    private readonly RadioButton _newQueryWindowRadio;
    private readonly Button _advancedButton;
    private readonly Control _fileOptionsPanel;
    private bool _syncing;

    public GenerateScriptsSetOptionsPage(
        Localizer language,
        GenerateScriptsOptionsModel model,
        Func<Window> ownerProvider)
    {
        _language = language;
        _model = model;
        _ownerProvider = ownerProvider;

        Name = "GenerateScriptsSetOptionsPage";
        BorderThickness = new Thickness(1);
        Margin = new Thickness(0, 10, 0, 0);
        Padding = new Thickness(12);
        this.Bind(BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        _saveAsFileRadio = new RadioButton
        {
            Name = "GenerateScriptsTargetFile",
            GroupName = "GenerateScriptsTarget",
            VerticalAlignment = VerticalAlignment.Center
        };
        _saveAsFileRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsSaveAsScriptFile"));
        _saveAsFileRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsSaveAsScriptFile"));
        _saveAsFileRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _saveAsFileRadio.IsChecked == true)
                _model.Target = GenerateScriptsTargetKind.ScriptFile;
        };

        _advancedButton = new Button
        {
            Name = "GenerateScriptsAdvanced",
            MinWidth = 96,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _advancedButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsAdvancedButton"));
        _advancedButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsAdvancedButton"));
        _advancedButton.Click += async (_, _) => await OpenAdvancedDialogAsync();

        var fileHeaderRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { _saveAsFileRadio, _advancedButton }
        };
        Grid.SetColumn(_advancedButton, 1);

        var filesToGenerateLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        filesToGenerateLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsFilesToGenerate"));

        _singleFileRadio = new RadioButton
        {
            Name = "GenerateScriptsSingleFile",
            GroupName = "GenerateScriptsFileMode"
        };
        _singleFileRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsSingleFile"));
        _singleFileRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsSingleFile"));
        _singleFileRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _singleFileRadio.IsChecked == true)
                _model.FileMode = GenerateScriptsFileMode.SingleFile;
        };

        _oneFilePerObjectRadio = new RadioButton
        {
            Name = "GenerateScriptsOneFilePerObject",
            GroupName = "GenerateScriptsFileMode"
        };
        _oneFilePerObjectRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsOneFilePerObject"));
        _oneFilePerObjectRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsOneFilePerObject"));
        _oneFilePerObjectRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _oneFilePerObjectRadio.IsChecked == true)
                _model.FileMode = GenerateScriptsFileMode.OneFilePerObject;
        };

        var fileModeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("140,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            RowSpacing = 4,
            Children = { filesToGenerateLabel, _singleFileRadio, _oneFilePerObjectRadio }
        };
        Grid.SetColumn(_singleFileRadio, 1);
        Grid.SetRow(_oneFilePerObjectRadio, 1);
        Grid.SetColumn(_oneFilePerObjectRadio, 1);

        _pathLabel = new TextBlock
        {
            Name = "GenerateScriptsPathLabel",
            VerticalAlignment = VerticalAlignment.Center
        };

        _pathBox = new TextBox
        {
            Name = "GenerateScriptsPathBox",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _pathBox.TextChanged += (_, _) =>
        {
            if (!_syncing)
                _model.CurrentPath = _pathBox.Text ?? string.Empty;
        };

        _browseButton = new Button
        {
            Name = "GenerateScriptsBrowse",
            MinWidth = 34,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _browseButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsBrowseButton"));
        _browseButton.Click += async (_, _) => await BrowsePathAsync();

        var pathGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("140,*,Auto"),
            ColumnSpacing = 6,
            Children = { _pathLabel, _pathBox, _browseButton }
        };
        Grid.SetColumn(_pathBox, 1);
        Grid.SetColumn(_browseButton, 2);

        _overwriteCheck = new CheckBox
        {
            Name = "GenerateScriptsOverwriteExistingFile"
        };
        _overwriteCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsOverwriteExistingFile"));
        _overwriteCheck.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsOverwriteExistingFile"));
        _overwriteCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
                _model.OverwriteExistingFile = _overwriteCheck.IsChecked == true;
        };

        var saveAsLabel = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        saveAsLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsSaveAsLabel"));

        _utf8Radio = new RadioButton
        {
            Name = "GenerateScriptsEncodingUtf8",
            GroupName = "GenerateScriptsEncoding"
        };
        _utf8Radio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsEncodingUtf8"));
        _utf8Radio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsEncodingUtf8"));
        _utf8Radio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _utf8Radio.IsChecked == true)
                _model.Encoding = GenerateScriptsFileEncoding.Utf8;
        };

        _unicodeRadio = new RadioButton
        {
            Name = "GenerateScriptsEncodingUnicode",
            GroupName = "GenerateScriptsEncoding"
        };
        _unicodeRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsEncodingUnicode"));
        _unicodeRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsEncodingUnicode"));
        _unicodeRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _unicodeRadio.IsChecked == true)
                _model.Encoding = GenerateScriptsFileEncoding.Unicode;
        };

        _ansiRadio = new RadioButton
        {
            Name = "GenerateScriptsEncodingAnsi",
            GroupName = "GenerateScriptsEncoding"
        };
        _ansiRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsEncodingAnsi"));
        _ansiRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsEncodingAnsi"));
        _ansiRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _ansiRadio.IsChecked == true)
                _model.Encoding = GenerateScriptsFileEncoding.Ansi;
        };

        var encodingRadios = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children = { _utf8Radio, _unicodeRadio, _ansiRadio }
        };

        var encodingGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("140,*"),
            Children = { saveAsLabel, encodingRadios }
        };
        Grid.SetColumn(encodingRadios, 1);

        _fileOptionsPanel = new StackPanel
        {
            Name = "GenerateScriptsFileOptionsPanel",
            Margin = new Thickness(24, 6, 0, 10),
            Spacing = 10,
            Children = { fileModeGrid, pathGrid, _overwriteCheck, encodingGrid }
        };

        _clipboardRadio = new RadioButton
        {
            Name = "GenerateScriptsTargetClipboard",
            GroupName = "GenerateScriptsTarget"
        };
        _clipboardRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsSaveToClipboard"));
        _clipboardRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsSaveToClipboard"));
        _clipboardRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _clipboardRadio.IsChecked == true)
                _model.Target = GenerateScriptsTargetKind.Clipboard;
        };

        _newQueryWindowRadio = new RadioButton
        {
            Name = "GenerateScriptsTargetNewQueryWindow",
            GroupName = "GenerateScriptsTarget"
        };
        _newQueryWindowRadio.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "GenerateScriptsOpenInNewQueryWindow"));
        _newQueryWindowRadio.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsOpenInNewQueryWindow"));
        _newQueryWindowRadio.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && _newQueryWindowRadio.IsChecked == true)
                _model.Target = GenerateScriptsTargetKind.NewQueryWindow;
        };

        Child = new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    fileHeaderRow,
                    _fileOptionsPanel,
                    _clipboardRadio,
                    _newQueryWindowRadio
                }
            }
        };

        _model.OptionsChanged += (_, _) => SyncFromModel();
        SyncFromModel();
    }

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>>? PickSaveFile { get; set; }
    internal Func<FolderPickerOpenOptions, Task<IReadOnlyList<IStorageFolder>>>? PickFolder { get; set; }

    private void SyncFromModel()
    {
        _syncing = true;
        try
        {
            _saveAsFileRadio.IsChecked = _model.Target == GenerateScriptsTargetKind.ScriptFile;
            _clipboardRadio.IsChecked = _model.Target == GenerateScriptsTargetKind.Clipboard;
            _newQueryWindowRadio.IsChecked = _model.Target == GenerateScriptsTargetKind.NewQueryWindow;

            var fileTarget = _model.IsFileTarget;
            _fileOptionsPanel.IsEnabled = fileTarget;
            _singleFileRadio.IsEnabled = fileTarget;
            _oneFilePerObjectRadio.IsEnabled = fileTarget;
            _pathBox.IsEnabled = fileTarget;
            _browseButton.IsEnabled = fileTarget;
            _overwriteCheck.IsEnabled = fileTarget;
            _utf8Radio.IsEnabled = fileTarget;
            _unicodeRadio.IsEnabled = fileTarget;
            _ansiRadio.IsEnabled = fileTarget;

            _singleFileRadio.IsChecked = _model.FileMode == GenerateScriptsFileMode.SingleFile;
            _oneFilePerObjectRadio.IsChecked = _model.FileMode == GenerateScriptsFileMode.OneFilePerObject;

            var labelText = _model.IsOneFilePerObject
                ? _language["GenerateScriptsDirectoryNameLabel"]
                : _language["GenerateScriptsFileNameLabel"];
            _pathLabel.Text = labelText;
            AutomationProperties.SetName(_pathBox, labelText);
            AutomationProperties.SetName(
                _browseButton,
                _language[_model.IsOneFilePerObject
                    ? "GenerateScriptsBrowseDirectoryName"
                    : "GenerateScriptsBrowseFileName"]);

            if (!string.Equals(_pathBox.Text ?? string.Empty, _model.CurrentPath, StringComparison.Ordinal))
                _pathBox.Text = _model.CurrentPath;

            _overwriteCheck.IsChecked = _model.OverwriteExistingFile;

            _utf8Radio.IsChecked = _model.Encoding == GenerateScriptsFileEncoding.Utf8;
            _unicodeRadio.IsChecked = _model.Encoding == GenerateScriptsFileEncoding.Unicode;
            _ansiRadio.IsChecked = _model.Encoding == GenerateScriptsFileEncoding.Ansi;
        }
        finally
        {
            _syncing = false;
        }
    }

    private async Task BrowsePathAsync()
    {
        var owner = _ownerProvider();
        if (_model.IsOneFilePerObject)
        {
            var picker = PickFolder ?? owner.StorageProvider.OpenFolderPickerAsync;
            var folders = await picker(new FolderPickerOpenOptions
            {
                Title = _language["GenerateScriptsSelectFolderDialogTitle"],
                AllowMultiple = false
            });
            var folder = folders.FirstOrDefault();
            var localPath = folder?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
                _model.DirectoryPath = localPath;
        }
        else
        {
            var picker = PickSaveFile ?? owner.StorageProvider.SaveFilePickerAsync;
            var file = await picker(new FilePickerSaveOptions
            {
                Title = _language["GenerateScriptsSaveFileDialogTitle"],
                SuggestedFileName = Path.GetFileName(_model.SingleFilePath),
                DefaultExtension = "sql",
                FileTypeChoices =
                [
                    new FilePickerFileType("SQL Files") { Patterns = ["*.sql"] },
                    FilePickerFileTypes.All
                ]
            });
            var localPath = file?.TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(localPath))
                _model.SingleFilePath = localPath;
        }
    }

    private async Task OpenAdvancedDialogAsync()
    {
        var owner = _ownerProvider();
        var dialog = new GenerateScriptsAdvancedOptionsDialog(_language, _model)
        {
            RequestedThemeVariant = owner.RequestedThemeVariant
        };
        await dialog.ShowDialog(owner);
    }
}

/// <summary>Modal Advanced Scripting Options dialog embedding <see cref="PropertyGrid"/>
/// with the General and Table/View Options categories (DLG-009 §4, §5, §7 rule 12).</summary>
internal sealed class GenerateScriptsAdvancedOptionsDialog : Window
{
    private readonly GenerateScriptsOptionsModel _model;
    private readonly GenerateScriptsAdvancedOptions _workingBaseline;
    private readonly IReadOnlyList<PropertyGridEntry> _entries;

    public GenerateScriptsAdvancedOptionsDialog(
        Localizer language,
        GenerateScriptsOptionsModel model)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(model);

        _model = model;
        _workingBaseline = model.Advanced;
        _entries = model.BuildAdvancedEntries(key => language[key], _workingBaseline);

        Name = "GenerateScriptsAdvancedOptionsDialog";
        Title = language["GenerateScriptsAdvancedDialogTitle"];
        Width = 540;
        Height = 520;
        MinWidth = 420;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var caption = new TextBlock
        {
            Name = "GenerateScriptsAdvancedCaption",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        };
        caption.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "GenerateScriptsAdvancedDialogCaption"));

        // Pass settings: null because DLG-009 §7 rule 12 specifies wizard advanced options are not persisted.
        Grid = new PropertyGrid(language, settings: null)
        {
            Name = "GenerateScriptsAdvancedPropertyGrid"
        };
        Grid.SetProperties(_entries);

        var okButton = new Button
        {
            Name = "GenerateScriptsAdvancedOk",
            IsDefault = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        okButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        okButton.Click += (_, _) =>
        {
            _model.Advanced = GenerateScriptsOptionsModel.FromAdvancedEntries(_entries, _workingBaseline);
            Close(true);
        };

        var cancelButton = new Button
        {
            Name = "GenerateScriptsAdvancedCancel",
            IsCancel = true,
            MinWidth = 84,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        cancelButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "WizardCancel"));
        cancelButton.Click += (_, _) => Close(false);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0),
            Children = { okButton, cancelButton }
        };

        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Margin = new Thickness(12),
            Children = { caption, Grid, buttons }
        };
        Avalonia.Controls.Grid.SetRow(Grid, 1);
        Avalonia.Controls.Grid.SetRow(buttons, 2);

        Content = layout;
    }

    internal PropertyGrid Grid { get; }
    internal IReadOnlyList<PropertyGridEntry> Entries => _entries;
}

/// <summary>Summary preview page showing source database, target, and preserved scripting options
/// (DLG-009 §4).</summary>
internal sealed class GenerateScriptsSummaryPage : Border
{
    private readonly Localizer _language;
    private readonly string _serverName;
    private readonly GenerateScriptsChooseObjectsModel _selectionModel;
    private readonly GenerateScriptsOptionsModel _optionsModel;
    private readonly TreeView _summaryTree;

    public GenerateScriptsSummaryPage(
        Localizer language,
        string serverName,
        GenerateScriptsChooseObjectsModel selectionModel,
        GenerateScriptsOptionsModel optionsModel)
    {
        _language = language;
        _serverName = serverName;
        _selectionModel = selectionModel;
        _optionsModel = optionsModel;

        Name = "GenerateScriptsSummaryPage";
        BorderThickness = new Thickness(1);
        Margin = new Thickness(0, 10, 0, 0);
        Padding = new Thickness(6);
        this.Bind(BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        _summaryTree = new TreeView { Name = "GenerateScriptsSummaryTree" };
        _summaryTree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GenerateScriptsStepSummary"));
        Child = _summaryTree;

        AttachedToVisualTree += (_, _) => RebuildSummary();
        selectionModel.SelectionChanged += (_, _) => RebuildSummary();
        optionsModel.OptionsChanged += (_, _) => RebuildSummary();
        RebuildSummary();
    }

    private void RebuildSummary()
    {
        _summaryTree.Items.Clear();

        var selection = _selectionModel.CreateSnapshot();
        var options = _optionsModel.CreateSnapshot();

        // Source node (expanded)
        var selectedObjectsText = selection.Mode == GenerateScriptsSelectionMode.EntireDatabase
            ? _language["GenerateScriptsSummaryEntireDatabase"]
            : BuildSpecificObjectsSummary(selection);

        var sourceItem = new TreeViewItem
        {
            Name = "GenerateScriptsSummarySourceNode",
            Header = _language["GenerateScriptsSummarySource"],
            IsExpanded = true
        };
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryServer"], _serverName)
        });
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryDatabase"], selection.DatabaseName)
        });
        sourceItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummarySelectedObjects"], selectedObjectsText)
        });
        _summaryTree.Items.Add(sourceItem);

        // Target node (expanded)
        var targetItem = new TreeViewItem
        {
            Name = "GenerateScriptsSummaryTargetNode",
            Header = _language["GenerateScriptsSummaryTarget"],
            IsExpanded = true
        };
        var destinationText = options.Target switch
        {
            GenerateScriptsTargetKind.ScriptFile when options.FileMode == GenerateScriptsFileMode.OneFilePerObject =>
                _language["GenerateScriptsSummaryDestFilePerObject"],
            GenerateScriptsTargetKind.ScriptFile =>
                _language["GenerateScriptsSummaryDestFileSingle"],
            GenerateScriptsTargetKind.Clipboard =>
                _language["GenerateScriptsSummaryDestClipboard"],
            GenerateScriptsTargetKind.NewQueryWindow =>
                _language["GenerateScriptsSummaryDestNewQueryWindow"],
            _ => _language["GenerateScriptsSummaryDestFileSingle"]
        };
        targetItem.Items.Add(new TreeViewItem
        {
            Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryDestination"], destinationText)
        });

        if (options.Target == GenerateScriptsTargetKind.ScriptFile)
        {
            var pathKey = options.FileMode == GenerateScriptsFileMode.OneFilePerObject
                ? "GenerateScriptsSummaryDirectoryName"
                : "GenerateScriptsSummaryFileName";
            targetItem.Items.Add(new TreeViewItem
            {
                Header = string.Format(CultureInfo.CurrentCulture, _language[pathKey], options.OutputPath)
            });
            targetItem.Items.Add(new TreeViewItem
            {
                Header = string.Format(
                    CultureInfo.CurrentCulture,
                    _language["GenerateScriptsSummaryOverwrite"],
                    options.OverwriteExistingFile ? _language["PropertyGridTrue"] : _language["PropertyGridFalse"])
            });
            var encodingLabel = options.Encoding switch
            {
                GenerateScriptsFileEncoding.Utf8 => _language["GenerateScriptsEncodingUtf8"],
                GenerateScriptsFileEncoding.Unicode => _language["GenerateScriptsEncodingUnicode"],
                GenerateScriptsFileEncoding.Ansi => _language["GenerateScriptsEncodingAnsi"],
                _ => _language["GenerateScriptsEncodingUtf8"]
            };
            targetItem.Items.Add(new TreeViewItem
            {
                Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryEncoding"], encodingLabel)
            });
        }

        _summaryTree.Items.Add(targetItem);

        // Options node (expanded, with General and Table/View Options collapsed per DLG-009 §4)
        var optionsItem = new TreeViewItem
        {
            Name = "GenerateScriptsSummaryOptionsNode",
            Header = _language["GenerateScriptsSummaryOptions"],
            IsExpanded = true
        };

        var generalNode = new TreeViewItem
        {
            Name = "GenerateScriptsSummaryGeneralNode",
            Header = _language["GenerateScriptsAdvCategoryGeneral"],
            IsExpanded = false
        };
        var tableViewNode = new TreeViewItem
        {
            Name = "GenerateScriptsSummaryTableViewNode",
            Header = _language["GenerateScriptsAdvCategoryTableView"],
            IsExpanded = false
        };

        var entries = _optionsModel.BuildAdvancedEntries(key => _language[key], options.Advanced);
        foreach (var entry in entries)
        {
            var displayValue = GenerateScriptsOptionsModel.FormatEntryDisplayValue(entry, key => _language[key]);
            var row = new TreeViewItem
            {
                Header = string.Format(CultureInfo.CurrentCulture, _language["GenerateScriptsSummaryOptionPair"], entry.Label, displayValue)
            };

            if (string.Equals(entry.Category.Id, GenerateScriptsOptionsModel.GeneralCategoryId, StringComparison.Ordinal))
                generalNode.Items.Add(row);
            else
                tableViewNode.Items.Add(row);
        }

        optionsItem.Items.Add(generalNode);
        optionsItem.Items.Add(tableViewNode);
        _summaryTree.Items.Add(optionsItem);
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
