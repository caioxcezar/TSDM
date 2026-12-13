using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-002 §4.1 information and controls for one query editor pane.</summary>
internal sealed class EditorMarginBar : Border
{
    private readonly Localizer _language;
    private SqlEditor _activeEditor;
    private SqlEditor _scrollEditor;
    private readonly DropDownButton _zoom;
    private readonly Button _issues;
    private readonly TextBlock _issuesText;
    private int? _issueCount;
    private readonly ScrollBar _scrollBar;
    private readonly Border _caretCell;
    private readonly TextBlock _caret;
    private readonly TextBlock _selection;
    private readonly TextBlock _indentation;
    private readonly Button _lineEnding;
    private readonly Button _encoding;
    private readonly MenuItem _convertToCrLf;
    private readonly MenuItem _convertToLf;
    private ScrollViewer? _scrollViewer;
    private TextFileFormat _format = TextFileFormat.Default;
    private bool _updatingScrollBar;

    public EditorMarginBar(Localizer language, SqlEditor editor)
    {
        _language = language;
        _activeEditor = editor;
        _scrollEditor = editor;
        Classes.Add("queryMarginBar");
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorMarginName"));

        var zoomPresets = new MenuFlyout();
        foreach (var percent in EditorZoom.Presets)
        {
            var preset = new MenuItem { Header = EditorZoom.FormatPercent(percent) };
            preset.Click += (_, _) =>
            {
                _activeEditor.ZoomPercent = percent;
                _activeEditor.TextArea.Focus();
            };
            zoomPresets.Items.Add(preset);
        }

        _zoom = new DropDownButton { Name = "MarginZoom", Classes = { "queryMarginButton" }, Flyout = zoomPresets };
        _zoom.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorMarginZoom"));
        _issues = MarginButton("OpenMarginErrorList", "ErrorList");
        _issuesText = Label("MarginIssues");
        _issues.Content = _issuesText;
        _issues.Click += (_, _) => ErrorListRequested?.Invoke(this, EventArgs.Empty);
        SetIssueCount(null);

        _scrollBar = new ScrollBar
        {
            Name = "MarginHorizontalScrollBar",
            Orientation = Orientation.Horizontal,
            AllowAutoHide = false,
            FlowDirection = Avalonia.Media.FlowDirection.LeftToRight,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0)
        };
        _scrollBar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorMarginScroll"));
        _scrollBar.ValueChanged += (_, _) =>
        {
            if (!_updatingScrollBar && _scrollViewer is { } scrollViewer)
                scrollViewer.Offset = new Vector(_scrollBar.Value, scrollViewer.Offset.Y);
        };

