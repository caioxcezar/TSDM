using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Shell bridge used by <see cref="FindInFilesView"/> to inspect open documents/solutions,
/// pick folders, open Find Results 1/2, and apply Replace in Files changes.</summary>
internal interface IFindInFilesHost
{
    IReadOnlyList<FindInFilesTargetDocument> GetCurrentDocumentTargets();
    IReadOnlyList<FindInFilesTargetDocument> GetAllOpenDocumentTargets();
    IReadOnlyList<FindInFilesTargetDocument> GetCurrentProjectTargets();
    IReadOnlyList<FindInFilesTargetDocument> GetEntireSolutionTargets();
    IReadOnlyDictionary<string, FindInFilesTargetDocument> GetOpenDocumentsByCanonicalPath();
    string? GetSuggestedFindText(QuickFindMode mode);
    Task<string?> PickFolderAsync();
    FindResultsView? OpenResultsWindow(FindResultsTarget target);
    Task<bool> ConfirmDirectReplaceAsync(int fileCount, int occurrenceCount);
    Task<int> ReplaceInDocumentAsync(
        FindInFilesTargetDocument target,
        string query,
        string replacement,
        QuickFindOptions options,
        bool saveAfterReplace,
        bool displayFileNamesOnly,
        Action<FindInFilesMatch> onMatch);
    void SetStatus(string message);
}

/// <summary>Dockable Find in Files / Replace in Files tool window (P2-006 §4, §5, §7.6, §8, §10).</summary>
internal sealed class FindInFilesView : DockPanel
{
    private const string HistoryChevron = "M3,5 L7,9 L11,5";

    private readonly Localizer _language;
    private readonly SearchSessionState _state;
    private readonly ToggleButton _findModeTab;
    private readonly ToggleButton _replaceModeTab;
    private readonly StackPanel _replaceSection;
    private readonly Grid _folderRow;
    private readonly CheckBox _keepModifiedOpenCheck;
    private readonly CheckBox _includeSubfoldersCheck;
    private readonly CheckBox _matchCaseCheck;
    private readonly CheckBox _wholeWordCheck;
    private readonly CheckBox _usePatternCheck;
    private readonly ComboBox _patternModeBox;
    private readonly ComboBox _scopeBox;
    private readonly ComboBox _resultsTargetBox;
    private readonly CheckBox _fileNamesOnlyCheck;
    private readonly Button _chooseFolderButton;
    private readonly Button _findAllButton;
    private readonly Button _replaceAllButton;
    private readonly Button _skipFileButton;
    private readonly Button _stopButton;
    private CancellationTokenSource? _activeRunCts;
    private int _skipFileRequested;
    private bool _replaceMode;
    private bool _syncingOptions;

