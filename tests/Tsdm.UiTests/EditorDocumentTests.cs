using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class EditorDocumentTests
{
    [AvaloniaFact]
    public void QE002_MarginsAreIndicatorLineNumbersChangeBarAndOutliningAfterToggles()
    {
        var (window, editor) = ShowEditor(string.Empty);
        try
        {
            AssertMargins(editor, lineNumbers: true);
            Assert.Equal(16, editor.IndicatorMargin.Bounds.Width);
            Assert.Equal(4, editor.ChangeBar.Bounds.Width);
            Assert.Equal(12, editor.OutliningMargin.Bounds.Width);

            editor.ApplyOptions(editor.EditorOptions with { LineNumbers = false });
            Update(window);
            AssertMargins(editor, lineNumbers: false);

            editor.ShowLineNumbers = true;
            Update(window);
            AssertMargins(editor, lineNumbers: true);
        }
        finally { window.Close(); }

        static void AssertMargins(SqlEditor editor, bool lineNumbers)
        {
            var margins = editor.TextArea.LeftMargins;
            Assert.Same(editor.IndicatorMargin, margins[0]);
            if (lineNumbers)
                Assert.IsType<LineNumberMargin>(margins[1]);
            Assert.Equal([editor.ChangeBar, editor.OutliningMargin], margins.Skip(lineNumbers ? 2 : 1));
        }
    }

    [AvaloniaFact]
    public void QE002_EditorStartsWithCapturedViewDefaults()
    {
        var (window, editor) = ShowEditor(string.Empty);
        try
        {
            Assert.Same(EditorOptions.Default, editor.EditorOptions);
            Assert.True(editor.ShowLineNumbers);
            Assert.Equal(4, editor.Options.IndentationSize);
            Assert.False(editor.Options.ConvertTabsToSpaces);
            Assert.False(editor.Options.EnableVirtualSpace);
            Assert.True(editor.Options.CutCopyWholeLine);
            Assert.True(editor.Options.HighlightCurrentLine);
            Assert.True(editor.ChangeBar.IsVisible);
            Assert.NotNull(editor.TextArea.TextView.CurrentLineBackground);
            Assert.Equal(0, editor.TextArea.TextView.CurrentLineBorder?.Thickness);

            // Virtual space off: Right at the end of a line moves to the start of the next.
            editor.Text = "ab\ncd";
            editor.CaretOffset = 2;
            window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None,
                Avalonia.Input.PhysicalKey.ArrowRight, null);
            Assert.Equal(3, editor.CaretOffset);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_TypingIsUndoneOneWordAtATime()
    {
        var (window, editor) = ShowEditor(string.Empty);
        try
        {
            foreach (var character in "SELECT  name,x")
                window.KeyTextInput(character.ToString());
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT  name,x", editor.Text);

            string[] expected = ["SELECT  name,", "SELECT  name", "SELECT  ", "SELECT", ""];
            foreach (var text in expected)
            {
                Assert.True(editor.Undo());
                Assert.Equal(text, editor.Text);
            }
            Assert.False(editor.CanUndo);

            // A caret move between keystrokes splits the word.
            foreach (var character in "ab")
                window.KeyTextInput(character.ToString());
            editor.CaretOffset = 0;
            window.KeyTextInput("c");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("cab", editor.Text);
            editor.Undo();
            Assert.Equal("ab", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_UndoHistoryIsUnlimited()
    {
        var (window, editor) = ShowEditor(string.Empty);
        try
        {
            Assert.Equal(int.MaxValue, editor.Document.UndoStack.SizeLimit);
            for (var i = 0; i < 1_000; i++)
                editor.Document.Insert(editor.Document.TextLength, ";");
            for (var i = 0; i < 1_000; i++)
                Assert.True(editor.Undo());
            Assert.Equal(string.Empty, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_SavingKeepsUndoHistoryAndTurnsChangeBarMarksSaved()
    {
        var filePath = Path.GetTempFileName();
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenQuery(window);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Document.Insert(0, "SELECT 1;\n\nSELECT 2;");
            editor.ChangeBar.Reset();
            editor.Document.Insert(editor.Document.GetLineByNumber(3).Offset, "-- edited\n");
            Assert.Equal(LineChange.None, editor.ChangeBar.GetChange(1));
            Assert.Equal(LineChange.Unsaved, editor.ChangeBar.GetChange(3));
            Assert.Equal(LineChange.Unsaved, editor.ChangeBar.GetChange(4));

            var query = tab.GetValue(QueryDocument.StateProperty)!;
            query.PickFile = async _ =>
                Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(filePath));
            Assert.True(await query.SaveAsync());
            Update(window);

            Assert.Equal(LineChange.Saved, editor.ChangeBar.GetChange(3));
            Assert.Equal(LineChange.None, editor.ChangeBar.GetChange(1));
            Assert.True(editor.CanUndo);
            editor.Undo();
            Assert.Equal("SELECT 1;\n\nSELECT 2;", editor.Text);
            Assert.True(tab.IsModified);
            Assert.Equal(LineChange.Unsaved, editor.ChangeBar.GetChange(3));
        }
        finally
        {
            window.Close();
            File.Delete(filePath);
        }
    }

    [AvaloniaFact]
    public void QE002_TrackChangesOffHidesChangeBarAndRecordsNothing()
    {
        var (window, editor) = ShowEditor("SELECT 1;");
        try
        {
            editor.ApplyOptions(editor.EditorOptions with { TrackChanges = false });
            editor.Document.Insert(0, "x");
            Assert.False(editor.ChangeBar.IsVisible);
            Assert.Equal(LineChange.None, editor.ChangeBar.GetChange(1));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_EditMenuCommandsFollowEditorState()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = Assert.IsType<QueryDocumentView>(OpenQuery(window).Content).Editor;
            Assert.True(editor.TextArea.IsFocused);
            var commands = window.Commands;
            Assert.False(commands["Undo"].CanExecute(null));
            Assert.False(commands["Redo"].CanExecute(null));

            foreach (var character in "SELECT 1")
                window.KeyTextInput(character.ToString());
            Update(window);
            Assert.True(commands["Undo"].CanExecute(null));
            commands["Undo"].Execute(null);
            Assert.Equal("SELECT ", editor.Text);
            Assert.True(commands["Redo"].CanExecute(null));
            commands["Redo"].Execute(null);
            Assert.Equal("SELECT 1", editor.Text);

            Assert.True(commands["SelectAll"].CanExecute(null));
            commands["SelectAll"].Execute(null);
            Update(window);
            Assert.Equal("SELECT 1", editor.SelectedText);
            Assert.True(commands["Copy"].CanExecute(null));
            Assert.True(commands["Cut"].CanExecute(null));
            Assert.True(commands["Delete"].CanExecute(null));
            commands["Delete"].Execute(null);
            Assert.Equal(string.Empty, editor.Text);

            // Undo and Redo belong to the document, so they stay available when focus leaves the editor.
            var view = Assert.IsType<QueryDocumentView>(editor.FindAncestorOfType<QueryDocumentView>());
            var output = view.Output;
            view.ResultsVisible = true;
            view.ResultsPane.ShowTabs(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages));
            Update(window);
            output.TextArea.Focus();
            Update(window);
            Assert.True(commands["Undo"].CanExecute(null));
            Assert.False(commands["Delete"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    private static (Window Window, SqlEditor Editor) ShowEditor(string text)
    {
        var editor = new SqlEditor(((DesktopApp)Application.Current!).Language) { Text = text };
        var window = new Window { Content = editor, Width = 400, Height = 200 };
        window.Show();
        editor.TextArea.Focus();
        Update(window);
        return (window, editor);
    }

    private static Document OpenQuery(MainWindow window)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
        return Assert.IsType<Document>(dock.ActiveDockable);
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