        _caret = Label("MarginCaret");
        _caretCell = new Border { Child = _caret, Focusable = true, Classes = { "queryMarginCaret" } };
        _caretCell.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GoToLineTitle"));
        _caretCell.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "GoToLineTitle"));
        _caretCell.DoubleTapped += async (_, _) => await _activeEditor.ShowGoToLineDialogAsync();
        _caretCell.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space)
            {
                args.Handled = true;
                await _activeEditor.ShowGoToLineDialogAsync();
            }
        };
        _selection = Label("MarginSelection");
        _indentation = Label("MarginIndentation");
        _convertToCrLf = new MenuItem();
        _convertToCrLf.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(language, "EditorMarginConvertCrLf"));
        _convertToLf = new MenuItem();
        _convertToLf.Bind(HeaderedSelectingItemsControl.HeaderProperty, LocExtension.Bind(language, "EditorMarginConvertLf"));
        _lineEnding = MarginButton("MarginLineEnding", "EditorMarginLineEnding");
        _lineEnding.Flyout = new MenuFlyout { Items = { _convertToCrLf, _convertToLf } };
        _encoding = MarginButton("MarginEncoding", "AdvancedSaveOptions");

        var tools = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"),
            Children = { _zoom, _issues, _scrollBar }
        };
        Grid.SetColumn(_issues, 1);
        Grid.SetColumn(_scrollBar, 2);
        var details = new WrapPanel
        {
            Children = { _caretCell, _selection, _indentation, _lineEnding, _encoding }
        };
        Child = new MarginLayout(tools, details);

        SubscribeActiveEditor(editor);
        SubscribeScrollEditor(editor);
        AttachedToVisualTree += (_, _) =>
        {
            language.PropertyChanged += OnLanguageChanged;
            UpdateDisplayOptions();
            UpdateDocumentText();
            UpdateFileFormat();
        };
        DetachedFromVisualTree += (_, _) => language.PropertyChanged -= OnLanguageChanged;
        UpdateZoom();
        UpdateScrollBar();
        UpdateDisplayOptions();
        UpdateDocumentText();
        UpdateFileFormat();
    }

    /// <summary>Rebinds caret, selection, zoom and Go To Line indicators to the focused split pane.</summary>
    public void SetActiveEditor(SqlEditor editor)
    {
        if (ReferenceEquals(_activeEditor, editor))
            return;
        UnsubscribeActiveEditor(_activeEditor);
        _activeEditor = editor;
        SubscribeActiveEditor(editor);
        UpdateZoom();
        UpdateDisplayOptions();
        UpdateDocumentText();
    }

    /// <summary>Rebinds the margin horizontal scrollbar to the bottom-most editor pane.</summary>
    public void SetScrollEditor(SqlEditor editor)
    {
        if (ReferenceEquals(_scrollEditor, editor))
            return;
        UnsubscribeScrollEditor(_scrollEditor);
        _scrollEditor = editor;
        SubscribeScrollEditor(editor);
        UpdateScrollBar();
        UpdateBarVisibility();
    }

    private void SubscribeActiveEditor(SqlEditor editor)
    {
        editor.PropertyChanged += OnActiveEditorPropertyChanged;
        editor.OptionsChanged += OnActiveEditorOptionsChanged;
        editor.TextArea.Caret.PositionChanged += OnActiveCaretPositionChanged;
        editor.TextArea.SelectionChanged += OnActiveSelectionChanged;
        editor.TextChanged += OnActiveTextChanged;
        editor.Options.PropertyChanged += OnActiveOptionsPropertyChanged;
    }

    private void UnsubscribeActiveEditor(SqlEditor editor)
    {
        editor.PropertyChanged -= OnActiveEditorPropertyChanged;
        editor.OptionsChanged -= OnActiveEditorOptionsChanged;
        editor.TextArea.Caret.PositionChanged -= OnActiveCaretPositionChanged;
        editor.TextArea.SelectionChanged -= OnActiveSelectionChanged;
        editor.TextChanged -= OnActiveTextChanged;
        editor.Options.PropertyChanged -= OnActiveOptionsPropertyChanged;
    }

    private void SubscribeScrollEditor(SqlEditor editor)
    {
        editor.TemplateApplied += OnScrollEditorTemplateApplied;
        editor.PropertyChanged += OnScrollEditorPropertyChanged;
        editor.OptionsChanged += OnScrollEditorOptionsChanged;
        AttachScrollViewer(editor.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(sv => sv.Name == "PART_ScrollViewer"));
    }

    private void UnsubscribeScrollEditor(SqlEditor editor)
    {
        editor.TemplateApplied -= OnScrollEditorTemplateApplied;
        editor.PropertyChanged -= OnScrollEditorPropertyChanged;
        editor.OptionsChanged -= OnScrollEditorOptionsChanged;
        AttachScrollViewer(null);
    }

    private void AttachScrollViewer(ScrollViewer? viewer)
    {
        if (ReferenceEquals(_scrollViewer, viewer))
            return;
        if (_scrollViewer != null)
            _scrollViewer.ScrollChanged -= OnEditorScrollChanged;
        _scrollViewer = viewer;
        if (_scrollViewer != null)
            _scrollViewer.ScrollChanged += OnEditorScrollChanged;
    }

    private void OnScrollEditorTemplateApplied(object? sender, TemplateAppliedEventArgs args)
    {
        AttachScrollViewer(args.NameScope.Find<ScrollViewer>("PART_ScrollViewer"));
        UpdateScrollBar();
    }

    private void OnScrollEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == SqlEditor.WordWrapProperty)
        {
            UpdateScrollBar();
            UpdateBarVisibility();
        }
    }

    private void OnScrollEditorOptionsChanged(object? sender, EditorOptions options)
    {
        UpdateScrollBar();
        UpdateBarVisibility();
    }

    private void OnActiveEditorOptionsChanged(object? sender, EditorOptions options)
    {
        UpdateDisplayOptions();
        UpdateIndentation();
        UpdateSelection();
    }

    private void OnActiveEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == SqlEditor.ZoomPercentProperty)
            UpdateZoom();
    }

    private void OnActiveCaretPositionChanged(object? sender, EventArgs args) => UpdateCaret();

    private void OnActiveSelectionChanged(object? sender, EventArgs args) => UpdateSelection();

    private void OnActiveTextChanged(object? sender, EventArgs args) => UpdateDocumentText();

    private void OnActiveOptionsPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(_activeEditor.Options.ConvertTabsToSpaces))
            UpdateIndentation();
    }

    public void BindFileCommands(CommandRegistry commands)
    {
        _convertToCrLf.Command = commands["CrLf"];
        _convertToLf.Command = commands["Lf"];
        _encoding.Command = commands["AdvancedSaveOptions"];
    }

    public void SetFileFormat(TextFileFormat format)
    {
        _format = format;
        UpdateFileFormat();
    }

    internal event EventHandler? ErrorListRequested;

    internal void SetIssueCount(int? count)
    {
        _issueCount = count;
        _issuesText.Text = count switch
        {
            null => _language["EditorMarginIssuesUnavailable"],
            0 => _language["EditorMarginNoIssues"],
            int errors => _language.Format("ErrorListErrorCount", errors)
        };
    }

    private Button MarginButton(string name, string action)
    {
        var button = new Button { Name = name, Classes = { "queryMarginButton" } };
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, action));
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, action));
        return button;
    }

    private static TextBlock Label(string name) => new()
    {
        Name = name,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(4, 0)
    };

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != "Item[]")
            return;
        UpdateDocumentText();
        UpdateFileFormat();
        SetIssueCount(_issueCount);
    }

    private void UpdateDocumentText()
    {
        UpdateCaret();
        UpdateSelection();
        UpdateIndentation();
    }

    private void UpdateZoom() => _zoom.Content = EditorZoom.FormatPercent(_activeEditor.ZoomPercent);

    private void OnEditorScrollChanged(object? sender, ScrollChangedEventArgs args) => UpdateScrollBar();

    private void UpdateDisplayOptions()
    {
        var opts = _activeEditor.EditorOptions;
        var showContext = opts.ShowEditingContext;
        _zoom.IsVisible = showContext && opts.ShowZoomControl;
        _issues.IsVisible = showContext && opts.ShowFileHealthIndicator;
        _caretCell.IsVisible = showContext && opts.ShowLineCol;
        _indentation.IsVisible = showContext && opts.ShowTabSpace;
        _lineEnding.IsVisible = showContext && opts.ShowLineEndings;
        _encoding.IsVisible = showContext && opts.ShowEncoding;
        UpdateBarVisibility();
    }

    private void UpdateBarVisibility()
    {
        var opts = _activeEditor.EditorOptions;
        var hasVisibleCell = opts.ShowEditingContext && (
            opts.ShowZoomControl ||
            opts.ShowFileHealthIndicator ||
            opts.ShowLineCol ||
            opts.ShowSelectionInfo ||
            opts.ShowTabSpace ||
            opts.ShowLineEndings ||
            opts.ShowEncoding);
        IsVisible = _scrollBar.IsVisible || hasVisibleCell;
    }

    private void UpdateScrollBar()
    {
        var viewportWidth = _scrollViewer?.Viewport.Width ?? 0;
        _updatingScrollBar = true;
        try
        {
            _scrollBar.IsVisible = !_scrollEditor.WordWrap && _scrollEditor.EditorOptions.ShowHorizontalScrollBar;
            _scrollBar.Maximum = Math.Max(0, (_scrollViewer?.Extent.Width ?? 0) - viewportWidth);
            _scrollBar.ViewportSize = viewportWidth;
            _scrollBar.SmallChange = ((ILogicalScrollable)_scrollEditor.TextArea.TextView).ScrollSize.Width;
            _scrollBar.LargeChange = viewportWidth;
            _scrollBar.Value = _scrollViewer?.Offset.X ?? 0;
        }
        finally
        {
            _updatingScrollBar = false;
        }
    }

    private void UpdateCaret()
    {
        var caret = _activeEditor.TextArea.Caret;
        _caret.Text = _language.Format("EditorMarginCaret", caret.Line, caret.Column);
    }

    private void UpdateSelection()
    {
        var selection = _activeEditor.TextArea.Selection;
        var characters = selection.Length;
        var opts = _activeEditor.EditorOptions;
        _selection.IsVisible = opts.ShowEditingContext && opts.ShowSelectionInfo && characters > 0;
        if (characters == 0 || _activeEditor.Document is not { } document)
            return;

        int lines;
        if (selection is RectangleSelection)
        {
            lines = Math.Abs(selection.EndPosition.Line - selection.StartPosition.Line) + 1;
        }
        else
        {
            lines = 0;
            var lastCountedLine = 0;
            foreach (var segment in selection.Segments)
            {
                if (segment.Length == 0 || segment.EndOffset > document.TextLength)
                    continue;
                var firstLine = document.GetLineByOffset(segment.StartOffset).LineNumber;
                var lastLine = document.GetLineByOffset(segment.EndOffset - 1).LineNumber;
                lines += Math.Max(0, lastLine - Math.Max(lastCountedLine, firstLine - 1));
                lastCountedLine = lastLine;
            }
        }
        _selection.Text = _language.Format("EditorMarginSelection", characters, lines);
    }

    private void UpdateIndentation() =>
        _indentation.Text = _language[_activeEditor.EditorOptions.UsesSpaceIndentation(_activeEditor.Text)
            ? "EditorMarginSpaces"
            : "EditorMarginTabs"];

    private void UpdateFileFormat()
    {
        _lineEnding.Content = _language[_format switch
        {
            { HasMixedLineEndings: true } => "EditorMarginMixed",
            { LineEnding: LineEndingStyle.CrLf } => "CrLf",
            { LineEnding: LineEndingStyle.Cr } => "EditorMarginCr",
            _ => "Lf"
        }];
        _encoding.Content = _format.Encoding.CodePage switch
        {
            65001 => _language[_format.Encoding.HasBom ? "EditorMarginUtf8Bom" : "EditorMarginUtf8"],
            1200 => _language["Utf16Le"],
            1201 => _language["Utf16Be"],
            1252 => _language["EditorMarginWindows1252"],
            _ => _format.Encoding.CreateEncoding().WebName
        };
    }

    private sealed class MarginLayout : Panel
    {
        private readonly Grid _tools;
        private readonly WrapPanel _details;
        private bool _stacked;

        public MarginLayout(Grid tools, WrapPanel details)
        {
            _tools = tools;
            _details = details;
            Children.Add(tools);
            Children.Add(details);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var naturalSize = new Size(double.PositiveInfinity, availableSize.Height);
            _tools.Measure(naturalSize);
            _details.Measure(naturalSize);
            _stacked = _tools.DesiredSize.Width + _details.DesiredSize.Width > availableSize.Width;

            if (_stacked)
            {
                _tools.Measure(availableSize);
                _details.Measure(availableSize);
                return new Size(Math.Max(_tools.DesiredSize.Width, _details.DesiredSize.Width),
                    _tools.DesiredSize.Height + _details.DesiredSize.Height);
            }

            _tools.Measure(new Size(availableSize.Width - _details.DesiredSize.Width, availableSize.Height));
            return new Size(_tools.DesiredSize.Width + _details.DesiredSize.Width,
                Math.Max(_tools.DesiredSize.Height, _details.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var detailsWidth = Math.Min(_details.DesiredSize.Width, finalSize.Width);
            var toolsHeight = _stacked ? Math.Min(_tools.DesiredSize.Height, finalSize.Height) : finalSize.Height;
            var detailsTop = _stacked ? toolsHeight : 0;
            _tools.Arrange(new Rect(0, 0, _stacked ? finalSize.Width : finalSize.Width - detailsWidth, toolsHeight));
            _details.Arrange(new Rect(finalSize.Width - detailsWidth, detailsTop, detailsWidth, finalSize.Height - detailsTop));
            return finalSize;
        }
    }
}
