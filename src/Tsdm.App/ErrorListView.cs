using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

internal sealed record ErrorListEntry(QueryDocument Query, SqlSyntaxDiagnostic Diagnostic)
{
    public string File => Query.FileName;
}

/// <summary>The bottom-docked list of live editor diagnostics (QE-004 §4).</summary>
internal sealed class ErrorListView : DockPanel
{
    private readonly Localizer _language;
    private readonly ToggleButton _errors;
    private readonly ToggleButton _warnings;
    private readonly TextBox _search;
    private IReadOnlyList<ErrorListEntry> _entries = [];

    internal ErrorListView(Localizer language)
    {
        _language = language;
        Name = "ErrorListView";
        var toolbar = new DockPanel { Margin = new Thickness(6, 4) };
        _errors = new ToggleButton { Name = "ErrorListErrors", IsChecked = true, Margin = new Thickness(0, 0, 4, 0) };
        _warnings = new ToggleButton { Name = "ErrorListWarnings", IsChecked = true };
        _search = new TextBox { Name = "ErrorListSearch", Width = 190, HorizontalAlignment = HorizontalAlignment.Right };
        _search.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "ErrorListSearch"));
        _search.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ErrorListSearch"));
        SetDock(_errors, DockSide.Left);
        SetDock(_warnings, DockSide.Left);
        toolbar.Children.Add(_errors);
        toolbar.Children.Add(_warnings);
        toolbar.Children.Add(_search);
        SetDock(toolbar, DockSide.Top);
        Children.Add(toolbar);

        var header = Columns();
        header.Margin = new Thickness(10, 0, 10, 0);
        AddHeader(1, "ErrorListDescription");
        AddHeader(2, "ErrorListFile");
        AddHeader(3, "ErrorListLine");
        AddHeader(4, "ErrorListColumn");
        SetDock(header, DockSide.Top);
        Children.Add(header);

        List = new ListBox
        {
            Name = "ErrorListEntries",
            ItemTemplate = new FuncDataTemplate<ErrorListEntry>((entry, _) => entry == null ? null : CreateRow(entry))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ErrorList"));
        List.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if (e.Source is Visual source &&
                (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>())?.Content is ErrorListEntry entry)
            {
                NavigateRequested?.Invoke(entry);
                e.Handled = true;
            }
        }, handledEventsToo: true);
        List.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && List.SelectedItem is ErrorListEntry entry)
            {
                NavigateRequested?.Invoke(entry);
                e.Handled = true;
            }
        });
        Children.Add(List);

        _errors.IsCheckedChanged += (_, _) => UpdateRows();
        _search.TextChanged += (_, _) => UpdateRows();
        AttachedToVisualTree += (_, _) =>
        {
            language.PropertyChanged += OnLanguageChanged;
            UpdateRows();
        };
        DetachedFromVisualTree += (_, _) => language.PropertyChanged -= OnLanguageChanged;
        UpdateRows();

        void AddHeader(int column, string key)
        {
            var label = Cell();
            label.FontWeight = FontWeight.SemiBold;
            label.Bind(TextBlock.TextProperty, LocExtension.Bind(language, key));
            Grid.SetColumn(label, column);
            header.Children.Add(label);
        }
    }

    internal ListBox List { get; }
    internal event Action<ErrorListEntry>? NavigateRequested;

    internal void SetEntries(IReadOnlyList<ErrorListEntry> entries)
    {
        _entries = entries;
        UpdateRows();
    }

    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
            UpdateRows();
    }

    private void UpdateRows()
    {
        _errors.Content = _language.Format("ErrorListErrorCount", _entries.Count);
        _warnings.Content = _language.Format("ErrorListWarningCount", 0);
        var search = _search.Text?.Trim();
        var selected = List.SelectedItem;
        List.ItemsSource = _errors.IsChecked == true
            ? _entries.Where(entry => string.IsNullOrEmpty(search) ||
                entry.Diagnostic.Message.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                entry.File.Contains(search, StringComparison.CurrentCultureIgnoreCase)).ToArray()
            : Array.Empty<ErrorListEntry>();
        if (selected != null)
            List.SelectedItem = selected;
    }

    private Control CreateRow(ErrorListEntry entry)
    {
        var grid = Columns();
        var icon = new PathIcon
        {
            Data = Geometry.Parse("M8,1 A7,7 0 1 1 8,15 A7,7 0 1 1 8,1 M7,4 H9 V9 H7 Z M7,10 H9 V12 H7 Z"),
            Width = 14,
            Height = 14,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        icon.Bind(TemplatedControl.ForegroundProperty, new DynamicResourceExtension("ErrorIconBrush"));
        grid.Children.Add(icon);
        AddCell(1, entry.Diagnostic.Message);
        AddCell(2, entry.File);
        AddCell(3, entry.Diagnostic.Line.ToString(CultureInfo.CurrentCulture));
        AddCell(4, entry.Diagnostic.Column.ToString(CultureInfo.CurrentCulture));
        AutomationProperties.SetName(grid, _language.Format("ErrorListEntryName",
            entry.Diagnostic.Message, entry.File, entry.Diagnostic.Line, entry.Diagnostic.Column));
        return grid;

        void AddCell(int column, string text)
        {
            var cell = Cell();
            cell.Text = text;
            ToolTip.SetTip(cell, text);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
    }

    private static Grid Columns() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("26,3*,2*,56,56"),
        MinHeight = 24
    };

    private static TextBlock Cell() => new()
    {
        Margin = new Thickness(4, 0),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };
}
