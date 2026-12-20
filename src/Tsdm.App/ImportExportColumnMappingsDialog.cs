using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Column Mappings (P2-010 §4): the destination table options and the Source | Destination | Type |
/// Nullable | Size | Precision | Scale grid for one source. Edit SQL... opens Create Table SQL Statement.</summary>
internal sealed class ImportExportColumnMappingsDialog : Window
{
    private const string LearnRoot = "https://learn.microsoft.com/sql/integration-services/import-export-data/";
    private static readonly Uri MappingsHelp = new(LearnRoot + "column-mappings-sql-server-import-and-export-wizard");
    private static readonly Uri CreateTableHelp =
        new(LearnRoot + "create-table-sql-statement-sql-server-import-and-export-wizard");

    private readonly Localizer _language;
    private readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("*,*,Auto,Auto,70,70,70"), ColumnSpacing = 6, RowSpacing = 4 };
    private readonly List<MappingRow> _rows = [];
    private readonly TextBlock _status = new() { Name = "ImportExportMappingStatus", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _ok;
    private readonly Button _editSql;
    private readonly Dictionary<RadioButton, ImportExportTableAction> _actions = [];
    private ImportExportColumnMappings _mappings;
    private bool _updating;

    public ImportExportColumnMappingsDialog(Localizer language, ImportExportColumnMappings mappings)
    {
        _language = language;
        _mappings = mappings;
        Name = "ImportExportColumnMappingsDialog";
        Title = language["ImportExportColumnMappingsTitle"];
        Width = 780;
        Height = 520;
        MinWidth = 560;
        MinHeight = 360;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var names = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*"), ColumnSpacing = 6 };
        AddTo(names, Text(language["ImportExportMappingSource"]), 0, 0);
        AddTo(names, new TextBlock { Name = "ImportExportMappingSourceName", Text = mappings.Source, TextTrimming = TextTrimming.CharacterEllipsis }, 0, 1);
        AddTo(names, Text(language["ImportExportMappingDestination"]), 0, 2);
        AddTo(names, new TextBlock
        {
            Name = "ImportExportMappingDestinationName",
            Text = mappings.DestinationDisplayName,
            TextTrimming = TextTrimming.CharacterEllipsis
        }, 0, 3);

        var create = Action("ImportExportCreateTable", "ImportExportMappingCreate", ImportExportTableAction.Create);
        var delete = Action("ImportExportDeleteRows", "ImportExportMappingDeleteRows", ImportExportTableAction.DeleteRows);
        var append = Action("ImportExportAppendRows", "ImportExportMappingAppendRows", ImportExportTableAction.Append);
        _editSql = new Button { Name = "ImportExportEditSql", Content = language["ImportExportEditSql"], IsEnabled = mappings.IsNewTable };
        _editSql.Click += async (_, _) => await EditSqlAsync();
        // The reference re-creates the table only when a saved package runs again; TSDM runs once (P2-010 §4 †).
        var drop = new CheckBox
        {
            Name = "ImportExportMappingDropRecreate",
            Content = language["ImportExportDropRecreate"],
            IsEnabled = false
        };
        var identity = new CheckBox
        {
            Name = "ImportExportMappingIdentityInsert",
            Content = language["ImportExportIdentityInsert"],
            IsChecked = mappings.EnableIdentityInsert,
            IsEnabled = !mappings.IsFlatFileDestination
        };
        identity.IsCheckedChanged += (_, _) => _mappings = _mappings with { EnableIdentityInsert = identity.IsChecked == true };
        var options = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { create, _editSql } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { delete, append } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { drop, identity } }
            }
        };

        var mappingsLabel = Text(language["ImportExportMappingsLabel"]);
        BuildGrid();
        var list = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = new ScrollViewer { Name = "ImportExportMappingsList", Content = _grid }
        };
        list.Bind(Border.BorderBrushProperty, list.GetResourceObservable("BorderBrush"));
        AutomationProperties.SetLabeledBy(list.Child, mappingsLabel);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        _ok = new Button { Name = "ImportExportMappingOk", Content = language["DialogOk"], IsDefault = true, MinWidth = 80 };
        _ok.Click += (_, _) =>
        {
            if (_mappings.Validate() is null && _rows.All(row => !row.InvalidArgument))
                Close(_mappings);
        };
        var cancel = new Button { Name = "ImportExportMappingCancel", Content = language["DialogCancel"], IsCancel = true, MinWidth = 80 };
        cancel.Click += (_, _) => Close(null);
        var help = new HyperlinkButton { Name = "ImportExportMappingHelp", Content = language["ErrorHelp"], NavigateUri = MappingsHelp };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { _ok, cancel, help }
        };

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto"), RowSpacing = 8, Margin = new Thickness(12) };
        AddTo(layout, names, 0, 0);
        AddTo(layout, options, 1, 0);
        AddTo(layout, mappingsLabel, 2, 0);
        AddTo(layout, list, 3, 0);
        AddTo(layout, _status, 4, 0);
        AddTo(layout, buttons, 5, 0);
        Content = layout;
        Refresh();
    }

    private RadioButton Action(string textKey, string name, ImportExportTableAction action)
    {
        var button = new RadioButton
        {
            Name = name,
            GroupName = "ImportExportTableAction",
            Content = _language[textKey],
            IsEnabled = _mappings.AvailableActions.Contains(action),
            IsChecked = _mappings.AvailableActions.Contains(action) && _mappings.Action == action
        };
        button.IsCheckedChanged += (_, _) =>
        {
            if (button.IsChecked == true)
                _mappings = _mappings.WithAction(action);
        };
        _actions[button] = action;
        return button;
    }

    private static TextBlock Text(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static void AddTo(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private void BuildGrid()
    {
        _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        string[] headers = ["ImportExportSourceColumn", "ImportExportDestinationColumn", "ImportExportMapType",
            "ImportExportMapNullable", "ImportExportMapSize", "ImportExportMapPrecision", "ImportExportMapScale"];
        for (var column = 0; column < headers.Length; column++)
            AddTo(_grid, new TextBlock { Text = _language[headers[column]], FontWeight = FontWeight.SemiBold }, 0, column);
        for (var index = 0; index < _mappings.Columns.Count; index++)
        {
            var row = new MappingRow(this, index);
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            row.AddTo(_grid, index + 1);
            _rows.Add(row);
        }
    }

    private void Update(Func<ImportExportColumnMappings, ImportExportColumnMappings> change)
    {
        if (_updating)
            return;
        _mappings = change(_mappings);
        Refresh();
    }

    private void Refresh()
    {
        _updating = true;
        try
        {
            foreach (var row in _rows)
                row.Refresh();
        }
        finally
        {
            _updating = false;
        }

        var problem = _mappings.Validate();
        var invalid = _rows.FirstOrDefault(row => row.InvalidArgument);
        var message = problem is not null
            ? problem.Kind switch
            {
                ImportExportMappingProblemKind.NothingMapped => _language["ImportExportMappingNothing"],
                ImportExportMappingProblemKind.DuplicateDestination => _language.Format("ImportExportMappingDuplicate", problem.Column),
                ImportExportMappingProblemKind.InvalidColumnName => _language["ImportExportMappingInvalidName"],
                ImportExportMappingProblemKind.UnknownColumn => _language.Format("ImportExportMappingUnknownColumn", problem.Column),
                _ => _language.Format("ImportExportMappingInvalidType", problem.Column)
            }
            : invalid is not null
                ? _language.Format("ImportExportMappingInvalidArgument", invalid.Name)
                : null;
        _status.Text = message ?? string.Empty;
        _status.IsVisible = message is not null;
        _ok.IsEnabled = message is null;
        _editSql.IsEnabled = _mappings.IsNewTable;
    }

    private async Task EditSqlAsync()
    {
        var statement = new TextBox
        {
            Name = "ImportExportCreateTableSql",
            Text = _mappings.CreateTableSql,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        statement.Bind(TextBox.FontFamilyProperty, statement.GetResourceObservable("EditorFont"));
        ScrollViewer.SetHorizontalScrollBarVisibility(statement, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        var label = Text(_language["ImportExportSqlStatement"]);
        AutomationProperties.SetLabeledBy(statement, label);
        var autoGenerate = new Button { Name = "ImportExportAutoGenerate", Content = _language["ImportExportAutoGenerate"] };
        autoGenerate.Click += (_, _) => statement.Text = _mappings.GeneratedCreateTableSql;
        // Enter adds a line in the statement, so OK is not the default button here (P2-010 §10).
        var ok = new Button { Name = "ImportExportCreateTableOk", Content = _language["DialogOk"], MinWidth = 80 };
        var cancel = new Button { Name = "ImportExportCreateTableCancel", Content = _language["DialogCancel"], IsCancel = true, MinWidth = 80 };
        var help = new HyperlinkButton { Name = "ImportExportCreateTableHelp", Content = _language["ErrorHelp"], NavigateUri = CreateTableHelp };
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 8 };
        AddTo(buttons, autoGenerate, 0, 0);
        AddTo(buttons, ok, 0, 2);
        AddTo(buttons, cancel, 0, 3);
        AddTo(buttons, help, 0, 4);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8, Margin = new Thickness(12) };
        AddTo(layout, label, 0, 0);
        AddTo(layout, statement, 1, 0);
        AddTo(layout, buttons, 2, 0);
        var dialog = new Window
        {
            Name = "ImportExportCreateTableDialog",
            Title = _language["ImportExportCreateTableSqlTitle"],
            Width = 620,
            Height = 420,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Content = layout
        };
        ok.Click += (_, _) => dialog.Close(statement.Text ?? string.Empty);
        cancel.Click += (_, _) => dialog.Close(null);
        var result = await dialog.ShowDialog<string?>(this);
        if (result is not null)
            _mappings = _mappings.WithCreateTableSql(result);
    }

    /// <summary>One Source | Destination | Type | Nullable | Size | Precision | Scale row.</summary>
    private sealed class MappingRow
    {
        private readonly ImportExportColumnMappingsDialog _owner;
        private readonly int _index;
        private readonly TextBlock _source;
        private readonly ComboBox _destination;
        private readonly ComboBox _type;
        private readonly CheckBox _nullable;
        private readonly TextBox _size;
        private readonly TextBox _precision;
        private readonly TextBox _scale;
        private readonly string _ignore;

        public MappingRow(ImportExportColumnMappingsDialog owner, int index)
        {
            _owner = owner;
            _index = index;
            var language = owner._language;
            var mappings = owner._mappings;
            _ignore = language["ImportExportIgnore"];
            Name = mappings.Columns[index].Source;
            _source = new TextBlock { Name = "ImportExportMapSource", Text = Name, VerticalAlignment = VerticalAlignment.Center };
            // A new table or flat file destination takes any typed column name; an existing table offers its writable columns only.
            var editableName = mappings.IsNewTable || mappings.IsFlatFileDestination;
            _destination = new ComboBox
            {
                Name = "ImportExportMapDestination",
                IsEditable = editableName,
                ItemsSource = new[] { _ignore }.Concat(mappings.DestinationChoices).ToArray(),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _type = new ComboBox
            {
                Name = "ImportExportMapType",
                IsEnabled = mappings.IsNewTable,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinWidth = 130
            };
            _nullable = new CheckBox { Name = "ImportExportMapNullable", HorizontalAlignment = HorizontalAlignment.Center };
            _size = Argument("ImportExportMapSize", TableDesignerTypeArgument.Length);
            _precision = Argument("ImportExportMapPrecision", TableDesignerTypeArgument.Precision);
            _scale = Argument("ImportExportMapScale", TableDesignerTypeArgument.Scale);
            AutomationProperties.SetName(_destination, language.Format("ImportExportMapDestinationField", Name));
            AutomationProperties.SetName(_type, language.Format("ImportExportMapTypeField", Name));
            AutomationProperties.SetName(_nullable, language.Format("ImportExportMapNullableField", Name));
            AutomationProperties.SetName(_size, language.Format("ImportExportMapSizeField", Name));
            AutomationProperties.SetName(_precision, language.Format("ImportExportMapPrecisionField", Name));
            AutomationProperties.SetName(_scale, language.Format("ImportExportMapScaleField", Name));

            if (editableName)
                _destination.PropertyChanged += (_, args) =>
                {
                    if (args.Property == ComboBox.TextProperty)
                        SetDestination(_destination.Text);
                };
            else
                _destination.SelectionChanged += (_, _) => SetDestination(_destination.SelectedItem as string);
            _type.SelectionChanged += (_, _) =>
            {
                if (_type.SelectedItem is not string type || _owner._updating)
                    return;
                InvalidArgument = false;
                _owner.Update(current => current.WithType(_index, type));
            };
            _nullable.IsCheckedChanged += (_, _) => _owner.Update(current => current.WithNullable(_index, _nullable.IsChecked == true));
        }

        /// <summary>The source column name.</summary>
        public string Name { get; }

        /// <summary>True while a typed Size, Precision or Scale is not valid for the type.</summary>
        public bool InvalidArgument { get; private set; }

        private ImportExportColumnMapping Mapping => _owner._mappings.Columns[_index];

        private TextBox Argument(string name, TableDesignerTypeArgument argument)
        {
            var box = new TextBox { Name = name };
            box.PropertyChanged += (_, args) =>
            {
                if (args.Property != TextBox.TextProperty || _owner._updating)
                    return;
                InvalidArgument = !_owner._mappings.TryWithArgument(_index, argument, box.Text, out var changed);
                if (InvalidArgument)
                    _owner.Refresh();
                else
                    _owner.Update(_ => changed);
            };
            return box;
        }

        private void SetDestination(string? text)
        {
            if (_owner._updating)
                return;
            var destination = text is null || text == _ignore ? null : text.Trim();
            InvalidArgument = false;
            _owner.Update(current => current.WithDestination(_index, destination));
        }

        public void AddTo(Grid grid, int row)
        {
            Control[] cells = [_source, _destination, _type, _nullable, _size, _precision, _scale];
            for (var column = 0; column < cells.Length; column++)
                ImportExportColumnMappingsDialog.AddTo(grid, cells[column], row, column);
        }

        public void Refresh()
        {
            var mapping = Mapping;
            var mappings = _owner._mappings;
            var shown = mapping.Destination ?? _ignore;
            if (mappings.IsNewTable || mappings.IsFlatFileDestination)
            {
                if (_destination.Text != shown && !(_destination.Text?.Trim() == shown))
                    _destination.Text = shown;
            }
            else
                _destination.SelectedItem = shown;

            var parts = ImportExportColumnMappings.TypeParts(mapping.Type);
            var types = TableDesignerDataTypeCatalog.BaseTypeNames;
            IReadOnlyList<string> items = mapping.IsIgnored ? []
                : types.Contains(parts.BaseType, StringComparer.OrdinalIgnoreCase) ? types : [parts.BaseType, .. types];
            if (_type.ItemsSource is not IReadOnlyList<string> current || !current.SequenceEqual(items))
                _type.ItemsSource = items;
            _type.SelectedItem = items.FirstOrDefault(type => string.Equals(type, parts.BaseType, StringComparison.OrdinalIgnoreCase));
            var editable = mappings.IsNewTable && !mapping.IsIgnored;
            _type.IsEnabled = editable;
            _nullable.IsChecked = !mapping.IsIgnored && mapping.Nullable;
            _nullable.IsEnabled = editable;
            TableDesignerDataTypeCatalog.TryParse(mapping.Type, out var spec);
            Set(_size, parts.Size, TableDesignerTypeArgument.Length);
            Set(_precision, parts.Precision, TableDesignerTypeArgument.Precision);
            Set(_scale, parts.Scale, TableDesignerTypeArgument.Scale);

            void Set(TextBox box, string value, TableDesignerTypeArgument argument)
            {
                if (!InvalidArgument)
                    box.Text = mapping.IsIgnored ? string.Empty : value;
                box.IsEnabled = editable && TableDesignerDataTypeCatalog.SupportsArgument(spec, argument);
            }
        }
    }
}
