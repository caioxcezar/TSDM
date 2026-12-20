using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal static partial class ImportExportDataWizard
{
    private static readonly AppPaths PreviewPaths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private static TextBlock Status(string name)
    {
        var status = Label(string.Empty);
        status.Name = name;
        status.IsVisible = false;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        return status;
    }

    private static void Show(TextBlock status, string? text)
    {
        status.Text = text ?? string.Empty;
        status.IsVisible = !string.IsNullOrEmpty(text);
    }

    /// <summary>Specify Table Copy or Query (P2-010 §4).</summary>
    private sealed class TransferPage : StackPanel
    {
        private readonly RadioButton _query;

        public TransferPage(Localizer language)
        {
            Margin = new Thickness(0, 12, 0, 0);
            Spacing = 10;
            var copy = new RadioButton
            {
                Name = "ImportExportCopyTables",
                GroupName = "ImportExportTransfer",
                Content = language["ImportExportCopyTables"],
                IsChecked = true
            };
            _query = new RadioButton
            {
                Name = "ImportExportWriteQuery",
                GroupName = "ImportExportTransfer",
                Content = language["ImportExportWriteQuery"]
            };
            _query.IsCheckedChanged += (_, _) => Changed?.Invoke();
            Children.Add(copy);
            Children.Add(_query);
        }

        public event Action? Changed;

        public ImportExportTransfer Transfer => _query.IsChecked == true ? ImportExportTransfer.Query : ImportExportTransfer.CopyTables;
    }

    /// <summary>Provide a Source Query (P2-010 §4): the SQL statement box, Browse... and Parse.</summary>
    private sealed class QueryPage : Grid, IDisposable
    {
        private readonly Localizer _language;
        private readonly FilePickers _pickers;
        private readonly Func<IImportExportCatalog> _openCatalog;
        private readonly TextBox _statement;
        private readonly Button _parse;
        private readonly Button _browse;
        private readonly TextBlock _status = Status("ImportExportParseStatus");
        private readonly CancellationTokenSource _lifetime = new();
        private bool _busy;

        public QueryPage(Localizer language, FilePickers pickers, Func<IImportExportCatalog> openCatalog)
        {
            _language = language;
            _pickers = pickers;
            _openCatalog = openCatalog;
            Margin = new Thickness(0, 12, 0, 0);
            RowSpacing = 6;
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto");
            var label = Label(language["ImportExportSqlStatement"]);
            _statement = new TextBox
            {
                Name = "ImportExportQuery",
                AcceptsReturn = true,
                AcceptsTab = true,
                TextWrapping = TextWrapping.NoWrap,
                MinHeight = 200,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            _statement.Bind(TextBox.FontFamilyProperty, _statement.GetResourceObservable("EditorFont"));
            ScrollViewer.SetHorizontalScrollBarVisibility(_statement, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            AutomationProperties.SetLabeledBy(_statement, label);
            _statement.PropertyChanged += (_, args) =>
            {
                if (args.Property != TextBox.TextProperty)
                    return;
                Show(_status, null);
                Changed?.Invoke();
            };
            _browse = new Button { Name = "ImportExportQueryBrowse", Content = language["FlatFileBrowse"] };
            _browse.Click += async (_, _) => await BrowseAsync();
            _parse = new Button { Name = "ImportExportParse", Content = language["ImportExportParse"] };
            _parse.Click += async (_, _) => await ParseAsync();
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { _browse, _parse }
            };
            Children.Add(label);
            Children.Add(_statement);
            Children.Add(buttons);
            Children.Add(_status);
            SetRow(_statement, 1);
            SetRow(buttons, 2);
            SetRow(_status, 3);
        }

        public event Action? Changed;

        public string Query => _statement.Text ?? string.Empty;

        public bool IsValid => !_busy && ImportExportSourceSelection.IsQueryEntered(_statement.Text);

        /// <summary>Parse: reports whether the engine accepts the statement and returns a result set.</summary>
        public async Task<bool> ParseAsync()
        {
            if (_busy || !ImportExportSourceSelection.IsQueryEntered(_statement.Text))
                return false;

            var query = Query;
            SetBusy(true);
            Show(_status, _language["ImportExportParsing"]);
            try
            {
                var result = await _openCatalog().ParseQueryAsync(query, _lifetime.Token);
                if (_lifetime.IsCancellationRequested)
                    return false;
                Show(_status, result.Succeeded
                    ? _language["ImportExportParseValid"]
                    : result.HasNoResultSet
                        ? _language["ImportExportParseNoResult"]
                        : _language.Format("ImportExportParseFailed", result.Error!));
                return result.Succeeded && Query == query;
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception error) when (!_lifetime.IsCancellationRequested)
            {
                Show(_status, _language.Format("ImportExportConnectFailed", error.Message));
                return false;
            }
            finally
            {
                if (!_lifetime.IsCancellationRequested)
                    SetBusy(false);
            }
        }

        /// <summary>Next parses the statement first and stays on the page when it is not valid.</summary>
        public Task<bool> ParseBeforeNextAsync() => ParseAsync();

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _parse.IsEnabled = !busy;
            _browse.IsEnabled = !busy;
            _statement.IsReadOnly = busy;
            Changed?.Invoke();
        }

        private async Task BrowseAsync()
        {
            _browse.IsEnabled = false;
            try
            {
                var files = await _pickers.Open(new FilePickerOpenOptions
                {
                    Title = _language["ImportExportPickQuery"],
                    FileTypeFilter =
                    [
                        new(_language["ImportExportSqlFilter"]) { Patterns = ["*.sql"] },
                        FilePickerFileTypes.All
                    ]
                });
                if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
                    return;
                _statement.Text = await File.ReadAllTextAsync(path, _lifetime.Token);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Show(_status, _language.Format("ImportExportQueryFileUnreadable", error.Message));
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            finally
            {
                if (!_lifetime.IsCancellationRequested)
                    _browse.IsEnabled = !_busy;
            }
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }

    /// <summary>What Select Source Tables and Views lists, read from the earlier pages.</summary>
    private sealed record TablesRequest(ImportExportProvider SourceProvider, ImportExportTransfer Transfer, string Query,
        string FilePath, FlatFileSourceOptions? FlatFileSource, IImportExportCatalog? SourceCatalog,
        IImportExportCatalog DestinationCatalog, string SourceKey, string DestinationKey)
    {
        public bool IsQuery => SourceProvider == ImportExportProvider.SqlServer && Transfer == ImportExportTransfer.Query;

        public string Key => string.Join('\u001f', SourceKey, DestinationKey, IsQuery ? "query:" + Query : "tables");
    }

    /// <summary>Select Source Tables and Views (P2-010 §4): <c>[x] Source | Destination</c> rows, and Preview....</summary>
    private sealed class TablesPage : Grid, IDisposable
    {
        private readonly Localizer _language;
        private readonly Func<TablesRequest> _request;
        private readonly Grid _rows = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,*"), ColumnSpacing = 8, RowSpacing = 4 };
        private readonly List<SourceRow> _sources = [];
        private readonly TextBlock _status = Status("ImportExportTablesStatus");
        private readonly Button _preview;
        private readonly Button _editMappings;
        private readonly CancellationTokenSource _lifetime = new();
        private IReadOnlyList<ImportExportTable> _destinationTables = [];
        private CancellationTokenSource? _load;
        private bool _readingColumns;
        private string? _loadedKey;
        private TablesRequest? _loadedRequest;
        private SourceRow? _current;

        public TablesPage(Localizer language, Func<TablesRequest> request)
        {
            _language = language;
            _request = request;
            Margin = new Thickness(0, 12, 0, 0);
            RowSpacing = 6;
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto");
            var label = Label(language["ImportExportTablesLabel"]);
            var list = new Border
            {
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                Child = new ScrollViewer { Content = _rows, Name = "ImportExportTablesList" }
            };
            list.Bind(Border.BorderBrushProperty, list.GetResourceObservable("BorderBrush"));
            AutomationProperties.SetLabeledBy(list.Child, label);
            _preview = new Button { Name = "ImportExportPreview", Content = language["ImportExportPreview"], IsEnabled = false };
            _preview.Click += async (_, _) => await PreviewAsync();
            _editMappings = new Button { Name = "ImportExportEditMappings", Content = language["ImportExportEditMappings"], IsEnabled = false };
            _editMappings.Click += async (_, _) => await EditMappingsAsync();
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { _editMappings, _preview }
            };
            Children.Add(label);
            Children.Add(list);
            Children.Add(buttons);
            Children.Add(_status);
            SetRow(list, 1);
            SetRow(buttons, 2);
            SetRow(_status, 3);
            AttachedToVisualTree += (_, _) => _ = LoadAsync();
        }

        public event Action? Changed;

        public bool IsValid => _load is null && _loadedKey is not null &&
            ImportExportSourceSelection.IsValid(Mappings, _loadedRequest?.IsQuery == true);

        public IReadOnlyList<ImportExportMapping> Mappings =>
            _sources.Select(row => new ImportExportMapping(row.Name, row.Destination, row.Selected, row.Columns)).ToArray();

        public bool HasEditedWarningMappings =>
            _sources.Any(row => row.Selected && row.Columns is { } cols &&
                ImportExportTypeMappingReview.Assess([cols]).NeedsReview);

        /// <summary>Resolves column mappings for every checked source row before advancing to Review Data Type
        /// Mapping / Save and Run Package.</summary>
        public async Task<IReadOnlyList<(ImportExportSource? SqlSource, ImportExportColumnMappings Mappings)>?> ResolveSelectedMappingsAsync()
        {
            if (_loadedRequest is not { } request)
                return null;
            var selected = _sources.Where(row => row.Selected).ToArray();
            if (selected.Length == 0)
                return null;

            _readingColumns = true;
            UpdatePreview();
            try
            {
                var results = new List<(ImportExportSource?, ImportExportColumnMappings)>(selected.Length);
                var token = _lifetime.Token;
                foreach (var row in selected)
                {
                    if (ImportExportSourceSelection.TryParseTwoPart(row.Destination) is not { } parsed)
                        return null;
                    var existing = _destinationTables.FirstOrDefault(table => !table.IsView && SameTable(table, parsed));
                    var destination = existing ?? parsed;
                    var mappings = row.Columns is { } kept && SameTable(kept.Destination, destination) &&
                                   kept.IsNewTable == (existing is null)
                        ? kept
                        : null;
                    if (mappings is null)
                    {
                        Show(_status, _language["ImportExportReadingColumns"]);
                        var sourceColumns = row.Data is { } source && request.SourceCatalog is { } catalog
                            ? await catalog.DescribeAsync(source, token)
                            : request.FlatFileSource is { } flatFile
                                ? await Task.Run(() => FlatFileSourceReader.DescribeColumns(flatFile, token), token)
                                : await Task.Run(() => ImportExportColumnMappings.FlatFileColumns(FlatFileSample.Read(row.Name, token)), token);
                        var destinationColumns = existing is null
                            ? null
                            : await request.DestinationCatalog.DescribeAsync(ImportExportSource.FromTable(existing), token);
                        if (token.IsCancellationRequested)
                            return null;
                        mappings = ImportExportColumnMappings.Create(row.Name, sourceColumns, destination, destinationColumns);
                        row.Columns = mappings;
                    }
                    results.Add((row.Data, mappings));
                }

                Show(_status, null);
                return results;
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception error) when (!_lifetime.IsCancellationRequested)
            {
                Show(_status, _language.Format("ImportExportColumnsFailed", error.Message));
                return null;
            }
            finally
            {
                if (!_lifetime.IsCancellationRequested)
                {
                    _readingColumns = false;
                    UpdatePreview();
                }
            }
        }

        private async Task LoadAsync()
        {
            var request = _request();
            if (request.Key == _loadedKey || _lifetime.IsCancellationRequested)
                return;

            _load?.Cancel();
            using var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _load = load;
            var token = load.Token;
            _loadedKey = null;
            ClearRows();
            Show(_status, _language["ImportExportLoadingTables"]);
            Changed?.Invoke();
            try
            {
                var destinationTables = await request.DestinationCatalog.ListTablesAndViewsAsync(token);
                IReadOnlyList<ImportExportSource> sources = request.IsQuery
                    ? [ImportExportSource.FromQuery(request.Query)]
                    : request.SourceCatalog is { } catalog
                        ? (await catalog.ListTablesAndViewsAsync(token)).Select(ImportExportSource.FromTable).ToArray()
                        : [];
                if (token.IsCancellationRequested)
                    return;

                _destinationTables = destinationTables;
                var destinations = destinationTables.Where(table => !table.IsView).Select(table => table.DisplayName).ToArray();
                if (request.SourceProvider == ImportExportProvider.FlatFile)
                    AddRow(new SourceRow(this, request.FilePath, null,
                        ImportExportSourceSelection.DefaultDestinationForFile(request.FilePath, destinationTables), destinations, true));
                foreach (var source in sources)
                    AddRow(new SourceRow(this, source.DisplayName, source,
                        ImportExportSourceSelection.DefaultDestination(source, destinationTables), destinations, request.IsQuery));
                _loadedKey = request.Key;
                _loadedRequest = request;
                _current = _sources.FirstOrDefault();
                Show(_status, _sources.Count == 0 ? _language["ImportExportNoTables"] : null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                Show(_status, _language.Format("ImportExportTablesFailed", error.Message));
            }
            finally
            {
                if (ReferenceEquals(_load, load))
                    _load = null;
                if (!_lifetime.IsCancellationRequested)
                {
                    UpdatePreview();
                    Changed?.Invoke();
                }
            }
        }

        private void ClearRows()
        {
            _sources.Clear();
            _rows.Children.Clear();
            _rows.RowDefinitions.Clear();
            _current = null;
            _rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            AddCell(Header("ImportExportSourceColumn"), 0, 1);
            AddCell(Header("ImportExportDestinationColumn"), 0, 2);
        }

        private TextBlock Header(string key) => new() { Text = _language[key], FontWeight = FontWeight.SemiBold };

        private void AddCell(Control control, int row, int column)
        {
            SetRow(control, row);
            SetColumn(control, column);
            _rows.Children.Add(control);
        }

        private void AddRow(SourceRow row)
        {
            var index = _rows.RowDefinitions.Count;
            _rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            AddCell(row.Check, index, 0);
            AddCell(row.Source, index, 1);
            AddCell(row.DestinationBox, index, 2);
            _sources.Add(row);
        }

        private void OnRowChanged(SourceRow row, bool focused)
        {
            if (focused)
                _current = row;
            UpdatePreview();
            Changed?.Invoke();
        }

        private void UpdatePreview()
        {
            _preview.IsEnabled = _load is null &&
                (_current?.Data is not null || (_current is not null && _loadedRequest?.FlatFileSource is not null));
            _editMappings.IsEnabled = _load is null && !_readingColumns && _current is { Selected: true } current &&
                ImportExportSourceSelection.TryParseTwoPart(current.Destination) is not null;
        }

        private static bool SameTable(ImportExportTable left, ImportExportTable? right) =>
            right is not null &&
            string.Equals(left.Schema, right.Schema, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);

        /// <summary>Edit Mappings... (P2-010 §4): reads the current source's columns and, for an existing destination
        /// table, its columns, then opens Column Mappings. The result is kept for the row until its destination
        /// changes.</summary>
        private async Task EditMappingsAsync()
        {
            if (_current is not { Selected: true } row || _loadedRequest is not { } request ||
                ImportExportSourceSelection.TryParseTwoPart(row.Destination) is not { } parsed ||
                TopLevel.GetTopLevel(this) is not Window owner)
                return;

            var existing = _destinationTables.FirstOrDefault(table => !table.IsView && SameTable(table, parsed));
            var destination = existing ?? parsed;
            var mappings = row.Columns is { } kept && SameTable(kept.Destination, destination) &&
                           kept.IsNewTable == (existing is null)
                ? kept
                : null;
            _readingColumns = true;
            UpdatePreview();
            try
            {
                if (mappings is null)
                {
                    Show(_status, _language["ImportExportReadingColumns"]);
                    var token = _lifetime.Token;
                    var sourceColumns = row.Data is { } source && request.SourceCatalog is { } catalog
                        ? await catalog.DescribeAsync(source, token)
                        : request.FlatFileSource is { } flatFile
                            ? await Task.Run(() => FlatFileSourceReader.DescribeColumns(flatFile, token), token)
                            : await Task.Run(() => ImportExportColumnMappings.FlatFileColumns(FlatFileSample.Read(row.Name, token)), token);
                    var destinationColumns = existing is null
                        ? null
                        : await request.DestinationCatalog.DescribeAsync(ImportExportSource.FromTable(existing), token);
                    if (_lifetime.IsCancellationRequested)
                        return;
                    mappings = ImportExportColumnMappings.Create(row.Name, sourceColumns, destination, destinationColumns);
                }

                Show(_status, null);
                var result = await new ImportExportColumnMappingsDialog(_language, mappings)
                {
                    RequestedThemeVariant = owner.RequestedThemeVariant
                }.ShowDialog<ImportExportColumnMappings?>(owner);
                // The list may have been read again, or the destination retyped, while the columns were read.
                if (result is not null && _sources.Contains(row) &&
                    SameTable(destination, ImportExportSourceSelection.TryParseTwoPart(row.Destination)))
                    row.Columns = result;
                Changed?.Invoke();
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            catch (Exception error) when (!_lifetime.IsCancellationRequested)
            {
                Show(_status, _language.Format("ImportExportColumnsFailed", error.Message));
            }
            finally
            {
                if (!_lifetime.IsCancellationRequested)
                {
                    _readingColumns = false;
                    UpdatePreview();
                }
            }
        }

        private async Task PreviewAsync()
        {
            if (_current is null || _loadedRequest is not { } request || TopLevel.GetTopLevel(this) is not Window owner)
                return;

            _preview.IsEnabled = false;
            try
            {
                ImportExportPreview preview;
                if (_current.Data is { } source && request.SourceCatalog is { } catalog)
                {
                    IReadOnlyList<ImportExportColumn> columns = [];
                    var rows = new List<IReadOnlyList<string?>>();
                    await catalog.ReadAsync(source, ImportExportSource.PreviewRowLimit, read => columns = read,
                        values => rows.Add(values.Select(ImportExportSourceSelection.FormatPreviewValue).ToArray()),
                        _lifetime.Token);
                    if (_lifetime.IsCancellationRequested)
                        return;
                    preview = new ImportExportPreview(columns, rows);
                }
                else if (request.FlatFileSource is { } flatFile)
                {
                    preview = await Task.Run(() => FlatFileSourceReader.ReadPreview(flatFile,
                        ImportExportSource.PreviewRowLimit, applyDataRowsToSkip: true, _lifetime.Token), _lifetime.Token);
                    if (_lifetime.IsCancellationRequested)
                        return;
                }
                else
                    return;

                Show(_status, null);
                await ShowPreviewAsync(owner, _language, preview);
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            catch (Exception error) when (!_lifetime.IsCancellationRequested)
            {
                Show(_status, _language.Format("ImportExportPreviewFailed", error.Message));
            }
            finally
            {
                if (!_lifetime.IsCancellationRequested)
                    UpdatePreview();
            }
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        /// <summary>One <c>[x] Source | Destination</c> row.</summary>
        private sealed class SourceRow
        {
            public SourceRow(TablesPage page, string name, ImportExportSource? data, string destination,
                IReadOnlyList<string> destinations, bool selected)
            {
                Name = name;
                Data = data;
                Check = new CheckBox
                {
                    Name = "ImportExportSourceSelected",
                    IsChecked = selected,
                    // A query has exactly one source row, which is always copied (P2-010 §4).
                    IsEnabled = data?.IsQuery != true,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(Check, page._language.Format("ImportExportSourceSelectedField", name));
                Source = new TextBlock { Name = "ImportExportSourceName", Text = name, VerticalAlignment = VerticalAlignment.Center };
                DestinationBox = new ComboBox
                {
                    Name = "ImportExportDestinationName",
                    IsEditable = true,
                    ItemsSource = destinations,
                    Text = destination,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                AutomationProperties.SetName(DestinationBox, page._language.Format("ImportExportDestinationField", name));
                Check.IsCheckedChanged += (_, _) => page.OnRowChanged(this, focused: true);
                DestinationBox.PropertyChanged += (_, args) =>
                {
                    if (args.Property != ComboBox.TextProperty)
                        return;
                    // Column Mappings belong to one destination; another destination starts from its defaults.
                    if (Columns is { } kept && !SameTable(kept.Destination, ImportExportSourceSelection.TryParseTwoPart(Destination)))
                        Columns = null;
                    page.OnRowChanged(this, focused: false);
                };
                foreach (var control in new Control[] { Check, DestinationBox })
                    control.GotFocus += (_, _) => page.OnRowChanged(this, focused: true);
            }

            public string Name { get; }
            public ImportExportSource? Data { get; }
            public CheckBox Check { get; }
            public TextBlock Source { get; }
            public ComboBox DestinationBox { get; }
            public bool Selected => Check.IsChecked == true;
            public string Destination => DestinationBox.Text ?? string.Empty;

            /// <summary>Column Mappings accepted for the current destination, or <c>null</c> for the defaults.</summary>
            public ImportExportColumnMappings? Columns { get; set; }
        }
    }
}
