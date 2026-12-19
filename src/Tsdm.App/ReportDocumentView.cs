using System.ComponentModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Built-in standard report viewer: toolbar, then a scrolling read-only page of headings,
/// key/value blocks, sortable tables and pie charts rendered from a declarative definition
/// (P2-016 §4, §5, §7, §10).</summary>
internal sealed class ReportDocumentView : DockPanel
{
    private readonly Localizer _language;
    private readonly Func<CancellationToken, Task<ReportData>> _run;
    private readonly StackPanel _page;
    private readonly ScrollViewer _scroller;
    private readonly Dictionary<int, (int Column, bool Descending)> _sorts = [];
    private CancellationTokenSource? _loading;
    private bool _printing;
    private bool _closed;

    public ReportDocumentView(Localizer language, ReportDefinition definition, ReportContext context,
        Func<CancellationToken, Task<ReportData>> run)
    {
        _language = language;
        Definition = definition;
        Context = context;
        _run = run;
        Commands = new CommandScope();
        Commands.Register("Refresh", () => _ = RefreshAsync(), CanRefresh);
        Commands.Register("Print", () => _ = PrintAsync(), CanExport);
        Commands.Register("CancelReport", () => _loading?.Cancel(), () => IsLoading);
        SetValue(MainWindow.CommandScopeProperty, Commands);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.Report);

