using System.Globalization;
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
    private static readonly Uri ConfigureFlatFileDestHelp =
        new(LearnRoot + "configure-flat-file-destination-sql-server-import-and-export-wizard");

    /// <summary>Creates a fixed, non-editable delimiter drop-down with the eight documented items (P2-010 §4).</summary>
    private static ComboBox DelimiterCombo(Localizer language, string name, FlatFileDelimiter initial)
    {
        var box = new ComboBox
        {
            Name = name,
            IsEditable = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = FlatFileDelimiters.All
                .Select(delimiter => Choice(language[FlatFileDelimiters.LabelKey(delimiter)], delimiter))
                .ToArray()
        };
        SelectTag(box, initial);
        return box;
    }

    private static T SelectedTag<T>(ComboBox box, T fallback) =>
        (box.SelectedItem as ComboBoxItem)?.Tag is T value ? value : fallback;

    private static void SelectTag<T>(ComboBox box, T value)
    {
        if (box.ItemsSource is not IEnumerable<ComboBoxItem> items)
            return;
        var index = 0;
        foreach (var item in items)
        {
            if (item.Tag is T tag && EqualityComparer<T>.Default.Equals(tag, value))
            {
                box.SelectedIndex = index;
                return;
            }
            index++;
        }
    }

    private static ResultGrid CreatePreviewGrid(Localizer language, ImportExportPreview preview, string name,
        string accessibleName)
    {
        var columns = preview.Columns.Select(column => new ResultColumn(column.Name, column.TypeName, column.Nullable))
            .ToArray();
        var store = ResultRowStore.Create(PreviewPaths, columns.Length);
        ResultGrid grid;
        try
        {
            grid = new ResultGrid(language, columns, store, jsonInTextAsLink: false,
                readRowOverride: row => preview.Rows[row], rowCountOverride: () => preview.Rows.Count);
        }
        catch
        {
            store.Dispose();
            throw;
        }

        grid.Name = name;
        AutomationProperties.SetName(grid.Surface, accessibleName);
        grid.Refresh();
        return grid;
    }

    private static async Task ShowPreviewAsync(Window owner, Localizer language, ImportExportPreview preview)
    {
        using var grid = CreatePreviewGrid(language, preview, "ImportExportPreviewGrid", language["ImportExportPreviewTitle"]);
        var close = new Button
        {
            Name = "ImportExportPreviewClose",
            Content = language["Close"],
            IsDefault = true,
            IsCancel = true,
            MinWidth = 90,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(12), RowSpacing = 12 };
        layout.Children.Add(grid);
        layout.Children.Add(close);
        Grid.SetRow(close, 1);
        var dialog = new Window
        {
            Name = "ImportExportPreviewDialog",
            Title = language["ImportExportPreviewTitle"],
            Width = 720,
            Height = 480,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = owner.RequestedThemeVariant,
            Content = layout
        };
        close.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(owner);
    }

    /// <summary>Flat File Source with four tabs: General, Columns, Advanced and Preview (P2-010 §4, §7 rule 3).</summary>
    private sealed class FlatFileSourcePanel : Grid, IDisposable
    {
        private readonly Localizer _language;
        private readonly FilePickers _pickers;
        private readonly TextBox _path;
        private readonly TextBlock _status;
        private readonly ComboBox _locale;
        private readonly CheckBox _unicode;
        private readonly ComboBox _codePage;
        private readonly ComboBox _format;
        private readonly TextBox _qualifier;
        private readonly ComboBox _headerRowDelimiter;
        private readonly NumericUpDown _headerRowsToSkip;
        private readonly CheckBox _columnNames;

        // Columns tab
        private readonly ComboBox _rowDelimiter;
        private readonly ComboBox _columnDelimiter;
        private readonly Border _columnsPreviewHost;
        private readonly TextBlock _columnsPreviewStatus;
        private ResultGrid? _columnsPreviewGrid;

        // Advanced tab
        private readonly ListBox _advancedList;
        private readonly TextBox _advName;
        private readonly ComboBox _advColumnDelimiter;
        private readonly ComboBox _advColumnType;
        private readonly NumericUpDown _advInputWidth;
        private readonly NumericUpDown _advDataPrecision;
        private readonly NumericUpDown _advDataScale;
        private readonly ComboBox _advDataType;
        private readonly NumericUpDown _advOutputWidth;
        private readonly CheckBox _advTextQualified;
        private readonly Button _advDelete;
        private readonly Button _advSuggestTypes;

        // Preview tab
        private readonly NumericUpDown _dataRowsToSkip;
        private readonly Border _previewHost;
        private readonly TextBlock _previewStatus;
        private ResultGrid? _previewGrid;

        private readonly List<FlatFileSourceColumn> _columns = [];
        private bool _updating;
        private bool _columnsCustomized;
        private string _lastDetectedPath = string.Empty;

        public FlatFileSourcePanel(Localizer language, string prefix, FilePickers pickers)
        {
            _language = language;
            _pickers = pickers;

            // General tab controls
            _path = new TextBox { Name = prefix + "FileName" };
            var browse = new Button { Name = prefix + "Browse", Content = language["FlatFileBrowse"] };
            browse.Click += async (_, _) => await BrowseAsync(browse);
            var pathRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            pathRow.Children.Add(_path);
            pathRow.Children.Add(browse);
            Grid.SetColumn(browse, 1);

            _status = Status(prefix + "FileStatus");
            var cultures = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
                .OrderBy(culture => culture.DisplayName, StringComparer.CurrentCulture).ToArray();
            var current = CultureInfo.CurrentCulture.IsNeutralCulture || string.IsNullOrEmpty(CultureInfo.CurrentCulture.Name)
                ? CultureInfo.GetCultureInfo("en-US")
                : CultureInfo.CurrentCulture;
            _locale = new ComboBox
            {
                Name = prefix + "Locale",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = cultures.Select(culture => Choice(culture.DisplayName, culture.Name)).ToArray()
            };
            _locale.SelectedIndex = Math.Max(0, Array.FindIndex(cultures, culture => culture.Name == current.Name));
            _unicode = new CheckBox { Name = prefix + "Unicode", Content = language["ImportExportUnicode"] };
            _codePage = new ComboBox
            {
                Name = prefix + "CodePage",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = ImportExportWizard.CodePages
                    .Select(page => Choice(language["ImportExportCodePage" + page.ToString(CultureInfo.InvariantCulture)], page))
                    .ToArray(),
                SelectedIndex = 0
            };
            _format = new ComboBox
            {
                Name = prefix + "Format",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    Choice(language["ImportExportFormatDelimited"], FlatFileLayout.Delimited),
                    Choice(language["ImportExportFormatFixedWidth"], FlatFileLayout.FixedWidth),
                    Choice(language["ImportExportFormatRaggedRight"], FlatFileLayout.RaggedRight)
                },
                SelectedIndex = 0
            };
            _qualifier = new TextBox { Name = prefix + "TextQualifier", PlaceholderText = language["ImportExportNone"] };
            _headerRowDelimiter = DelimiterCombo(language, prefix + "HeaderRowDelimiter", FlatFileDelimiter.CrLf);
            _headerRowsToSkip = CreateNonNegativeIntBox(prefix + "HeaderRowsToSkip");
            _columnNames = new CheckBox
            {
                Name = prefix + "ColumnNames",
                Content = language["ImportExportColumnNames"],
                IsChecked = true
            };

            var generalPanel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
            AddField(generalPanel, language, "ImportExportFileName", _path, pathRow);
            generalPanel.Children.Add(_status);
            var localeCodeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), ColumnSpacing = 8 };
            var localeStack = new StackPanel { Spacing = 4 };
            AddField(localeStack, language, "ImportExportLocale", _locale);
            _unicode.VerticalAlignment = VerticalAlignment.Bottom;
            _unicode.Margin = new Thickness(4, 0, 4, 4);
            var codePageStack = new StackPanel { Spacing = 4 };
            AddField(codePageStack, language, "ImportExportCodePageLabel", _codePage);
            localeCodeRow.Children.Add(localeStack);
            localeCodeRow.Children.Add(_unicode);
            localeCodeRow.Children.Add(codePageStack);
            SetColumn(_unicode, 1);
            SetColumn(codePageStack, 2);
            generalPanel.Children.Add(localeCodeRow);

            var formatRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
            var formatStack = new StackPanel { Spacing = 4 };
            AddField(formatStack, language, "ImportExportFormatLabel", _format);
            var qualifierStack = new StackPanel { Spacing = 4 };
            AddField(qualifierStack, language, "ImportExportTextQualifier", _qualifier);
            formatRow.Children.Add(formatStack);
            formatRow.Children.Add(qualifierStack);
            SetColumn(qualifierStack, 1);
            generalPanel.Children.Add(formatRow);

            var headerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
            var headerDelimStack = new StackPanel { Spacing = 4 };
            AddField(headerDelimStack, language, "ImportExportHeaderRowDelimiter", _headerRowDelimiter);
            var headerSkipStack = new StackPanel { Spacing = 4 };
            AddField(headerSkipStack, language, "ImportExportHeaderRowsToSkip", _headerRowsToSkip);
            headerRow.Children.Add(headerDelimStack);
            headerRow.Children.Add(headerSkipStack);
            SetColumn(headerSkipStack, 1);
            generalPanel.Children.Add(headerRow);

            generalPanel.Children.Add(_columnNames);

            // Columns tab controls
            _rowDelimiter = DelimiterCombo(language, prefix + "RowDelimiter", FlatFileDelimiter.CrLf);
            _columnDelimiter = DelimiterCombo(language, prefix + "ColumnDelimiter", FlatFileDelimiter.Comma);
            _columnsPreviewHost = PreviewHost();
            _columnsPreviewStatus = Status(prefix + "ColumnsPreviewStatus");
            var columnsRefresh = new Button { Name = prefix + "ColumnsRefresh", Content = language["ImportExportRefresh"] };
            columnsRefresh.Click += (_, _) => RefreshPreviews();
            var resetColumns = new Button { Name = prefix + "ResetColumns", Content = language["ImportExportResetColumns"] };
            resetColumns.Click += (_, _) => ResetColumns();

            var delimRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
            var rowDelimStack = new StackPanel { Spacing = 4 };
            AddField(rowDelimStack, language, "ImportExportRowDelimiter", _rowDelimiter);
            var colDelimStack = new StackPanel { Spacing = 4 };
            AddField(colDelimStack, language, "ImportExportColumnDelimiter", _columnDelimiter);
            delimRow.Children.Add(rowDelimStack);
            delimRow.Children.Add(colDelimStack);
            SetColumn(colDelimStack, 1);

            var columnsButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { columnsRefresh, resetColumns }
            };
            var columnsTab = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0),
                RowSpacing = 6,
                RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto")
            };
            columnsTab.Children.Add(delimRow);
            var previewRowsLabel = Label(language["ImportExportPreviewRows"]);
            columnsTab.Children.Add(previewRowsLabel);
            columnsTab.Children.Add(_columnsPreviewHost);
            columnsTab.Children.Add(columnsButtons);
            columnsTab.Children.Add(_columnsPreviewStatus);
            SetRow(previewRowsLabel, 1);
            SetRow(_columnsPreviewHost, 2);
            SetRow(columnsButtons, 3);
            SetRow(_columnsPreviewStatus, 4);

            // Advanced tab controls
            _advancedList = new ListBox { Name = prefix + "AdvancedColumns", MinHeight = 180 };
            _advName = new TextBox { Name = "ImportExportAdvName" };
            _advColumnDelimiter = DelimiterCombo(language, "ImportExportAdvColumnDelimiter", FlatFileDelimiter.Comma);
            _advColumnType = new ComboBox
            {
                Name = "ImportExportAdvColumnType",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    Choice(language["ImportExportFormatDelimited"], FlatFileColumnKind.Delimited),
                    Choice(language["ImportExportFormatFixedWidth"], FlatFileColumnKind.FixedWidth)
                },
                SelectedIndex = 0
            };
            _advInputWidth = CreateNonNegativeIntBox("ImportExportAdvInputColumnWidth");
            _advDataPrecision = CreateNonNegativeIntBox("ImportExportAdvDataPrecision", maximum: 38);
            _advDataScale = CreateNonNegativeIntBox("ImportExportAdvDataScale", maximum: 38);
            _advDataType = new ComboBox
            {
                Name = "ImportExportAdvDataType",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = FlatFileSourceReader.AdvancedDataTypes.ToArray()
            };
            _advOutputWidth = CreateNonNegativeIntBox("ImportExportAdvOutputColumnWidth");
            _advTextQualified = new CheckBox
            {
                Name = "ImportExportAdvTextQualified",
                Content = language["ImportExportAdvTextQualified"]
            };

            var propsGrid = new Grid
            {
                Name = prefix + "AdvancedProperties",
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                ColumnSpacing = 8,
                RowSpacing = 4
            };
            AddPropertyRow(propsGrid, 0, language["ImportExportAdvName"], _advName);
            AddPropertyRow(propsGrid, 1, language["ImportExportAdvColumnDelimiter"], _advColumnDelimiter);
            AddPropertyRow(propsGrid, 2, language["ImportExportAdvColumnType"], _advColumnType);
            AddPropertyRow(propsGrid, 3, language["ImportExportAdvInputColumnWidth"], _advInputWidth);
            AddPropertyRow(propsGrid, 4, language["ImportExportAdvDataPrecision"], _advDataPrecision);
            AddPropertyRow(propsGrid, 5, language["ImportExportAdvDataScale"], _advDataScale);
            AddPropertyRow(propsGrid, 6, language["ImportExportAdvDataType"], _advDataType);
            AddPropertyRow(propsGrid, 7, language["ImportExportAdvOutputColumnWidth"], _advOutputWidth);
            propsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            SetRow(_advTextQualified, 8);
            SetColumnSpan(_advTextQualified, 2);
            propsGrid.Children.Add(_advTextQualified);

            var listBorder = new Border
            {
                BorderThickness = new Thickness(1),
                Child = _advancedList
            };
            listBorder.Bind(Border.BorderBrushProperty, listBorder.GetResourceObservable("BorderBrush"));
            var listLabel = Label(language["ImportExportColumnsList"]);
            AutomationProperties.SetLabeledBy(_advancedList, listLabel);
            var listCol = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 4 };
            listCol.Children.Add(listLabel);
            listCol.Children.Add(listBorder);
            SetRow(listBorder, 1);

            var propsLabel = Label(language["ImportExportColumnProperties"]);
            var propsCol = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 4 };
            propsCol.Children.Add(propsLabel);
            var propsScroll = new ScrollViewer { Content = propsGrid };
            propsCol.Children.Add(propsScroll);
            SetRow(propsScroll, 1);

            var advSplit = new Grid { ColumnDefinitions = new ColumnDefinitions("180,*"), ColumnSpacing = 10 };
            advSplit.Children.Add(listCol);
            advSplit.Children.Add(propsCol);
            SetColumn(propsCol, 1);

            var newMenu = new MenuFlyout();
            var insertBefore = new MenuItem { Name = prefix + "InsertBefore", Header = language["ImportExportInsertBefore"] };
            insertBefore.Click += (_, _) => InsertColumn(Math.Max(0, _advancedList.SelectedIndex));
            var insertAfter = new MenuItem { Name = prefix + "InsertAfter", Header = language["ImportExportInsertAfter"] };
            insertAfter.Click += (_, _) => InsertColumn(_advancedList.SelectedIndex < 0 ? _columns.Count : _advancedList.SelectedIndex + 1);
            var addEnd = new MenuItem { Name = prefix + "AddColumn", Header = language["ImportExportAddColumn"] };
            addEnd.Click += (_, _) => InsertColumn(_columns.Count);
            newMenu.Items.Add(insertBefore);
            newMenu.Items.Add(insertAfter);
            newMenu.Items.Add(addEnd);

            var advNew = new Button
            {
                Name = prefix + "AdvancedNew",
                Content = language["ImportExportNewColumn"],
                Flyout = newMenu
            };
            _advDelete = new Button
            {
                Name = prefix + "AdvancedDelete",
                Content = language["ImportExportDeleteColumn"],
                IsEnabled = false
            };
            _advDelete.Click += (_, _) => DeleteSelectedColumn();
            _advSuggestTypes = new Button
            {
                Name = prefix + "SuggestTypes",
                Content = language["ImportExportSuggestTypes"],
                IsEnabled = false
            };
            _advSuggestTypes.Click += (_, _) => RunSuggestTypes();

            var advButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { advNew, _advDelete, _advSuggestTypes }
            };
            var advTab = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0),
                RowSpacing = 8,
                RowDefinitions = new RowDefinitions("*,Auto")
            };
            advTab.Children.Add(advSplit);
            advTab.Children.Add(advButtons);
            SetRow(advButtons, 1);

            // Preview tab controls
            _dataRowsToSkip = CreateNonNegativeIntBox(prefix + "DataRowsToSkip");
            var previewRefresh = new Button { Name = prefix + "PreviewRefresh", Content = language["ImportExportRefresh"] };
            previewRefresh.Click += (_, _) => RefreshPreviews();
            var skipLabel = Label(language["ImportExportDataRowsToSkip"]);
            skipLabel.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLabeledBy(_dataRowsToSkip, skipLabel);
            var previewTop = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,100,*,Auto"), ColumnSpacing = 8 };
            previewTop.Children.Add(skipLabel);
            previewTop.Children.Add(_dataRowsToSkip);
            previewTop.Children.Add(previewRefresh);
            SetColumn(_dataRowsToSkip, 1);
            SetColumn(previewRefresh, 3);
            _previewHost = PreviewHost();
            _previewStatus = Status(prefix + "PreviewStatus");
            var previewTab = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0),
                RowSpacing = 6,
                RowDefinitions = new RowDefinitions("Auto,*,Auto")
            };
            previewTab.Children.Add(previewTop);
            previewTab.Children.Add(_previewHost);
            previewTab.Children.Add(_previewStatus);
            SetRow(_previewHost, 1);
            SetRow(_previewStatus, 2);

            var tabs = new TabControl
            {
                Name = prefix + "Tabs",
                Items =
                {
                    new TabItem { Name = prefix + "GeneralTab", Header = language["ImportExportTabGeneral"], Content = generalPanel },
                    new TabItem { Name = prefix + "ColumnsTab", Header = language["ImportExportTabColumns"], Content = columnsTab },
                    new TabItem { Name = prefix + "AdvancedTab", Header = language["ImportExportTabAdvanced"], Content = advTab },
                    new TabItem { Name = prefix + "PreviewTab", Header = language["ImportExportTabPreview"], Content = previewTab }
                }
            };
            Children.Add(tabs);

            WireEvents();
            SetPropertiesEnabled(false);
        }

        public event Action? Changed;

        public string Path => _path.Text ?? string.Empty;

        public bool IsValid => ImportExportWizard.IsReadableFile(_path.Text);

        public FlatFileSourceOptions Options => new(
            Path: _path.Text ?? string.Empty,
            Locale: SelectedTag(_locale, "en-US"),
            Unicode: _unicode.IsChecked == true,
            CodePage: SelectedTag(_codePage, FlatFileDestinationOptions.DefaultCodePage),
            Format: SelectedTag(_format, FlatFileLayout.Delimited),
            TextQualifier: _qualifier.Text ?? string.Empty,
            HeaderRowDelimiter: SelectedTag(_headerRowDelimiter, FlatFileDelimiter.CrLf),
            HeaderRowsToSkip: (int)(_headerRowsToSkip.Value ?? 0),
            ColumnNamesInFirstRow: _columnNames.IsChecked == true,
            RowDelimiter: SelectedTag(_rowDelimiter, FlatFileDelimiter.CrLf),
            ColumnDelimiter: SelectedTag(_columnDelimiter, FlatFileDelimiter.Comma),
            DataRowsToSkip: (int)(_dataRowsToSkip.Value ?? 0),
            Columns: _columns.ToArray());

        public string Key
        {
            get
            {
                var options = Options;
                var cols = string.Join(';', options.ConfiguredColumns.Select(c => $"{c.Name}:{c.ResolvedSqlType}:{c.ColumnDelimiter}:{c.InputColumnWidth}:{c.TextQualified}"));
                return string.Join('\u001f', options.Path, options.Unicode, options.CodePage, options.Format,
                    options.TextQualifier, options.HeaderRowDelimiter, options.HeaderRowsToSkip,
                    options.ColumnNamesInFirstRow, options.RowDelimiter, options.ColumnDelimiter,
                    options.DataRowsToSkip, cols);
            }
        }

        private void WireEvents()
        {
            _path.PropertyChanged += (_, args) =>
            {
                if (args.Property != TextBox.TextProperty)
                    return;
                OnPathChanged();
            };
            _unicode.IsCheckedChanged += (_, _) =>
            {
                _codePage.IsEnabled = _unicode.IsChecked != true;
                OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            };
            _codePage.SelectionChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _locale.SelectionChanged += (_, _) => Changed?.Invoke();
            _format.SelectionChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _qualifier.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                    OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            };
            _headerRowDelimiter.SelectionChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _headerRowsToSkip.ValueChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _columnNames.IsCheckedChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _rowDelimiter.SelectionChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _columnDelimiter.SelectionChanged += (_, _) => OnParsingOptionChanged(redetectColumns: !_columnsCustomized);
            _dataRowsToSkip.ValueChanged += (_, _) =>
            {
                if (!_updating)
                {
                    RefreshPreviews();
                    Changed?.Invoke();
                }
            };

            _advancedList.SelectionChanged += (_, _) => LoadSelectedColumnProperties();
            _advName.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                    UpdateSelectedColumn(col => col with { Name = _advName.Text ?? string.Empty }, refreshList: true);
            };
            _advColumnDelimiter.SelectionChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { ColumnDelimiter = SelectedTag(_advColumnDelimiter, FlatFileDelimiter.Comma) });
            _advColumnType.SelectionChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { ColumnType = SelectedTag(_advColumnType, FlatFileColumnKind.Delimited) });
            _advInputWidth.ValueChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { InputColumnWidth = (int)(_advInputWidth.Value ?? 0) });
            _advDataPrecision.ValueChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { DataPrecision = (int)(_advDataPrecision.Value ?? 0) });
            _advDataScale.ValueChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { DataScale = (int)(_advDataScale.Value ?? 0) });
            _advDataType.SelectionChanged += (_, _) =>
            {
                if (_advDataType.SelectedItem is string type)
                    UpdateSelectedColumn(col => col with { DataType = type });
            };
            _advOutputWidth.ValueChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { OutputColumnWidth = (int)(_advOutputWidth.Value ?? 0) });
            _advTextQualified.IsCheckedChanged += (_, _) =>
                UpdateSelectedColumn(col => col with { TextQualified = _advTextQualified.IsChecked == true });
        }

        private void OnPathChanged()
        {
            var path = _path.Text;
            var valid = IsValid;
            Show(_status, !string.IsNullOrWhiteSpace(path) && !valid ? _language["ImportExportFileUnreadable"] : null);
            _advSuggestTypes.IsEnabled = valid;
            if (!valid)
            {
                _columns.Clear();
                _columnsCustomized = false;
                _lastDetectedPath = string.Empty;
                SyncAdvancedList(-1);
                ClearPreviews();
                Changed?.Invoke();
                return;
            }

            if (!string.Equals(_lastDetectedPath, path, StringComparison.Ordinal))
            {
                _lastDetectedPath = path!;
                _columnsCustomized = false;
                var detected = FlatFileSourceReader.DetectLineDelimiter(path!, _unicode.IsChecked == true,
                    SelectedTag(_codePage, FlatFileDestinationOptions.DefaultCodePage));
                _updating = true;
                try
                {
                    SelectTag(_headerRowDelimiter, detected);
                    SelectTag(_rowDelimiter, detected);
                }
                finally
                {
                    _updating = false;
                }
            }

            RedetectColumns();
            Changed?.Invoke();
        }

        private void OnParsingOptionChanged(bool redetectColumns)
        {
            if (_updating)
                return;
            if (IsValid)
            {
                if (redetectColumns)
                    RedetectColumns();
                else
                    RefreshPreviews();
            }
            Changed?.Invoke();
        }

        private void ResetColumns()
        {
            _columnsCustomized = false;
            RedetectColumns();
            Changed?.Invoke();
        }

        private void RedetectColumns()
        {
            if (!IsValid)
                return;
            try
            {
                var detected = FlatFileSourceReader.DetectColumns(Options with { Columns = null });
                _columns.Clear();
                _columns.AddRange(detected);
                SyncAdvancedList(_columns.Count > 0 ? 0 : -1);
                RefreshPreviews();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Show(_columnsPreviewStatus, _language.Format("ImportExportSourcePreviewError", error.Message));
                Show(_previewStatus, _language.Format("ImportExportSourcePreviewError", error.Message));
            }
        }

        private void RunSuggestTypes()
        {
            if (!IsValid)
                return;
            try
            {
                var selected = _advancedList.SelectedIndex;
                var suggested = FlatFileSourceReader.SuggestTypes(Options);
                _columns.Clear();
                _columns.AddRange(suggested);
                _columnsCustomized = true;
                SyncAdvancedList(selected >= 0 && selected < _columns.Count ? selected : (_columns.Count > 0 ? 0 : -1));
                RefreshPreviews();
                Changed?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Show(_columnsPreviewStatus, _language.Format("ImportExportSourcePreviewError", error.Message));
            }
        }

        private void InsertColumn(int index)
        {
            var used = new HashSet<string>(_columns.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
            var number = _columns.Count;
            string name;
            do
            {
                name = FormattableString.Invariant($"Column {number++}");
            } while (!used.Add(name));

            var format = SelectedTag(_format, FlatFileLayout.Delimited);
            var column = new FlatFileSourceColumn(
                Name: name,
                ColumnDelimiter: SelectedTag(_columnDelimiter, FlatFileDelimiter.Comma),
                ColumnType: format == FlatFileLayout.FixedWidth ? FlatFileColumnKind.FixedWidth : FlatFileColumnKind.Delimited,
                InputColumnWidth: format == FlatFileLayout.FixedWidth ? 10 : 0,
                DataType: ImportExportColumnMappings.FlatFileColumnType,
                OutputColumnWidth: 50,
                TextQualified: true);
            var target = Math.Clamp(index, 0, _columns.Count);
            _columns.Insert(target, column);
            _columnsCustomized = true;
            SyncAdvancedList(target);
            RefreshPreviews();
            Changed?.Invoke();
        }

        private void DeleteSelectedColumn()
        {
            var index = _advancedList.SelectedIndex;
            if (index < 0 || index >= _columns.Count)
                return;
            _columns.RemoveAt(index);
            _columnsCustomized = true;
            SyncAdvancedList(_columns.Count == 0 ? -1 : Math.Min(index, _columns.Count - 1));
            RefreshPreviews();
            Changed?.Invoke();
        }

        private void SyncAdvancedList(int selectedIndex)
        {
            _updating = true;
            try
            {
                _advancedList.ItemsSource = _columns.Select(column => column.Name).ToArray();
                _advancedList.SelectedIndex = selectedIndex;
            }
            finally
            {
                _updating = false;
            }
            LoadSelectedColumnProperties();
        }

        private void LoadSelectedColumnProperties()
        {
            var index = _advancedList.SelectedIndex;
            var hasSelection = index >= 0 && index < _columns.Count;
            _advDelete.IsEnabled = hasSelection;
            SetPropertiesEnabled(hasSelection);
            if (!hasSelection)
                return;

            var col = _columns[index];
            _updating = true;
            try
            {
                _advName.Text = col.Name;
                SelectTag(_advColumnDelimiter, col.ColumnDelimiter);
                SelectTag(_advColumnType, col.ColumnType);
                _advInputWidth.Value = col.InputColumnWidth;
                _advDataPrecision.Value = col.DataPrecision;
                _advDataScale.Value = col.DataScale;
                var baseType = ImportExportColumnMappings.TypeParts(col.DataType).BaseType;
                var types = FlatFileSourceReader.AdvancedDataTypes;
                var items = types.Contains(baseType, StringComparer.OrdinalIgnoreCase)
                    ? types.ToArray()
                    : [baseType, .. types];
                _advDataType.ItemsSource = items;
                _advDataType.SelectedItem = items.FirstOrDefault(t => string.Equals(t, baseType, StringComparison.OrdinalIgnoreCase));
                _advOutputWidth.Value = col.OutputColumnWidth;
                _advTextQualified.IsChecked = col.TextQualified;
            }
            finally
            {
                _updating = false;
            }
        }

        private void UpdateSelectedColumn(Func<FlatFileSourceColumn, FlatFileSourceColumn> mutate, bool refreshList = false)
        {
            if (_updating)
                return;
            var index = _advancedList.SelectedIndex;
            if (index < 0 || index >= _columns.Count)
                return;
            _columns[index] = mutate(_columns[index]);
            _columnsCustomized = true;
            if (refreshList)
            {
                _updating = true;
                try
                {
                    _advancedList.ItemsSource = _columns.Select(c => c.Name).ToArray();
                    _advancedList.SelectedIndex = index;
                }
                finally
                {
                    _updating = false;
                }
            }
            RefreshPreviews();
            Changed?.Invoke();
        }

        private void SetPropertiesEnabled(bool enabled)
        {
            foreach (var control in new Control[]
                     {
                         _advName, _advColumnDelimiter, _advColumnType, _advInputWidth, _advDataPrecision,
                         _advDataScale, _advDataType, _advOutputWidth, _advTextQualified
                     })
                control.IsEnabled = enabled;
        }

        private void RefreshPreviews()
        {
            if (!IsValid)
            {
                ClearPreviews();
                return;
            }

            try
            {
                var options = Options;
                var columnsPreview = FlatFileSourceReader.ReadPreview(options, applyDataRowsToSkip: false);
                var dataPreview = FlatFileSourceReader.ReadPreview(options, applyDataRowsToSkip: true);
                SetPreview(_columnsPreviewHost, ref _columnsPreviewGrid, columnsPreview,
                    "ImportExportSourceColumnsPreviewGrid", _language["ImportExportPreviewRows"]);
                SetPreview(_previewHost, ref _previewGrid, dataPreview,
                    "ImportExportSourcePreviewGrid", _language["ImportExportTabPreview"]);
                Show(_columnsPreviewStatus, null);
                Show(_previewStatus, null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                ClearPreviews();
                var message = _language.Format("ImportExportSourcePreviewError", error.Message);
                Show(_columnsPreviewStatus, message);
                Show(_previewStatus, message);
            }
        }

        private void SetPreview(Border host, ref ResultGrid? current, ImportExportPreview preview, string name,
            string accessibleName)
        {
            current?.Dispose();
            current = null;
            if (preview.Columns.Count == 0)
            {
                host.Child = null;
                return;
            }
            current = CreatePreviewGrid(_language, preview, name, accessibleName);
            host.Child = current;
        }

        private void ClearPreviews()
        {
            _columnsPreviewGrid?.Dispose();
            _columnsPreviewGrid = null;
            _columnsPreviewHost.Child = null;
            _previewGrid?.Dispose();
            _previewGrid = null;
            _previewHost.Child = null;
        }

        private async Task BrowseAsync(Button button)
        {
            button.IsEnabled = false;
            try
            {
                var files = await _pickers.Open(new FilePickerOpenOptions
                {
                    Title = _language["ImportExportPickSource"],
                    FileTypeFilter =
                    [
                        new(_language["FlatFilePickerFilter"]) { Patterns = ["*.csv", "*.txt"] },
                        FilePickerFileTypes.All
                    ]
                });
                if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
                    _path.Text = path;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Show(_status, _language["ImportExportFileUnreadable"]);
            }
            finally
            {
                button.IsEnabled = true;
            }
        }

        private static NumericUpDown CreateNonNegativeIntBox(string name, decimal maximum = 100_000) => new()
        {
            Name = name,
            Minimum = 0,
            Maximum = maximum,
            Increment = 1,
            FormatString = "0",
            Value = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        private static Border PreviewHost()
        {
            var host = new Border { BorderThickness = new Thickness(1), MinHeight = 160 };
            host.Bind(Border.BorderBrushProperty, host.GetResourceObservable("BorderBrush"));
            return host;
        }

        private static void AddPropertyRow(Grid grid, int row, string labelText, Control input)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = Label(labelText);
            label.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLabeledBy(input, label);
            SetRow(label, row);
            SetColumn(label, 0);
            SetRow(input, row);
            SetColumn(input, 1);
            grid.Children.Add(label);
            grid.Children.Add(input);
        }

        public void Dispose() => ClearPreviews();
    }

    /// <summary>What Configure Flat File Destination needs from the earlier pages.</summary>
    private sealed record FlatFileDestRequest(ImportExportTransfer Transfer, string Query, string DestinationFilePath,
        IImportExportCatalog SourceCatalog, string SourceKey)
    {
        public bool IsQuery => Transfer == ImportExportTransfer.Query;
        public string Key => string.Join('\u001f', SourceKey, IsQuery ? "query:" + Query : "tables", DestinationFilePath);
    }

    /// <summary>Configure Flat File Destination (P2-010 §4, §10): Source table or view (or [Query]), fixed
    /// Row delimiter and Column delimiter drop-downs with no custom value, Edit Mappings... and Preview....</summary>
    private sealed class ConfigureFlatFileDestinationPage : StackPanel, IDisposable
    {
        private readonly Localizer _language;
        private readonly Func<FlatFileDestRequest> _request;
        private readonly ComboBox _sourceTable;
        private readonly ComboBox _rowDelimiter;
        private readonly ComboBox _columnDelimiter;
        private readonly Button _editMappings;
        private readonly Button _preview;
        private readonly TextBlock _status = Status("ImportExportDestConfigStatus");
        private readonly CancellationTokenSource _lifetime = new();
        private readonly Dictionary<string, ImportExportColumnMappings> _mappingsBySource = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _load;
        private string? _loadedKey;
        private FlatFileDestRequest? _loadedRequest;
        private bool _busy;

        public ConfigureFlatFileDestinationPage(Localizer language, Func<FlatFileDestRequest> request)
        {
            _language = language;
            _request = request;
            Name = "ImportExportConfigureFlatFileDestPage";
            Margin = new Thickness(0, 12, 0, 0);
            Spacing = 8;

            _sourceTable = new ComboBox
            {
                Name = "ImportExportDestSourceTable",
                IsEditable = false,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _sourceTable.SelectionChanged += (_, _) =>
            {
                UpdateButtons();
                Changed?.Invoke();
            };

            _rowDelimiter = DelimiterCombo(language, "ImportExportDestRowDelimiter",
                FlatFileDelimiters.DefaultDestinationRow);
            _columnDelimiter = DelimiterCombo(language, "ImportExportDestColumnDelimiter",
                FlatFileDelimiters.DefaultDestinationColumn);

            _editMappings = new Button
            {
                Name = "ImportExportDestEditMappings",
                Content = language["ImportExportEditMappings"],
                IsEnabled = false
            };
            _editMappings.Click += async (_, _) => await EditMappingsAsync();

            _preview = new Button
            {
                Name = "ImportExportDestPreview",
                Content = language["ImportExportPreview"],
                IsEnabled = false
            };
            _preview.Click += async (_, _) => await PreviewAsync();

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0),
                Children = { _editMappings, _preview }
            };

            AddField(this, language, "ImportExportSourceTableOrView", _sourceTable);
            AddField(this, language, "ImportExportRowDelimiter", _rowDelimiter);
            AddField(this, language, "ImportExportColumnDelimiter", _columnDelimiter);
            Children.Add(buttons);
            Children.Add(_status);
            AttachedToVisualTree += (_, _) => _ = LoadAsync();
        }

        public event Action? Changed;

        public bool IsValid => _load is null && !_busy && _loadedKey is not null && SelectedSource is not null;

        public FlatFileDestinationSettings? Settings => SelectedSource is { } source
            ? new(source,
                SelectedTag(_rowDelimiter, FlatFileDelimiters.DefaultDestinationRow),
                SelectedTag(_columnDelimiter, FlatFileDelimiters.DefaultDestinationColumn),
                _mappingsBySource.GetValueOrDefault(source.DisplayName))
            : null;

        /// <summary>Ensures column mappings are resolved for the selected source before advancing.</summary>
        public async Task<(ImportExportSource Source, ImportExportColumnMappings Mappings, FlatFileDestinationSettings Settings)?>
            ResolveSettingsAsync()
        {
            if (SelectedSource is not { } source || _loadedRequest is not { } request)
                return null;
            _busy = true;
            UpdateButtons();
            try
            {
                if (!_mappingsBySource.TryGetValue(source.DisplayName, out var mappings))
                {
                    Show(_status, _language["ImportExportReadingColumns"]);
                    var columns = await request.SourceCatalog.DescribeAsync(source, _lifetime.Token);
                    if (_lifetime.IsCancellationRequested)
                        return null;
                    mappings = ImportExportColumnMappings.CreateForFlatFile(source.DisplayName, columns,
                        request.DestinationFilePath);
                    _mappingsBySource[source.DisplayName] = mappings;
                }

                Show(_status, null);
                var settings = new FlatFileDestinationSettings(
                    source,
                    SelectedTag(_rowDelimiter, FlatFileDelimiters.DefaultDestinationRow),
                    SelectedTag(_columnDelimiter, FlatFileDelimiters.DefaultDestinationColumn),
                    mappings);
                return (source, mappings, settings);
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
                    _busy = false;
                    UpdateButtons();
                    Changed?.Invoke();
                }
            }
        }

        private ImportExportSource? SelectedSource =>
            (_sourceTable.SelectedItem as ComboBoxItem)?.Tag as ImportExportSource;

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
            _mappingsBySource.Clear();
            _sourceTable.ItemsSource = null;
            Show(_status, _language["ImportExportLoadingTables"]);
            UpdateButtons();
            Changed?.Invoke();
            try
            {
                IReadOnlyList<ImportExportSource> sources = request.IsQuery
                    ? [ImportExportSource.FromQuery(request.Query)]
                    : (await request.SourceCatalog.ListTablesAndViewsAsync(token))
                        .Select(ImportExportSource.FromTable).ToArray();
                if (token.IsCancellationRequested)
                    return;

                _sourceTable.ItemsSource = sources.Select(source => Choice(source.DisplayName, source)).ToArray();
                _sourceTable.SelectedIndex = sources.Count > 0 ? 0 : -1;
                _sourceTable.IsEnabled = !request.IsQuery;
                _loadedKey = request.Key;
                _loadedRequest = request;
                Show(_status, sources.Count == 0 ? _language["ImportExportNoTables"] : null);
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
                    UpdateButtons();
                    Changed?.Invoke();
                }
            }
        }

        private async Task EditMappingsAsync()
        {
            if (SelectedSource is not { } source || _loadedRequest is not { } request ||
                TopLevel.GetTopLevel(this) is not Window owner)
                return;

            _busy = true;
            UpdateButtons();
            try
            {
                if (!_mappingsBySource.TryGetValue(source.DisplayName, out var mappings))
                {
                    Show(_status, _language["ImportExportReadingColumns"]);
                    var columns = await request.SourceCatalog.DescribeAsync(source, _lifetime.Token);
                    if (_lifetime.IsCancellationRequested)
                        return;
                    mappings = ImportExportColumnMappings.CreateForFlatFile(source.DisplayName, columns,
                        request.DestinationFilePath);
                }

                Show(_status, null);
                var result = await new ImportExportColumnMappingsDialog(_language, mappings)
                {
                    RequestedThemeVariant = owner.RequestedThemeVariant
                }.ShowDialog<ImportExportColumnMappings?>(owner);
                if (result is not null)
                    _mappingsBySource[source.DisplayName] = result;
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
                    _busy = false;
                    UpdateButtons();
                    Changed?.Invoke();
                }
            }
        }

        private async Task PreviewAsync()
        {
            if (SelectedSource is not { } source || _loadedRequest is not { } request ||
                TopLevel.GetTopLevel(this) is not Window owner)
                return;

            _busy = true;
            UpdateButtons();
            IReadOnlyList<ImportExportColumn> columns = [];
            var rows = new List<IReadOnlyList<string?>>();
            try
            {
                await request.SourceCatalog.ReadAsync(source, ImportExportSource.PreviewRowLimit,
                    read => columns = read,
                    values => rows.Add(values.Select(ImportExportSourceSelection.FormatPreviewValue).ToArray()),
                    _lifetime.Token);
                if (_lifetime.IsCancellationRequested)
                    return;
                Show(_status, null);
                await ShowPreviewAsync(owner, _language, new ImportExportPreview(columns, rows));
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
                {
                    _busy = false;
                    UpdateButtons();
                    Changed?.Invoke();
                }
            }
        }

        private void UpdateButtons()
        {
            var ready = _load is null && !_busy && SelectedSource is not null;
            _editMappings.IsEnabled = ready;
            _preview.IsEnabled = ready;
        }

        public void Dispose()
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
