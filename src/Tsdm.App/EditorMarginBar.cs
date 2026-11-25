using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-002 §4.1 information and controls for one query editor pane.</summary>
internal sealed class EditorMarginBar : Border
{
    private readonly Localizer _language;
    private readonly SqlEditor _editor;
    private readonly DropDownButton _zoom;
    private readonly ScrollBar _scrollBar;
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
        _editor = editor;
        Classes.Add("queryMarginBar");
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorMarginName"));

        var zoomPresets = new MenuFlyout();
        foreach (var percent in EditorZoom.Presets)
        {
            var preset = new MenuItem { Header = EditorZoom.FormatPercent(percent) };
            preset.Click += (_, _) =>
            {
                editor.ZoomPercent = percent;
                editor.TextArea.Focus();
            };
            zoomPresets.Items.Add(preset);
        }

        _zoom = new DropDownButton { Name = "MarginZoom", Classes = { "queryMarginButton" }, Flyout = zoomPresets };
        _zoom.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "EditorMarginZoom"));
        var issues = Label("MarginIssues");
        issues.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "EditorMarginIssuesUnavailable"));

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
        editor.TemplateApplied += (_, args) =>
        {
            if (_scrollViewer != null)
                _scrollViewer.ScrollChanged -= OnEditorScrollChanged;
            _scrollViewer = args.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
            if (_scrollViewer != null)
                _scrollViewer.ScrollChanged += OnEditorScrollChanged;
            UpdateScrollBar();
        };

        _caret = Label("MarginCaret");
        var caretCell = new Border { Child = _caret, Focusable = true, Classes = { "queryMarginCaret" } };
        caretCell.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GoToLineTitle"));
        caretCell.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "GoToLineTitle"));
        caretCell.DoubleTapped += async (_, _) => await editor.ShowGoToLineDialogAsync();
        caretCell.KeyDown += async (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space)
            {
                args.Handled = true;
                await editor.ShowGoToLineDialogAsync();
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

        var layout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto,Auto,Auto,Auto")
        };
        Control[] cells = [_zoom, issues, _scrollBar, caretCell, _selection, _indentation, _lineEnding, _encoding];
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            layout.Children.Add(cells[i]);
        }
        Child = layout;

        editor.PropertyChanged += (_, args) =>
        {
            if (args.Property == SqlEditor.ZoomPercentProperty)
                UpdateZoom();
            else if (args.Property == SqlEditor.WordWrapProperty)
                UpdateScrollBar();
        };
        editor.TextArea.Caret.PositionChanged += (_, _) => UpdateCaret();
        editor.TextArea.SelectionChanged += (_, _) => UpdateSelection();
        editor.TextChanged += (_, _) => UpdateDocumentText();
        editor.Options.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(editor.Options.ConvertTabsToSpaces))
                UpdateIndentation();
        };
        AttachedToVisualTree += (_, _) =>
        {
            language.PropertyChanged += OnLanguageChanged;
            UpdateDocumentText();
            UpdateFileFormat();
        };
        DetachedFromVisualTree += (_, _) => language.PropertyChanged -= OnLanguageChanged;
        UpdateZoom();
        UpdateScrollBar();
        UpdateDocumentText();
        UpdateFileFormat();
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
    }

    private void UpdateDocumentText()
    {
        UpdateCaret();
        UpdateSelection();
        UpdateIndentation();
    }

    private void UpdateZoom() => _zoom.Content = EditorZoom.FormatPercent(_editor.ZoomPercent);

    private void OnEditorScrollChanged(object? sender, ScrollChangedEventArgs args) => UpdateScrollBar();

    private void UpdateScrollBar()
    {
        var viewportWidth = _scrollViewer?.Viewport.Width ?? 0;
        _updatingScrollBar = true;
        try
        {
            _scrollBar.IsVisible = !_editor.WordWrap;
            _scrollBar.Maximum = Math.Max(0, (_scrollViewer?.Extent.Width ?? 0) - viewportWidth);
            _scrollBar.ViewportSize = viewportWidth;
            _scrollBar.SmallChange = ((ILogicalScrollable)_editor.TextArea.TextView).ScrollSize.Width;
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
        var caret = _editor.TextArea.Caret;
        _caret.Text = _language.Format("EditorMarginCaret", caret.Line, caret.Column);
    }

    private void UpdateSelection()
    {
        var selection = _editor.TextArea.Selection;
        var characters = selection.Length;
        _selection.IsVisible = characters > 0;
        if (characters == 0 || _editor.Document is not { } document)
            return;

        var lines = 0;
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
        _selection.Text = _language.Format("EditorMarginSelection", characters, lines);
    }

    private void UpdateIndentation() =>
        _indentation.Text = _language[_editor.EditorOptions.UsesSpaceIndentation(_editor.Text)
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
}
