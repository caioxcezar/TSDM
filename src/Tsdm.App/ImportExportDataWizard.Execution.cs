using System.Globalization;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;

namespace Tsdm.App;

internal static partial class ImportExportDataWizard
{
    private static readonly Uri ReviewMappingHelp =
        new(LearnRoot + "review-data-type-mapping-sql-server-import-and-export-wizard");
    private static readonly Uri SaveAndRunHelp =
        new(LearnRoot + "save-and-run-package-sql-server-import-and-export-wizard");
    private static readonly Uri CompleteHelp =
        new(LearnRoot + "complete-the-wizard-sql-server-import-and-export-wizard");
    private static readonly Uri PerformingOperationHelp =
        new(LearnRoot + "performing-operation-sql-server-import-and-export-wizard");

    /// <summary>Review Data Type Mapping page (P2-010 §4): upper Table list, middle Data type mapping list with
    /// Convert / On Error / On Truncation and double-click Column Conversion Details, bottom global On Error and
    /// On Truncation drop-downs.</summary>
    private sealed class ReviewDataTypeMappingPage : Grid
    {
        private readonly Localizer _language;
        private readonly ListBox _tablesList;
        private readonly Grid _columnsGrid;
        private readonly ComboBox _globalOnError;
        private readonly ComboBox _globalOnTruncation;
        private ImportExportTypeMappingReview _review = new([]);
        private bool _updating;

        public ReviewDataTypeMappingPage(Localizer language)
        {
            _language = language;
            Name = "ImportExportReviewPage";
            Margin = new Thickness(0, 12, 0, 0);
            RowSpacing = 8;
            RowDefinitions = new RowDefinitions("Auto,120,Auto,*,Auto");

            var tablesLabel = Label(language["ImportExportReviewTableLabel"]);
            _tablesList = new ListBox { Name = "ImportExportReviewTables" };
            AutomationProperties.SetLabeledBy(_tablesList, tablesLabel);
            _tablesList.SelectionChanged += (_, _) => RenderColumns();
            var tablesBorder = new Border { BorderThickness = new Thickness(1), Child = _tablesList };
            tablesBorder.Bind(Border.BorderBrushProperty, tablesBorder.GetResourceObservable("BorderBrush"));

            var columnsLabel = Label(language["ImportExportReviewColumnsLabel"]);
            _columnsGrid = new Grid
            {
                Name = "ImportExportReviewColumns",
                ColumnDefinitions = new ColumnDefinitions("24,*,*,*,*,Auto,110,110"),
                ColumnSpacing = 6,
                RowSpacing = 4
            };
            var columnsScroll = new ScrollViewer
            {
                Content = _columnsGrid,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
            };
            AutomationProperties.SetLabeledBy(columnsScroll, columnsLabel);
            var columnsBorder = new Border
            {
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                Child = columnsScroll
            };
            columnsBorder.Bind(Border.BorderBrushProperty, columnsBorder.GetResourceObservable("BorderBrush"));

            _globalOnError = GlobalActionCombo(language, "ImportExportGlobalOnError");
            _globalOnTruncation = GlobalActionCombo(language, "ImportExportGlobalOnTruncation");
            _globalOnError.SelectionChanged += (_, _) =>
            {
                if (!_updating)
                    _review = _review with { GlobalOnError = SelectedTag(_globalOnError, ImportExportErrorAction.Fail) };
            };
            _globalOnTruncation.SelectionChanged += (_, _) =>
            {
                if (!_updating)
                    _review = _review with { GlobalOnTruncation = SelectedTag(_globalOnTruncation, ImportExportErrorAction.Fail) };
            };

            var globals = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
            var errStack = new StackPanel { Spacing = 4 };
            AddField(errStack, language, "ImportExportGlobalOnError", _globalOnError);
            var truncStack = new StackPanel { Spacing = 4 };
            AddField(truncStack, language, "ImportExportGlobalOnTruncation", _globalOnTruncation);
            globals.Children.Add(errStack);
            globals.Children.Add(truncStack);
            SetColumn(truncStack, 1);

            Children.Add(tablesLabel);
            Children.Add(tablesBorder);
            Children.Add(columnsLabel);
            Children.Add(columnsBorder);
            Children.Add(globals);
            SetRow(tablesBorder, 1);
            SetRow(columnsLabel, 2);
            SetRow(columnsBorder, 3);
            SetRow(globals, 4);
        }

