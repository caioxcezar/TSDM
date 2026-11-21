using Avalonia;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Tsdm.App;

internal sealed class MessageEditor : TextEditor
{
    public static readonly StyledProperty<IBrush?> ErrorBrushProperty =
        AvaloniaProperty.Register<MessageEditor, IBrush?>(nameof(ErrorBrush));

    private readonly Dictionary<int, int?> _errors = [];

    public IBrush? ErrorBrush
    {
        get => GetValue(ErrorBrushProperty);
        set => SetValue(ErrorBrushProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public MessageEditor()
    {
        Name = "QueryOutput";
        IsReadOnly = true;
        WordWrap = false;
        Classes.Add("messagesText");
        this.Bind(ErrorBrushProperty, new DynamicResourceExtension("QueryMessageErrorBrush"));
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        TextArea.TextView.LineTransformers.Add(new ErrorColorizer(this));
        TextArea.AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (args.ClickCount == 2 && args.GetCurrentPoint(TextArea).Properties.IsLeftButtonPressed &&
                GetPositionFromPoint(args.GetPosition(this)) is { } position && Navigate(position.Line))
                args.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        TextArea.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && Navigate(TextArea.Caret.Line))
                args.Handled = true;
            else if (args.Key == Key.F6)
            {
                EditorRequested?.Invoke(null);
                args.Handled = true;
            }
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ErrorBrushProperty)
            TextArea.TextView.Redraw();
    }

    public event Action<int?>? EditorRequested;

    public void MarkError(int firstLine, int lineCount, int? editorLine)
    {
        for (int line = firstLine; line < firstLine + lineCount; line++)
            _errors.Add(line, editorLine);
    }

    public void ClearMessages()
    {
        _errors.Clear();
        Text = string.Empty;
    }

    internal IBrush? ErrorForeground(int line) => _errors.ContainsKey(line) ? ErrorBrush : null;

    private bool Navigate(int line)
    {
        if (!_errors.TryGetValue(line, out var target) || target is null)
            return false;
        EditorRequested?.Invoke(target);
        return true;
    }

    private sealed class ErrorColorizer(MessageEditor editor) : DocumentColorizingTransformer
    {
        protected override void ColorizeLine(DocumentLine line)
        {
            if (line.Length > 0 && editor.ErrorForeground(line.LineNumber) is { } foreground)
                ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(foreground));
        }
    }
}
