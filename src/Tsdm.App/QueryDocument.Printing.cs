using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed partial class QueryDocument
{
    private sealed class PrintPreferences
    {
        public QueryPageSetup Setup { get; set; } = new();
    }

    private static readonly ConditionalWeakTable<Window, PrintPreferences> PrinterPreferences = new();
    private bool _printing;

    private bool CanPrint() => !IsClosed && !_printing;

    private void RegisterPrintCommands(Control control, Func<QueryPrintSource> source)
    {
        var scope = control.GetValue(MainWindow.CommandScopeProperty) ?? new CommandScope();
        control.SetValue(MainWindow.CommandScopeProperty, scope);
        scope.Register("Print", async () => await PrintAsync(source), CanPrint);
    }

    private void RegisterEditorPrinting(SqlEditor sqlEditor) => RegisterPrintCommands(sqlEditor,
        () => new QueryPrintSource(sqlEditor.Text, sqlEditor.Options.IndentationSize, SupportsLineNumbers: true));

    private Task ShowPageSetupAsync() => PrintAsync(null);

    private async Task PrintAsync(Func<QueryPrintSource>? getSource)
    {
        if (!CanPrint())
            return;

        _printing = true;
        _refreshCommands();
        var preferences = PrinterPreferences.GetOrCreateValue(owner);
        try
        {
            var source = getSource?.Invoke();
            var printers = source == null ? [] : await CupsPrinter.ListAsync();
            if (IsClosed)
                return;

            var dialog = new QueryPrintDialog(language, preferences.Setup, source == null,
                printers, source?.SupportsLineNumbers == true);
            var choice = await dialog.ShowDialog<QueryPrintChoice?>(owner);
            if (choice == null || IsClosed)
                return;
            preferences.Setup = choice.Setup;
            if (source == null)
                return;

            using var destination = choice.Printer == null
                ? await PickFile(new FilePickerSaveOptions
                {
                    Title = language["PrintSavePdf"],
                    SuggestedFileName = Path.GetFileNameWithoutExtension(FileName) + ".pdf",
                    DefaultExtension = "pdf",
                    ShowOverwritePrompt = true,
                    FileTypeChoices = [new FilePickerFileType(language["PrintPdfFileType"]) { Patterns = ["*.pdf"] }]
                })
                : null;
            if (IsClosed || (destination == null && choice.Printer == null))
                return;

            var temporaryDirectory = Directory.CreateTempSubdirectory("tsdm-print-");
            try
            {
                var path = Path.Combine(temporaryDirectory.FullName, "print.pdf");
                var family = FontsAndColorsCatalog.GetCustomFontFamily(settings, FontsAndColorsCatalog.Printer);
                var typeface = new Typeface(new FontFamily(family ?? "avares://Tsdm.App/Assets/Fonts/CascadiaMono#Cascadia Mono"));
                int points = FontsAndColorsCatalog.GetEffectiveFontSize(settings, FontsAndColorsCatalog.Printer);
                await using (var pdf = File.Create(path))
                    await QueryPrintPdf.WriteAsync(pdf, source, choice.Setup, typeface, points, choice.LineNumbers, () => IsClosed);
                if (IsClosed)
                    return;

                if (choice.Printer is { } printer)
                    await CupsPrinter.SubmitAsync(printer, FileName, path, choice.Setup.Media);
                else if (destination != null)
                {
                    await using var input = File.OpenRead(path);
                    await using var output = await destination.OpenWriteAsync();
                    if (output.CanSeek)
                        output.SetLength(0);
                    await input.CopyToAsync(output);
                }
            }
            finally
            {
                temporaryDirectory.Delete(recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            if (!IsClosed)
                await new ErrorDialog(language["PrintTitle"], language["PrintFailed"],
                    OperationErrors.Capture(error)).ShowDialog(owner);
        }
        finally
        {
            _printing = false;
            _refreshCommands();
        }
    }
}

internal static class CupsPrinter
{
    internal static async Task<string[]> ListAsync()
    {
        if (!OperatingSystem.IsLinux())
            return [];

        try
        {
            var (_, output, _) = await RunAsync("lpstat", "-a");
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split(' ', 2)[0].Trim())
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.Ordinal).ToArray();
        }
        catch (Exception error) when (error is Win32Exception or OperationCanceledException)
        {
            return [];
        }
    }

    internal static async Task SubmitAsync(string printer, string title, string path, string media)
    {
        var (code, _, error) = await RunAsync("lp", "-d", printer, "-t", title, "-o", $"media={media}",
            "-o", "print-scaling=none", path);
        if (code != 0)
            throw new IOException(error.Trim());
    }

    private static async Task<(int Code, string Output, string Error)> RunAsync(string command, params string[] args)
    {
        var start = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = Process.Start(start) ?? throw new IOException();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill();
            await process.WaitForExitAsync();
            throw;
        }
        return (process.ExitCode, await stdout, await stderr);
    }
}
