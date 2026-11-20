using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class SqlEditor : TextEditor
{
    // QE-002 §4 margin widths, left to right around the line numbers.
    internal const double IndicatorMarginWidth = 16;
    internal const double OutliningMarginWidth = 12;

    private readonly TypingUndoGrouping _typing = new();
    private object _burst = new();
    private bool _typingGroupOpen;
    private bool _arrangingMargins;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SqlEditor(Localizer language)
    {
        Classes.Add("sqlEditor");
        SetValue(MainWindow.IsTextEditorProperty, true);
        Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SqlEditorName"));
        IndicatorMargin = new EditorStripMargin("IndicatorMargin", IndicatorMarginWidth);
        OutliningMargin = new EditorStripMargin("OutliningMargin", OutliningMarginWidth);
        ChangeBar = new ChangeBarMargin();
        ChangeBar.Bind(ChangeBarMargin.UnsavedBrushProperty, ChangeBar.GetResourceObservable("ChangeBarUnsavedBrush"));
        ChangeBar.Bind(ChangeBarMargin.SavedBrushProperty, ChangeBar.GetResourceObservable("ChangeBarSavedBrush"));
        TextArea.TextView.Bind(TextView.CurrentLineBackgroundProperty, this.GetResourceObservable("EditorCurrentLineBrush"));
        // A zero-width pen; a null pen leaves the highlight renderer on its default green border.
        TextArea.TextView.Bind(TextView.CurrentLineBorderProperty, this.GetResourceObservable("EditorCurrentLineBorder"));
        ApplyOptions(EditorOptions.Default);
        TextArea.TextEntering += BeginTyping;
        TextArea.TextEntered += (_, _) => EndTyping();
        ActualThemeVariantChanged += (_, _) => RefreshHighlighting();
        RefreshHighlighting();
    }

    public EditorStripMargin IndicatorMargin { get; }
    public ChangeBarMargin ChangeBar { get; }
    public EditorStripMargin OutliningMargin { get; }
    public EditorOptions EditorOptions { get; private set; } = EditorOptions.Default;

    /// <summary>Applies QE-002 §5 view options to this editor.</summary>
    public void ApplyOptions(EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        EditorOptions = options;
        // AvaloniaEdit uses one width for tab stops and indentation; Q-07 indents by IndentSize.
        Options.IndentationSize = options.TabSize;
        Options.ConvertTabsToSpaces = options.InsertSpaces;
        Options.EnableVirtualSpace = options.VirtualSpace;
        Options.CutCopyWholeLine = options.CutCopyWholeLine;
        Options.EnableTextDragDrop = options.DragDropEditing;
        Options.HighlightCurrentLine = options.HighlightCurrentLine;
        ChangeBar.IsTracking = options.TrackChanges;
        ShowLineNumbers = options.LineNumbers;
        ArrangeMargins();
    }

    /// <summary>Registers the Edit menu commands: clipboard and selection on the editor's focus
    /// scope, Undo and Redo on the document so they follow the document wherever focus is.</summary>
    internal void RegisterCommands(CommandScope focus, CommandScope document, Action refresh)
    {
        SetValue(MainWindow.CommandScopeProperty, focus);
        document.Register("Undo", () => Undo(), () => CanUndo);
        document.Register("Redo", () => Redo(), () => CanRedo);
        focus.Register("Cut", Cut, () => CanCut);
        focus.Register("Copy", Copy, () => CanCopy);
        focus.Register("Paste", Paste, () => CanPaste);
        focus.Register("Delete", Delete, () => CanDelete);
        focus.Register("SelectAll", SelectAll, () => CanSelectAll);
        TextArea.SelectionChanged += (_, _) => refresh();
        TextChanged += (_, _) => refresh();
        DocumentChanged += (_, _) => refresh();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowLineNumbersProperty)
            Dispatcher.UIThread.Post(ArrangeMargins, DispatcherPriority.Send);
    }

    /// <summary>Keeps the QE-002 §4 order: indicator, line numbers, change bar, outlining.
    /// AvaloniaEdit inserts its line-number margin and a dotted separator at the front.</summary>
    private void ArrangeMargins()
    {
        if (_arrangingMargins)
            return;
        _arrangingMargins = true;
        try
        {
            var margins = TextArea.LeftMargins;
            foreach (var separator in margins.OfType<Line>().ToArray())
                margins.Remove(separator);
            var index = 0;
            Place(IndicatorMargin);
            if (margins.OfType<LineNumberMargin>().FirstOrDefault() is { } numbers)
                Place(numbers);
            Place(ChangeBar);
            Place(OutliningMargin);

            void Place(Control margin)
            {
                var current = margins.IndexOf(margin);
                if (current != index)
                {
                    if (current >= 0)
                        margins.RemoveAt(current);
                    margins.Insert(index, margin);
                }
                index++;
            }
        }
        finally { _arrangingMargins = false; }
    }

    private void BeginTyping(object? sender, TextInputEventArgs e)
    {
        EndTyping();
        if (string.IsNullOrEmpty(e.Text) || Document is not { } document)
            return;
        var undo = document.UndoStack;
        var continues = _typing.Continues(e.Text, CaretOffset, !TextArea.Selection.IsEmpty)
            && ReferenceEquals(undo.LastGroupDescriptor, _burst);
        if (continues)
        {
            undo.StartContinuedUndoGroup(_burst);
        }
        else
        {
            _burst = new object();
            undo.StartUndoGroup(_burst);
        }
        _typingGroupOpen = true;
        // TextEntered is skipped when a later handler consumes the input; close the group anyway.
        Dispatcher.UIThread.Post(EndTyping, DispatcherPriority.Send);
    }

    private void EndTyping()
    {
        if (!_typingGroupOpen)
            return;
        _typingGroupOpen = false;
        Document?.UndoStack.EndUndoGroup();
    }

    private void RefreshHighlighting()
    {
        using var stream = AssetLoader.Open(new Uri("avares://Tsdm.App/Assets/Editor/Sql.xshd"));
        var definition = XDocument.Load(stream);
        var variant = ActualThemeVariant ?? ThemeVariant.Light;
        var resources = (DesktopApp)Application.Current!;
        foreach (var color in definition.Root!.Elements(definition.Root.Name.Namespace + "Color"))
        {
            var key = $"Sql{color.Attribute("name")!.Value}Brush";
            for (ThemeVariant? current = variant; current != null; current = current.InheritVariant)
            {
                if (resources.TryGetResource(key, current, out var value) && value is ISolidColorBrush brush)
                {
                    color.SetAttributeValue("foreground", brush.Color.ToString());
                    break;
                }
            }
        }

        using var reader = definition.CreateReader();
        SyntaxHighlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
