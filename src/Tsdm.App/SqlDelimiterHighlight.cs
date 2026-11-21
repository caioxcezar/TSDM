using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class SqlDelimiterHighlight(TextView view) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Selection;
    public SqlDelimiterPair? Pair { get; private set; }
    public IBrush? Brush { get; set; }

    public void Show(SqlDelimiterPair? pair)
    {
        if (Pair == pair)
            return;
        Pair = pair;
        view.InvalidateLayer(Layer);
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (Pair is not { } pair || Brush is null || !textView.VisualLinesValid)
            return;
        var geometry = new BackgroundGeometryBuilder { AlignToWholePixels = true };
        Add(pair.Opening);
        Add(pair.Closing);
        if (geometry.CreateGeometry() is { } shape)
            drawingContext.DrawGeometry(Brush, null, shape);

        void Add(SqlDelimiter delimiter)
        {
            geometry.AddSegment(textView, new SimpleSegment(delimiter.Start, delimiter.Length));
            if (delimiter.Qualifier is { } qualifier)
                geometry.AddSegment(textView, new SimpleSegment(qualifier.Start, qualifier.Length));
        }
    }
}
