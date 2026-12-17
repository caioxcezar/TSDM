using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class TableDesignerDefinitionsDialog<T> : Window where T : class
{
    internal sealed record Entry(T? Original, T Draft)
    {
        public string Label { get; init; } = "";
        public T? Comparison { get; init; }
    }

    private readonly Localizer _language;
    private readonly Func<T, string> _name;
    private readonly Func<T, T, bool> _same;
    private readonly Func<T> _add;
    private readonly Func<TableDesignerDefinitionForm, T, Func<T?>> _edit;
    private readonly ObservableCollection<Entry> _entries;
    private readonly List<T> _removed;
    private readonly ListBox _list = new() { Name = "DesignerDefinitionList" };
    private readonly TableDesignerDefinitionForm _form;
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _delete;
    private Entry? _selected;
    private Func<T?>? _read;
    private bool _updating;

    internal TableDesignerDefinitionsDialog(Localizer language, string prefix, IEnumerable<Entry> entries, IEnumerable<T> removed,
        Func<T, string> name, Func<T, T, bool> same, Func<T> add, Func<TableDesignerDefinitionForm, T, Func<T?>> edit, bool addNew = false)
    {
        _language = language;
        _name = name;
        _same = same;
        _add = add;
        _edit = edit;
        _entries = new(entries.Select(entry => entry with { Label = name(entry.Draft) }));
        _removed = removed.ToList();
        _form = new(language);

        Name = prefix + "Dialog";
        Width = 640;
        Height = 490;
        MinWidth = 490;
        MinHeight = 335;
        ShowInTaskbar = false;
        CanMinimize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, prefix + "Title"));

        _list.ItemsSource = _entries;
        _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<Entry>(
            (entry, _) => new TextBlock { Text = entry?.Label, TextTrimming = TextTrimming.CharacterEllipsis });
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, prefix + "Selected"));
        _list.SelectionChanged += (_, _) => Select();
        var heading = _form.Label(prefix + "Selected");
        var addButton = _form.Button("DesignerAddDefinition", "DesignerDefinitionAdd");
        addButton.Click += (_, _) => Add();
        _delete = _form.Button("DesignerDeleteDefinition", "DesignerDefinitionDelete");
        _delete.Click += (_, _) => Delete();
        var close = _form.Button("DesignerCloseDefinitions", "DesignerDefinitionClose");
        close.IsDefault = true;
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => Close();

        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { addButton, _delete } };
        Grid.SetRow(_list, 1);
        Grid.SetRow(actions, 2);
        left.Children.AddRange([heading, _list, actions]);

        var editor = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        var help = _form.Label(prefix + "Editing");
        var scroll = new ScrollViewer { Content = _form };
        Grid.SetRow(scroll, 1);
        editor.Children.AddRange([help, scroll]);
        Grid.SetColumn(editor, 1);

        var layout = new Grid
        {
            Margin = new Thickness(12),
            RowDefinitions = new RowDefinitions("*,Auto,Auto"),
            ColumnDefinitions = new ColumnDefinitions("190,*"),
            RowSpacing = 8,
            ColumnSpacing = 12
        };
        Grid.SetRow(_error, 1);
        Grid.SetColumnSpan(_error, 2);
        Grid.SetRow(close, 2);
        Grid.SetColumn(close, 1);
        layout.Children.AddRange([left, editor, _error, close]);
        Content = layout;
        Closing += (_, args) => args.Cancel = !Commit();
        if (addNew)
            Add();
        else if (_entries.Count > 0)
            _list.SelectedIndex = 0;
        _delete.IsEnabled = _selected != null;
    }

    internal IEnumerable<(T? Original, T? Draft)> Changes =>
        _removed.Select(original => ((T?)original, (T?)null))
            .Concat(_entries.Where(entry => (entry.Comparison ?? entry.Original) is not { } original || !_same(original, entry.Draft))
                .Select(entry => (entry.Original, (T?)entry.Draft)));

    internal IEnumerable<T> Drafts => _entries.Select(entry => entry.Draft);

    internal IEnumerable<T> OtherDrafts => _entries.Where(entry => !ReferenceEquals(entry, _selected)).Select(entry => entry.Draft);

    private void Add()
    {
        if (!Commit())
            return;
        var draft = _add();
        _entries.Add(new(null, draft) { Label = _name(draft) });
        _list.SelectedIndex = _entries.Count - 1;
    }

    private void Delete()
    {
        if (_selected is not { } entry)
            return;
        var index = _list.SelectedIndex;
        if (entry.Original != null)
            _removed.Add(entry.Original);
        _updating = true;
        _entries.Remove(entry);
        _list.SelectedIndex = Math.Min(index, _entries.Count - 1);
        _updating = false;
        _read = null;
        _error.Text = null;
        Select();
    }

    private void Select()
    {
        if (_updating)
            return;
        var next = _list.SelectedItem as Entry;
        if (!Commit())
        {
            _updating = true;
            _list.SelectedItem = _selected;
            _updating = false;
            return;
        }

        _selected = next;
        _delete.IsEnabled = next != null;
        _form.Children.Clear();
        _read = next == null ? null : _edit(_form, next.Draft);
    }

    private bool Commit()
    {
        if (_selected is not { } entry || _read == null)
            return true;

        var value = _read();
        var name = value == null ? "" : _name(value);
        if (name.Length is 0 or > TableDesignerModel.MaxColumnNameLength ||
            _entries.Any(other => !ReferenceEquals(entry, other) &&
                string.Equals(_name(other.Draft), name, StringComparison.OrdinalIgnoreCase)))
        {
            _error.Text = _language["DesignerDefinitionInvalid"];
            return false;
        }

        _error.Text = null;
        if (_same(entry.Draft, value!))
            return true;

        var index = _entries.IndexOf(entry);
        var next = _list.SelectedItem;
        var replacement = entry with { Draft = value!, Label = name };
        _updating = true;
        _entries[index] = replacement;
        _selected = replacement;
        _list.SelectedItem = ReferenceEquals(next, entry) ? replacement : next;
        _updating = false;
        return true;
    }
}

