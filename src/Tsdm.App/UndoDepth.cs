using System.Reflection;
using AvaloniaEdit.Document;

namespace Tsdm.App;

/// <summary>Number of undo or redo steps on an AvaloniaEdit <see cref="UndoStack"/>. The stack
/// keeps its steps private, so the count is read from its internal deques when present; if a
/// future AvaloniaEdit renames them, the count falls back to 1 while a step is available.</summary>
internal static class UndoDepth
{
    private static readonly FieldInfo? UndoSteps =
        typeof(UndoStack).GetField("_undostack", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo? RedoSteps =
        typeof(UndoStack).GetField("_redostack", BindingFlags.Instance | BindingFlags.NonPublic);

    public static int Count(UndoStack? stack, bool redo)
    {
        if (stack == null || !(redo ? stack.CanRedo : stack.CanUndo))
            return 0;

        var steps = (redo ? RedoSteps : UndoSteps)?.GetValue(stack);
        return steps?.GetType().GetProperty("Count")?.GetValue(steps) is int count && count > 0 ? count : 1;
    }
}
