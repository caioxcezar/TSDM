using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class FlatFileColumnsPage : Grid
{
    private readonly Localizer _language;
    private readonly Grid _columns = new() { ColumnDefinitions = new ColumnDefinitions("*,*,Auto,Auto"), ColumnSpacing = 8, RowSpacing = 6 };
    private readonly CheckBox _allKeys = new() { Name = "FlatFileAllKeys", IsThreeState = true, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly CheckBox _allNullable = new() { Name = "FlatFileAllNullable", IsThreeState = true, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly List<(TextBox Name, ComboBox Type, CheckBox Key, CheckBox Nullable)> _rows = [];
    private FlatFileSample? _sample;

    public FlatFileColumnsPage(Localizer language)
    {
        _language = language;
        Margin = new Thickness(0, 12, 0, 0);
        RowDefinitions = new RowDefinitions("*,Auto");
        var scroll = new ScrollViewer { Content = _columns };
        Children.Add(scroll);
        Children.Add(_status);
        SetRow(_status, 1);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _status.Text = language["FlatFileInvalidColumns"];
        _status.IsVisible = false;

        _allKeys.Click += (_, _) =>
        {
            bool check = !_rows.All(row => row.Key.IsChecked == true);
            foreach (var row in _rows)
                row.Key.IsChecked = check;
        };
        _allNullable.Click += (_, _) =>
        {
            var eligible = _rows.Where(row => row.Nullable.IsEnabled).ToArray();
            bool check = !eligible.All(row => row.Nullable.IsChecked == true);
            foreach (var row in eligible)
                row.Nullable.IsChecked = check;
        };
    }

    public bool IsValid { get; private set; }
    public event Action? ValidationChanged;

    public FlatFileImportColumn[] ReadColumns() => _rows.Select(row => new FlatFileImportColumn(
        row.Name.Text ?? string.Empty, row.Type.Text ?? string.Empty, row.Nullable.IsChecked == true,
        row.Key.IsChecked == true)).ToArray();

    public void SetSample(FlatFileSample? sample)
    {
        if (ReferenceEquals(sample, _sample))
            return;

        _sample = sample;
        _rows.Clear();
        _columns.Children.Clear();
        _columns.RowDefinitions.Clear();
        if (sample is null)
        {
            UpdateValidation();
            return;
        }

        _columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        AddCell(Header("TableDesignerColumnNameHeader"), 0, 0);
        AddCell(Header("TableDesignerDataTypeHeader"), 0, 1);
        AddCell(CheckHeader("FlatFilePrimaryKey", "FlatFileToggleAllKeys", _allKeys), 0, 2);
        AddCell(CheckHeader("TableDesignerAllowNullsHeader", "FlatFileToggleAllNullable", _allNullable), 0, 3);
        foreach (var column in sample.Columns)
        {
            var name = new TextBox { Name = "FlatFileColumnName", Text = column.Name };
            var type = new ComboBox
            {
                Name = "FlatFileColumnType",
                IsEditable = true,
                Text = column.SqlType,
                ItemsSource = TableDesignerDataTypeCatalog.StandardTypes,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var key = new CheckBox { Name = "FlatFileColumnKey", HorizontalAlignment = HorizontalAlignment.Center };
            var nullable = new CheckBox
            {
                Name = "FlatFileColumnNullable",
                IsChecked = column.AllowNulls,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            AutomationProperties.SetName(name, _language.Format("FlatFileColumnNameField", column.Name));
            AutomationProperties.SetName(type, _language.Format("FlatFileColumnTypeField", column.Name));
            AutomationProperties.SetName(key, _language.Format("FlatFileColumnKeyField", column.Name));
            AutomationProperties.SetName(nullable, _language.Format("FlatFileColumnNullableField", column.Name));

            int index = _columns.RowDefinitions.Count;
            _columns.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            AddCell(name, index, 0);
            AddCell(type, index, 1);
            AddCell(key, index, 2);
            AddCell(nullable, index, 3);
            _rows.Add((name, type, key, nullable));
            name.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                    UpdateValidation();
            };
            type.PropertyChanged += (_, args) =>
            {
                if (args.Property == ComboBox.TextProperty)
                    UpdateValidation();
            };
            key.IsCheckedChanged += (_, _) =>
            {
                nullable.IsEnabled = key.IsChecked != true;
                if (!nullable.IsEnabled)
                    nullable.IsChecked = false;
                UpdateValidation();
            };
            nullable.IsCheckedChanged += (_, _) => UpdateValidation();
        }
        UpdateValidation();
    }

    private TextBlock Header(string key) => new()
    {
        Text = _language[key],
        FontWeight = Avalonia.Media.FontWeight.SemiBold,
        VerticalAlignment = VerticalAlignment.Center
    };

    private StackPanel CheckHeader(string label, string automationName, CheckBox toggle)
    {
        AutomationProperties.SetName(toggle, _language[automationName]);
        return new StackPanel { Children = { Header(label), toggle } };
    }

    private void AddCell(Control control, int row, int column)
    {
        SetRow(control, row);
        SetColumn(control, column);
        _columns.Children.Add(control);
    }

    private void UpdateValidation()
    {
        IsValid = FlatFileImport.AreValidColumns(ReadColumns());
        _status.IsVisible = _sample is not null && !IsValid;
        _allKeys.IsChecked = CombinedState(_rows.Select(row => row.Key));
        _allNullable.IsChecked = CombinedState(_rows.Where(row => row.Nullable.IsEnabled).Select(row => row.Nullable));
        _allNullable.IsEnabled = _rows.Any(row => row.Nullable.IsEnabled);
        ValidationChanged?.Invoke();
    }

    private static bool? CombinedState(IEnumerable<CheckBox> boxes)
    {
        var states = boxes.Select(box => box.IsChecked == true).Distinct().ToArray();
        return states.Length > 1 ? null : states.FirstOrDefault();
    }
}
