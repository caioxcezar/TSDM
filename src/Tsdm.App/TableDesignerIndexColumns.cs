using Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerIndexColumns
{
    private readonly TableDesignerDefinitionForm _form;
    private readonly string[] _names;
    private readonly StackPanel _rows = new() { Spacing = 4 };
    private readonly List<(ComboBox Column, ComboBox Order)> _editors = [];

    internal TableDesignerIndexColumns(TableDesignerDefinitionForm form, TableDesignerIndexDefinition index, string[] names)
    {
        _form = form;
        _names = names;
        var add = form.Button("DesignerIndexAddColumn", "DesignerIndexAddColumn");
        add.Click += (_, _) => AddRow(null);
        var list = new StackPanel { Spacing = 6, Children = { _rows, add } };
        form.Field("DesignerIndexColumns", list);
        foreach (var column in index.Columns)
            AddRow(column);
    }

    internal TableDesignerIndexColumn[]? SelectedColumns()
    {
        var columns = _editors.Where(edit => edit.Column.SelectedItem is string)
            .Select(edit => new TableDesignerIndexColumn((string)edit.Column.SelectedItem!,
                IsDescending: edit.Order.SelectedIndex == 1, IsIncluded: edit.Order.SelectedIndex == 2)).ToArray();
        return columns.Length == _editors.Count && columns.Any(column => !column.IsIncluded) &&
            columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() == columns.Length
                ? columns : null;
    }

    private void AddRow(TableDesignerIndexColumn? value)
    {
        var rowForm = new TableDesignerDefinitionForm(_form.Language);
        var column = rowForm.Field("DesignerIndexColumn", new ComboBox
        {
            ItemsSource = _names,
            SelectedItem = value?.Name
        });
        var order = rowForm.Choose("DesignerIndexOrder",
            ["DesignerIndexAscending", "DesignerIndexDescending", "DesignerIndexIncluded"],
            value?.IsIncluded == true ? 2 : value?.IsDescending == true ? 1 : 0);
        var remove = rowForm.Button("DesignerIndexRemoveColumn", "DesignerDefinitionDelete");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,Auto"), ColumnSpacing = 6 };
        rowForm.Children.Clear();
        Grid.SetColumn(order, 1);
        Grid.SetColumn(remove, 2);
        row.Children.AddRange([column, order, remove]);
        _rows.Children.Add(row);
        _editors.Add((column, order));
        remove.Click += (_, _) =>
        {
            _editors.Remove((column, order));
            _rows.Children.Remove(row);
        };
    }
}
