using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    public static bool SkiaPrintingEnabled => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TSDM_USE_SKIA"));

    [AvaloniaFact]
    public async Task Q28_FileAndCtrlPUseTheFocusedEditorGridOrTextResult()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                for (int set = 0; set < 2; set++)
                {
                    receive(new BatchEvent.Columns(set, [new ResultColumn($"Set{set}", "int", false)]));
                    receive(new BatchEvent.Row(set, [$"{set}"]));
                    receive(new BatchEvent.SetEnd(set));
                }
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var menus = Assert.Single(window.GetVisualDescendants().OfType<ShellMenu>());
            var file = Assert.Single(menus.GetVisualDescendants().OfType<Menu>().SelectMany(menu => menu.Items.OfType<MenuItem>()),
                item => item.Name == "FileMenu");
            var filePrint = Assert.Single(file.Items.OfType<MenuItem>(), item => item.Name == "Print");
            var print = window.Commands["Print"];
            Assert.False(print.CanExecute(null));
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 1;";

            var state = State(tab);
            await state.ExecuteAsync();
            Update(window);

            Assert.True(view.Editor.TextArea.Focus());
            window.Commands["PageSetup"].Execute(null);
            var setup = await OpenPrintDialogAsync(window);
            Assert.Equal("QueryPageSetupDialog", setup.Name);
            setup.Close(new QueryPrintChoice(new QueryPageSetup(Letter: true, Landscape: true), null, false));
            await WaitUntilAsync(window, () => print.CanExecute(null));

            window.KeyPress(Key.P, RawInputModifiers.Control, PhysicalKey.P, "p");
            var dialog = await OpenPrintDialogAsync(window);
            var lineNumbers = Assert.Single(dialog.GetVisualDescendants().OfType<CheckBox>(),
                box => box.Name == "QueryPrintLineNumbers");
            Assert.False(lineNumbers.IsChecked);
            Assert.Equal(1, Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>(),
                box => box.Name == "QueryPrintPaper").SelectedIndex);
            dialog.Close();

            var grid = view.ResultsPane.Grids[1];
            Assert.True(grid.Surface.Focus());
            await WaitUntilAsync(window, () => print.CanExecute(null));
            Assert.True(filePrint.Command!.CanExecute(null));
            Assert.Null(filePrint.InputGesture);
            filePrint.Command.Execute(null);
            dialog = await OpenPrintDialogAsync(window);
            Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<CheckBox>(), box => box.Name == "QueryPrintLineNumbers");
            dialog.Close();

            Assert.Equal(["Set1"], grid.CreatePrintSource().Grid!.Headers);
            Assert.Equal("1", Assert.Single(grid.CreatePrintSource().Grid!.ReadRow(0)));
            var menu = Assert.IsType<ContextMenu>(grid.Surface.ContextMenu);
            await WaitUntilAsync(window, () => print.CanExecute(null));
            var gridPrint = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "GridPrint");
            gridPrint.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            (await OpenPrintDialogAsync(window)).Close();

            state.Destination = ResultDestination.Text;
            await state.ExecuteAsync();
            Update(window);
            Assert.True(view.ResultsPane.TextView.TextArea.Focus());
            await WaitUntilAsync(window, () => print.CanExecute(null));
            window.KeyPress(Key.P, RawInputModifiers.Control, PhysicalKey.P, "p");
            dialog = await OpenPrintDialogAsync(window);
            Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<CheckBox>(), box => box.Name == "QueryPrintLineNumbers");
            dialog.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact(Skip = "Set TSDM_USE_SKIA=1 to exercise native PDF rendering.", SkipUnless = nameof(SkiaPrintingEnabled))]
    public async Task Q28_PdfPaginatesLongEditorTextAndWideGrid()
    {
        using var text = new MemoryStream();
        var editor = new QueryPrintSource(string.Join("\n", Enumerable.Repeat("SELECT N'café 東京';", 100)),
            SupportsLineNumbers: true);
        var typeface = new Typeface("avares://Tsdm.App/Assets/Fonts/CascadiaMono#Cascadia Mono");
        await QueryPrintPdf.WriteAsync(text, editor, new QueryPageSetup(), typeface, 12, true, () => false);
        var numberedPages = await ExtractPagesAsync(text);
        Assert.True(numberedPages.Length > 1);
        Assert.Equal(Enumerable.Range(1, 100), numberedPages
            .SelectMany(page => Regex.Matches(page, @"(?m)^\s*(\d+) +SELECT"))
            .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));

        using var unnumbered = new MemoryStream();
        await QueryPrintPdf.WriteAsync(unnumbered, editor, new QueryPageSetup(), typeface, 12, false, () => false);
        var unnumberedPages = await ExtractPagesAsync(unnumbered);
        Assert.True(unnumberedPages.Length > 1);
        Assert.Equal(100, unnumberedPages.Sum(page => Regex.Matches(page, @"(?m)^ *SELECT").Count));
        Assert.All(unnumberedPages, page => Assert.DoesNotMatch(@"(?m)^ *\d+ +SELECT", page));

        using var grid = new MemoryStream();
        var data = new PrintGridData(["First header", "Second header"], [400, 400], 200,
            row => [row.ToString(System.Globalization.CultureInfo.InvariantCulture), "second column"]);
        await QueryPrintPdf.WriteAsync(grid, new QueryPrintSource(null, Grid: data), new QueryPageSetup(),
            typeface, 12, false, () => false);
        var gridPages = await ExtractPagesAsync(grid);
        Assert.True(gridPages.Length > 2);
        Assert.Equal(0, gridPages.Length % 2);
        int pagesPerBand = gridPages.Length / 2;
        Assert.All(gridPages[..pagesPerBand], page => Assert.StartsWith("First header", page.TrimStart(), StringComparison.Ordinal));
        Assert.All(gridPages[pagesPerBand..], page => Assert.StartsWith("Second header", page.TrimStart(), StringComparison.Ordinal));

        if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q28_PRINT_ARTIFACTS") is { Length: > 0 } directory)
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "query.pdf"), text.ToArray(), TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "grid.pdf"), grid.ToArray(), TestContext.Current.CancellationToken);
            foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                var dialog = new QueryPrintDialog(new Localizer(System.Globalization.CultureInfo.GetCultureInfo("en"), viewResources: DesktopApp.AppStrings),
                    new QueryPageSetup(), false, [], true)
                { RequestedThemeVariant = theme };
                dialog.Show();
                try
                {
                    dialog.UpdateLayout();
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(directory, $"Q-28-{theme.Key.ToString()!.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                }
                finally
                {
                    dialog.Close();
                }
            }
        }

        static async Task<string[]> ExtractPagesAsync(MemoryStream pdf)
        {
            var content = Encoding.Latin1.GetString(pdf.ToArray());
            Assert.StartsWith("%PDF-", content, StringComparison.Ordinal);
            Assert.Contains("/Font", content, StringComparison.Ordinal);

            var ct = TestContext.Current.CancellationToken;
            using var process = Process.Start(new ProcessStartInfo("pdftotext")
            {
                ArgumentList = { "-layout", "-", "-" },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            })!;
            var output = process.StandardOutput.ReadToEndAsync(ct);
            var errors = process.StandardError.ReadToEndAsync(ct);
            pdf.Position = 0;
            await pdf.CopyToAsync(process.StandardInput.BaseStream, ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            Assert.True(process.ExitCode == 0, await errors);
            var pages = (await output).Split('\f', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(Regex.Matches(content, @"/Type /Page\b").Count, pages.Length);
            return pages;
        }
    }

    private static async Task<QueryPrintDialog> OpenPrintDialogAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<QueryPrintDialog>().Any());
        return Assert.Single(window.OwnedWindows.OfType<QueryPrintDialog>());
    }
}