        RefreshButton = ToolbarButton("ReportRefreshButton", "Refresh", () => _ = RefreshAsync());
        PrintButton = ToolbarButton("ReportPrintButton", "ReportPrint", () => _ = PrintAsync());
        ExportButton = ToolbarButton("ReportExportButton", "ReportExport", () => { });
        var exportMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        exportMenu.Items.Add(ExportItem("ReportExportHtml", "ReportExportHtml", () => ExportAsync(ReportExportKind.Html)));
        exportMenu.Items.Add(ExportItem("ReportExportPdf", "ReportExportPdf", () => ExportAsync(ReportExportKind.Pdf)));
        exportMenu.Items.Add(ExportItem("ReportExportCsv", "ReportExportCsv", () => ExportAsync(ReportExportKind.Csv)));
        var exportLabel = new TextBlock();
        exportLabel.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ReportExport"));
        ExportButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { exportLabel, new TextBlock { Text = "▾" } }
        };
        ExportButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ReportExport"));
        ExportButton.Flyout = exportMenu;
        ExportMenu = exportMenu;

        var toolbar = new StackPanel
        {
            Name = "ReportToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(6, 4),
            Children = { RefreshButton, PrintButton, ExportButton }
        };
        toolbar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ReportToolbarName"));
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);

        LoadingPanel = new StackPanel
        {
            Name = "ReportLoading",
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 4),
            IsVisible = false
        };
        var spinner = new ProgressBar { IsIndeterminate = true, Width = 120, VerticalAlignment = VerticalAlignment.Center };
        var loadingText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        loadingText.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ReportLoading"));
        CancelButton = ToolbarButton("ReportCancelButton", "ReportCancel", () => _loading?.Cancel());
        LoadingPanel.Children.Add(spinner);
        LoadingPanel.Children.Add(loadingText);
        LoadingPanel.Children.Add(CancelButton);
        SetDock(LoadingPanel, Avalonia.Controls.Dock.Top);
        Children.Add(LoadingPanel);

        TitleText = new TextBlock { Name = "ReportTitle", FontWeight = FontWeight.SemiBold };
        TitleText.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("WizardTitleFontSize"));
        DatabaseText = new TextBlock { Name = "ReportDatabase", HorizontalAlignment = HorizontalAlignment.Right };
        SubtitleText = new TextBlock { Name = "ReportSubtitle", Margin = new Thickness(0, 2, 0, 12), Opacity = 0.8 };
        var header = new DockPanel();
        SetDock(DatabaseText, Avalonia.Controls.Dock.Right);
        header.Children.Add(DatabaseText);
        header.Children.Add(TitleText);
        _page = new StackPanel { Name = "ReportPage", Margin = new Thickness(16, 8), Spacing = 6 };
        _page.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ReportPageName"));
        var content = new StackPanel { Margin = new Thickness(16, 8, 16, 0), Children = { header, SubtitleText } };
        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel { Children = { content, _page } }
        };
        // A wide table makes the page scroll sideways; key-value rows still wrap at the visible width.
        _scroller.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty)
                FitPairs();
        };
        Children.Add(_scroller);

        TitleText.Text = language[definition.Title];
        DatabaseText.Text = context.Database is { Length: > 0 } database ? $"[{database}]" : string.Empty;
        UpdateCommands();
    }

    public ReportDefinition Definition { get; }
    public ReportContext Context { get; }
    public CommandScope Commands { get; }
    public ReportData? Data { get; private set; }
    public ReportPage? Page { get; private set; }
    public bool IsLoading => _loading != null;

    /// <summary>Raised after a run completes, fails or is canceled, so the shell can retitle the tab.</summary>
    public event Action? Updated;

    /// <summary>Called when command availability changes.</summary>
    public Action? CommandsChanged { get; set; }

    internal Func<FilePickerSaveOptions, Task<IStorageFile?>>? PickSaveFile { get; set; }
    internal Func<Task<string[]>> ListPrinters { get; set; } = CupsPrinter.ListAsync;
    internal Func<QueryPrintDialog, Window, Task<QueryPrintChoice?>> ShowPrintDialog { get; set; } =
        (dialog, owner) => dialog.ShowDialog<QueryPrintChoice?>(owner);
    internal Button RefreshButton { get; }
    internal Button PrintButton { get; }
    internal Button ExportButton { get; }
    internal MenuFlyout ExportMenu { get; }
    internal Button CancelButton { get; }
    internal StackPanel LoadingPanel { get; }
    internal TextBlock TitleText { get; }
    internal TextBlock DatabaseText { get; }
    internal TextBlock SubtitleText { get; }
    internal TextBlock? MessageText { get; private set; }
    internal StackPanel PageContent => _page;

    /// <summary>The document tab title: <c>&lt;report name&gt; - &lt;timestamp&gt; - &lt;server&gt;</c> †.</summary>
    public string TabTitle => _language.Format("ReportTabTitle", _language[Definition.Title],
        (Data?.Timestamp ?? DateTime.Now).ToString("G", CultureInfo.CurrentCulture), Context.Server);

    private bool CanRefresh() => !_closed && !IsLoading;
    private bool CanExport() => !_closed && !IsLoading && !_printing && Page != null;

    /// <summary>Re-runs the report's queries (P2-016 §5 Refresh); the previous page stays until the run ends.</summary>
    public async Task RefreshAsync()
    {
        if (!CanRefresh())
            return;

        using var loading = new CancellationTokenSource();
        _loading = loading;
        LoadingPanel.IsVisible = true;
        UpdateCommands();
        try
        {
            var data = await _run(loading.Token);
            if (_closed)
                return;
            Data = data;
            Render();
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
            if (!_closed)
                ShowMessage(_language["ReportCanceled"]);
        }
        catch (Exception error) when (error is System.Data.Common.DbException or InvalidOperationException
            or NotSupportedException or IOException or CertificateValidationException or ArgumentException)
        {
            if (!_closed)
                ShowMessage(_language.Format("ReportFailed", error.Message));
        }
        finally
        {
            _loading = null;
            LoadingPanel.IsVisible = false;
            UpdateCommands();
            if (!_closed)
                Updated?.Invoke();
        }
    }

    /// <summary>Cancels a running load and ignores later results once the tab closes.</summary>
    public void Close()
    {
        _closed = true;
        _loading?.Cancel();
        _language.PropertyChanged -= OnLanguageChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _language.PropertyChanged -= OnLanguageChanged;
        _language.PropertyChanged += OnLanguageChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _language.PropertyChanged -= OnLanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        TitleText.Text = _language[Definition.Title];
        if (Data != null)
            Render();
        Updated?.Invoke();
    }

    internal ReportPage BuildPage(ReportData data) => ReportPage.Build(Definition, Context, data,
        key => _language[key],
        (server, timestamp) => _language.Format("ReportSubtitle", server, timestamp),
        (permission, message) => _language.Format("ReportPermissionDenied", permission, message),
        CultureInfo.CurrentCulture);

    private void Render()
    {
        var page = BuildPage(Data!);
        Page = page;
        SubtitleText.Text = page.Subtitle;
        _page.Children.Clear();
        MessageText = null;
        if (page.Message != null)
        {
            ShowMessage(page.Message);
            return;
        }

        for (var index = 0; index < page.Blocks.Count; index++)
            _page.Children.Add(RenderBlock(page.Blocks[index], index));
    }

    private void ShowMessage(string message)
    {
        _page.Children.Clear();
        MessageText = new TextBlock { Name = "ReportMessage", Text = message, TextWrapping = TextWrapping.Wrap };
        var border = new Border
        {
            Name = "ReportMessageBlock",
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10),
            Child = MessageText
        };
        border.Bind(Border.BackgroundProperty, new DynamicResourceExtension("InfoBannerBackgroundBrush"));
        border.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("InfoBannerBorderBrush"));
        _page.Children.Add(border);
    }

    private Control RenderBlock(ReportPageBlock block, int index)
    {
        Control body = block.Kind switch
        {
            ReportBlockKind.Heading => Heading(block.Title),
            ReportBlockKind.KeyValue => FitPairs(RenderPairs(block)),
            ReportBlockKind.Table => RenderTable(block, index),
            _ => RenderPie(block)
        };
        if (block.Kind == ReportBlockKind.Heading || block.Title == null)
            return body;
        if (block.Source.Collapsible)
        {
            // P2-016 §5: a ⊞ section expands and collapses its detail.
            return new Expander
            {
                Name = FormattableString.Invariant($"ReportSection{index}"),
                Header = block.Title,
                IsExpanded = block.Source.Expanded,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = body
            };
        }
        return new StackPanel
        {
            Spacing = 4,
            Children = { new TextBlock { Text = block.Title, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) }, body }
        };
    }

    private static TextBlock Heading(string? text)
    {
        var heading = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
        heading.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("DockDialogTitleFontSize"));
        return heading;
    }

    private WrapPanel FitPairs(WrapPanel panel)
    {
        if (_scroller.Viewport.Width > 0)
            panel.MaxWidth = Math.Max(0, _scroller.Viewport.Width - _page.Margin.Left - _page.Margin.Right);
        return panel;
    }

    private void FitPairs()
    {
        foreach (var panel in _page.GetLogicalDescendants().OfType<WrapPanel>().Where(panel => panel.Name == PairsPanelName))
            FitPairs(panel);
    }

    private const string PairsPanelName = "ReportPairs";

    private static WrapPanel RenderPairs(ReportPageBlock block)
    {
        var panel = new WrapPanel { Name = PairsPanelName, Orientation = Orientation.Horizontal };
        foreach (var (label, value) in block.Pairs)
        {
            panel.Children.Add(new TextBlock
            {
                Margin = new Thickness(0, 0, 24, 4),
                Inlines = [new Avalonia.Controls.Documents.Run(label + ": ") { FontWeight = FontWeight.SemiBold },
                    new Avalonia.Controls.Documents.Run(value)]
            });
        }
        return panel;
    }

    private Control RenderTable(ReportPageBlock block, int index)
    {
        var culture = CultureInfo.CurrentCulture;
        var grid = new Grid { Name = FormattableString.Invariant($"ReportTable{index}") };
        for (var column = 0; column < block.Headers.Count; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var order = Enumerable.Range(0, block.Rows.Count).ToArray();
        _sorts.TryGetValue(index, out var sort);
        if (_sorts.ContainsKey(index))
        {
            // Stable sort so equal cells keep the report's own order.
            order = sort.Descending
                ? [.. order.OrderByDescending(row => block.Rows[row][sort.Column], Comparer<object?>.Create((a, b) => ReportValueFormatter.Compare(a, b, culture)))]
                : [.. order.OrderBy(row => block.Rows[row][sort.Column], Comparer<object?>.Create((a, b) => ReportValueFormatter.Compare(a, b, culture)))];
        }

        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < block.Headers.Count; column++)
        {
            var target = column;
            var label = block.Headers[column];
            if (_sorts.ContainsKey(index) && sort.Column == column)
                label += sort.Descending ? " ▼" : " ▲";
            var headerButton = new Button
            {
                Name = FormattableString.Invariant($"ReportTable{index}Header{column}"),
                Content = label,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(6, 2),
                Margin = new Thickness(0, 0, 1, 1)
            };
            AutomationProperties.SetName(headerButton, _language.Format("ReportSortColumn", block.Headers[column]));
            headerButton.Click += (_, _) => SortTable(index, target);
            Grid.SetColumn(headerButton, column);
            grid.Children.Add(headerButton);
        }

        if (order.Length == 0)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var empty = new TextBlock { Text = _language["ReportNoRows"], Margin = new Thickness(6, 2) };
            Grid.SetRow(empty, 1);
            Grid.SetColumnSpan(empty, Math.Max(1, block.Headers.Count));
            grid.Children.Add(empty);
        }

        for (var position = 0; position < order.Length; position++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var column = 0; column < block.Headers.Count; column++)
            {
                var numeric = block.Source.Items[column].Format is ReportValueFormat.Integer or ReportValueFormat.Decimal
                    or ReportValueFormat.Megabytes or ReportValueFormat.Percent;
                var cell = new SelectableTextBlock
                {
                    Text = block.FormatCell(order[position], column, culture),
                    Margin = new Thickness(6, 2),
                    TextAlignment = numeric ? TextAlignment.Right : TextAlignment.Left
                };
                Grid.SetRow(cell, position + 1);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private Control RenderPie(ReportPageBlock block)
    {
        if (block.Slices.Count == 0)
            return new TextBlock { Text = _language["ReportNoRows"] };

        var legend = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < block.Slices.Count; i++)
        {
            legend.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new Border { Width = 10, Height = 10, Background = ReportPieChart.SliceBrush(i), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = $"{block.Slices[i].Label}: {block.Slices[i].FormattedValue}" }
                }
            });
        }
        var chart = new ReportPieChart(block.Slices) { Width = 140, Height = 140 };
        if (block.Title != null)
            AutomationProperties.SetName(chart, block.Title);
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { chart, legend } };
    }

    internal void SortTable(int index, int column)
    {
        _sorts[index] = _sorts.TryGetValue(index, out var current) && current.Column == column
            ? (column, !current.Descending)
            : (column, false);
        if (Data != null)
            Render();
    }

    internal async Task ExportAsync(ReportExportKind kind)
    {
        if (!CanExport() || Page is not { } page || PickSaveFile is not { } pick)
            return;

        var (extension, typeKey) = kind switch
        {
            ReportExportKind.Html => ("html", "ReportHtmlFileType"),
            ReportExportKind.Pdf => ("pdf", "PrintPdfFileType"),
            _ => ("csv", "ReportCsvFileType")
        };
        _printing = true;
        UpdateCommands();
        try
        {
            using var file = await pick(new FilePickerSaveOptions
            {
                Title = _language["ReportExportTitle"],
                SuggestedFileName = SafeFileName(page.Title) + "." + extension,
                DefaultExtension = extension,
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType(_language[typeKey]) { Patterns = ["*." + extension] }]
            });
            if (file == null || _closed)
                return;

            await using var output = await file.OpenWriteAsync();
            if (output.CanSeek)
                output.SetLength(0);
            var culture = CultureInfo.CurrentCulture;
            if (kind == ReportExportKind.Pdf)
            {
                await WritePdfAsync(output, page, new QueryPageSetup());
                return;
            }
            var text = kind == ReportExportKind.Html ? page.ToHtml(culture, _language["ReportNoRows"]) : page.ToCsv(culture);
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: kind == ReportExportKind.Csv).GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(text)).ToArray();
            await output.WriteAsync(bytes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException)
        {
            if (!_closed && TopLevel.GetTopLevel(this) is Window owner)
                await new ErrorDialog(_language["ReportExportTitle"], _language["ReportExportFailed"],
                    OperationErrors.Capture(error)).ShowDialog(owner);
        }
        finally
        {
            _printing = false;
            UpdateCommands();
        }
    }

    /// <summary>Prints the report's text layout through the shared print dialog and CUPS, or saves it as
    /// PDF when no printer is chosen (P2-016 §5 Print, §8 Ctrl+P).</summary>
    internal async Task PrintAsync()
    {
        if (!CanExport() || Page is not { } page || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        _printing = true;
        UpdateCommands();
        try
        {
            var printers = await ListPrinters();
            var choice = await ShowPrintDialog(new QueryPrintDialog(_language, new QueryPageSetup(), false, printers, false), owner);
            if (choice == null || _closed)
                return;

            if (choice.Printer == null)
            {
                _printing = false;
                await ExportAsync(ReportExportKind.Pdf);
                return;
            }

            var directory = Directory.CreateTempSubdirectory("tsdm-report-print-");
            try
            {
                var path = Path.Combine(directory.FullName, "report.pdf");
                await using (var pdf = File.Create(path))
                    await WritePdfAsync(pdf, page, choice.Setup);
                await CupsPrinter.SubmitAsync(choice.Printer, page.Title, path, choice.Setup.Media);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or OperationCanceledException or ArgumentException)
        {
            if (!_closed)
                await new ErrorDialog(_language["PrintTitle"], _language["PrintFailed"],
                    OperationErrors.Capture(error)).ShowDialog(owner);
        }
        finally
        {
            _printing = false;
            UpdateCommands();
        }
    }

    // P2-016 §10: PDF uses the toolkit's print-to-PDF path shared with the query editor.
    private Task WritePdfAsync(Stream output, ReportPage page, QueryPageSetup setup) =>
        QueryPrintPdf.WriteAsync(output, new QueryPrintSource(page.ToText(CultureInfo.CurrentCulture, _language["ReportNoRows"])),
            setup, new Typeface(new FontFamily("avares://Tsdm.App/Assets/Fonts/CascadiaMono#Cascadia Mono")), 9,
            lineNumbers: false, () => _closed);

    private static string SafeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string([.. title.Select(c => invalid.Contains(c) ? '_' : c)]);
    }

    private void UpdateCommands()
    {
        RefreshButton.IsEnabled = CanRefresh();
        PrintButton.IsEnabled = CanExport();
        ExportButton.IsEnabled = CanExport();
        CommandsChanged?.Invoke();
    }

    private Button ToolbarButton(string name, string key, Action click)
    {
        var button = new Button { Name = name, Padding = new Thickness(8, 2) };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => click();
        return button;
    }

    private MenuItem ExportItem(string name, string key, Func<Task> click)
    {
        var item = new MenuItem { Name = name };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        item.Click += (_, _) => _ = click();
        return item;
    }
}