        public ImportExportTypeMappingReview Review => _review;

        public void Load(ImportExportTypeMappingReview review)
        {
            _review = review;
            _updating = true;
            try
            {
                SelectTag(_globalOnError, review.GlobalOnError);
                SelectTag(_globalOnTruncation, review.GlobalOnTruncation);
                _tablesList.ItemsSource = review.Tables.Select(BuildTableItem).ToArray();
                _tablesList.SelectedIndex = review.Tables.Count > 0 ? 0 : -1;
            }
            finally
            {
                _updating = false;
            }
            RenderColumns();
        }

        private ListBoxItem BuildTableItem(ImportExportTableConversion table)
        {
            var icon = SeverityBadge(table.Severity);
            var destGlyph = new TextBlock
            {
                Text = table.IsFlatFileDestination ? "📄" : "▦",
                VerticalAlignment = VerticalAlignment.Center
            };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("24,*,24,*"), ColumnSpacing = 6 };
            var sourceText = new TextBlock { Text = table.Source, VerticalAlignment = VerticalAlignment.Center };
            var destText = new TextBlock { Text = table.Destination, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            row.Children.Add(sourceText);
            row.Children.Add(destGlyph);
            row.Children.Add(destText);
            SetColumn(sourceText, 1);
            SetColumn(destGlyph, 2);
            SetColumn(destText, 3);
            var item = new ListBoxItem { Content = row };
            AutomationProperties.SetName(item, $"{SeverityText(table.Severity)}: {table.Source} -> {table.Destination}");
            return item;
        }

