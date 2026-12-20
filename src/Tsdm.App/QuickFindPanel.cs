using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The in-editor Quick Find / Quick Replace panel shown at the top-right of a
/// <see cref="SqlEditor"/> (P2-006 §4, §7). The search itself lives in <see cref="QuickFindEngine"/>;
/// this class binds the boxes, toggles and scope list to the editor.</summary>
internal sealed class QuickFindPanel : Border
{
    private const string ChevronDown = "M3,5 L7,9 L11,5";
    private const string ChevronRight = "M5,3 L9,7 L5,11";
    private const string FindNextGlyph = "M2,7 H12 M8,3 L12,7 L8,11";
    private const string CloseGlyph = "M3,3 L11,11 M11,3 L3,11";
    private const string ReplaceNextGlyph = "M2,5 H11 M8,2 L11,5 L8,8 M12,10 H3 M6,7 L3,10 L6,13";
    private const string ReplaceAllGlyph = "M1,4 H9 M6,1 L9,4 L6,7 M1,8 H9 M6,5 L9,8 L6,11 M13,12 H4 M7,9 L4,12 L7,15";

    private readonly SqlEditor _editor;
    private readonly Localizer _language;
    private readonly QuickFindHighlight _highlight;
    private readonly ToggleButton _replaceToggle;
    private readonly Path _replaceToggleGlyph;
    private readonly Grid _replaceRow;
    private ShellStatus? _status;
    private SearchSessionState _state = new();
    private AnchorSegment? _selectionScope;

    public QuickFindPanel(SqlEditor editor, Localizer language)
    {
        _editor = editor;
        _language = language;
        Name = "QuickFindPanel";
        Classes.Add("quickFindPanel");
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 2, 20, 0);
        Padding = new Thickness(4);
        BorderThickness = new Thickness(1);
        Bind(BackgroundProperty, this.GetResourceObservable("QuickFindBackgroundBrush"));
        Bind(BorderBrushProperty, this.GetResourceObservable("QuickFindBorderBrush"));
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QuickFindPanelName"));
        Cursor = new Cursor(StandardCursorType.Arrow);

        _replaceToggleGlyph = CreateGlyph(ChevronRight);
        _replaceToggle = new ToggleButton
        {
            Name = "QuickFindToggleReplace",
            Content = _replaceToggleGlyph,
            VerticalAlignment = VerticalAlignment.Top,
            Classes = { "explorerToolButton" }
        };
        BindLabel(_replaceToggle, "QuickFindToggleReplace");
        _replaceToggle.IsCheckedChanged += (_, _) => SetReplaceVisible(_replaceToggle.IsChecked == true);

        FindBox = CreateBox("QuickFindFindBox", "QuickFindFindWhat", () => _state.FindHistory);
        ReplaceBox = CreateBox("QuickFindReplaceBox", "QuickFindReplaceWith", () => _state.ReplaceHistory);
        FindBox.TextChanged += (_, _) =>
        {
            FindBox.Classes.Remove("notFound");
            RefreshHighlight();
        };

        FindNextButton = CreateButton("QuickFindFindNext", "QuickFindFindNext", FindNextGlyph, () => FindNext(forward: true));
        CloseButton = CreateButton("QuickFindClose", "QuickFindClose", CloseGlyph, () => Close());
        ReplaceNextButton = CreateButton("QuickFindReplaceNext", "QuickFindReplaceNext", ReplaceNextGlyph, ReplaceNext);
        ReplaceAllButton = CreateButton("QuickFindReplaceAll", "QuickFindReplaceAll", ReplaceAllGlyph, () => ReplaceAll());

        MatchCaseToggle = CreateToggle("QuickFindMatchCase", "QuickFindMatchCase", "Aa", underline: false);
        WholeWordToggle = CreateToggle("QuickFindMatchWholeWord", "QuickFindMatchWholeWord", "ab", underline: true);
        RegexToggle = CreateToggle("QuickFindUseRegularExpressions", "QuickFindUseRegularExpressions", ".*", underline: false);
        MatchCaseToggle.IsCheckedChanged += (_, _) => OnOptionsChanged();
        WholeWordToggle.IsCheckedChanged += (_, _) => OnOptionsChanged();
        RegexToggle.IsCheckedChanged += (_, _) => OnOptionsChanged();