internal enum ReportExportKind
{
    Html,
    Pdf,
    Csv
}

/// <summary>Draws pie-chart slices in <see cref="ReportPage.SliceColors"/> order.</summary>
internal sealed class ReportPieChart(IReadOnlyList<ReportSlice> slices) : Control
{
    public IReadOnlyList<ReportSlice> Slices { get; } = slices;

    internal static IBrush SliceBrush(int index) =>
        new SolidColorBrush(Color.Parse(ReportPage.SliceColors[index % ReportPage.SliceColors.Count]));

    public override void Render(DrawingContext context)
    {
        var total = Slices.Sum(slice => slice.Value);
        if (total <= 0)
            return;

        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double start = 0;
        for (var i = 0; i < Slices.Count; i++)
        {
            var fraction = Slices[i].Value / total;
            if (fraction >= 0.999999)
            {
                context.DrawEllipse(SliceBrush(i), null, center, radius, radius);
                return;
            }
            var end = start + fraction;
            var geometry = new StreamGeometry();
            using (var figure = geometry.Open())
            {
                figure.BeginFigure(center, isFilled: true);
                figure.LineTo(PointAt(start));
                figure.ArcTo(PointAt(end), new Size(radius, radius), 0, fraction > 0.5, SweepDirection.Clockwise);
                figure.EndFigure(isClosed: true);
            }
            context.DrawGeometry(SliceBrush(i), null, geometry);
            start = end;
        }

        Point PointAt(double turn) => new(center.X + radius * Math.Sin(turn * 2 * Math.PI),
            center.Y - radius * Math.Cos(turn * 2 * Math.PI));
    }
}
