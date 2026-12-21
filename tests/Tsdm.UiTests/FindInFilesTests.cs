using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class FindInFilesTests : IDisposable
{
    private readonly string _root;

    public FindInFilesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"tsdm-find-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Ignore temp cleanup races.
        }
    }

    [AvaloniaFact]
    public async Task P2006_6_FindInFiles_ListsMatchesInFindResults1_DoubleClickOpensFileAtLine()
    {
        var sub = Path.Combine(_root, "queries");
        Directory.CreateDirectory(sub);
        var fileA = Path.Combine(_root, "orders.sql");
        var fileB = Path.Combine(sub, "customers.sql");
        var ignored = Path.Combine(_root, "skip.cs");
        File.WriteAllText(fileA, "-- header\nSELECT OrderTotal\nFROM dbo.Orders;\n", Encoding.UTF8);
        File.WriteAllText(fileB, "SELECT 1;\nSELECT 2;\nSELECT OrderTotal FROM dbo.Customers;\n", Encoding.UTF8);
        File.WriteAllText(ignored, "OrderTotal in C#", Encoding.UTF8);

        var window = NewWindow();
        try
        {
            Assert.True(window.Commands["FindInFiles"].CanExecute(null));
            window.Commands["FindInFiles"].Execute(null);
            Update(window);

            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            Assert.False(view.IsReplaceMode);
            view.SetScope(FindInFilesScope.Folder);
            view.FolderBox.Text = _root;
            view.FindBox.Text = "OrderTotal";
            Update(window);

            await view.StartFindAllAsync();
            Update(window);

            Assert.NotNull(window.FindResults1View);
            var results = window.FindResults1View!;
            var matchLines = results.Lines.Where(line => line.Match != null).ToArray();
            Assert.Equal(2, matchLines.Length);
            Assert.Equal($"{fileA}(2): SELECT OrderTotal", matchLines[0].Text);
            Assert.Equal($"{fileB}(3): SELECT OrderTotal FROM dbo.Customers;", matchLines[1].Text);

            // Double-click the second match in Find Results 1 to open customers.sql at line 3.
            var targetLine = matchLines[1];
            results.List.SelectedItem = targetLine;
            Update(window);
            var itemContainer = Assert.IsType<ListBoxItem>(results.List.ContainerFromItem(targetLine));
            itemContainer.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = itemContainer });
            await PumpUntilAsync(window, () => GetActiveEditor(window) != null);

            var editor = GetActiveEditor(window);
            Assert.NotNull(editor);
            Assert.Equal(3, editor.Document.GetLineByOffset(editor.CaretOffset).LineNumber);
            Assert.Equal("OrderTotal", editor.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2006_FindResults2_DisplayFileNamesOnly_AndContextMenuGoToCopyClear()
    {
        var file = Path.Combine(_root, "report.sql");
        File.WriteAllText(file, "SELECT alpha;\nSELECT alpha;\n", Encoding.UTF8);

        var window = NewWindow();
        try
        {
            window.Commands["FindInFiles"].Execute(null);
            Update(window);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            view.SetScope(FindInFilesScope.Folder);
            view.FolderBox.Text = _root;
            view.FindBox.Text = "alpha";
            view.ResultsTargetBox.SelectedIndex = 1; // Find Results 2 window
            view.DisplayFileNamesOnlyCheck.IsChecked = true;
            Update(window);

            await view.StartFindAllAsync();
            Update(window);

            Assert.NotNull(window.FindResults2View);
            var results2 = window.FindResults2View!;
            var match = Assert.Single(results2.Lines, line => line.Match != null);
            Assert.Equal(file, match.Text);

            results2.List.SelectedItem = match;
            Update(window);

            // Context menu Copy copies the selected line text.
            await results2.CopySelectedAsync();
            Assert.Equal(file, await window.Clipboard!.TryGetTextAsync());

            // Context menu Go To Location opens the file at line 1.
            results2.NavigateSelected();
            await PumpUntilAsync(window, () => GetActiveEditor(window) != null);
            var editor = GetActiveEditor(window);
            Assert.NotNull(editor);
            Assert.Equal(1, editor.Document.GetLineByOffset(editor.CaretOffset).LineNumber);

            // Clear All empties the Find Results 2 list.
            results2.ClearAll();
            Update(window);
            Assert.Empty(results2.Lines);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2006_ReplaceInFiles_CtrlShiftH_KeepModifiedOpen_UndoesInOneStep()
    {
        var file = Path.Combine(_root, "rename.sql");
        const string original = "SELECT o.OrderId, o.CustomerId FROM dbo.Orders o;\n";
        File.WriteAllText(file, original, Encoding.UTF8);

        var window = NewWindow();
        try
        {
            // Ctrl+Shift+H opens Replace in Files (P2-006 §8).
            Press(window, Key.H, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.H);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            Assert.True(view.IsReplaceMode);
            Assert.True(view.KeepModifiedOpenCheck.IsChecked == true);

            view.SetScope(FindInFilesScope.Folder);
            view.FolderBox.Text = _root;
            view.FindBox.Text = @"o\.(\w+)Id\b";
            view.ReplaceBox.Text = "o.[$1Key]";
            view.UsePatternCheck.IsChecked = true;
            view.PatternModeBox.SelectedIndex = 0; // Regular expressions
            Update(window);

            await view.StartReplaceAllAsync();
            Update(window);

            // File is opened as modified (not saved to disk) and one Ctrl+Z undoes all replacements.
            var editor = GetActiveEditor(window);
            Assert.NotNull(editor);
            Assert.Equal("SELECT o.[OrderKey], o.[CustomerKey] FROM dbo.Orders o;\n", editor.Text);
            Assert.Equal(original, File.ReadAllText(file, Encoding.UTF8));

            editor.Undo();
            Update(window);
            Assert.Equal(original, editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2006_ReplaceInFiles_SaveDirectlyAfterConfirmation_AndCancelLeavesDiskUntouched()
    {
        var file = Path.Combine(_root, "direct.sql");
        const string original = "SELECT OldName FROM dbo.OldName;\n";
        File.WriteAllText(file, original, Encoding.UTF8);

        var window = NewWindow();
        try
        {
            window.Commands["ReplaceInFiles"].Execute(null);
            Update(window);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            view.SetScope(FindInFilesScope.Folder);
            view.FolderBox.Text = _root;
            view.FindBox.Text = "OldName";
            view.ReplaceBox.Text = "NewName";
            view.KeepModifiedOpenCheck.IsChecked = false;
            Update(window);

            // Declining confirmation leaves the file untouched on disk.
            var confirmCalls = 0;
            window.ConfirmDirectReplace = (files, occurrences) =>
            {
                confirmCalls++;
                Assert.Equal(1, files);
                Assert.Equal(2, occurrences);
                return Task.FromResult(false);
            };
            await view.StartReplaceAllAsync();
            Update(window);
            Assert.Equal(1, confirmCalls);
            Assert.Equal(original, File.ReadAllText(file, Encoding.UTF8));

            // Confirming saves directly to disk without opening the file.
            window.ConfirmDirectReplace = (_, _) => Task.FromResult(true);
            await view.StartReplaceAllAsync();
            Update(window);
            Assert.Equal("SELECT NewName FROM dbo.NewName;\n", File.ReadAllText(file, Encoding.UTF8));
            Assert.Null(GetActiveEditor(window));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2006_FindInFiles_AllOpenDocuments_AndWildcardMalformedPattern()
    {
        var window = NewWindow();
        try
        {
            await window.OpenScriptQueryAsync("SELECT Item10 FROM dbo.A;");
            await window.OpenScriptQueryAsync("SELECT Item25 FROM dbo.B;");
            Update(window);

            window.Commands["FindInFiles"].Execute(null);
            Update(window);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            view.SetScope(FindInFilesScope.AllOpenDocuments);
            view.FindBox.Text = "Item##";
            view.UsePatternCheck.IsChecked = true;
            view.PatternModeBox.SelectedIndex = 1; // Wildcards
            Update(window);

            await view.StartFindAllAsync();
            Update(window);

            Assert.NotNull(window.FindResults1View);
            var results = window.FindResults1View!;
            var matches = results.Lines.Where(line => line.Match != null).ToArray();
            Assert.Equal(2, matches.Length);

            // Malformed regular expression turns Find what red and sets status bar message.
            view.PatternModeBox.SelectedIndex = 0; // Regular expressions
            view.FindBox.Text = "(unclosed";
            Update(window);
            await view.StartFindAllAsync();
            Update(window);
            Assert.Contains("notFound", view.FindBox.Classes);
            Assert.StartsWith("The search pattern is not valid:", window.StatusText, StringComparison.Ordinal);

            // Choose Search Folders button populates FolderBox via PickSearchFolder.
            window.PickSearchFolder = () => Task.FromResult<string?>(_root);
            view.SetScope(FindInFilesScope.Folder);
            Update(window);
            Click(window, view.ChooseFolderButton);
            await PumpUntilAsync(window, () => view.FolderBox.Text == _root);
            Assert.Equal(_root, view.FolderBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2006_FindInFiles_CurrentProject_EntireSolution_AndCopyPasteInBoxes()
    {
        var proj1Dir = Path.Combine(_root, "Proj1");
        var proj2Dir = Path.Combine(_root, "Proj2");
        Directory.CreateDirectory(proj1Dir);
        Directory.CreateDirectory(proj2Dir);
        var q1 = Path.Combine(proj1Dir, "q1.sql");
        var q2 = Path.Combine(proj2Dir, "q2.sql");
        File.WriteAllText(q1, "SELECT SharedSymbol FROM dbo.One;\n", Encoding.UTF8);
        File.WriteAllText(q2, "SELECT SharedSymbol FROM dbo.Two;\n", Encoding.UTF8);

        var proj1 = new SqlProject(Path.Combine(proj1Dir, "Proj1.tsdmproj"));
        proj1.Queries.Add(new ProjectQuery(q1, null));
        var proj2 = new SqlProject(Path.Combine(proj2Dir, "Proj2.tsdmproj"));
        proj2.Queries.Add(new ProjectQuery(q2, null));
        var solution = new SqlSolution("Demo", Path.Combine(_root, "Demo.tsdmsln"));
        solution.Projects.Add(proj1);
        solution.Projects.Add(proj2);

        var window = NewWindow();
        try
        {
            window.Solutions!.Workspace.Open(solution);
            Update(window);

            window.Commands["ReplaceInFiles"].Execute(null);
            Update(window);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;

            // Copy from FindBox and paste into ReplaceBox (P2-006 §7.9).
            view.FindBox.Text = "SharedSymbol";
            view.FindBox.Focus();
            view.FindBox.SelectAll();
            Update(window);
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C);
            Assert.Equal("SharedSymbol", await window.Clipboard!.TryGetTextAsync());

            view.ReplaceBox.Focus();
            view.ReplaceBox.Text = string.Empty;
            Update(window);
            Press(window, Key.V, RawInputModifiers.Control, PhysicalKey.V);
            Assert.Equal("SharedSymbol", view.ReplaceBox.Text);

            // Current Project searches only Proj1.
            view.SetScope(FindInFilesScope.CurrentProject);
            await view.StartFindAllAsync();
            Update(window);
            Assert.NotNull(window.FindResults1View);
            var projectMatches = window.FindResults1View!.Lines.Where(l => l.Match != null).ToArray();
            var singleProjectMatch = Assert.Single(projectMatches);
            Assert.Equal(q1, singleProjectMatch.Match!.FilePath);

            // Entire Solution searches both Proj1 and Proj2.
            view.SetScope(FindInFilesScope.EntireSolution);
            await view.StartFindAllAsync();
            Update(window);
            var solutionMatches = window.FindResults1View!.Lines.Where(l => l.Match != null).ToArray();
            Assert.Equal(2, solutionMatches.Length);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureFindInFilesScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var fileA = Path.Combine(_root, "orders.sql");
        var fileB = Path.Combine(_root, "customers.sql");
        File.WriteAllText(fileA, "SELECT o.OrderId, o.OrderTotal\nFROM dbo.Orders o\nWHERE o.OrderTotal > 100;\n", Encoding.UTF8);
        File.WriteAllText(fileB, "SELECT c.CustomerId, c.Name\nFROM dbo.Customers c\nWHERE EXISTS (SELECT 1 FROM dbo.Orders o WHERE o.OrderTotal > 0);\n", Encoding.UTF8);

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = NewWindow();
        try
        {
            await window.OpenScriptQueryAsync(File.ReadAllText(fileA, Encoding.UTF8));
            Update(window);

            window.Commands["FindInFiles"].Execute(null);
            Update(window);
            Assert.NotNull(window.FindInFilesView);
            var view = window.FindInFilesView!;
            view.SetScope(FindInFilesScope.Folder);
            view.FolderBox.Text = _root;
            view.FindBox.Text = "OrderTotal";
            Update(window);

            await view.StartFindAllAsync();
            Update(window);

            if (window.FindResults1View is { } results)
            {
                results.List.SelectedItem = results.Lines.FirstOrDefault(l => l.Match != null);
                Update(window);
            }

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"P-20-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static MainWindow NewWindow()
    {
        var window = new MainWindow { Width = 1280, Height = 760, OpenDisconnectedNewQuery = true };
        window.Show();
        Update(window);
        return window;
    }

    private static SqlEditor? GetActiveEditor(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().FirstOrDefault();
        if (host?.Factory == null || host.Layout == null)
            return null;
        if (host.Factory.FindDockable(host.Layout, item => item.Id == "documents") is not DocumentDock dock)
            return null;
        if (dock.ActiveDockable is not Document doc)
            return null;
        return doc.Content switch
        {
            QueryDocumentView view => view.ActiveEditor,
            SqlEditor editor => editor,
            _ => null
        };
    }

    private static void Click(MainWindow window, Control control)
    {
        Update(window);
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(point);
        window.MouseDown(point.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        Update(window);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Update(window);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task PumpUntilAsync(MainWindow window, Func<bool> condition, int timeoutMs = 3000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition() && Environment.TickCount64 < deadline)
        {
            Update(window);
            await Task.Delay(10);
        }
        Update(window);
    }
}