        ScopeBox = new ComboBox
        {
            Name = "QuickFindScope",
            MinWidth = 150,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ItemsSource = new[]
            {
                CreateScopeItem("QuickFindScopeCurrentDocument"),
                CreateScopeItem("QuickFindScopeSelection")
            },
            SelectedIndex = 0
        };
        ScopeBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QuickFindLookIn"));
        ScopeBox.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "QuickFindLookIn"));
        ScopeBox.SelectionChanged += (_, _) => OnScopeChanged();

        var findRow = Row(FindBox, FindNextButton, CloseButton);
        _replaceRow = Row(ReplaceBox, ReplaceNextButton, ReplaceAllButton);
        _replaceRow.IsVisible = false;
        _replaceRow.Margin = new Thickness(0, 4, 0, 0);
        var optionsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 4, 0, 0),
            Children = { MatchCaseToggle, WholeWordToggle, RegexToggle, ScopeBox }
        };

        var rows = new StackPanel { Children = { findRow, _replaceRow, optionsRow } };
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        layout.Children.Add(_replaceToggle);
        Grid.SetColumn(rows, 1);
        layout.Children.Add(rows);
        Child = layout;

        var scope = new CommandScope();
        RegisterCommands(scope);
        SetValue(MainWindow.CommandScopeProperty, scope);
        AddHandler(KeyDownEvent, HandleKeyDown, RoutingStrategies.Tunnel);
        // The editor's own context menu belongs to the text, not to the panel's buttons.
        AddHandler(ContextRequestedEvent, (_, e) => e.Handled = true, RoutingStrategies.Bubble);

        _highlight = new QuickFindHighlight(this);
        editor.TextArea.TextView.BackgroundRenderers.Add(_highlight);
        editor.DocumentChanged += (_, _) =>
        {
            _selectionScope = null;
            if (IsSelectionScope)
                ScopeBox.SelectedIndex = 0;
            RefreshHighlight();
        };
        editor.TextChanged += (_, _) => RefreshHighlight();
    }

    internal TextBox FindBox { get; }
    internal TextBox ReplaceBox { get; }
    internal Button FindNextButton { get; }
    internal Button CloseButton { get; }
    internal Button ReplaceNextButton { get; }
    internal Button ReplaceAllButton { get; }
    internal ToggleButton ReplaceToggle => _replaceToggle;
    internal ToggleButton MatchCaseToggle { get; }
    internal ToggleButton WholeWordToggle { get; }
    internal ToggleButton RegexToggle { get; }
    internal ComboBox ScopeBox { get; }

    internal bool IsOpen => IsVisible;
    internal bool IsReplaceVisible => _replaceRow.IsVisible;
    internal bool IsSelectionScope => ScopeBox.SelectedIndex == 1;
    internal bool IsNotFound => FindBox.Classes.Contains("notFound");

    /// <summary>The panel offers plain text and regular expressions; wildcards belong to the Find in
    /// Files <c>Use</c> list (P2-006 §4, §5).</summary>
    internal QuickFindOptions Options => new(
        MatchCaseToggle.IsChecked == true,
        WholeWordToggle.IsChecked == true,
        RegexToggle.IsChecked == true ? QuickFindMode.RegularExpressions : QuickFindMode.Plain);

    /// <summary>The range Scope <c>Selection</c> searches, tracked through edits; null for Current Document.</summary>
    internal SearchTextRange? ScopeRange
    {
        get
        {
            if (!IsSelectionScope)
                return null;
            if (_selectionScope is not { } segment)
                return new SearchTextRange(_editor.CaretOffset, 0);
            return new SearchTextRange(segment.Offset, segment.Length);
        }
    }

    /// <summary>Connects the panel to the window's status bar and the search options shared by every editor.</summary>
    internal void Attach(ShellStatus? status, SearchSessionState? state)
    {
        _status = status;
        _state = state ?? new SearchSessionState();
    }

    /// <summary>Ctrl+F / Ctrl+H: shows the panel (with the Replace row when <paramref name="replace"/>),
    /// fills Find what from the editor and focuses the box (P2-006 §7.1).</summary>
    internal void Open(bool replace)
    {
        if (_editor.Document is not { } document)
            return;
        _editor.IncrementalSearch.End(restoreStatus: true);
        _editor.DismissCompletion();

        RestoreOptions();
        var text = document.Text;
        var selectionStart = _editor.SelectionStart;
        var selectionLength = _editor.SelectionLength;
        if (QuickFindDefaults.LimitSearchToSelection &&
            QuickFindEngine.IsMultiLineSelection(text, selectionStart, selectionLength))
        {
            CaptureSelectionScope(document, selectionStart, selectionLength);
            ScopeBox.SelectedIndex = 1;
        }
        else
        {
            if (QuickFindDefaults.PopulateFindWhatFromEditor &&
                QuickFindEngine.SuggestFindText(text, selectionStart, selectionLength, _editor.CaretOffset) is { } suggestion)
                FindBox.Text = QuickFindEngine.EscapeForMode(suggestion, Options.Mode);
            if (IsSelectionScope)
                ScopeBox.SelectedIndex = 0;
        }

        if (string.IsNullOrEmpty(FindBox.Text) && _state.FindHistory.Count > 0)
            FindBox.Text = _state.FindHistory[0];
        // Ctrl+F is the find-only form and Ctrl+H the replace form (P2-006 §7.1).
        _replaceToggle.IsChecked = replace;

        IsVisible = true;
        FindBox.Classes.Remove("notFound");
        RefreshHighlight();
        var box = replace && !string.IsNullOrEmpty(FindBox.Text) ? ReplaceBox : FindBox;
        box.Focus();
        box.SelectAll();
    }

    /// <summary>Esc / Close: hides the panel and returns focus to the editor, leaving the match selected.</summary>
    internal void Close()
    {
        if (!IsVisible)
            return;
        IsVisible = false;
        RefreshHighlight();
        _editor.TextArea.Focus();
    }

    /// <summary>Find Next / Find Previous (Enter, Shift+Enter, F3, Shift+F3; P2-006 §7.1, §7.5).</summary>
    internal bool FindNext(bool forward)
    {
        var query = FindBox.Text ?? string.Empty;
        if (_editor.Document is not { } document || query.Length == 0)
            return false;
        RememberFind(query);
        if (ShowPatternError(query))
            return false;

        var from = forward
            ? _editor.SelectionLength > 0 ? _editor.SelectionStart + _editor.SelectionLength : _editor.CaretOffset
            : _editor.SelectionLength > 0 ? _editor.SelectionStart : _editor.CaretOffset;
        var result = QuickFindEngine.FindNext(document.Text, query, Options, from, forward, ScopeRange);
        return Show(result, query);
    }

    /// <summary>F3 / Shift+F3 without the panel: repeats the last search (P2-006 §7.5).</summary>
    internal bool RepeatLastSearch(bool forward)
    {
        if (string.IsNullOrEmpty(FindBox.Text) && _state.FindHistory.Count > 0)
            FindBox.Text = _state.FindHistory[0];
        if (string.IsNullOrEmpty(FindBox.Text))
        {
            Open(replace: false);
            return false;
        }
        RestoreOptions();
        return FindNext(forward);
    }

    /// <summary>Ctrl+F3 / Ctrl+Shift+F3: searches for the selection or the word at the caret (P2-006 §7.5).</summary>
    internal bool FindSelected(bool forward)
    {
        if (_editor.Document is not { } document)
            return false;
        if (QuickFindEngine.SuggestFindText(document.Text, _editor.SelectionStart, _editor.SelectionLength, _editor.CaretOffset)
            is not { Length: > 0 } suggestion)
            return false;
        var query = QuickFindEngine.EscapeForMode(suggestion, Options.Mode);
        FindBox.Text = query;
        if (IsSelectionScope)
            ScopeBox.SelectedIndex = 0;
        if (_editor.SelectionLength == 0)
        {
            // Search from the start of the word so the next occurrence is a different one.
            var match = QuickFindEngine.FindNext(document.Text, query, Options,
                Math.Max(0, _editor.CaretOffset - suggestion.Length + 1), forward: true);
            if (match.Found && match.Start <= _editor.CaretOffset && _editor.CaretOffset <= match.End)
                _editor.Select(match.Start, match.Length);
        }
        return FindNext(forward);
    }

    /// <summary>Replace Next: replaces the selected match and moves to the next one (P2-006 §7.4).</summary>
    internal void ReplaceNext()
    {
        var query = FindBox.Text ?? string.Empty;
        if (_editor.Document is not { } document || query.Length == 0 || _editor.IsReadOnly)
            return;
        var replacement = ReplaceBox.Text ?? string.Empty;
        RememberFind(query);
        QuickFindEngine.Remember(_state.ReplaceHistory, replacement);
        if (ShowPatternError(query))
            return;

        // In regular-expression mode the replacement expands this match's group references (P2-006 §5).
        if (QuickFindEngine.ReplacementAt(document.Text, query, replacement, Options,
                _editor.SelectionStart, _editor.SelectionLength, ScopeRange) is { } expanded)
        {
            var start = _editor.SelectionStart;
            document.Replace(start, _editor.SelectionLength, expanded);
            _editor.Select(start + expanded.Length, 0);
            _editor.CaretOffset = start + expanded.Length;
        }
        FindNext(forward: true);
    }

    /// <summary>Replace All: one undo step for the whole document; reports the count (P2-006 §7.4).</summary>
    internal int ReplaceAll()
    {
        var query = FindBox.Text ?? string.Empty;
        if (_editor.Document is not { } document || query.Length == 0 || _editor.IsReadOnly)
            return 0;
        var replacement = ReplaceBox.Text ?? string.Empty;
        RememberFind(query);
        QuickFindEngine.Remember(_state.ReplaceHistory, replacement);
        if (ShowPatternError(query))
            return 0;

        var edits = QuickFindEngine.PlanReplaceAll(document.Text, query, replacement, Options, ScopeRange);
        if (edits.Count == 0)
        {
            Show(QuickFindResult.NotFound, query);
            return 0;
        }

        document.BeginUpdate();
        try
        {
            for (var i = edits.Count - 1; i >= 0; i--)
                document.Replace(edits[i].Start, edits[i].Length, edits[i].Replacement);
        }
        finally
        {
            document.EndUpdate();
        }
        FindBox.Classes.Remove("notFound");
        _status?.ShowFindReplaced(edits.Count);
        return edits.Count;
    }

    private bool Show(QuickFindResult result, string query)
    {
        if (!result.Found)
        {
            if (!FindBox.Classes.Contains("notFound"))
                FindBox.Classes.Add("notFound");
            _status?.ShowFindNotFound(query);
            return false;
        }

        FindBox.Classes.Remove("notFound");
        _editor.Select(result.Start, result.Length);
        _editor.CaretOffset = result.End;
        _editor.TextArea.Caret.BringCaretToView();
        if (result.Wrapped)
            _status?.ShowFindWrapped();
        else
            _status?.EndFind();
        return true;
    }

    /// <summary>A malformed expression turns Find what red and says why in the status bar (P2-006 §7.7 †).</summary>
    private bool ShowPatternError(string query)
    {
        if (QuickFindEngine.PatternError(query, Options) is not { } error)
            return false;
        if (!FindBox.Classes.Contains("notFound"))
            FindBox.Classes.Add("notFound");
        _status?.ShowFindInvalidPattern(error);
        return true;
    }

    private void RestoreOptions()
    {
        MatchCaseToggle.IsChecked = _state.MatchCase;
        WholeWordToggle.IsChecked = _state.WholeWord;
        RegexToggle.IsChecked = _state.UseRegularExpressions;
    }

    private void RememberFind(string query)
    {
        QuickFindEngine.Remember(_state.FindHistory, query);
        _state.LastSearchText = query;
    }

    private void OnOptionsChanged()
    {
        _state.MatchCase = MatchCaseToggle.IsChecked == true;
        _state.WholeWord = WholeWordToggle.IsChecked == true;
        _state.UseRegularExpressions = RegexToggle.IsChecked == true;
        FindBox.Classes.Remove("notFound");
        RefreshHighlight();
    }

    private void OnScopeChanged()
    {
        if (IsSelectionScope && _editor.Document is { } document && _editor.SelectionLength > 0)
            CaptureSelectionScope(document, _editor.SelectionStart, _editor.SelectionLength);
        FindBox.Classes.Remove("notFound");
        RefreshHighlight();
    }

    private void CaptureSelectionScope(TextDocument document, int start, int length)
    {
        // Text replaced at either edge of the scope stays inside it.
        var startAnchor = document.CreateAnchor(start);
        startAnchor.MovementType = AnchorMovementType.BeforeInsertion;
        startAnchor.SurviveDeletion = true;
        var endAnchor = document.CreateAnchor(start + length);
        endAnchor.MovementType = AnchorMovementType.AfterInsertion;
        endAnchor.SurviveDeletion = true;
        _selectionScope = new AnchorSegment(startAnchor, endAnchor);
    }

    private void SetReplaceVisible(bool visible)
    {
        _replaceRow.IsVisible = visible;
        _replaceToggleGlyph.Data = Geometry.Parse(visible ? ChevronDown : ChevronRight);
        if (!visible && ReplaceBox.IsKeyboardFocusWithin)
            FindBox.Focus();
    }

    private void RefreshHighlight() => _editor.TextArea.TextView.InvalidateLayer(_highlight.Layer);

    private void HandleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
            return;
        var source = e.Source as Control;
        var inReplace = source?.FindAncestorOfType<TextBox>(includeSelf: true) == ReplaceBox;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Enter, KeyModifiers.None) when inReplace:
                ReplaceNext();
                break;
            case (Key.Enter, KeyModifiers.None):
                FindNext(forward: true);
                break;
            case (Key.Enter, KeyModifiers.Shift):
                FindNext(forward: false);
                break;
            case (Key.Escape, KeyModifiers.None):
                Close();
                break;
            case (Key.C, KeyModifiers.Alt):
                MatchCaseToggle.IsChecked = MatchCaseToggle.IsChecked != true;
                break;
            case (Key.W, KeyModifiers.Alt):
                WholeWordToggle.IsChecked = WholeWordToggle.IsChecked != true;
                break;
            case (Key.E, KeyModifiers.Alt):
                RegexToggle.IsChecked = RegexToggle.IsChecked != true;
                break;
            case (Key.R, KeyModifiers.Alt):
                ReplaceNext();
                break;
            case (Key.A, KeyModifiers.Alt):
                ReplaceAll();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Clipboard and undo act on the focused box rather than the editor text (P2-006 §7.9);
    /// the search commands keep working while focus is inside the panel.</summary>
    private void RegisterCommands(CommandScope scope)
    {
        scope.Register("Cut", () => FocusedBox()?.Cut(), () => FocusedBox() is { } box && box.CanCut);
        scope.Register("Copy", () => FocusedBox()?.Copy(), () => FocusedBox() is { } box && box.CanCopy);
        scope.Register("Paste", () => FocusedBox()?.Paste(), () => FocusedBox() is { } box && box.CanPaste);
        scope.Register("SelectAll", () => FocusedBox()?.SelectAll(), () => FocusedBox() != null);
        scope.Register("Undo", () => FocusedBox()?.Undo(), () => FocusedBox() is { } box && box.CanUndo);
        scope.Register("Redo", () => FocusedBox()?.Redo(), () => FocusedBox() is { } box && box.CanRedo);
        scope.Register("QuickFind", () => Open(replace: false), () => _editor.Document != null);
        scope.Register("QuickReplace", () => Open(replace: true), () => _editor.Document != null);
        scope.Register("FindNext", () => FindNext(forward: true), () => _editor.Document != null);
        scope.Register("FindPrevious", () => FindNext(forward: false), () => _editor.Document != null);
    }

    private TextBox? FocusedBox() =>
        FindBox.IsKeyboardFocusWithin ? FindBox : ReplaceBox.IsKeyboardFocusWithin ? ReplaceBox : null;

    private TextBox CreateBox(string name, string labelKey, Func<List<string>> history)
    {
        var box = new TextBox { Name = name, MinWidth = 200, VerticalAlignment = VerticalAlignment.Center };
        box.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, labelKey));
        box.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(_language, labelKey));
        var historyButton = new Button
        {
            Name = name + "History",
            Content = CreateGlyph(ChevronDown),
            Padding = new Thickness(2),
            Classes = { "explorerToolButton" },
            Focusable = false
        };
        historyButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "QuickFindHistory"));
        historyButton.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, "QuickFindHistory"));
        historyButton.Click += (_, _) =>
        {
            var entries = history();
            if (entries.Count == 0)
                return;
            var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
            foreach (var entry in entries)
            {
                var item = new MenuItem { Header = entry };
                item.Click += (_, _) =>
                {
                    box.Text = entry;
                    box.Focus();
                    box.SelectAll();
                };
                flyout.Items.Add(item);
            }
            flyout.ShowAt(box);
        };
        box.InnerRightContent = historyButton;
        return box;
    }

    private Button CreateButton(string name, string labelKey, string glyph, Action action)
    {
        var button = new Button
        {
            Name = name,
            Content = CreateGlyph(glyph),
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "explorerToolButton" }
        };
        BindLabel(button, labelKey);
        button.Click += (_, _) => action();
        return button;
    }

    private ToggleButton CreateToggle(string name, string labelKey, string text, bool underline)
    {
        var label = new TextBlock
        {
            Text = text,
            FontWeight = FontWeight.SemiBold,
            TextDecorations = underline ? TextDecorations.Underline : null
        };
        // Keep the label readable on the checked background instead of the theme's checked foreground.
        label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable("QuickFindGlyphBrush"));
        var toggle = new ToggleButton
        {
            Name = name,
            Content = label,
            Margin = new Thickness(0, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "explorerToolButton" }
        };
        BindLabel(toggle, labelKey);
        return toggle;
    }

    private ComboBoxItem CreateScopeItem(string key)
    {
        var item = new ComboBoxItem();
        item.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        item.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        return item;
    }

    private void BindLabel(Control control, string key)
    {
        control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        control.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, key + "Tip"));
    }

    private static Grid Row(TextBox box, Button first, Button second)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        row.Children.Add(box);
        Grid.SetColumn(first, 1);
        Grid.SetColumn(second, 2);
        row.Children.Add(first);
        row.Children.Add(second);
        return row;
    }

    private static Path CreateGlyph(string data)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 16,
            Height = 16,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        path.Bind(Shape.StrokeProperty, path.GetResourceObservable("QuickFindGlyphBrush"));
        return path;
    }

    /// <summary>Highlights every match in the visible part of the document while the panel is open (P2-006 §7.2 †).</summary>
    private sealed class QuickFindHighlight(QuickFindPanel panel) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Selection;

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!panel.IsVisible || textView.Document is not { } document || !textView.VisualLinesValid ||
                string.IsNullOrEmpty(panel.FindBox.Text) || textView.VisualLines.Count == 0)
                return;
            if (!panel.TryFindResource("QuickFindMatchBrush", panel.ActualThemeVariant, out var resource) ||
                resource is not IBrush brush)
                return;

            var query = panel.FindBox.Text;
            var options = panel.Options;
            var visibleStart = textView.VisualLines[0].FirstDocumentLine.Offset;
            var visibleEnd = textView.VisualLines[^1].LastDocumentLine.EndOffset;
            // Plain text reads a little past the visible lines so whole-word checks see the neighbouring
            // characters. Pattern matches have no fixed length, so they are searched in the visible lines
            // themselves, which start and end at line breaks (P2-006 §7.2 †).
            var pad = options.Mode == QuickFindMode.Plain ? query.Length + 1 : 0;
            var readStart = Math.Max(0, visibleStart - pad);
            var readEnd = Math.Min(document.TextLength, visibleEnd + pad);
            var text = document.GetText(readStart, readEnd - readStart);
            SearchTextRange? scope = null;
            if (panel.ScopeRange is { } range)
                scope = new SearchTextRange(range.Start - readStart, range.Length);

            var geometry = new BackgroundGeometryBuilder { AlignToWholePixels = true };
            foreach (var match in QuickFindEngine.FindAll(text, query, options, scope))
            {
                var start = match.Start + readStart;
                if (start + match.Length < visibleStart || start > visibleEnd)
                    continue;
                if (pad > 0 && (readStart > 0 && match.Start == 0 || readEnd < document.TextLength && match.End == text.Length))
                    continue;
                geometry.AddSegment(textView, new SimpleSegment(start, match.Length));
            }
            if (geometry.CreateGeometry() is { } shape)
                drawingContext.DrawGeometry(brush, null, shape);
        }
    }
}