internal sealed class TableDesignerDefinitionForm(Localizer language) : StackPanel
{
    internal Localizer Language => language;

    internal TextBlock Label(string key)
    {
        var label = new TextBlock { TextWrapping = TextWrapping.Wrap };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
        return label;
    }

    internal Button Button(string name, string key)
    {
        var button = new Button { Name = name };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        return button;
    }

    internal T Field<T>(string key, T editor) where T : Control
    {
        var label = Label(key);
        label.Margin = new Thickness(0, 6, 0, 2);
        Children.Add(label);
        editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
        editor.HorizontalAlignment = HorizontalAlignment.Stretch;
        Children.Add(editor);
        return editor;
    }

    internal TextBox Text(string key, string? value) => Field(key, new TextBox { Name = key, Text = value });

    internal CheckBox Check(string key, bool value)
    {
        var check = new CheckBox { Name = key, IsChecked = value };
        check.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
        Children.Add(check);
        return check;
    }

    internal ComboBox Choose(string key, string[] keys, int index) => Field(key, new ComboBox
    {
        Name = key,
        ItemsSource = keys.Select(key => language[key]).ToArray(),
        SelectedIndex = index
    });

    internal static string NextName(string prefix, string table, IEnumerable<string> used)
    {
        var names = used.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var basis = prefix + table;
        for (var index = 0; ; index++)
        {
            var suffix = index == 0 ? "" : "_" + index.ToString(CultureInfo.InvariantCulture);
            var candidate = basis[..Math.Min(basis.Length, TableDesignerModel.MaxColumnNameLength - suffix.Length)] + suffix;
            if (!names.Contains(candidate))
                return candidate;
        }
    }
}
