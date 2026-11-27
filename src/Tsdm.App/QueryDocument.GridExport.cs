using System.Globalization;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed partial class QueryDocument
{
    private CancellationTokenSource? _gridExportCancellation;
    private Task? _gridExportWrite;
    internal Func<FilePickerSaveOptions, Task<string?>>? PickGridExportPath { get; set; }

    private bool CanSaveGridResults(ResultGrid grid) =>
        !IsExecuting && !_preparing && !IsClosed && grid.Columns.Count > 0 && _pane.Grids.Contains(grid) &&
        (owner as MainWindow)?.CancelGridExport == null;

    internal async Task<bool> SaveGridResultsAsAsync(ResultGrid grid)
    {
        if (!CanSaveGridResults(grid))
            return false;

        _preparing = true;
        _refreshCommands();
        var shell = owner as MainWindow;
        try
        {
            var location = settings?.Get(SettingsStore.GridExportLastLocation) ?? new GridResultSaveLocation();
            var dialog = new GridResultSaveDialog(language, location.FileType,
                settings?.Get(SettingsStore.GridExportIncludeHeaders) ?? SettingsStore.GridExportIncludeHeaders.DefaultValue);
            var options = await dialog.ShowDialog<GridResultSaveOptions?>(owner);
            if (options == null || IsClosed)
                return false;

            var pickerOptions = GridResultSaveDialog.PickerOptions(language, options.FileType);
            using var startFolder = await GetGridExportFolderAsync(location.Directory);
            pickerOptions.SuggestedStartLocation = startFolder;
            var path = await (PickGridExportPath ?? PickGridExportPathAsync)(pickerOptions);
            if (path == null || IsClosed)
                return false;

            using var cancellation = new CancellationTokenSource();
            _gridExportCancellation = cancellation;
            if (shell != null)
            {
                shell.CancelGridExport = cancellation.Cancel;
                shell.Status.ShowSavingGridResults();
            }
            try
            {
                var culture = CultureInfo.CurrentCulture;
                bool quote = settings?.Get(SettingsStore.GridExportQuoteCsv) ?? SettingsStore.GridExportQuoteCsv.DefaultValue;
                bool retain = settings?.Get(SettingsStore.GridExportRetainLineBreaks) ?? SettingsStore.GridExportRetainLineBreaks.DefaultValue;
                _gridExportWrite = Task.Run(() => GridResultExport.Save(path, grid.Store, grid.Columns,
                    options, culture, quote, retain, cancellation.Token));
                await _gridExportWrite;
            }
            finally
            {
                _gridExportWrite = null;
                _gridExportCancellation = null;
                if (shell != null)
                {
                    shell.CancelGridExport = null;
                    shell.Status.EndSavingGridResults();
                }
            }

            shell?.Status.ShowItemsSaved();
            try
            {
                settings?.Set(SettingsStore.GridExportLastLocation,
                    new GridResultSaveLocation(options.FileType, Path.GetDirectoryName(path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!IsClosed)
                    await ShowGridExportErrorAsync("GridExportRememberFailed", ex.Message);
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!IsClosed)
                await ShowGridExportErrorAsync("SaveResultsFailed", ex.Message);
            return false;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    private async Task<string?> PickGridExportPathAsync(FilePickerSaveOptions options)
    {
        using var file = await PickFile(options);
        var path = file?.TryGetLocalPath();
        if (file != null && path == null && !IsClosed)
            await ShowGridExportErrorAsync("GridExportLocalFolderRequired");
        return path;
    }

    private async Task<IStorageFolder?> GetGridExportFolderAsync(string? lastFolder)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        var configured = settings?.Get(SettingsStore.QueryResultsDirectory);
        if (string.IsNullOrWhiteSpace(configured) && !string.IsNullOrEmpty(documents))
            configured = Path.Combine(documents, "TSDM");
        foreach (var folder in new[] { lastFolder, configured })
        {
            if (Path.IsPathFullyQualified(folder ?? string.Empty) && Directory.Exists(folder) &&
                await owner.StorageProvider.TryGetFolderFromPathAsync(folder!) is { } location)
                return location;
        }
        return null;
    }

    private Task ShowGridExportErrorAsync(string message, string? detail = null) =>
        new ErrorDialog(language["GridExportTitle"], language[message],
            detail == null ? [] : [new OperationError(detail)]).ShowDialog(owner);
}
