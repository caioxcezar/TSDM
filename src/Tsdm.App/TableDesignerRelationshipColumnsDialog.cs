using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerRelationshipColumnsDialog : Window
{
    private readonly Localizer _language;
    private readonly TableDesignerRelationshipTable _local;
    private readonly TableDesignerForeignKey _original;
    private readonly ComboBox _parent;
    private readonly ComboBox _referenced;
    private readonly StackPanel _pairs = new() { Spacing = 6 };
    private readonly TextBlock _validation = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly List<(ComboBox Parent, ComboBox Referenced, Grid Row)> _rows = [];

    internal TableDesignerRelationshipColumnsDialog(Localizer language, TableDesignerRelationshipTable local,
        IReadOnlyList<TableDesignerRelationshipTable> tables, TableDesignerForeignKey original)
    {
        _language = language;
        _local = local;
        _original = original;

        Name = "DesignerRelationshipColumnsDialog";
        Width = 520;
        Height = 380;
        MinWidth = 420;
        MinHeight = 320;
        ShowInTaskbar = false;
        CanMinimize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "TableDesignerRelationshipColumnsTitle"));

        _parent = TablePicker("RelationshipParent", "TableDesignerRelationshipForeignTable",
            original.ParentSchema, original.ParentTable, original.Columns);
        _referenced = TablePicker("RelationshipReferenced", "TableDesignerRelationshipPrimaryTable",
            original.ReferencedSchema, original.ReferencedTable, original.ReferencedColumns);

        var selectors = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8
        };
        var parentLabel = Label("TableDesignerRelationshipForeignTable");
        var refLabel = Label("TableDesignerRelationshipPrimaryTable");
        Grid.SetColumn(refLabel, 1);
        Grid.SetColumn(_referenced, 1);
        Grid.SetRow(_parent, 1);
        Grid.SetRow(_referenced, 1);
        selectors.Children.AddRange([parentLabel, refLabel, _parent, _referenced]);

        var add = ButtonFor("AddRelationshipPair", "TableDesignerRelationshipAddPair");
        add.Click += (_, _) => AddPair();
        var ok = ButtonFor("ApplyRelationshipColumns", "DialogOk");
        ok.IsDefault = true;
        ok.Click += (_, _) => Accept();
        var cancel = ButtonFor("CancelRelationshipColumns", "DialogCancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();

        var scroll = new ScrollViewer { Content = _pairs };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { ok, cancel }
        };
        var layout = new Grid
        {
            Margin = new Thickness(12),
            RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto"),
            RowSpacing = 8
        };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(add, 2);
        Grid.SetRow(_validation, 3);
        Grid.SetRow(actions, 4);
        layout.Children.AddRange([selectors, scroll, add, _validation, actions]);
        Content = layout;

        foreach (var (parent, referenced) in original.Columns.Zip(original.ReferencedColumns))
            AddPair(parent, referenced);
        if (_rows.Count == 0)
            AddPair();

        _parent.SelectionChanged += (_, _) => RefreshColumns(isParent: true);
        _referenced.SelectionChanged += (_, _) => RefreshColumns(isParent: false);

        ComboBox TablePicker(string name, string key, string schema, string table, IReadOnlyList<string> columns)
        {
            var selected = tables.FirstOrDefault(candidate => candidate.Schema == schema && candidate.Name == table)
                ?? new TableDesignerRelationshipTable(schema, table, columns);
            var picker = new ComboBox
            {
                Name = name,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = tables.Contains(selected) ? tables : [.. tables, selected],
                SelectedItem = selected
            };
            picker.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
            return picker;
        }
    }

    private void AddPair(string? parent = null, string? referenced = null)
    {
        var foreign = ColumnPicker(_parent, parent, "TableDesignerRelationshipForeignColumn");
        var primary = ColumnPicker(_referenced, referenced, "TableDesignerRelationshipPrimaryColumn");
        var remove = ButtonFor("RemoveRelationshipPair", "TableDesignerRelationshipsDelete");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(primary, 1);
        Grid.SetColumn(remove, 2);
        row.Children.AddRange([foreign, primary, remove]);
        _rows.Add((foreign, primary, row));
        _pairs.Children.Add(row);
        remove.Click += (_, _) =>
        {
            _rows.Remove((foreign, primary, row));
            _pairs.Children.Remove(row);
        };
    }

    private ComboBox ColumnPicker(ComboBox table, string? name, string resourceKey)
    {
        var options = ((TableDesignerRelationshipTable)table.SelectedItem!).Columns;
        var picker = new ComboBox { ItemsSource = options, SelectedItem = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        picker.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, resourceKey));
        return picker;
    }

    private void RefreshColumns(bool isParent)
    {
        var table = (isParent ? _parent : _referenced).SelectedItem as TableDesignerRelationshipTable;
        foreach (var row in _rows)
        {
            var picker = isParent ? row.Parent : row.Referenced;
            var previous = picker.SelectedItem as string;
            picker.ItemsSource = table?.Columns;
            picker.SelectedItem = previous;
        }
    }

    private void Accept()
    {
        var parent = (TableDesignerRelationshipTable)_parent.SelectedItem!;
        var referenced = (TableDesignerRelationshipTable)_referenced.SelectedItem!;
        var columns = _rows.Select(row => row.Parent.SelectedItem as string).OfType<string>().ToArray();
        var referencedColumns = _rows.Select(row => row.Referenced.SelectedItem as string).OfType<string>().ToArray();
        if (parent != _local && referenced != _local || columns.Length == 0 ||
            columns.Length != _rows.Count || referencedColumns.Length != _rows.Count ||
            columns.Distinct(StringComparer.Ordinal).Count() != columns.Length ||
            referencedColumns.Distinct(StringComparer.Ordinal).Count() != referencedColumns.Length)
        {
            _validation.Text = _language["TableDesignerRelationshipInvalidColumns"];
            return;
        }

        Close(_original with
        {
            ParentSchema = parent.Schema,
            ParentTable = parent.Name,
            Columns = columns,
            ReferencedSchema = referenced.Schema,
            ReferencedTable = referenced.Name,
            ReferencedColumns = referencedColumns
        });
    }

    private TextBlock Label(string key)
    {
        var label = new TextBlock();
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return label;
    }

    private Button ButtonFor(string name, string key)
    {
        var button = new Button { Name = name };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }
}
