using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerRelationshipsDialog : Window
{
    private static readonly string[] Actions = ["NO_ACTION", "CASCADE", "SET_NULL", "SET_DEFAULT"];

    private readonly Localizer _language;
    private readonly TableDesignerModel _model;
    private readonly TableDesignerRelationshipTable _local;
    private readonly TableDesignerRelationshipTable[] _tables;
    private readonly ObservableCollection<TableDesignerRelationshipChange> _entries = [];
    private readonly List<TableDesignerRelationshipChange> _removed = [];
    private readonly ListBox _list = new() { Name = "DesignerRelationshipList" };
    private readonly StackPanel _editor = new() { Spacing = 8 };
    private readonly TextBlock _validation = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete;
    private readonly Button _close;
    private TableDesignerRelationshipChange? _selected;
    private Func<TableDesignerForeignKey?>? _readDraft;
    private bool _switching;

    internal TableDesignerRelationshipsDialog(Localizer language, TableDesignerModel model,
        IReadOnlyList<TableDesignerRelationshipTable> tables, TableDesignerRecreationSource? source, bool addNew)
    {
        _language = language;
        _model = model;
        _local = new(model.SchemaName, model.TableName, model.DefinedColumns
            .Where(row => row.ColumnName.Length > 0).Select(row => row.ColumnName).ToArray());
        _tables = [.. tables.Where(table => table.Schema != _local.Schema || table.Name != _local.Name), _local];
        foreach (var original in source?.ForeignKeys ?? [])
        {
            var saved = original with
            {
                Description = source!.ExtendedProperties?.FirstOrDefault(property =>
                    property.Name == "MS_Description" && TableDesignerScript.IsForeignKeyProperty(original, property))?.Value ?? ""
            };
            var pending = model.RelationshipChanges.FirstOrDefault(change =>
                change.Original != null && TableDesignerScript.SameForeignKey(change.Original, original));
            if (pending is { Draft: null })
                _removed.Add(pending);
            else
                _entries.Add(new(saved, pending?.Draft ?? model.MapLoadedRelationship(saved)));
        }
        foreach (var pending in model.RelationshipChanges.Where(change => change.Original is null))
            _entries.Add(pending);

        Name = "DesignerRelationshipsDialog";
        Width = 680;
        Height = 510;
        MinWidth = 500;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        CanMinimize = false;
        this.Bind(TitleProperty, LocExtension.Bind(language, "TableDesignerRelationshipsTitle"));

        _list.ItemsSource = _entries;
        _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<TableDesignerRelationshipChange>(
            (entry, _) => new TextBlock { Text = entry?.Draft?.Name, TextTrimming = TextTrimming.CharacterEllipsis });
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TableDesignerRelationshipsSelected"));
        _list.SelectionChanged += (_, _) => SelectRelationship();
        var label = Label("TableDesignerRelationshipsSelected");
        var add = CreateButton("AddRelationship", "TableDesignerRelationshipsAdd", (_, _) => AddRelationship());
        _delete = CreateButton("DeleteRelationship", "TableDesignerRelationshipsDelete", (_, _) => DeleteRelationship());
        _close = CreateButton("CloseRelationships", "TableDesignerRelationshipsClose", (_, _) => Close());
        _close.IsDefault = true;
        _close.HorizontalAlignment = HorizontalAlignment.Right;
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { add, _delete } };
        Grid.SetRow(_list, 1);
        Grid.SetRow(actions, 2);
        left.Children.AddRange([label, _list, actions]);
        var fields = new ScrollViewer { Content = _editor };
        Grid.SetColumn(fields, 1);

        var layout = new Grid
        {
            Margin = new Thickness(12),
            RowDefinitions = new RowDefinitions("*,Auto,Auto"),
            ColumnDefinitions = new ColumnDefinitions("165,*"),
            ColumnSpacing = 12,
            RowSpacing = 8
        };
        Grid.SetRow(_validation, 1);
        Grid.SetColumnSpan(_validation, 2);
        Grid.SetRow(_close, 2);
        Grid.SetColumn(_close, 1);
        layout.Children.AddRange([left, fields, _validation, _close]);
        Content = layout;

        Closing += (_, args) => args.Cancel = !CommitCurrent();
        KeyDown += (_, args) =>
        {
            if (args.Key == Avalonia.Input.Key.Escape)
            {
                args.Handled = true;
                Close();
            }
        };
        if (addNew)
            AddRelationship();
        else
            _list.SelectedIndex = 0;
        _delete.IsEnabled = _list.SelectedIndex >= 0;
    }

    internal IReadOnlyList<TableDesignerRelationshipChange> Changes =>
        [.. _removed, .. _entries.Where(entry => entry.Original == null || !EqualToOriginal(entry))];

    private bool EqualToOriginal(TableDesignerRelationshipChange entry)
    {
        var original = _model.MapLoadedRelationship(entry.Original!);
        var draft = entry.Draft!;
        return original with { Columns = draft.Columns, ReferencedColumns = draft.ReferencedColumns } == draft
            && original.Columns.SequenceEqual(draft.Columns, StringComparer.Ordinal)
            && original.ReferencedColumns.SequenceEqual(draft.ReferencedColumns, StringComparer.Ordinal);
    }

    private void AddRelationship()
    {
        if (!CommitCurrent())
            return;
        var suffix = 0;
        string name;
        do
        {
            var basis = $"FK_{_local.Name}";
            var ending = suffix == 0 ? "" : "_" + suffix.ToString(CultureInfo.InvariantCulture);
            name = basis[..Math.Min(basis.Length, TableDesignerModel.MaxColumnNameLength - ending.Length)] + ending;
            suffix++;
        }
        while (_entries.Any(entry => string.Equals(entry.Draft?.Name, name, StringComparison.OrdinalIgnoreCase)));

        var target = _tables.FirstOrDefault(table => table != _local) ?? _local;
        _entries.Add(new(null, new(name, _local.Schema, _local.Name, [],
            target.Schema, target.Name, [])));
        _list.SelectedIndex = _entries.Count - 1;
    }

    private void DeleteRelationship()
    {
        if (_selected is not { } selected)
            return;
        var index = _list.SelectedIndex;
        if (selected.Original != null)
            _removed.Add(selected with { Draft = null });
        _switching = true;
        _entries.Remove(selected);
        _list.SelectedIndex = Math.Min(index, _entries.Count - 1);
        _switching = false;
        _readDraft = null;
        _validation.Text = null;
        SelectRelationship();
    }

    private void SelectRelationship()
    {
        if (_switching)
            return;
        var selection = _list.SelectedItem as TableDesignerRelationshipChange;
        if (!CommitCurrent())
        {
            _switching = true;
            _list.SelectedItem = _selected;
            _switching = false;
            return;
        }

        _selected = selection;
        _delete.IsEnabled = selection != null;
        _editor.Children.Clear();
        _readDraft = null;
        if (selection?.Draft is not { } draft)
            return;

        _editor.Children.Add(Label("TableDesignerRelationshipsEditing"));
        var name = Field("TableDesignerRelationshipName", new TextBox { Name = "RelationshipName", Text = draft.Name });
        var description = Field("TableDesignerRelationshipDescription", new TextBox { Text = draft.Description });
        var checkExisting = Check("TableDesignerRelationshipCheckExisting", !draft.IsNotTrusted);
        var enforce = Check("TableDesignerRelationshipEnforce", !draft.IsDisabled);
        var replicate = Check("TableDesignerRelationshipReplicate", !draft.IsNotForReplication);
        var delete = Field("TableDesignerRelationshipDeleteRule", Rule(draft.DeleteAction));
        var update = Field("TableDesignerRelationshipUpdateRule", Rule(draft.UpdateAction));

        var specification = CreateButton("RelationshipColumns", "TableDesignerRelationshipTableColumns", async (_, _) =>
        {
            var columnsDialog = new TableDesignerRelationshipColumnsDialog(_language, _local, _tables, draft);
            if (await columnsDialog.ShowDialog<TableDesignerForeignKey?>(this) is { } columns)
                draft = columns;
        });
        _editor.Children.Add(specification);

        _readDraft = () =>
        {
            var value = name.Text?.Trim() ?? "";
            if (value.Length == 0 || value.Length > TableDesignerModel.MaxColumnNameLength ||
                _entries.Any(entry => !ReferenceEquals(entry, _selected) &&
                    entry.Draft is { } existing && existing.ParentSchema == draft.ParentSchema &&
                    string.Equals(existing.Name, value, StringComparison.OrdinalIgnoreCase)))
                return null;
            if (draft.Columns.Count == 0 || draft.Columns.Count != draft.ReferencedColumns.Count)
                return null;

            return draft with
            {
                Name = value,
                Description = description.Text ?? "",
                IsNotTrusted = checkExisting.IsChecked != true,
                IsDisabled = enforce.IsChecked != true,
                IsNotForReplication = replicate.IsChecked != true,
                DeleteAction = Actions[delete.SelectedIndex],
                UpdateAction = Actions[update.SelectedIndex]
            };
        };
    }

    private bool CommitCurrent()
    {
        if (_selected is not { } entry || _readDraft == null)
            return true;

        var draft = _readDraft();
        if (draft == null)
        {
            _validation.Text = _language["TableDesignerRelationshipInvalid"];
            return false;
        }

        _validation.Text = null;
        var index = _entries.IndexOf(entry);
        if (index < 0 || entry.Draft == draft)
            return true;
        var selection = _list.SelectedItem;
        _switching = true;
        var revised = entry with { Draft = draft };
        _entries[index] = revised;
        _selected = revised;
        _list.SelectedItem = ReferenceEquals(entry, selection) ? revised : selection;
        _switching = false;
        return true;
    }

    private ComboBox Rule(string action) => new()
    {
        ItemsSource = Actions.Select(value => _language[$"TableDesignerRelationshipRule_{value}"]).ToArray(),
        SelectedIndex = Math.Max(0, Array.IndexOf(Actions, action))
    };

    private CheckBox Check(string key, bool value)
    {
        var check = new CheckBox { IsChecked = value };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        _editor.Children.Add(check);
        return check;
    }

    private T Field<T>(string key, T editor) where T : Control
    {
        _editor.Children.Add(Label(key));
        editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        editor.HorizontalAlignment = HorizontalAlignment.Stretch;
        _editor.Children.Add(editor);
        return editor;
    }

    private TextBlock Label(string key)
    {
        var label = new TextBlock { TextWrapping = TextWrapping.Wrap };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return label;
    }

    private Button CreateButton(string name, string key, EventHandler<RoutedEventArgs> click)
    {
        var button = new Button { Name = name };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Click += click;
        return button;
    }
}