        private void RenderColumns()
        {
            _columnsGrid.Children.Clear();
            _columnsGrid.RowDefinitions.Clear();
            _columnsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            AddColumnHeader(1, "ImportExportReviewSourceColumn");
            AddColumnHeader(2, "ImportExportReviewSourceType");
            AddColumnHeader(3, "ImportExportReviewDestinationColumn");
            AddColumnHeader(4, "ImportExportReviewDestinationType");
            AddColumnHeader(5, "ImportExportReviewConvert");
            AddColumnHeader(6, "ImportExportReviewOnError");
            AddColumnHeader(7, "ImportExportReviewOnTruncation");

            var tableIndex = _tablesList.SelectedIndex;
            if (tableIndex < 0 || tableIndex >= _review.Tables.Count)
                return;

            var table = _review.Tables[tableIndex];
            for (var c = 0; c < table.Columns.Count; c++)
            {
                var colIndex = c;
                var col = table.Columns[c];
                var rowIndex = c + 1;
                _columnsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var icon = SeverityBadge(col.Severity);
                icon.Name = "ImportExportReviewColumnSeverity";
                var srcCol = CellText(col.SourceColumn);
                var srcType = CellText(col.SourceType);
                var dstCol = CellText(col.DestinationColumn);
                var dstType = CellText(col.DestinationType);

                var convert = new CheckBox
                {
                    Name = "ImportExportReviewConvert",
                    IsChecked = col.Convert,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(convert, $"{_language["ImportExportReviewConvert"]}: {col.SourceColumn}");
                convert.IsCheckedChanged += (_, _) =>
                    _review = _review.WithColumn(tableIndex, colIndex, x => x with { Convert = convert.IsChecked == true });

                var onError = ColumnActionCombo(_language, "ImportExportReviewRowOnError", col.OnError);
                AutomationProperties.SetName(onError, $"{_language["ImportExportReviewOnError"]}: {col.SourceColumn}");
                onError.SelectionChanged += (_, _) =>
                    _review = _review.WithColumn(tableIndex, colIndex,
                        x => x with { OnError = SelectedTag(onError, ImportExportColumnErrorAction.UseGlobal) });

                var onTruncation = ColumnActionCombo(_language, "ImportExportReviewRowOnTruncation", col.OnTruncation);
                AutomationProperties.SetName(onTruncation, $"{_language["ImportExportReviewOnTruncation"]}: {col.SourceColumn}");
                onTruncation.SelectionChanged += (_, _) =>
                    _review = _review.WithColumn(tableIndex, colIndex,
                        x => x with { OnTruncation = SelectedTag(onTruncation, ImportExportColumnErrorAction.UseGlobal) });

                foreach (var textControl in new Control[] { icon, srcCol, srcType, dstCol, dstType })
                    textControl.DoubleTapped += async (_, _) => await OpenColumnDetailsAsync(tableIndex, colIndex);

                AddGridCell(icon, rowIndex, 0);
                AddGridCell(srcCol, rowIndex, 1);
                AddGridCell(srcType, rowIndex, 2);
                AddGridCell(dstCol, rowIndex, 3);
                AddGridCell(dstType, rowIndex, 4);
                AddGridCell(convert, rowIndex, 5);
                AddGridCell(onError, rowIndex, 6);
                AddGridCell(onTruncation, rowIndex, 7);
            }
        }

        private async Task OpenColumnDetailsAsync(int tableIndex, int columnIndex)
        {
            if (TopLevel.GetTopLevel(this) is not Window owner ||
                tableIndex < 0 || tableIndex >= _review.Tables.Count ||
                columnIndex < 0 || columnIndex >= _review.Tables[tableIndex].Columns.Count)
                return;

            var current = _review.Tables[tableIndex].Columns[columnIndex];
            var convertCheck = new CheckBox
            {
                Name = "ImportExportDetailsConvert",
                Content = _language["ImportExportReviewConvert"],
                IsChecked = current.Convert
            };
            var onErrorBox = ColumnActionCombo(_language, "ImportExportDetailsOnError", current.OnError);
            var onTruncBox = ColumnActionCombo(_language, "ImportExportDetailsOnTruncation", current.OnTruncation);
            var ok = new Button { Name = "ImportExportDetailsOk", Content = _language["DialogOk"], IsDefault = true, MinWidth = 80 };
            var cancel = new Button { Name = "ImportExportDetailsCancel", Content = _language["DialogCancel"], IsCancel = true, MinWidth = 80 };

            var content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 8,
                Children =
                {
                    Label($"{_language["ImportExportReviewSourceColumn"]}: {current.SourceColumn} ({current.SourceType})"),
                    Label($"{_language["ImportExportReviewDestinationColumn"]}: {current.DestinationColumn} ({current.DestinationType})"),
                    Label($"{_language["ImportExportColumnStatus"]}: {SeverityText(current.Severity)}"),
                    Label(ReasonText(current.Reason)),
                    convertCheck
                }
            };
            AddField(content, _language, "ImportExportReviewOnError", onErrorBox);
            AddField(content, _language, "ImportExportReviewOnTruncation", onTruncBox);
            content.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0),
                Children = { ok, cancel }
            });

            var dialog = new Window
            {
                Name = "ImportExportColumnDetailsDialog",
                Title = _language["ImportExportColumnDetailsTitle"],
                Width = 460,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                RequestedThemeVariant = owner.RequestedThemeVariant,
                Content = content
            };
            ok.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close(false);

            if (await dialog.ShowDialog<bool>(owner))
            {
                _review = _review.WithColumn(tableIndex, columnIndex, x => x with
                {
                    Convert = convertCheck.IsChecked == true,
                    OnError = SelectedTag(onErrorBox, ImportExportColumnErrorAction.UseGlobal),
                    OnTruncation = SelectedTag(onTruncBox, ImportExportColumnErrorAction.UseGlobal)
                });
                RenderColumns();
            }
        }

        private void AddColumnHeader(int column, string key)
        {
            var header = new TextBlock { Text = _language[key], FontWeight = FontWeight.SemiBold };
            AddGridCell(header, 0, column);
        }

        private void AddGridCell(Control control, int row, int column)
        {
            SetRow(control, row);
            SetColumn(control, column);
            _columnsGrid.Children.Add(control);
        }

        private static TextBlock CellText(string text) => new()
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        private TextBlock SeverityBadge(ImportExportConversionSeverity severity)
        {
            var (glyph, brushKey) = severity switch
            {
                ImportExportConversionSeverity.Success => ("✓", "WizardSuccessBrush"),
                ImportExportConversionSeverity.Warning => ("⚠", "WarningBannerIconBrush"),
                _ => ("×", "ErrorIconBrush")
            };
            var text = new TextBlock
            {
                Text = glyph,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            text.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension(brushKey));
            ToolTip.SetTip(text, SeverityText(severity));
            AutomationProperties.SetName(text, SeverityText(severity));
            return text;
        }

        private string SeverityText(ImportExportConversionSeverity severity) => severity switch
        {
            ImportExportConversionSeverity.Success => _language["ImportExportSeveritySuccess"],
            ImportExportConversionSeverity.Warning => _language["ImportExportSeverityWarning"],
            _ => _language["ImportExportSeverityError"]
        };

        private string ReasonText(ImportExportConversionReason reason) => reason switch
        {
            ImportExportConversionReason.None => _language["ImportExportReasonNone"],
            ImportExportConversionReason.StringToTyped => _language["ImportExportReasonStringToTyped"],
            ImportExportConversionReason.NarrowingNumeric => _language["ImportExportReasonNarrowingNumeric"],
            ImportExportConversionReason.PossibleTruncation => _language["ImportExportReasonPossibleTruncation"],
            ImportExportConversionReason.PrecisionOrScaleLoss => _language["ImportExportReasonPrecisionOrScaleLoss"],
            ImportExportConversionReason.UnicodeToNonUnicode => _language["ImportExportReasonUnicodeToNonUnicode"],
            ImportExportConversionReason.NullableToNonNullable => _language["ImportExportReasonNullableToNonNullable"],
            ImportExportConversionReason.DateTimeNarrowing => _language["ImportExportReasonDateTimeNarrowing"],
            _ => _language["ImportExportReasonIncompatibleTypes"]
        };

        private static ComboBox GlobalActionCombo(Localizer language, string name) => new()
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                Choice(language["ImportExportActionFail"], ImportExportErrorAction.Fail),
                Choice(language["ImportExportActionIgnore"], ImportExportErrorAction.Ignore)
            },
            SelectedIndex = 0
        };

        private static ComboBox ColumnActionCombo(Localizer language, string name, ImportExportColumnErrorAction selected)
        {
            var box = new ComboBox
            {
                Name = name,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = new[]
                {
                    Choice(language["ImportExportActionUseGlobal"], ImportExportColumnErrorAction.UseGlobal),
                    Choice(language["ImportExportActionFail"], ImportExportColumnErrorAction.Fail),
                    Choice(language["ImportExportActionIgnore"], ImportExportColumnErrorAction.Ignore)
                }
            };
            SelectTag(box, selected);
            return box;
        }
    }

    /// <summary>Save and Run Package page (P2-010 §4, §7 rule 5, §11 #9): shows Run immediately only.</summary>
    private sealed class SaveAndRunPackagePage : StackPanel
    {
        public SaveAndRunPackagePage(Localizer language)
        {
            Name = "ImportExportSaveAndRunPage";
            Margin = new Thickness(0, 12, 0, 0);
            Spacing = 12;

            var runImmediately = new CheckBox
            {
                Name = "ImportExportRunImmediately",
                Content = language["ImportExportRunImmediately"],
                IsChecked = true,
                IsEnabled = false
            };
            var note = Label(language["ImportExportSavePackageNote"]);
            note.Name = "ImportExportSavePackageNote";
            Children.Add(runImmediately);
            Children.Add(note);
        }
    }

    /// <summary>Complete the Wizard page (P2-010 §4): summary of source, destination, data and run immediately.</summary>
    private sealed class CompleteWizardPage : Grid
    {
        private readonly TextBox _summary;
        private readonly Func<string> _buildSummary;

        public CompleteWizardPage(Localizer language, Func<string> buildSummary)
        {
            _buildSummary = buildSummary;
            Name = "ImportExportCompletePage";
            Margin = new Thickness(0, 12, 0, 0);
            RowDefinitions = new RowDefinitions("*");

            _summary = new TextBox
            {
                Name = "ImportExportSummaryText",
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            AutomationProperties.SetName(_summary, language["ImportExportCompleteWizard"]);
            ScrollViewer.SetVerticalScrollBarVisibility(_summary, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            Children.Add(_summary);
            AttachedToVisualTree += (_, _) => _summary.Text = _buildSummary();
        }
    }

    /// <summary>Performing Operation page (P2-010 §4, §7 rules 6–8, §11 #8): progress grid with
    /// Action | Status | Message, Stop button, and Report ▾ (View, Save, Copy).</summary>
    private sealed class PerformingOperationView : Grid
    {
        private readonly Localizer _language;
        private readonly FilePickers _pickers;
        private readonly Action _requestStop;
        private readonly TextBlock _summary;
        private readonly ProgressBar _progress;
        private readonly Grid _grid;
        private readonly Button _stop;
        private readonly Button _report;
        private readonly Dictionary<string, (int RowIndex, Control Action, Control Status, Control Message, ImportExportStepProgress Value)> _rows = [];
        private readonly List<string> _order = [];
        private bool _hasErrors;

        public PerformingOperationView(Localizer language, FilePickers pickers, Action requestStop)
        {
            _language = language;
            _pickers = pickers;
            _requestStop = requestStop;
            Name = "ImportExportPerformingOperationView";
            Margin = new Thickness(0, 12, 0, 0);
            RowSpacing = 8;
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");

            _summary = Label(language["ImportExportExecutionRunning"]);
            _summary.Name = "ImportExportOperationSummary";
            AutomationProperties.SetLiveSetting(_summary, AutomationLiveSetting.Polite);

            _progress = new ProgressBar
            {
                Name = "ImportExportOperationProgress",
                Maximum = 100,
                Value = 0
            };
            AutomationProperties.SetName(_progress, language["WizardProgress"]);

            _grid = new Grid
            {
                Name = "ImportExportOperationGrid",
                ColumnDefinitions = new ColumnDefinitions("*,Auto,*"),
                ColumnSpacing = 12,
                RowSpacing = 4
            };
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            AddHeader(0, "ImportExportColumnAction");
            AddHeader(1, "ImportExportColumnStatus");
            AddHeader(2, "ImportExportColumnMessage");

            var gridBorder = new Border
            {
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6),
                Child = new ScrollViewer { Content = _grid }
            };
            gridBorder.Bind(Border.BorderBrushProperty, gridBorder.GetResourceObservable("BorderBrush"));

            _stop = new Button
            {
                Name = "ImportExportStop",
                Content = language["ImportExportStop"],
                MinWidth = 90,
                IsEnabled = false
            };
            _stop.Click += (_, _) =>
            {
                _stop.IsEnabled = false;
                _requestStop();
            };

            var reportMenu = new MenuFlyout();
            var viewItem = new MenuItem { Name = "ImportExportViewReport", Header = language["ImportExportViewReport"] };
            viewItem.Click += async (_, _) => await ViewReportAsync();
            var saveItem = new MenuItem { Name = "ImportExportSaveReport", Header = language["ImportExportSaveReport"] };
            saveItem.Click += async (_, _) => await SaveReportAsync();
            var copyItem = new MenuItem { Name = "ImportExportCopyReport", Header = language["ImportExportCopyReport"] };
            copyItem.Click += async (_, _) => await CopyReportAsync();
            reportMenu.Items.Add(viewItem);
            reportMenu.Items.Add(saveItem);
            reportMenu.Items.Add(copyItem);

            _report = new Button
            {
                Name = "ImportExportReport",
                Content = language["ImportExportReportMenu"],
                MinWidth = 100,
                IsEnabled = false,
                Flyout = reportMenu
            };

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Children = { _stop, _report }
            };

            Children.Add(_summary);
            Children.Add(_progress);
            Children.Add(gridBorder);
            Children.Add(actions);
            SetRow(_progress, 1);
            SetRow(gridBorder, 2);
            SetRow(actions, 3);
        }

        public bool HasErrors => _hasErrors;

        public void BeginRun()
        {
            _hasErrors = false;
            _stop.IsEnabled = true;
            _report.IsEnabled = false;
            _progress.Value = 0;
            _summary.Text = _language["ImportExportExecutionRunning"];
        }

        public void Update(ImportExportStepProgress update)
        {
            _progress.Value = Math.Clamp(update.Percent, 0, 100);
            if (update.Status == ImportExportStepStatus.Error)
                _hasErrors = true;

            int rowIndex;
            if (_rows.TryGetValue(update.ActionId, out var existing))
            {
                rowIndex = existing.RowIndex;
                _grid.Children.Remove(existing.Action);
                _grid.Children.Remove(existing.Status);
                _grid.Children.Remove(existing.Message);
            }
            else
            {
                rowIndex = _grid.RowDefinitions.Count;
                _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                _order.Add(update.ActionId);
            }

            var actionText = new TextBlock
            {
                Name = "ImportExportStepAction",
                Text = update.Action,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };

            var statusLabel = StatusIcon(update.Status) + " " + _language[StatusKey(update.Status)];
            Control statusControl;
            if (update.Status == ImportExportStepStatus.Error && update.Errors is { Count: > 0 } errors)
            {
                var link = new HyperlinkButton
                {
                    Name = "ImportExportStepStatus",
                    Content = statusLabel,
                    Padding = new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(link, _language[StatusKey(update.Status)]);
                link.Click += async (_, _) =>
                {
                    if (TopLevel.GetTopLevel(this) is Window owner)
                        await new ErrorDialog(owner.Title, update.Action, errors).ShowDialog(owner);
                };
                statusControl = link;
            }
            else
            {
                var statusText = new TextBlock
                {
                    Name = "ImportExportStepStatus",
                    Text = statusLabel,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (update.Status == ImportExportStepStatus.Success)
                    statusText.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("WizardSuccessBrush"));
                statusControl = statusText;
            }

            var messageText = new TextBlock
            {
                Name = "ImportExportStepMessage",
                Text = update.Message,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };

            AddCell(actionText, rowIndex, 0);
            AddCell(statusControl, rowIndex, 1);
            AddCell(messageText, rowIndex, 2);
            _rows[update.ActionId] = (rowIndex, actionText, statusControl, messageText, update);
        }

        public void ShowFailure(Exception exception) =>
            Update(new ImportExportStepProgress(100, Guid.NewGuid().ToString(),
                _language["WizardExecution"], ImportExportStepStatus.Error,
                exception.Message, [new(exception.Message)]));

        public void Complete(ImportExportRunResult? result, bool cancelled)
        {
            _stop.IsEnabled = false;
            if (result is { Cancelled: true } || cancelled)
            {
                if (!_rows.Values.Any(row => row.Value.Status == ImportExportStepStatus.Stopped))
                    Update(new ImportExportStepProgress(100, Guid.NewGuid().ToString(),
                        _language["WizardExecution"], ImportExportStepStatus.Stopped,
                        _language["ImportExportExecutionStopped"]));
                _summary.Text = _language["ImportExportExecutionStopped"];
            }
            else if (result is { Succeeded: true })
            {
                _progress.Value = 100;
                _summary.Text = _language.Format("ImportExportExecutionSucceeded",
                    result.TotalRowsTransferred.ToString(CultureInfo.CurrentCulture));
            }
            else
            {
                _hasErrors = true;
                _summary.Text = _language["ImportExportExecutionFailed"];
            }
            _report.IsEnabled = _order.Count > 0;
        }

        public string BuildPlainTextReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine(_summary.Text);
            sb.AppendLine();
            sb.Append(_language["ImportExportColumnAction"]).Append('\t')
                .Append(_language["ImportExportColumnStatus"]).Append('\t')
                .AppendLine(_language["ImportExportColumnMessage"]);
            foreach (var id in _order)
            {
                var step = _rows[id].Value;
                sb.Append(step.Action).Append('\t')
                    .Append(_language[StatusKey(step.Status)]).Append('\t')
                    .AppendLine(step.Message);
            }
            return sb.ToString();
        }

        private async Task ViewReportAsync()
        {
            if (TopLevel.GetTopLevel(this) is not Window owner)
                return;
            var box = new TextBox
            {
                Name = "ImportExportReportText",
                Text = BuildPlainTextReport(),
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap
            };
            var close = new Button
            {
                Name = "ImportExportReportClose",
                Content = _language["Close"],
                IsDefault = true,
                IsCancel = true,
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 90
            };
            var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(12), RowSpacing = 12 };
            layout.Children.Add(box);
            layout.Children.Add(close);
            SetRow(close, 1);
            var dialog = new Window
            {
                Name = "ImportExportReportDialog",
                Title = _language["ImportExportReportTitle"],
                Width = 640,
                Height = 420,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                RequestedThemeVariant = owner.RequestedThemeVariant,
                Content = layout
            };
            close.Click += (_, _) => dialog.Close();
            await dialog.ShowDialog(owner);
        }

        private async Task SaveReportAsync()
        {
            if (TopLevel.GetTopLevel(this) is not Window owner)
                return;
            try
            {
                var file = await _pickers.Save(new FilePickerSaveOptions
                {
                    Title = _language["ImportExportSaveReport"],
                    DefaultExtension = "txt",
                    FileTypeChoices =
                    [
                        FilePickerFileTypes.TextPlain,
                        new FilePickerFileType(_language["WizardHtml"]) { Patterns = ["*.html"] }
                    ]
                });
                if (file is null)
                    return;

                var html = file.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
                await using var stream = await file.OpenWriteAsync();
                if (stream.CanSeek)
                    stream.SetLength(0);
                await using var writer = new StreamWriter(stream);
                if (html)
                {
                    await writer.WriteLineAsync("<!doctype html><meta charset=\"utf-8\"><table>");
                    await writer.WriteLineAsync(
                        $"<tr><th>{WebUtility.HtmlEncode(_language["ImportExportColumnAction"])}</th>" +
                        $"<th>{WebUtility.HtmlEncode(_language["ImportExportColumnStatus"])}</th>" +
                        $"<th>{WebUtility.HtmlEncode(_language["ImportExportColumnMessage"])}</th></tr>");
                    foreach (var id in _order)
                    {
                        var step = _rows[id].Value;
                        await writer.WriteLineAsync(
                            $"<tr><td>{WebUtility.HtmlEncode(step.Action)}</td>" +
                            $"<td>{WebUtility.HtmlEncode(_language[StatusKey(step.Status)])}</td>" +
                            $"<td>{WebUtility.HtmlEncode(step.Message)}</td></tr>");
                    }
                    await writer.WriteLineAsync("</table>");
                }
                else
                {
                    await writer.WriteAsync(BuildPlainTextReport());
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await new ErrorDialog(owner.Title, _language["ImportExportSaveReport"], [new(error.Message)]).ShowDialog(owner);
            }
        }

        private async Task CopyReportAsync()
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(BuildPlainTextReport());
        }

        private void AddHeader(int column, string key)
        {
            var header = new TextBlock { Text = _language[key], FontWeight = FontWeight.SemiBold };
            AddCell(header, 0, column);
        }

        private void AddCell(Control control, int row, int column)
        {
            control.Margin = new Thickness(0, 3);
            SetRow(control, row);
            SetColumn(control, column);
            _grid.Children.Add(control);
        }

        private static string StatusKey(ImportExportStepStatus status) => status switch
        {
            ImportExportStepStatus.InProgress => "ImportExportStatusInProgress",
            ImportExportStepStatus.Success => "ImportExportStatusSuccess",
            ImportExportStepStatus.Warning => "ImportExportStatusWarning",
            ImportExportStepStatus.Error => "ImportExportStatusError",
            _ => "ImportExportStatusStopped"
        };

        private static string StatusIcon(ImportExportStepStatus status) => status switch
        {
            ImportExportStepStatus.InProgress => "…",
            ImportExportStepStatus.Success => "✓",
            ImportExportStepStatus.Warning => "⚠",
            ImportExportStepStatus.Error => "×",
            _ => "■"
        };
    }
}
