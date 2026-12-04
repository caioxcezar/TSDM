using Avalonia.Controls;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Integrates AvaloniaEdit rectangular (column/box) selection commands and
/// rectangular-shape-preserving clipboard copy, cut, and paste (QE-002 §7, SH-007 §7.4).</summary>
internal static class EditorRectangularSelection
{
    internal static readonly DataFormat<byte[]> RectangularFormat =
        DataFormat.CreateBytesApplicationFormat(RectangleSelection.RectangularSelectionDataType);

    internal static readonly RectangularClipboardTracker ClipboardTracker = new();

    private static readonly byte[] RectangularMarkerBytes = [1];

    /// <summary>Registers the eight SH-007 §7.4 box-selection commands on <paramref name="scope"/>
    /// so both default shortcuts and custom Keyboard Options bindings drive AvaloniaEdit.</summary>
    internal static void RegisterBoxSelectCommands(TextEditor editor, CommandScope scope)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(scope);

        bool HasDocument() => editor.Document != null;
        scope.Register("BoxSelectLeft", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectLeftByCharacter), HasDocument);
        scope.Register("BoxSelectRight", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectRightByCharacter), HasDocument);
        scope.Register("BoxSelectUp", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectUpByLine), HasDocument);
        scope.Register("BoxSelectDown", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectDownByLine), HasDocument);
        scope.Register("BoxSelectLineStart", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectToLineStart), HasDocument);
        scope.Register("BoxSelectLineEnd", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectToLineEnd), HasDocument);
        scope.Register("BoxSelectWordLeft", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectLeftByWord), HasDocument);
        scope.Register("BoxSelectWordRight", () => ExecuteBoxSelect(editor, RectangleSelection.BoxSelectRightByWord), HasDocument);
    }

    /// <summary>Replaces AvaloniaEdit's default Copy, Cut, and Paste command bindings on
    /// <paramref name="editor"/> so rectangular selections preserve their shape on the clipboard
    /// and paste back column-wise.</summary>
    internal static void InstallClipboardHandlers(TextEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.Options.EnableRectangularSelection = true;

        var bindings = editor.TextArea.DefaultInputHandler.Editing.CommandBindings;
        foreach (var existing in bindings.Where(binding =>
            ReferenceEquals(binding.Command, ApplicationCommands.Copy) ||
            ReferenceEquals(binding.Command, ApplicationCommands.Cut) ||
            ReferenceEquals(binding.Command, ApplicationCommands.Paste)).ToArray())
        {
            bindings.Remove(existing);
        }

        bindings.Add(new RoutedCommandBinding(
            ApplicationCommands.Copy,
            (_, args) =>
            {
                if (!CanCopy(editor))
                    return;
                args.Handled = true;
                _ = CopyAsync(editor);
            },
            (_, args) =>
            {
                args.CanExecute = CanCopy(editor);
                args.Handled = true;
            }));

        bindings.Add(new RoutedCommandBinding(
            ApplicationCommands.Cut,
            (_, args) =>
            {
                if (!CanCut(editor))
                    return;
                args.Handled = true;
                _ = CutAsync(editor);
            },
            (_, args) =>
            {
                args.CanExecute = CanCut(editor);
                args.Handled = true;
            }));

        bindings.Add(new RoutedCommandBinding(
            ApplicationCommands.Paste,
            (_, args) =>
            {
                if (!CanPaste(editor))
                    return;
                args.Handled = true;
                _ = PasteAsync(editor);
            },
            (_, args) =>
            {
                args.CanExecute = CanPaste(editor);
                args.Handled = true;
            }));
    }

    internal static void ExecuteBoxSelect(TextEditor editor, RoutedCommand command)
    {
        if (editor.Document == null)
            return;

        editor.Options.EnableRectangularSelection = true;
        editor.TextArea.TextView.EnsureVisualLines();
        command.Execute(null, editor.TextArea);
        editor.TextArea.Caret.BringCaretToView();
    }

    /// <summary>Extracts every row slice of <paramref name="selection"/> separated by
    /// <paramref name="newLine"/>, preserving empty rows at the top, middle, or bottom.</summary>
    internal static string GetRectangularText(TextEditor editor, RectangleSelection selection, string newLine)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(newLine);
        if (editor.Document is not { } document)
            return string.Empty;

        var slices = selection.Segments.Select(segment => document.GetText(segment)).ToArray();
        return RectangularSelectionText.FormatCopy(slices, newLine);
    }

    internal static async Task<bool> CopyAsync(TextEditor editor)
    {
        if (!CanCopy(editor) || editor.Document is not { } document)
            return false;

        var selection = editor.TextArea.Selection;
        if (selection is RectangleSelection rectSelection && !rectSelection.IsEmpty)
        {
            var text = GetRectangularText(editor, rectSelection, Environment.NewLine);
            ClipboardTracker.MarkRectangular(text);
            await WriteClipboardAsync(editor, text, rectangular: true);
            return true;
        }

        if (!selection.IsEmpty)
        {
            var text = TextUtilities.NormalizeNewLines(selection.GetText(), Environment.NewLine);
            ClipboardTracker.MarkStream();
            await WriteClipboardAsync(editor, text, rectangular: false);
            return true;
        }

        if (editor.Options.CutCopyWholeLine)
        {
            var line = document.GetLineByNumber(editor.TextArea.Caret.Line);
            if (editor is SqlEditor { EditorOptions.CutCopyBlankLines: false } &&
                string.IsNullOrWhiteSpace(document.GetText(line.Offset, line.Length)))
                return false;
            var text = document.GetText(line.Offset, line.TotalLength);
            if (line.DelimiterLength == 0)
                text += Environment.NewLine;
            else
                text = TextUtilities.NormalizeNewLines(text, Environment.NewLine);
            ClipboardTracker.MarkStream();
            await WriteClipboardAsync(editor, text, rectangular: false);
            return true;
        }

        return false;
    }

    internal static async Task<bool> CutAsync(TextEditor editor)
    {
        if (!CanCut(editor) || editor.Document is not { } document)
            return false;

        (editor as SqlEditor)?.BreakTypingUndoGroup();

        var selection = editor.TextArea.Selection;
        if (selection is RectangleSelection rectSelection && !rectSelection.IsEmpty)
        {
            if (!await CopyAsync(editor))
                return false;
            rectSelection.ReplaceSelectionWithText(string.Empty);
            editor.TextArea.Caret.BringCaretToView();
            return true;
        }

        if (!selection.IsEmpty)
        {
            if (!await CopyAsync(editor))
                return false;
            selection.ReplaceSelectionWithText(string.Empty);
            editor.TextArea.Caret.BringCaretToView();
            return true;
        }

        if (editor.Options.CutCopyWholeLine)
        {
            var line = document.GetLineByNumber(editor.TextArea.Caret.Line);
            if (editor is SqlEditor { EditorOptions.CutCopyBlankLines: false } &&
                string.IsNullOrWhiteSpace(document.GetText(line.Offset, line.Length)))
                return false;
            if (!await CopyAsync(editor))
                return false;

            var deletable = editor.TextArea.ReadOnlySectionProvider
                .GetDeletableSegments(new SimpleSegment(line.Offset, line.TotalLength))
                .ToArray();
            document.BeginUpdate();
            try
            {
                for (var i = deletable.Length - 1; i >= 0; i--)
                    document.Remove(deletable[i]);
            }
            finally
            {
                document.EndUpdate();
            }

            editor.TextArea.Caret.BringCaretToView();
            return true;
        }

        return false;
    }

    internal static async Task<bool> PasteAsync(TextEditor editor)
    {
        if (!CanPaste(editor) || editor.Document is not { } document)
            return false;

        var clipboard = TopLevel.GetTopLevel(editor)?.Clipboard;
        if (clipboard == null)
            return false;

        using var data = await clipboard.TryGetDataAsync();
        if (data == null)
            return false;

        var rawText = await data.TryGetTextAsync();
        if (string.IsNullOrEmpty(rawText))
            return false;

        var isRectangular = HasRectangularFormat(data) || ClipboardTracker.IsRectangularMatch(rawText);
        var newLine = TextUtilities.GetNewLineFromDocument(document, editor.TextArea.Caret.Line);
        var normalized = TextUtilities.NormalizeNewLines(rawText, newLine);

        (editor as SqlEditor)?.BreakTypingUndoGroup();

        var selection = editor.TextArea.Selection;
        if (selection is RectangleSelection rectSelection)
        {
            var pasteLines = RectangularSelectionText.SplitLines(normalized);
            if (pasteLines.Count == 1)
            {
                rectSelection.ReplaceSelectionWithText(pasteLines[0]);
            }
            else if (isRectangular || pasteLines.Count == rectSelection.Segments.Count())
            {
                ApplyRectangularReplacePaste(editor, document, rectSelection, pasteLines, newLine);
            }
            else
            {
                rectSelection.ReplaceSelectionWithText(normalized);
            }

            editor.TextArea.Caret.BringCaretToView();
            return true;
        }

        if (isRectangular)
        {
            var pasteLines = RectangularSelectionText.SplitLines(normalized);
            ApplyRectangularInsertPaste(editor, document, pasteLines, newLine);
            editor.TextArea.Caret.BringCaretToView();
            return true;
        }

        selection.ReplaceSelectionWithText(normalized);
        editor.TextArea.Caret.BringCaretToView();
        return true;
    }

    private static void ApplyRectangularInsertPaste(
        TextEditor editor,
        TextDocument document,
        IReadOnlyList<string> pasteLines,
        string newLine)
    {
        var tabSize = Math.Max(1, editor.Options.IndentationSize);
        int startLine;
        RectangularPastePlan plan;

        document.BeginUpdate();
        try
        {
            if (!editor.TextArea.Selection.IsEmpty)
                editor.TextArea.Selection.ReplaceSelectionWithText(string.Empty);

            startLine = editor.TextArea.Caret.Line;
            var startDocLine = document.GetLineByNumber(startLine);
            var startCharIndex = Math.Clamp(editor.TextArea.Caret.Offset - startDocLine.Offset, 0, startDocLine.Length);
            var targetVisualColumn = editor.TextArea.Caret.VisualColumn >= 0
                ? editor.TextArea.Caret.VisualColumn
                : RectangularSelectionText.MeasureVisualColumn(document.GetText(startDocLine), startCharIndex, tabSize);

            var existingCount = Math.Min(pasteLines.Count, document.LineCount - startLine + 1);
            var targetLines = new List<TextLineSpan>(existingCount);
            for (var i = 0; i < existingCount; i++)
            {
                var docLine = document.GetLineByNumber(startLine + i);
                targetLines.Add(new TextLineSpan(docLine.Offset, document.GetText(docLine)));
            }

            plan = RectangularSelectionText.PlanInsertPaste(
                targetLines, document.TextLength, targetVisualColumn, pasteLines, newLine, tabSize);
            ApplyEdits(document, plan.Edits);
        }
        finally
        {
            document.EndUpdate();
        }

        editor.TextArea.ClearSelection();
        SetCaret(editor, document, startLine + plan.FinalLineOffsetIndex, plan.FinalColumn);
    }

    private static void ApplyRectangularReplacePaste(
        TextEditor editor,
        TextDocument document,
        RectangleSelection rectSelection,
        IReadOnlyList<string> pasteLines,
        string newLine)
    {
        var tabSize = Math.Max(1, editor.Options.IndentationSize);
        var startLine = Math.Min(rectSelection.StartPosition.Line, rectSelection.EndPosition.Line);
        var endLine = Math.Max(rectSelection.StartPosition.Line, rectSelection.EndPosition.Line);
        var rawSegments = rectSelection.Segments.ToArray();

        var fallbackVisualColumn = Math.Min(rectSelection.StartPosition.VisualColumn, rectSelection.EndPosition.VisualColumn);
        var segments = new List<RectangularSelectionSegment>(rawSegments.Length);
        for (var i = 0; i < rawSegments.Length; i++)
        {
            var seg = rawSegments[i];
            var lineNumber = Math.Clamp(startLine + i, 1, document.LineCount);
            var docLine = document.GetLineByNumber(lineNumber);
            var lineText = document.GetText(docLine);
            var targetVisual = seg.StartVisualColumn >= 0
                ? seg.StartVisualColumn
                : fallbackVisualColumn >= 0
                    ? fallbackVisualColumn
                    : RectangularSelectionText.MeasureVisualColumn(lineText, seg.StartOffset - docLine.Offset, tabSize);
            segments.Add(new RectangularSelectionSegment(docLine.Offset, lineText, seg.StartOffset, seg.Length, targetVisual));
        }

        var extraRows = Math.Max(0, pasteLines.Count - segments.Count);
        var followingLines = new List<TextLineSpan>(extraRows);
        for (var i = 0; i < extraRows && endLine + 1 + i <= document.LineCount; i++)
        {
            var docLine = document.GetLineByNumber(endLine + 1 + i);
            followingLines.Add(new TextLineSpan(docLine.Offset, document.GetText(docLine)));
        }

        var plan = RectangularSelectionText.PlanReplacePaste(
            segments, followingLines, document.TextLength, pasteLines, newLine, tabSize);

        document.BeginUpdate();
        try
        {
            ApplyEdits(document, plan.Edits);
        }
        finally
        {
            document.EndUpdate();
        }

        editor.TextArea.ClearSelection();
        SetCaret(editor, document, startLine + plan.FinalLineOffsetIndex, plan.FinalColumn);
    }

    private static void ApplyEdits(TextDocument document, IReadOnlyList<TextEdit> edits)
    {
        for (var i = edits.Count - 1; i >= 0; i--)
        {
            var edit = edits[i];
            document.Replace(edit.Offset, edit.Length, edit.Replacement);
        }
    }

    private static void SetCaret(TextEditor editor, TextDocument document, int lineNumber, int zeroBasedColumn)
    {
        var clampedLine = Math.Clamp(lineNumber, 1, document.LineCount);
        var docLine = document.GetLineByNumber(clampedLine);
        var clampedCol = Math.Clamp(zeroBasedColumn, 0, docLine.Length);
        editor.CaretOffset = docLine.Offset + clampedCol;
    }

    private static bool HasRectangularFormat(IAsyncDataTransfer data) =>
        data.Formats.Any(format =>
            string.Equals(format.Identifier, RectangleSelection.RectangularSelectionDataType, StringComparison.Ordinal));

    private static async Task WriteClipboardAsync(TextEditor editor, string text, bool rectangular)
    {
        if (TopLevel.GetTopLevel(editor)?.Clipboard is not { } clipboard)
            return;

        var item = new DataTransferItem();
        item.Set(DataFormat.Text, text);
        if (rectangular)
            item.Set(RectangularFormat, RectangularMarkerBytes);

        var dataTransfer = new DataTransfer();
        dataTransfer.Add(item);
        await clipboard.SetDataAsync(dataTransfer);
    }

    private static bool CanCopy(TextEditor editor) =>
        editor.Document != null && (editor.Options.CutCopyWholeLine || !editor.TextArea.Selection.IsEmpty);

    private static bool CanCut(TextEditor editor) =>
        !editor.IsReadOnly && editor.Document != null && (editor.Options.CutCopyWholeLine || !editor.TextArea.Selection.IsEmpty);

    private static bool CanPaste(TextEditor editor) =>
        !editor.IsReadOnly && editor.Document != null;
}
