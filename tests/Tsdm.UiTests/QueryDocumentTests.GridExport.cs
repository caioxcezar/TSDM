using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS002_4_GridSaveDialogShowsDefaultOptionsAndFormatOrder(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);
            var surface = Assert.Single(Pane(tab).Grids).Surface;
            var menu = Assert.IsType<ContextMenu>(surface.ContextMenu);
            var point = surface.TranslatePoint(new Point(30, 30), window)!.Value;
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            Update(window);
            Assert.True(menu.IsOpen);
            var command = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "GridSaveResultsAs");
            command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();

            var dialog = Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>());
            var formats = ExportControl<ComboBox>(dialog, "GridExportFileType");
            Assert.Equal(["CSV (Comma delimited) (*.csv)", "Text (Tab delimited) (*.txt)", "JSON (*.json)",
                "XML (*.xml)", "Excel (*.xlsx)", "Markdown (*.md)", "All Files (*)"],
                formats.Items.Cast<ComboBoxItem>().Select(item => item.Content as string));
            Assert.Equal(0, formats.SelectedIndex);
            Assert.False(ExportControl<CheckBox>(dialog, "GridExportHeaders").IsChecked);
            Assert.Equal(0, ExportControl<ComboBox>(dialog, "GridExportEncoding").SelectedIndex);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R15_SCREENSHOTS") is { Length: > 0 } workbookFolder)
            {
                formats.SelectedIndex = (int)GridResultFileType.Excel;
                ExportControl<CheckBox>(dialog, "GridExportHeaders").IsChecked = true;
                dialog.UpdateLayout();
                using var image = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                image.Render(dialog);
                image.Save(Path.Combine(workbookFolder, $"R-15-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
                ExportControl<CheckBox>(dialog, "GridExportHeaders").IsChecked = false;
                formats.SelectedIndex = 0;
            }

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R08_SCREENSHOTS") is { Length: > 0 } folder)
            {
                formats.SelectedIndex = 2;
                dialog.UpdateLayout();
                using var image = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                image.Render(dialog);
                image.Save(Path.Combine(folder, $"R-08-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
                formats.SelectedIndex = 0;
            }

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R07_SCREENSHOTS") is { Length: > 0 } directory)
            {
                dialog.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"R-07-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }

            FilePickerSaveOptions? requested = null;
            State(tab).PickFile = options =>
            {
                requested = options;
                return Task.FromResult<IStorageFile?>(null);
            };
            ChooseExportFile(dialog);
            await WaitUntilAsync(window, () => requested != null);
            Assert.Equal("Results.csv", requested?.SuggestedFileName);
            Assert.True(requested?.ShowOverwritePrompt);
            Assert.Equal(GridResultFileType.Csv, paths.Store.Get(SettingsStore.GridExportLastLocation).FileType);
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData(GridResultFileType.Csv, "csv")]
    [InlineData(GridResultFileType.Json, "json")]
    [InlineData(GridResultFileType.Xml, "xml")]
    [InlineData(GridResultFileType.Excel, "xlsx")]
    [InlineData(GridResultFileType.Markdown, "md")]
    public async Task RS002_8_9_10_12_EditSaveExportsEveryRowOfFocusedGridWithQuotedHeaderAndValues(
        GridResultFileType type, string extension)
    {
        const int rowCount = 650;
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                await SelectTwoCustomers(receive);
                receive(new BatchEvent.Columns(1, [new("Customer, name", "nvarchar", true)]));
                receive(new BatchEvent.Row(1, ["Souza, \"Ana\""]));
                for (int i = 1; i < rowCount - 1; i++)
                    receive(new BatchEvent.Row(1, [i.ToString(CultureInfo.InvariantCulture)]));
                receive(new BatchEvent.Row(1, [null]));
                receive(new BatchEvent.SetEnd(1));
            }
        };
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);

            var grids = Pane(tab).Grids;
            Assert.Equal(2, grids.Count);
            Assert.True(grids[1].Surface.MaxFirstRow > 0);
            Assert.Equal(0, grids[1].Surface.FirstRow);
            Assert.True(grids[1].Surface.Focus());
            Update(window);
            var edit = Assert.Single(window.GetVisualDescendants().OfType<MenuItem>(), item => item.Name == "EditMenu");
            var save = Assert.Single(edit.Items.OfType<MenuItem>(), item => item.Name == "SaveResultsAs");
            Assert.True(save.IsVisible);
            Assert.True(save.Command!.CanExecute(null));

            var target = Path.Combine(directory.FullName, $"focused.{extension}");
            query.PickGridExportPath = options =>
            {
                Assert.Equal($"Results.{extension}", options.SuggestedFileName);
                Assert.Equal(extension, options.DefaultExtension);
                Assert.Equal("*." + extension, Assert.Single(Assert.Single(options.FileTypeChoices!).Patterns!));
                return Task.FromResult<string?>(target);
            };
            save.Command.Execute(null);
            var dialog = Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>());
            var formats = ExportControl<ComboBox>(dialog, "GridExportFileType");
            formats.SelectedIndex = (int)type;
            Assert.True(Assert.IsType<ComboBoxItem>(formats.SelectedItem).IsEnabled);
            var headers = ExportControl<CheckBox>(dialog, "GridExportHeaders");
            Assert.Equal(type is GridResultFileType.Csv or GridResultFileType.Markdown or GridResultFileType.Excel, headers.IsEnabled);
            if (headers.IsEnabled)
                headers.IsChecked = true;
            var encoding = ExportControl<ComboBox>(dialog, "GridExportEncoding");
            Assert.Equal(type != GridResultFileType.Excel, encoding.IsEnabled);
            if (encoding.IsEnabled)
                encoding.SelectedIndex = 2;
            ChooseExportFile(dialog);
            await WaitUntilAsync(window, () => File.Exists(target));
            await WaitUntilAsync(window, () => window.CancelGridExport == null);
            Assert.Equal(type, paths.Store.Get(SettingsStore.GridExportLastLocation).FileType);
            if (type == GridResultFileType.Excel)
            {
                using var workbook = ZipFile.OpenRead(target);
                using var sheet = workbook.GetEntry("xl/worksheets/sheet1.xml")!.Open();
                XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                var rows = XElement.Load(sheet).Descendants(spreadsheet + "row").ToArray();
                Assert.Equal(rowCount + 1, rows.Length);
                Assert.Equal("Customer, name", rows[0].Value);
                Assert.Equal("Souza, \"Ana\"", rows[1].Value);
                Assert.Equal("648", rows[^2].Value);
                Assert.Empty(Assert.Single(rows[^1].Elements()).Elements());
                return;
            }
            Assert.True(File.ReadAllBytes(target).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()));
            if (type == GridResultFileType.Json)
            {
                using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(target));
                Assert.Equal(rowCount, document.RootElement.GetArrayLength());
                Assert.Equal("648", document.RootElement[rowCount - 2].GetProperty("Customer, name").GetString());
                return;
            }
            if (type == GridResultFileType.Xml)
            {
                var rows = System.Xml.Linq.XElement.Load(target).Elements("row").ToArray();
                Assert.Equal(rowCount, rows.Length);
                Assert.Equal("648", rows[^2].Value);
                return;
            }
            var lines = File.ReadAllLines(target, Encoding.Unicode);
            if (type == GridResultFileType.Markdown)
            {
                Assert.Equal(rowCount + 2, lines.Length);
                Assert.Equal("| Customer, name |", lines[0]);
                Assert.Equal("| 648 |", lines[^2]);
                return;
            }
            Assert.Equal(rowCount + 1, lines.Length);
            Assert.Equal("\"Customer, name\"", lines[0]);
            Assert.Equal("\"Souza, \"\"Ana\"\"\"", lines[1]);
            Assert.Equal("648", lines[^2]);
            Assert.Equal("NULL", lines[^1]);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [AvaloniaTheory]
    [InlineData(GridResultFileType.AllFiles)]
    [InlineData(GridResultFileType.Excel)]
    public async Task RS002_11_SuccessfulSaveRemembersTypeAndFolderAcrossQueries(GridResultFileType type)
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession
        {
            OnExecute = SelectTwoCustomers,
            Sibling = new FakeQuerySession { OnExecute = SelectTwoCustomers }
        };
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            await WaitUntilAsync(window, () => !query.IsExecuting);
            var target = Path.Combine(directory.FullName, "results.data");
            File.WriteAllText(target, "previous contents");
            query.PickFile = _ => window.StorageProvider.TryGetFileFromPathAsync(target);

            var pending = query.SaveGridResultsAsAsync(Assert.Single(Pane(tab).Grids));
            var first = Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>());
            ExportControl<ComboBox>(first, "GridExportFileType").SelectedIndex = (int)type;
            ExportControl<CheckBox>(first, "GridExportHeaders").IsChecked = true;
            ChooseExportFile(first);
            Assert.True(await pending);
            if (type == GridResultFileType.AllFiles)
                Assert.StartsWith("2", File.ReadAllLines(target)[2], StringComparison.Ordinal);
            else
            {
                using var workbook = ZipFile.OpenRead(target);
                Assert.NotNull(workbook.GetEntry("xl/workbook.xml"));
            }

            paths.Store.Reload();
            var secondTab = OpenSelect(window);
            var secondQuery = State(secondTab);
            await secondQuery.ExecuteAsync();
            await WaitUntilAsync(window, () => !secondQuery.IsExecuting);
            FilePickerSaveOptions? pickerOptions = null;
            secondQuery.PickFile = options =>
            {
                pickerOptions = options;
                return Task.FromResult<IStorageFile?>(null);
            };

            var secondPending = secondQuery.SaveGridResultsAsAsync(Assert.Single(Pane(secondTab).Grids));
            var second = Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>());
            Assert.Equal((int)type, ExportControl<ComboBox>(second, "GridExportFileType").SelectedIndex);
            Assert.False(ExportControl<CheckBox>(second, "GridExportHeaders").IsChecked);
            ChooseExportFile(second);
            Assert.False(await secondPending);
            Assert.Equal(directory.FullName, pickerOptions?.SuggestedStartLocation?.TryGetLocalPath());
            Assert.Equal(type, paths.Store.Get(SettingsStore.GridExportLastLocation).FileType);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS002_13_ReadOnlyFolderShowsOsErrorAndCreatesNoFile()
    {
        if (!OperatingSystem.IsLinux())
            return;
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        var mode = File.GetUnixFileMode(directory.FullName);
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            await WaitUntilAsync(window, () => !query.IsExecuting);
            File.SetUnixFileMode(directory.FullName, mode & ~UnixFileMode.UserWrite);
            // A privileged runner can bypass mode bits. sysfs rejects file creation even for root.
            var folder = window.Title!.Contains("Administrator", StringComparison.Ordinal)
                ? "/sys/kernel" : directory.FullName;
            var target = Path.Combine(folder, $"tsdm-{Guid.NewGuid():N}.csv");
            query.PickGridExportPath = _ => Task.FromResult<string?>(target);
            var pending = query.SaveGridResultsAsAsync(Assert.Single(Pane(tab).Grids));
            ChooseExportFile(Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>()));
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());

            var error = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Could not save the results file.");
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains(folder, StringComparison.Ordinal) == true);
            Assert.False(File.Exists(target));
            Assert.Empty(directory.GetFileSystemInfos());
            error.Close();
            Assert.False(await pending);
        }
        finally
        {
            File.SetUnixFileMode(directory.FullName, mode);
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS002_SaveToNamedPipeShowsErrorPromptlyAndPreservesPipe(bool throughSymlink)
    {
        if (!OperatingSystem.IsLinux())
            return;
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        var pipe = Path.Combine(directory.FullName, "results.fifo");
        Task<bool>? pending = null;
        try
        {
            Assert.Equal(0, await RunFileUtilityAsync("mkfifo", pipe));
            var target = pipe;
            if (throughSymlink)
            {
                target = Path.Combine(directory.FullName, "linked.csv");
                File.CreateSymbolicLink(target, pipe);
            }

            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            await WaitUntilAsync(window, () => !query.IsExecuting);
            query.PickGridExportPath = _ => Task.FromResult<string?>(target);
            pending = query.SaveGridResultsAsAsync(Assert.Single(Pane(tab).Grids));
            ChooseExportFile(Assert.Single(window.OwnedWindows.OfType<GridResultSaveDialog>()));
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());

            var error = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Could not save the results file.");
            Assert.Contains(error.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains("Choose a regular file.", StringComparison.Ordinal) == true &&
                    text.Text.Contains(pipe, StringComparison.Ordinal));
            error.Close();
            Assert.False(await pending);
            Assert.False(query.IsPreparing);
            Assert.Null(window.CancelGridExport);
            Assert.Equal(0, await RunFileUtilityAsync("test", "-p", pipe));
            Assert.Empty(directory.GetFiles(".tsdm-*.tmp"));
        }
        finally
        {
            if (pending is { IsCompleted: false })
            {
                window.CancelGridExport?.Invoke();
                // If a regression blocks the write-only open, Linux lets a read/write open release it.
                using var unblock = File.OpenHandle(pipe, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                await WaitUntilAsync(window, () => pending.IsCompleted || window.OwnedWindows.OfType<ErrorDialog>().Any());
                foreach (var error in window.OwnedWindows.OfType<ErrorDialog>().ToArray())
                    error.Close();
                await pending.WaitAsync(TimeSpan.FromSeconds(5));
            }
            window.Close();
            directory.Delete(recursive: true);
        }

        static async Task<int> RunFileUtilityAsync(string utility, params string[] arguments)
        {
            using var process = Process.Start(new ProcessStartInfo(utility, arguments))!;
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            return process.ExitCode;
        }
    }

    [AvaloniaFact]
    public async Task RS002_1_2_3_MainWindowCopyAndCopyWithHeadersActOnFocusedGridAndHonorRetainOption()
    {
        static async Task TwoSets(Action<BatchEvent> receive)
        {
            await SelectTwoCustomers(receive);
            receive(new BatchEvent.Columns(1, [new("Note", "nvarchar", true), new("Value", "int", true)]));
            receive(new BatchEvent.Row(1, ["a\r\nb\tc", "1"]));
            receive(new BatchEvent.Row(1, [null, "2"]));
            receive(new BatchEvent.SetEnd(1));
        }

        var session = new FakeQuerySession
        {
            OnExecute = TwoSets,
            Sibling = new FakeQuerySession { OnExecute = TwoSets }
        };
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(settings: paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var grids = Pane(tab).Grids;
            Assert.Equal(2, grids.Count);
            Assert.True(grids[1].Surface.Focus());
            grids[1].Surface.SelectAll();
            Update(window);

            // Edit -> Copy mirrors Copy on the focused grid.
            var edit = Assert.Single(window.GetVisualDescendants().OfType<MenuItem>(), item => item.Name == "EditMenu");
            var copy = Assert.Single(edit.Items.OfType<MenuItem>(), item => item.Name == "Copy");
            Assert.True(copy.Command!.CanExecute(null));
            copy.Command.Execute(null);
            Update(window);
            Assert.Equal("a  b c\t1\r\nNULL\t2", await window.Clipboard!.TryGetTextAsync());

            // Ctrl+Shift+C invokes CopyWithHeaders via MainWindow key bindings.
            window.KeyPress(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.C, null);
            Update(window);
            Assert.Equal("Note\tValue\r\na  b c\t1\r\nNULL\t2", await window.Clipboard!.TryGetTextAsync());

            // Enabling Retain CR/LF on copy or save applies to new query windows.
            paths.Store.Set(SettingsStore.GridExportRetainLineBreaks, true);
            var retainedTab = OpenSelect(window);
            await State(retainedTab).ExecuteAsync();
            Update(window);
            var retainedGrid = Pane(retainedTab).Grids[1];
            Assert.True(retainedGrid.Surface.Focus());
            retainedGrid.Surface.SelectAll();
            Update(window);
            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Update(window);
            Assert.Equal("a\r\nb\tc\t1\r\nNULL\t2", await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            window.Close();
        }
    }

    private static T ExportControl<T>(GridResultSaveDialog dialog, string name) where T : Control =>
        Assert.Single(dialog.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void ChooseExportFile(GridResultSaveDialog dialog) =>
        ExportControl<Button>(dialog, "GridExportChooseFile").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
