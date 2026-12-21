using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Query Store page of the Database Properties task dialog (DLG-004 §4; P2-015 §6): the Query Store options
/// grid, the Current Disk Usage pies and Purge Query Data.</summary>
internal sealed class DatabasePropertiesQueryStorePage : Grid
{
    private readonly Localizer _language;
    private readonly DatabasePropertiesQueryStoreModel _model;
    private readonly PropertyGrid _grid;
    private readonly Grid _editorRoot;
    private readonly TextBlock _offlineMessage;
    private readonly ContentControl _databasePie = new() { Width = 64, Height = 64 };
    private readonly ContentControl _queryStorePie = new() { Width = 64, Height = 64 };
    private readonly StackPanel _databaseUsage = new() { Name = "DatabaseQueryStoreDatabaseUsage", Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _queryStoreUsage = new() { Name = "DatabaseQueryStoreUsage", Spacing = 2, VerticalAlignment = VerticalAlignment.Center };

    public DatabasePropertiesQueryStorePage(Localizer language, DatabasePropertiesQueryStoreModel model, SettingsStore? settings = null)
    {
        _language = language;
        _model = model;
        Name = "DatabasePropertiesQueryStorePage";

        _offlineMessage = new TextBlock
        {
            Name = "DatabasePropertiesQueryStoreOfflineMessage",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4),
            IsVisible = false
        };
        _offlineMessage.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabasePropertiesOfflineMessage"));

        _grid = new PropertyGrid(language, settings, settingsScope: "databasePropertiesQueryStore")
        {
            Name = "DatabasePropertiesQueryStoreGrid"
        };
        _grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabasePropertiesPageQueryStore"));

        var usageTitle = new TextBlock { FontWeight = FontWeight.SemiBold };
        usageTitle.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "DatabaseQueryStoreCurrentDiskUsage"));
        PurgeButton = new Button { Name = "DatabaseQueryStorePurge", HorizontalAlignment = HorizontalAlignment.Right };
        PurgeButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DatabaseQueryStorePurge"));
        PurgeButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DatabaseQueryStorePurge"));
        PurgeButton.Click += async (_, _) =>
        {
            if (PurgeAsync is { } purge)
                await purge();
        };
        var pies = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*"), ColumnSpacing = 8 };
        AddAt(pies, _databasePie, 0);
        AddAt(pies, _databaseUsage, 1);
        AddAt(pies, _queryStorePie, 2);
        AddAt(pies, _queryStoreUsage, 3);
        var usage = new StackPanel { Name = "DatabaseQueryStoreDiskUsage", Spacing = 6, Children = { usageTitle, pies, PurgeButton } };

        _editorRoot = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8 };
        SetRow(usage, 1);
        _editorRoot.Children.Add(_grid);
        _editorRoot.Children.Add(usage);
        Children.Add(_editorRoot);
        Children.Add(_offlineMessage);

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DatabasePropertiesQueryStoreModel.Entries))
                _grid.SetProperties(_model.Entries);
            if (args.PropertyName is nameof(DatabasePropertiesQueryStoreModel.Snapshot) or nameof(DatabasePropertiesQueryStoreModel.CanPurge))
                ShowUsage();
        };
        ShowUsage();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _language.PropertyChanged -= OnLanguageChanged;
        _language.PropertyChanged += OnLanguageChanged;
        ShowUsage();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _language.PropertyChanged -= OnLanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ShowUsage();

    public DatabasePropertiesQueryStoreModel Model => _model;

    internal Button PurgeButton { get; }

    /// <summary>The accessible summary of the database pie.</summary>
    internal string DatabaseUsageText { get; private set; } = string.Empty;

    /// <summary>The accessible summary of the Query Store pie.</summary>
    internal string QueryStoreUsageText { get; private set; } = string.Empty;

    /// <summary>Runs Purge Query Data (confirmation and the write); set by the dialog.</summary>
    internal Func<Task>? PurgeAsync { get; set; }

    public void SetOffline(bool isOffline)
    {
        _editorRoot.IsVisible = !isOffline;
        _offlineMessage.IsVisible = isOffline;
    }

    public string? Validate()
    {
        if (_model.Validate() is not { } error)
            return null;
        return _language.Format("DatabaseOptionsValidationNumber", _language["DatabaseQueryStore" + error.OptionId],
            error.Minimum, error.Maximum);
    }

    private void ShowUsage()
    {
        var (used, other, available) = _model.DiskUsage();
        var mb = (double value) => value.ToString("#,0.##", CultureInfo.CurrentCulture);
        ReportSlice[] database =
        [
            new(_language["DatabaseQueryStoreQueryStoreSlice"], used, mb(used)),
            new(_language["DatabaseQueryStoreOtherDataSlice"], other, mb(other))
        ];
        ReportSlice[] queryStore =
        [
            new(_language["DatabaseQueryStoreUsedSlice"], used, mb(used)),
            new(_language["DatabaseQueryStoreAvailableSlice"], available, mb(available))
        ];
        DatabaseUsageText = _language.Format("DatabaseQueryStoreDatabaseUsageText", mb(used + other), mb(used), mb(other));
        QueryStoreUsageText = _language.Format("DatabaseQueryStoreUsageText", mb(used + available), mb(used), mb(available));
        Show(_databasePie, _databaseUsage, database, _language.Format("DatabaseQueryStoreDatabaseSizeTitle", mb(used + other)),
            DatabaseUsageText);
        Show(_queryStorePie, _queryStoreUsage, queryStore, _language.Format("DatabaseQueryStoreSizeTitle", mb(used + available)),
            QueryStoreUsageText);
        PurgeButton.IsEnabled = _model.CanPurge;

        // Each pie is captioned by its total and a legend whose swatches match the slice colors.
        void Show(ContentControl pie, StackPanel legend, ReportSlice[] slices, string title, string summary)
        {
            pie.Content = new ReportPieChart(slices);
            AutomationProperties.SetName(pie, summary);
            legend.Children.Clear();
            legend.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold });
            for (var i = 0; i < slices.Length; i++)
            {
                legend.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        new Border { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center, Background = ReportPieChart.SliceBrush(i) },
                        new TextBlock { Text = _language.Format("DatabaseQueryStoreSliceLegend", slices[i].Label, slices[i].FormattedValue) }
                    }
                });
            }
        }
    }

    private static void AddAt(Grid grid, Control control, int column)
    {
        SetColumn(control, column);
        grid.Children.Add(control);
    }
}
