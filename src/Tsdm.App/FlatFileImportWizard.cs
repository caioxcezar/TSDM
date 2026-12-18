using System.Data.Common;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal static class FlatFileImportWizard
{
    private static readonly Uri HelpUri =
        new("https://learn.microsoft.com/sql/relational-databases/import-export/import-flat-file-wizard");

    public static WizardWindow Create(Localizer language, string server, string database, IFlatFileCatalog catalog,
        SettingsStore settings, Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>>? pickFiles, Action imported)
    {
        var skipIntro = new CheckBox
        {
            Content = language["FlatFileSkipIntroduction"],
            IsChecked = settings.Get(SettingsStore.FlatFileImportSkipIntroduction)
        };
        skipIntro.IsCheckedChanged += (_, _) =>
            settings.Set(SettingsStore.FlatFileImportSkipIntroduction, skipIntro.IsChecked == true);
        var introduction = new StackPanel
        {
            Margin = new Thickness(0, 12),
            Spacing = 12,
            Children = { Label(language["FlatFileIntroductionDescription"]), skipIntro }
        };

        var preview = new ContentControl { Name = "FlatFilePreview" };
        var columns = new FlatFileColumnsPage(language);
        var destination = Label(string.Empty);
        var source = Label(string.Empty);
        var summary = new StackPanel
        {
            Margin = new Thickness(0, 12, 0, 0),
            Spacing = 8,
            Children = { Label(language.Format("FlatFileSummaryServer", server)),
                Label(language.Format("FlatFileSummaryDatabase", database)), destination, source }
        };
        WizardWindow? wizard = null;
        var input = new InputPage(language, catalog,
            pickFiles ?? (options => wizard!.StorageProvider.OpenFilePickerAsync(options)), preview);
        wizard = new WizardWindow(language.Format("FlatFileImportTitle", database),
        [
            new(language["FlatFileIntroduction"], introduction, () => true, HelpUri: HelpUri),
            new(language["FlatFileSpecifyInput"], input, () => input.IsValid, HelpUri: HelpUri),
            new(language["FlatFilePreviewData"], preview, () => input.IsValid,
                Instruction: language["FlatFilePreviewInstruction"], HelpUri: HelpUri),
            new(language["FlatFileModifyColumns"], columns, () => input.IsValid && columns.IsValid, HelpUri: HelpUri),
            new(language["FlatFileSummary"], summary, () => input.IsValid && columns.IsValid, HelpUri: HelpUri)
        ], executionTitle: language["FlatFileResults"], execute: RunAsync, executionHelp: HelpUri,
            initialStep: skipIntro.IsChecked == true ? 1 : 0, finishFromSummary: true);

        input.ValidationChanged += () =>
        {
            columns.SetSample(input.Sample);
            destination.Text = language.Format("FlatFileSummaryTable", input.Schema, input.Table);
            source.Text = language.Format("FlatFileSummaryFile", input.Path);
            wizard.RefreshValidation();
        };
        columns.ValidationChanged += wizard.RefreshValidation;
        wizard.Opened += (_, _) => _ = input.LoadSchemasAsync();
        wizard.Closed += (_, _) => input.Dispose();
        return wizard;

        async Task RunAsync(IProgress<WizardProgress> progress, CancellationToken token)
        {
            const string actionId = "InsertData";
            string action = language["FlatFileInsertData"];
            long rows = 0;
            Report(-1, WizardActionStatus.InProgress);
            var request = new FlatFileImportRequest(input.Path, input.Schema, input.Table, input.Sample!, columns.ReadColumns());
            try
            {
                await Task.Run(() => catalog.ImportAsync(request, count =>
                {
                    rows = count;
                    Report(-1, WizardActionStatus.InProgress);
                }, token), token);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                IReadOnlyList<OperationError> errors = OperationErrors.Capture(error);
                if (error is FlatFileRowException row)
                {
                    const int valueLimit = 80;
                    var values = string.Join(", ", row.Values.Take(8).Select(value =>
                        value.Length <= valueLimit ? value : value[..valueLimit] + "…"));
                    if (row.Values.Count > 8)
                        values += "…";
                    var message = language.Format(row.Values.Count == 0 ? "FlatFileInvalidRecord" : "FlatFileRejectedRow",
                        row.RowNumber, values);
                    errors = row.InnerException is { } inner
                        ? [new(message), .. OperationErrors.Capture(inner).Select(entry => entry with { Depth = entry.Depth + 1 })]
                        : [new(message)];
                }
                Report(100, WizardActionStatus.Error, errors);
                return;
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested();
            }

            Report(100, WizardActionStatus.Success);
            imported();

            void Report(int percent, WizardActionStatus status, IReadOnlyList<OperationError>? errors = null) =>
                progress.Report(new(percent, actionId, new(action, status, errors),
                    status == WizardActionStatus.Error ? null : language.Format("FlatFileRowsRead", rows)));
        }
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private sealed class InputPage : StackPanel, IDisposable
    {
        private static readonly AppPaths Paths = AppPaths.Resolve(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

        private readonly Localizer _language;
        private readonly IFlatFileCatalog _catalog;
        private readonly Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>> _pickFiles;
        private readonly ContentControl _preview;
        private readonly TextBox _path = new() { Name = "FlatFilePath" };
        private readonly TextBox _table = new() { Name = "FlatFileTableName" };
        private readonly ComboBox _schema = new() { Name = "FlatFileSchema", HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TextBlock _fileStatus = Label(string.Empty);
        private readonly TextBlock _nameStatus = Label(string.Empty);
        private readonly Button _retrySchemas;
        private readonly CancellationTokenSource _lifetime = new();
        private CancellationTokenSource? _fileValidation;
        private CancellationTokenSource? _nameValidation;
        private bool _nameAvailable;
        private bool _disposed;

        public InputPage(Localizer language, IFlatFileCatalog catalog,
            Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>> pickFiles, ContentControl preview)
        {
            _language = language;
            _catalog = catalog;
            _pickFiles = pickFiles;
            _preview = preview;
            Margin = new Thickness(0, 12, 0, 0);
            Spacing = 6;

            var browse = new Button { Name = "FlatFileBrowse", Content = language["FlatFileBrowse"] };
            browse.Click += async (_, _) => await BrowseAsync(browse);
            var pathRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            pathRow.Children.Add(_path);
            pathRow.Children.Add(browse);
            Grid.SetColumn(browse, 1);

            _retrySchemas = new Button { Content = language["FlatFileRetrySchemas"], IsVisible = false };
            _retrySchemas.Click += async (_, _) => await LoadSchemasAsync();
            _fileStatus.Name = "FlatFileFileStatus";
            _nameStatus.Name = "FlatFileNameStatus";
            AutomationProperties.SetLiveSetting(_fileStatus, AutomationLiveSetting.Polite);
            AutomationProperties.SetLiveSetting(_nameStatus, AutomationLiveSetting.Polite);
            AddField("FlatFilePathLabel", _path, pathRow);
            AddStatus(_fileStatus);
            AddField("FlatFileTableLabel", _table, _table);
            AddField("FlatFileSchemaLabel", _schema, _schema);
            AddStatus(_nameStatus);
            Children.Add(_retrySchemas);

            _path.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                {
                    var path = _path.Text ?? string.Empty;
                    _table.Text = FlatFileImport.DefaultTableName(path);
                    _ = ValidateFileAsync();
                }
            };
            _table.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                    _ = ValidateNameAsync();
            };
            _schema.SelectionChanged += (_, _) => _ = ValidateNameAsync();
        }

        public string Path => _path.Text ?? string.Empty;
        public string Schema => _schema.SelectedItem as string ?? string.Empty;
        public string Table => _table.Text ?? string.Empty;
        public FlatFileSample? Sample { get; private set; }
        public bool IsValid => Sample is not null && _nameAvailable;
        public event Action? ValidationChanged;

        private void AddField(string labelKey, Control input, Control row)
        {
            var label = Label(_language[labelKey]);
            AutomationProperties.SetLabeledBy(input, label);
            Children.Add(label);
            Children.Add(row);
        }

        private void AddStatus(TextBlock status)
        {
            status.IsVisible = false;
            Children.Add(status);
        }

        public async Task LoadSchemasAsync()
        {
            _retrySchemas.IsVisible = false;
            Status(_nameStatus, "FlatFileLoadingSchemas");
            try
            {
                var schemas = await _catalog.ReadSchemasAsync(_lifetime.Token);
                if (_disposed)
                    return;

                _schema.ItemsSource = schemas;
                _schema.SelectedItem = schemas.FirstOrDefault(s => string.Equals(s, "dbo", StringComparison.Ordinal))
                    ?? schemas.FirstOrDefault();
                if (_schema.SelectedItem is null)
                    Status(_nameStatus, "FlatFileNoSchemas");
            }
            catch (OperationCanceledException) when (_disposed)
            {
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                if (!_disposed)
                {
                    Status(_nameStatus, "FlatFileSchemaError");
                    _retrySchemas.IsVisible = true;
                }
            }
        }

        private async Task BrowseAsync(Button button)
        {
            button.IsEnabled = false;
            try
            {
                var files = await _pickFiles(new FilePickerOpenOptions
                {
                    Title = _language["FlatFilePickerTitle"],
                    FileTypeFilter =
                    [
                        new FilePickerFileType(_language["FlatFilePickerFilter"]) { Patterns = ["*.csv", "*.txt"] },
                        FilePickerFileTypes.All
                    ]
                });
                if (_disposed || files.Count == 0)
                    return;

                if (files[0].TryGetLocalPath() is not { } path)
                {
                    Status(_fileStatus, "FlatFileLocalFileRequired");
                    return;
                }

                if (string.Equals(_path.Text, path, StringComparison.Ordinal))
                {
                    await ValidateFileAsync();
                    await ValidateNameAsync();
                }
                else
                    _path.Text = path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                if (!_disposed)
                    Status(_fileStatus, "FlatFileReadError");
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private async Task ValidateFileAsync()
        {
            _fileValidation?.Cancel();
            Sample = null;
            ReplacePreview(null);
            ValidationChanged?.Invoke();
            var path = _path.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(path))
            {
                Status(_fileStatus, null);
                return;
            }

            using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _fileValidation = request;
            var token = request.Token;
            Status(_fileStatus, "FlatFileReading");
            try
            {
                await Task.Delay(200, token);
                var sample = await Task.Run(() => FlatFileSample.Read(path, token), token);
                if (token.IsCancellationRequested)
                    return;

                ReplacePreview(CreatePreview(sample));
                Sample = sample;
                Status(_fileStatus, null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException)
            {
                if (!token.IsCancellationRequested)
                    Status(_fileStatus, ex is InvalidDataException or DecoderFallbackException
                        ? "FlatFileFormatError" : "FlatFileReadError");
            }
            finally
            {
                if (ReferenceEquals(_fileValidation, request))
                {
                    _fileValidation = null;
                    if (!_disposed)
                        ValidationChanged?.Invoke();
                }
            }
        }

        private async Task ValidateNameAsync()
        {
            _nameValidation?.Cancel();
            _nameAvailable = false;
            ValidationChanged?.Invoke();
            if (_schema.SelectedItem is not string schema)
                return;

            var name = _table.Text;
            if (!FlatFileImport.IsValidTableName(name))
            {
                Status(_nameStatus, string.IsNullOrEmpty(name) ? null : "FlatFileInvalidName");
                return;
            }

            using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _nameValidation = request;
            var token = request.Token;
            Status(_nameStatus, "FlatFileCheckingName");
            try
            {
                await Task.Delay(200, token);
                var available = await _catalog.IsTableNameAvailableAsync(schema, name!, token);
                if (token.IsCancellationRequested)
                    return;

                _nameAvailable = available;
                Status(_nameStatus, available ? null : "FlatFileUnavailableName");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex) when (IsConnectionError(ex))
            {
                if (!token.IsCancellationRequested)
                    Status(_nameStatus, "FlatFileNameError");
            }
            finally
            {
                if (ReferenceEquals(_nameValidation, request))
                {
                    _nameValidation = null;
                    if (!_disposed)
                        ValidationChanged?.Invoke();
                }
            }
        }

        private void Status(TextBlock text, string? key)
        {
            text.Text = key is null ? string.Empty : _language[key];
            text.IsVisible = key is not null;
        }

        private static bool IsConnectionError(Exception error) =>
            error is DbException or InvalidOperationException or NotSupportedException or IOException or
                CertificateValidationException or EntraSignInException or KerberosAuthenticationException;

        private ResultGrid CreatePreview(FlatFileSample sample)
        {
            var columns = sample.Columns.Select(column => new ResultColumn(column.Name, column.SqlType,
                column.AllowNulls)).ToArray();
            var store = ResultRowStore.Create(Paths, columns.Length);
            ResultGrid? grid = null;
            try
            {
                grid = new ResultGrid(_language, columns, store, jsonInTextAsLink: false,
                    readRowOverride: row => sample.PreviewRows[row], rowCountOverride: () => sample.PreviewRows.Count);
                AutomationProperties.SetName(grid.Surface, _language["FlatFilePreviewData"]);
                grid.Refresh();
                return grid;
            }
            catch
            {
                if (grid is null)
                    store.Dispose();
                else
                    grid.Dispose();
                throw;
            }
        }

        private void ReplacePreview(ResultGrid? grid)
        {
            var previous = _preview.Content as ResultGrid;
            _preview.Content = grid;
            previous?.Dispose();
        }

        public void Dispose()
        {
            _disposed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
            ReplacePreview(null);
        }
    }
}
