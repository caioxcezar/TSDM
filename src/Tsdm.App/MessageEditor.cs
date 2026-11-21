using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Tsdm.App;

internal sealed class MessageEditor : TextEditor
{
    private readonly Dictionary<int, int?> _errors = [];

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public MessageEditor()
    {
        Name = "QueryOutput";
        IsReadOnly = true;
        WordWrap = false;
        Classes.Add("messagesText");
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
        ActualThemeVariantChanged += (_, _) => TextArea.TextView.Redraw();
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

    internal IBrush? ErrorForeground(int line) => _errors.ContainsKey(line)
        ? ActualThemeVariant == ThemeVariant.Dark ? Brushes.LightCoral : Brushes.DarkRed
        : null;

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