    internal FindInFilesView(Localizer language, SearchSessionState state)
    {
        _language = language;
        _state = state;
        Name = "FindInFilesView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindInFiles"));

        // Mode switcher bar (Find in Files | Replace in Files)
        var modeBar = new Border { Classes = { "toolbar" } };
        var modePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(8, 4)
        };
        _findModeTab = new ToggleButton
        {
            Name = "FindInFilesModeTab",
            IsChecked = true,
            Padding = new Thickness(10, 4)
        };
        _findModeTab.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FindInFiles"));
        _findModeTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindInFiles"));
        _findModeTab.Click += (_, _) => SetMode(replaceMode: false, populateFromEditor: false);

        _replaceModeTab = new ToggleButton
        {
            Name = "ReplaceInFilesModeTab",
            IsChecked = false,
            Padding = new Thickness(10, 4)
        };
        _replaceModeTab.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ReplaceInFiles"));
        _replaceModeTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ReplaceInFiles"));
        _replaceModeTab.Click += (_, _) => SetMode(replaceMode: true, populateFromEditor: false);

        modePanel.Children.Add(_findModeTab);
        modePanel.Children.Add(_replaceModeTab);
        modeBar.Child = modePanel;
        SetDock(modeBar, DockSide.Top);
        Children.Add(modeBar);

        // Action buttons bar at bottom
        var actionBar = new Border
        {
            Padding = new Thickness(10, 8),
            BorderThickness = new Thickness(0, 1, 0, 0)
        };
        actionBar.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        var actionPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        _findAllButton = CreateActionButton("FindInFilesFindAllButton", "FindInFilesFindAll", () => _ = StartFindAllAsync());
        _replaceAllButton = CreateActionButton("FindInFilesReplaceAllButton", "FindInFilesReplaceAll", () => _ = StartReplaceAllAsync());
        _skipFileButton = CreateActionButton("FindInFilesSkipFileButton", "FindInFilesSkipFile", SkipCurrentFile);
        _stopButton = CreateActionButton("FindInFilesStopButton", "FindInFilesStop", Stop);
        _skipFileButton.IsEnabled = false;
        _stopButton.IsEnabled = false;
        _replaceAllButton.IsVisible = false;

        actionPanel.Children.Add(_findAllButton);
        actionPanel.Children.Add(_replaceAllButton);
        actionPanel.Children.Add(_skipFileButton);
        actionPanel.Children.Add(_stopButton);
        actionBar.Child = actionPanel;
        SetDock(actionBar, DockSide.Bottom);
        Children.Add(actionBar);

        // Main scrollable form
        var form = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(10)
        };

        // Find what
        FindBox = CreateHistoryBox("FindInFilesFindBox", "FindInFilesFindWhat", () => _state.FindHistory);
        FindBox.TextChanged += (_, _) => FindBox.Classes.Remove("notFound");
        form.Children.Add(LabeledField("FindInFilesFindWhat", FindBox));

        // Replace with (visible in Replace in Files mode)
        ReplaceBox = CreateHistoryBox("FindInFilesReplaceBox", "FindInFilesReplaceWith", () => _state.ReplaceHistory);
        _replaceSection = LabeledField("FindInFilesReplaceWith", ReplaceBox);
        _replaceSection.IsVisible = false;
        form.Children.Add(_replaceSection);

        // Look in scope
        _scopeBox = new ComboBox
        {
            Name = "FindInFilesScopeBox",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                CreateScopeItem(FindInFilesScope.Folder, "FindInFilesScopeCustomFolders"),
                CreateScopeItem(FindInFilesScope.CurrentDocument, "QuickFindScopeCurrentDocument"),
                CreateScopeItem(FindInFilesScope.AllOpenDocuments, "FindInFilesScopeAllOpenDocuments"),
                CreateScopeItem(FindInFilesScope.CurrentProject, "FindInFilesScopeCurrentProject"),
                CreateScopeItem(FindInFilesScope.EntireSolution, "FindInFilesScopeEntireSolution")
            },
            SelectedIndex = 0
        };
        _scopeBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QuickFindLookIn"));
        _scopeBox.SelectionChanged += (_, _) => UpdateScopeControls();

        FolderBox = CreateHistoryBox("FindInFilesFolderBox", "FindInFilesFoldersLabel", () => _state.LookInHistory);
        _chooseFolderButton = new Button
        {
            Name = "FindInFilesChooseFolderButton",
            Content = "...",
            MinWidth = 32,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _chooseFolderButton.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "FindInFilesChooseFolders"));
        _chooseFolderButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindInFilesChooseFolders"));
        _chooseFolderButton.Click += async (_, _) => await ChooseFolderAsync();

        _folderRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _folderRow.Children.Add(FolderBox);
        Grid.SetColumn(_chooseFolderButton, 1);
        _folderRow.Children.Add(_chooseFolderButton);

        var lookInStack = new StackPanel { Spacing = 4 };
        lookInStack.Children.Add(_scopeBox);
        lookInStack.Children.Add(_folderRow);
        form.Children.Add(LabeledField("QuickFindLookIn", lookInStack));

        _includeSubfoldersCheck = new CheckBox
        {
            Name = "FindInFilesIncludeSubfolders",
            IsChecked = _state.IncludeSubfolders
        };
        _includeSubfoldersCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FindInFilesIncludeSubfolders"));
        _includeSubfoldersCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.IncludeSubfolders = _includeSubfoldersCheck.IsChecked == true;
        };
        form.Children.Add(_includeSubfoldersCheck);

        // Find options section
        form.Children.Add(SectionHeader("FindInFilesFindOptions"));

        _matchCaseCheck = new CheckBox
        {
            Name = "FindInFilesMatchCase",
            IsChecked = _state.MatchCase
        };
        _matchCaseCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "QuickFindMatchCase"));
        _matchCaseCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.MatchCase = _matchCaseCheck.IsChecked == true;
        };
        form.Children.Add(_matchCaseCheck);

        _wholeWordCheck = new CheckBox
        {
            Name = "FindInFilesMatchWholeWord",
            IsChecked = _state.WholeWord
        };
        _wholeWordCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "QuickFindMatchWholeWord"));
        _wholeWordCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.WholeWord = _wholeWordCheck.IsChecked == true;
        };
        form.Children.Add(_wholeWordCheck);

        _usePatternCheck = new CheckBox
        {
            Name = "FindInFilesUsePattern",
            IsChecked = _state.FindInFilesMode != QuickFindMode.Plain,
            VerticalAlignment = VerticalAlignment.Center
        };
        _usePatternCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FindInFilesUse"));

        _patternModeBox = new ComboBox
        {
            Name = "FindInFilesPatternMode",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(6, 0, 0, 0),
            ItemsSource = new[]
            {
                CreateModeItem(QuickFindMode.RegularExpressions, "FindInFilesModeRegex"),
                CreateModeItem(QuickFindMode.Wildcards, "FindInFilesModeWildcards")
            },
            SelectedIndex = _state.FindInFilesMode == QuickFindMode.Wildcards ? 1 : 0,
            IsEnabled = _usePatternCheck.IsChecked == true
        };
        _patternModeBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindInFilesUse"));

        _usePatternCheck.IsCheckedChanged += (_, _) =>
        {
            _patternModeBox.IsEnabled = _usePatternCheck.IsChecked == true;
            SyncPatternModeToState();
        };
        _patternModeBox.SelectionChanged += (_, _) => SyncPatternModeToState();

        var useRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        useRow.Children.Add(_usePatternCheck);
        Grid.SetColumn(_patternModeBox, 1);
        useRow.Children.Add(_patternModeBox);
        form.Children.Add(useRow);

        _keepModifiedOpenCheck = new CheckBox
        {
            Name = "FindInFilesKeepModifiedOpen",
            IsChecked = _state.KeepModifiedFilesOpen,
            IsVisible = false
        };
        _keepModifiedOpenCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FindInFilesKeepModifiedOpen"));
        _keepModifiedOpenCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.KeepModifiedFilesOpen = _keepModifiedOpenCheck.IsChecked == true;
        };
        form.Children.Add(_keepModifiedOpenCheck);

        // Look at these file types
        FileTypesBox = CreateHistoryBox("FindInFilesFileTypesBox", "FindInFilesFileTypes", GetFileTypeSuggestions);
        FileTypesBox.Text = FindInFilesDefaults.DefaultFileTypes;
        form.Children.Add(LabeledField("FindInFilesFileTypes", FileTypesBox));

        // Result options section
        form.Children.Add(SectionHeader("FindInFilesResultOptions"));

        _resultsTargetBox = new ComboBox
        {
            Name = "FindInFilesResultsTarget",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                CreateTargetItem(FindResultsTarget.FindResults1, "FindInFilesResults1Window"),
                CreateTargetItem(FindResultsTarget.FindResults2, "FindInFilesResults2Window")
            },
            SelectedIndex = _state.ResultsTarget == FindResultsTarget.FindResults2 ? 1 : 0
        };
        _resultsTargetBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindInFilesResultOptions"));
        _resultsTargetBox.SelectionChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.ResultsTarget = SelectedResultsTarget;
        };
        form.Children.Add(_resultsTargetBox);

        _fileNamesOnlyCheck = new CheckBox
        {
            Name = "FindInFilesDisplayFileNamesOnly",
            IsChecked = _state.DisplayFileNamesOnly
        };
        _fileNamesOnlyCheck.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "FindInFilesDisplayFileNamesOnly"));
        _fileNamesOnlyCheck.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingOptions)
                _state.DisplayFileNamesOnly = _fileNamesOnlyCheck.IsChecked == true;
        };
        form.Children.Add(_fileNamesOnlyCheck);

        var scroller = new ScrollViewer
        {
            Content = form,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Children.Add(scroller);

        AddHandler(KeyDownEvent, HandleKeyDown, RoutingStrategies.Tunnel);
        UpdateScopeControls();
    }

    internal IFindInFilesHost? Host { get; set; }

    internal TextBox FindBox { get; }
    internal TextBox ReplaceBox { get; }
    internal TextBox FolderBox { get; }
    internal TextBox FileTypesBox { get; }
    internal ComboBox ScopeBox => _scopeBox;
    internal CheckBox IncludeSubfoldersCheck => _includeSubfoldersCheck;
    internal CheckBox MatchCaseCheck => _matchCaseCheck;
    internal CheckBox WholeWordCheck => _wholeWordCheck;
    internal CheckBox UsePatternCheck => _usePatternCheck;
    internal ComboBox PatternModeBox => _patternModeBox;
    internal CheckBox KeepModifiedOpenCheck => _keepModifiedOpenCheck;
    internal ComboBox ResultsTargetBox => _resultsTargetBox;
    internal CheckBox DisplayFileNamesOnlyCheck => _fileNamesOnlyCheck;
    internal Button ChooseFolderButton => _chooseFolderButton;
    internal Button FindAllButton => _findAllButton;
    internal Button ReplaceAllButton => _replaceAllButton;
    internal Button SkipFileButton => _skipFileButton;
    internal Button StopButton => _stopButton;
    internal ToggleButton FindModeTab => _findModeTab;
    internal ToggleButton ReplaceModeTab => _replaceModeTab;

    internal bool IsReplaceMode => _replaceMode;
    internal bool IsSearching => _activeRunCts != null;
    internal Task? ActiveRunTask { get; private set; }

    internal FindInFilesScope SelectedScope =>
        (_scopeBox.SelectedItem as ComboBoxItem)?.Tag is FindInFilesScope scope
            ? scope
            : FindInFilesScope.Folder;

    internal FindResultsTarget SelectedResultsTarget =>
        (_resultsTargetBox.SelectedItem as ComboBoxItem)?.Tag is FindResultsTarget target
            ? target
            : FindResultsTarget.FindResults1;

    internal QuickFindOptions MatchOptions
    {
        get
        {
            var mode = QuickFindMode.Plain;
            if (_usePatternCheck.IsChecked == true)
            {
                mode = (_patternModeBox.SelectedItem as ComboBoxItem)?.Tag is QuickFindMode selected
                    ? selected
                    : QuickFindMode.RegularExpressions;
            }
            return new QuickFindOptions(
                MatchCase: _matchCaseCheck.IsChecked == true,
                WholeWord: _wholeWordCheck.IsChecked == true,
                Mode: mode);
        }
    }

    internal void SetScope(FindInFilesScope scope)
    {
        if (_scopeBox.ItemsSource is IEnumerable<ComboBoxItem> items)
        {
            var index = 0;
            foreach (var item in items)
            {
                if (item.Tag is FindInFilesScope candidate && candidate == scope)
                {
                    _scopeBox.SelectedIndex = index;
                    break;
                }
                index++;
            }
        }
        UpdateScopeControls();
    }

    internal void SetMode(bool replaceMode, bool populateFromEditor)
    {
        _replaceMode = replaceMode;
        _findModeTab.IsChecked = !replaceMode;
        _replaceModeTab.IsChecked = replaceMode;
        _replaceSection.IsVisible = replaceMode;
        _keepModifiedOpenCheck.IsVisible = replaceMode;
        _replaceAllButton.IsVisible = replaceMode;

        RestoreOptionsFromState();

        if (populateFromEditor && Host?.GetSuggestedFindText(MatchOptions.Mode) is { Length: > 0 } suggestion)
            FindBox.Text = suggestion;

        FocusFindBox();
    }

    internal void FocusFindBox()
    {
        FindBox.Focus();
        FindBox.SelectAll();
    }

    internal void Stop()
    {
        _activeRunCts?.Cancel();
    }

    internal void SkipCurrentFile()
    {
        if (IsSearching)
            Interlocked.Exchange(ref _skipFileRequested, 1);
    }

    internal Task StartFindAllAsync()
    {
        var task = RunFindAllCoreAsync();
        ActiveRunTask = task;
        return task;
    }

    internal Task StartReplaceAllAsync()
    {
        var task = RunReplaceAllCoreAsync();
        ActiveRunTask = task;
        return task;
    }

    private async Task RunFindAllCoreAsync()
    {
        if (Host is not { } host)
            return;

        var query = FindBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(query))
        {
            FocusFindBox();
            return;
        }

        var options = MatchOptions;
        if (QuickFindEngine.PatternError(query, options) is { } error)
        {
            FindBox.Classes.Add("notFound");
            host.SetStatus(_language.Format("FindInvalidPatternStatus", error));
            return;
        }

        FindBox.Classes.Remove("notFound");
        RememberInputs(includeReplace: false);

        Stop();
        var cts = new CancellationTokenSource();
        BeginRun(cts);

        var scope = SelectedScope;
        var folders = FolderBox.Text?.Trim() ?? string.Empty;
        var includeSubfolders = _includeSubfoldersCheck.IsChecked == true;
        var fileTypes = string.IsNullOrWhiteSpace(FileTypesBox.Text)
            ? FindInFilesDefaults.DefaultFileTypes
            : FileTypesBox.Text.Trim();
        var displayFileNamesOnly = _fileNamesOnlyCheck.IsChecked == true;
        var targetWindow = SelectedResultsTarget;

        var resultsView = host.OpenResultsWindow(targetWindow);
        var scopeLabel = FormatScopeLabel(scope, folders);
        var header = _language.Format("FindResultsHeaderFind", query, FormatOptionsLabel(options, includeSubfolders, scope), scopeLabel, fileTypes);
        resultsView?.BeginSearch(header);

        var targets = ResolveTargets(host, scope, folders, fileTypes, includeSubfolders, cts.Token);

        try
        {
            var summary = await Task.Run(() => FindInFilesEngine.SearchTargetsAsync(
                targets,
                query,
                options,
                displayFileNamesOnly,
                async match =>
                {
                    if (resultsView != null)
                        await Dispatcher.UIThread.InvokeAsync(() => resultsView.AddMatch(match));
                },
                consumeSkipFile: () => Interlocked.Exchange(ref _skipFileRequested, 0) != 0,
                cancellationToken: cts.Token), cts.Token);

            var footer = summary.Cancelled
                ? _language["FindResultsStopped"]
                : _language.Format("FindResultsSummaryFind", summary.MatchingLines, summary.MatchingFiles, summary.TotalFilesSearched);
            resultsView?.CompleteSearch(footer);
            host.SetStatus(footer);
        }
        catch (OperationCanceledException)
        {
            var stopped = _language["FindResultsStopped"];
            resultsView?.CompleteSearch(stopped);
            host.SetStatus(stopped);
        }
        finally
        {
            EndRun(cts);
        }
    }

    private async Task RunReplaceAllCoreAsync()
    {
        if (Host is not { } host)
            return;

        var query = FindBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(query))
        {
            FocusFindBox();
            return;
        }

        var options = MatchOptions;
        if (QuickFindEngine.PatternError(query, options) is { } error)
        {
            FindBox.Classes.Add("notFound");
            host.SetStatus(_language.Format("FindInvalidPatternStatus", error));
            return;
        }

        FindBox.Classes.Remove("notFound");
        var replacement = ReplaceBox.Text ?? string.Empty;
        RememberInputs(includeReplace: true);

        Stop();
        var cts = new CancellationTokenSource();
        BeginRun(cts);

        var scope = SelectedScope;
        var folders = FolderBox.Text?.Trim() ?? string.Empty;
        var includeSubfolders = _includeSubfoldersCheck.IsChecked == true;
        var fileTypes = string.IsNullOrWhiteSpace(FileTypesBox.Text)
            ? FindInFilesDefaults.DefaultFileTypes
            : FileTypesBox.Text.Trim();
        var displayFileNamesOnly = _fileNamesOnlyCheck.IsChecked == true;
        var keepOpen = _keepModifiedOpenCheck.IsChecked == true;
        var targetWindow = SelectedResultsTarget;

        try
        {
            var targets = ResolveTargets(host, scope, folders, fileTypes, includeSubfolders, cts.Token).ToList();

            // P2-006 §7.6: when "Keep modified files open after Replace All" is off,
            // confirm before saving files directly to disk.
            if (!keepOpen)
            {
                var (candidateFiles, candidateOccurrences) = await Task.Run(
                    () => PreviewReplaceCountsAsync(targets, query, replacement, options, cts.Token),
                    cts.Token);

                if (candidateOccurrences == 0)
                {
                    var resultsEmpty = host.OpenResultsWindow(targetWindow);
                    var headerEmpty = _language.Format("FindResultsHeaderReplace", query, replacement,
                        FormatOptionsLabel(options, includeSubfolders, scope), FormatScopeLabel(scope, folders), fileTypes);
                    resultsEmpty?.BeginSearch(headerEmpty);
                    var footerEmpty = _language.Format("FindResultsSummaryReplace", 0, 0, targets.Count);
                    resultsEmpty?.CompleteSearch(footerEmpty);
                    host.SetStatus(_language.Format("FindReplacedStatus", 0));
                    return;
                }

                if (!await host.ConfirmDirectReplaceAsync(candidateFiles, candidateOccurrences))
                {
                    host.SetStatus(_language["FindResultsStopped"]);
                    return;
                }
            }

            var resultsView = host.OpenResultsWindow(targetWindow);
            var header = _language.Format("FindResultsHeaderReplace", query, replacement,
                FormatOptionsLabel(options, includeSubfolders, scope), FormatScopeLabel(scope, folders), fileTypes);
            resultsView?.BeginSearch(header);

            var totalReplaced = 0;
            var matchingFiles = 0;
            var totalSearched = 0;
            var cancelled = false;

            foreach (var target in targets)
            {
                if (cts.Token.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }
                if (Interlocked.Exchange(ref _skipFileRequested, 0) != 0)
                    continue;

                totalSearched++;
                int replacedInFile;
                if (keepOpen || target.OpenText != null || string.IsNullOrWhiteSpace(target.FilePath))
                {
                    replacedInFile = await host.ReplaceInDocumentAsync(
                        target, query, replacement, options,
                        saveAfterReplace: !keepOpen,
                        displayFileNamesOnly,
                        match => resultsView?.AddMatch(match));
                }
                else
                {
                    var diskResult = await Task.Run(
                        () => FindInFilesEngine.ReplaceFileOnDiskAsync(
                            target.FilePath, query, replacement, options, displayFileNamesOnly, cts.Token),
                        cts.Token);
                    replacedInFile = diskResult.ReplacedCount;
                    foreach (var match in diskResult.Matches)
                        resultsView?.AddMatch(match);
                }

                if (replacedInFile > 0)
                {
                    matchingFiles++;
                    totalReplaced += replacedInFile;
                }
            }

            var footer = cancelled
                ? _language["FindResultsStopped"]
                : _language.Format("FindResultsSummaryReplace", totalReplaced, matchingFiles, totalSearched);
            resultsView?.CompleteSearch(footer);
            host.SetStatus(cancelled ? footer : _language.Format("FindReplacedStatus", totalReplaced));
        }
        catch (OperationCanceledException)
        {
            var stopped = _language["FindResultsStopped"];
            host.OpenResultsWindow(targetWindow)?.CompleteSearch(stopped);
            host.SetStatus(stopped);
        }
        finally
        {
            EndRun(cts);
        }
    }

    private static async Task<(int Files, int Occurrences)> PreviewReplaceCountsAsync(
        IReadOnlyList<FindInFilesTargetDocument> targets,
        string query,
        string replacement,
        QuickFindOptions options,
        CancellationToken cancellationToken)
    {
        var files = 0;
        var occurrences = 0;
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = target.OpenText;
            if (text == null)
            {
                if (string.IsNullOrWhiteSpace(target.FilePath) || !File.Exists(target.FilePath))
                    continue;
                try
                {
                    await using var stream = new FileStream(target.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    text = (await TextFileCodec.ReadAsync(stream, settings: null, cancellationToken).ConfigureAwait(false)).Text;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
            }

            var count = QuickFindEngine.PlanReplaceAll(text, query, replacement, options).Count;
            if (count > 0)
            {
                files++;
                occurrences += count;
            }
        }
        return (files, occurrences);
    }

    private static IEnumerable<FindInFilesTargetDocument> ResolveTargets(
        IFindInFilesHost host,
        FindInFilesScope scope,
        string folders,
        string fileTypes,
        bool includeSubfolders,
        CancellationToken cancellationToken)
    {
        switch (scope)
        {
            case FindInFilesScope.CurrentDocument:
                return host.GetCurrentDocumentTargets();
            case FindInFilesScope.AllOpenDocuments:
                return host.GetAllOpenDocumentTargets();
            case FindInFilesScope.CurrentProject:
                return FilterByFileTypes(host.GetCurrentProjectTargets(), fileTypes);
            case FindInFilesScope.EntireSolution:
                return FilterByFileTypes(host.GetEntireSolutionTargets(), fileTypes);
            default:
                var openByPath = host.GetOpenDocumentsByCanonicalPath();
                var files = FindInFilesEngine.EnumerateFiles(
                    folders, fileTypes, includeSubfolders, FindInFilesDefaults.DefaultSkipHiddenFiles, cancellationToken);
                return files.Select(path =>
                {
                    var canonical = CanonicalFilePath.Resolve(path);
                    return openByPath.TryGetValue(canonical, out var open)
                        ? open with { DisplayPath = path, FilePath = path }
                        : new FindInFilesTargetDocument(path, path);
                });
        }
    }

    private static IReadOnlyList<FindInFilesTargetDocument> FilterByFileTypes(
        IReadOnlyList<FindInFilesTargetDocument> targets, string fileTypes)
    {
        var patterns = FindInFilesEngine.ParseFileTypePatterns(fileTypes);
        return
        [
            .. targets.Where(target =>
            {
                var name = Path.GetFileName(target.FilePath ?? target.DisplayPath);
                return FindInFilesEngine.MatchesFileType(name, patterns);
            })
        ];
    }

    private async Task ChooseFolderAsync()
    {
        if (Host is not { } host)
            return;
        if (await host.PickFolderAsync() is not { Length: > 0 } folder)
            return;
        SetScope(FindInFilesScope.Folder);
        FolderBox.Text = folder;
        QuickFindEngine.Remember(_state.LookInHistory, folder);
    }

    private void BeginRun(CancellationTokenSource cts)
    {
        _activeRunCts = cts;
        Interlocked.Exchange(ref _skipFileRequested, 0);
        _stopButton.IsEnabled = true;
        _skipFileButton.IsEnabled = true;
    }

    private void EndRun(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_activeRunCts, cts))
        {
            _activeRunCts = null;
            _stopButton.IsEnabled = false;
            _skipFileButton.IsEnabled = false;
        }
        cts.Dispose();
    }

    private void RememberInputs(bool includeReplace)
    {
        QuickFindEngine.Remember(_state.FindHistory, FindBox.Text);
        if (!string.IsNullOrEmpty(FindBox.Text))
            _state.LastSearchText = FindBox.Text;
        if (includeReplace)
            QuickFindEngine.Remember(_state.ReplaceHistory, ReplaceBox.Text);
        if (SelectedScope == FindInFilesScope.Folder && !string.IsNullOrWhiteSpace(FolderBox.Text))
            QuickFindEngine.Remember(_state.LookInHistory, FolderBox.Text.Trim());
        if (!string.IsNullOrWhiteSpace(FileTypesBox.Text))
            QuickFindEngine.Remember(_state.FileTypesHistory, FileTypesBox.Text.Trim());
    }

    private void RestoreOptionsFromState()
    {
        _syncingOptions = true;
        try
        {
            _matchCaseCheck.IsChecked = _state.MatchCase;
            _wholeWordCheck.IsChecked = _state.WholeWord;
            _usePatternCheck.IsChecked = _state.FindInFilesMode != QuickFindMode.Plain;
            _patternModeBox.SelectedIndex = _state.FindInFilesMode == QuickFindMode.Wildcards ? 1 : 0;
            _patternModeBox.IsEnabled = _usePatternCheck.IsChecked == true;
            _includeSubfoldersCheck.IsChecked = _state.IncludeSubfolders;
            _fileNamesOnlyCheck.IsChecked = _state.DisplayFileNamesOnly;
            _keepModifiedOpenCheck.IsChecked = _state.KeepModifiedFilesOpen;
            _resultsTargetBox.SelectedIndex = _state.ResultsTarget == FindResultsTarget.FindResults2 ? 1 : 0;
        }
        finally
        {
            _syncingOptions = false;
        }
    }

    private void SyncPatternModeToState()
    {
        if (_syncingOptions)
            return;
        _state.FindInFilesMode = MatchOptions.Mode;
        if (MatchOptions.Mode == QuickFindMode.RegularExpressions)
            _state.UseRegularExpressions = true;
        else if (MatchOptions.Mode == QuickFindMode.Plain)
            _state.UseRegularExpressions = false;
    }

    private void UpdateScopeControls()
    {
        var isFolder = SelectedScope == FindInFilesScope.Folder;
        _folderRow.IsVisible = isFolder;
        _includeSubfoldersCheck.IsEnabled = isFolder;
    }

    private void HandleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Enter)
        {
            if (ReplaceBox.IsFocused && _replaceMode)
                _ = StartReplaceAllAsync();
            else if (FindBox.IsFocused || FolderBox.IsFocused || FileTypesBox.IsFocused)
                _ = StartFindAllAsync();
            else
                return;
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Alt)
        {
            switch (e.Key)
            {
                case Key.C:
                    _matchCaseCheck.IsChecked = !(_matchCaseCheck.IsChecked == true);
                    e.Handled = true;
                    break;
                case Key.W:
                    _wholeWordCheck.IsChecked = !(_wholeWordCheck.IsChecked == true);
                    e.Handled = true;
                    break;
                case Key.E:
                    _usePatternCheck.IsChecked = !(_usePatternCheck.IsChecked == true);
                    e.Handled = true;
                    break;
                case Key.A when _replaceMode:
                    _ = StartReplaceAllAsync();
                    e.Handled = true;
                    break;
            }
        }
    }

    private string FormatScopeLabel(FindInFilesScope scope, string folders) => scope switch
    {
        FindInFilesScope.CurrentDocument => _language["QuickFindScopeCurrentDocument"],
        FindInFilesScope.AllOpenDocuments => _language["FindInFilesScopeAllOpenDocuments"],
        FindInFilesScope.CurrentProject => _language["FindInFilesScopeCurrentProject"],
        FindInFilesScope.EntireSolution => _language["FindInFilesScopeEntireSolution"],
        _ => folders
    };

    private string FormatOptionsLabel(QuickFindOptions options, bool includeSubfolders, FindInFilesScope scope)
    {
        var parts = new List<string>();
        if (options.MatchCase)
            parts.Add(_language["QuickFindMatchCase"]);
        if (options.WholeWord)
            parts.Add(_language["QuickFindMatchWholeWord"]);
        if (options.Mode == QuickFindMode.RegularExpressions)
            parts.Add(_language["FindInFilesModeRegex"]);
        else if (options.Mode == QuickFindMode.Wildcards)
            parts.Add(_language["FindInFilesModeWildcards"]);
        if (scope == FindInFilesScope.Folder && includeSubfolders)
            parts.Add(_language["FindInFilesSubfoldersTag"]);
        return parts.Count == 0 ? _language["FindInFilesDefaultOptionsTag"] : string.Join(", ", parts);
    }

    private IReadOnlyList<string> GetFileTypeSuggestions()
    {
        var items = new List<string>();
        foreach (var entry in _state.FileTypesHistory)
            items.Add(entry);
        foreach (var preset in FindInFilesDefaults.FileTypePresets)
        {
            if (!items.Contains(preset, StringComparer.OrdinalIgnoreCase))
                items.Add(preset);
        }
        return items;
    }

    private StackPanel LabeledField(string labelKey, Control control)
    {
        var label = new TextBlock();
        label.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("UiFontSize"));
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, labelKey));
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(label);
        stack.Children.Add(control);
        return stack;
    }

    private TextBlock SectionHeader(string key)
    {
        var header = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 4, 0, 0)
        };
        header.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return header;
    }

    private TextBox CreateHistoryBox(string name, string labelKey, Func<IReadOnlyList<string>> history)
    {
        var box = new TextBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        var drop = new Button
        {
            Name = $"{name}History",
            Content = CreateGlyph(HistoryChevron),
            Classes = { "explorerToolButton" },
            Focusable = false
        };
        drop.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "QuickFindHistory"));
        drop.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, "QuickFindHistory"));
        drop.Click += (_, _) =>
        {
            var entries = history();
            if (entries.Count == 0)
                return;
            var menu = new ContextMenu();
            foreach (var entry in entries)
            {
                var item = new MenuItem { Header = entry };
                item.Click += (_, _) =>
                {
                    box.Text = entry;
                    box.Focus();
                    box.SelectAll();
                };
                menu.Items.Add(item);
            }
            menu.Open(drop);
        };
        box.InnerRightContent = drop;
        return box;
    }

    private Button CreateActionButton(string name, string labelKey, Action onClick)
    {
        var button = new Button
        {
            Name = name,
            Margin = new Thickness(6, 2, 0, 2),
            Padding = new Thickness(12, 5)
        };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, labelKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        button.Click += (_, _) => onClick();
        return button;
    }

    private ComboBoxItem CreateScopeItem(FindInFilesScope scope, string key)
    {
        var item = new ComboBoxItem { Tag = scope };
        item.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return item;
    }

    private ComboBoxItem CreateModeItem(QuickFindMode mode, string key)
    {
        var item = new ComboBoxItem { Tag = mode };
        item.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return item;
    }

    private ComboBoxItem CreateTargetItem(FindResultsTarget target, string key)
    {
        var item = new ComboBoxItem { Tag = target };
        item.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return item;
    }

    private static Avalonia.Controls.Shapes.Path CreateGlyph(string data)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.4,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }
}
