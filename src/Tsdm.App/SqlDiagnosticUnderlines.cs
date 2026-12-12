using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class SqlDiagnosticUnderlines(TextView view) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Selection;
    public IBrush? Brush { get; set; }
    public IReadOnlyList<SqlSyntaxDiagnostic> Diagnostics { get; private set; } = [];

    public void Show(IReadOnlyList<SqlSyntaxDiagnostic> diagnostics)
    {
        Diagnostics = diagnostics;
        view.InvalidateLayer(Layer);
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (Diagnostics.Count == 0 || Brush is not { } brush || !textView.VisualLinesValid || textView.VisualLines.Count == 0)
            return;

        var first = textView.VisualLines[0].FirstDocumentLine.Offset;
        var last = textView.VisualLines[^1].LastDocumentLine.EndOffset;
        var pen = new Pen(brush);
        var wave = new StreamGeometry();
        using (var path = wave.Open())
        {
            foreach (var diagnostic in Diagnostics)
            {
                if (diagnostic.Length == 0 || diagnostic.Start + diagnostic.Length <= first || diagnostic.Start >= last)
                    continue;

                var segment = new SimpleSegment(diagnostic.Start, diagnostic.Length);
                foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
                {
                    var left = Math.Max(0, rect.Left);
                    var right = Math.Min(textView.Bounds.Width, rect.Right);
                    if (left >= right)
                        continue;
                    path.BeginFigure(new Point(left, rect.Bottom - 2), isFilled: false);
                    var rise = true;
                    for (var x = left + 2; x < right; x += 2)
                    {
                        path.LineTo(new Point(x, rect.Bottom - (rise ? 3 : 1)));
                        rise = !rise;
                    }
                    path.LineTo(new Point(right, rect.Bottom - 2));
                    path.EndFigure(isClosed: false);
                }
            }
        }
        drawingContext.DrawGeometry(null, pen, wave);
    }
}
