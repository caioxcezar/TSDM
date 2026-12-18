using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Property pane of Object Explorer Details (OE-008 §4, §5, §6, §7.5, §8).</summary>
internal sealed partial class ObjectExplorerDetailsView
{
    /// <summary>Initial height of the property pane (OE-008 §5 Splitter).</summary>
    internal const double DefaultPaneHeight = 90;

    /// <summary>Widths of the property name and value in one pane column.</summary>
    internal const double PropertyLabelWidth = 160;
    internal const double PropertyValueWidth = 200;

    private readonly ObservableCollection<PropertyRow> _properties = [];
    private bool _paneUpdatePending;

    internal Border PropertyPane { get; }
    internal GridSplitter PaneSplitter { get; }
    internal ObjectExplorerIconImage PaneIcon { get; }
    internal TextBlock PaneTitle { get; }
    internal TextBlock PaneSummary { get; }
    internal Button PaneCopyButton { get; }
    internal ListBox PropertyList { get; }

    private PropertyRow? SelectedProperty => PropertyList.SelectedItem as PropertyRow;

    /// <summary>Copies the selected property, or every property, to the clipboard: values only, or each name and
    /// value separated by a tab (OE-008 §6 property pane menu).</summary>
    internal async Task<bool> CopyPropertiesAsync(bool all, bool withNames)
    {
        PropertyRow[] rows = all ? [.. _properties] : SelectedProperty is { } selected ? [selected] : [];
        if (rows.Length == 0 || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return false;
        await clipboard.SetTextAsync(ObjectExplorerDetailsPane.FormatForCopy(
            rows.Select(row => (row.Name, row.Value)), withNames));
        return true;
    }

    private Border CreatePropertyPane(
        out ObjectExplorerIconImage icon,
        out TextBlock title,
        out TextBlock summary,
        out Button copy,
        out ListBox list)
    {
        icon = new ObjectExplorerIconImage { Name = "ObjectExplorerDetailsPaneIcon", VerticalAlignment = VerticalAlignment.Center };
        title = new TextBlock
        {
            Name = "ObjectExplorerDetailsPaneTitle",
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        summary = new TextBlock
        {
            Name = "ObjectExplorerDetailsPaneSummary",
            Margin = new Thickness(21, 2, 0, 0)
        };
        copy = new Button
        {
            Name = "ObjectExplorerDetailsPaneCopy",
            Classes = { "explorerToolButton" },
            Content = ObjectExplorerView.CreateStrokeIcon("M5.5,5.5 H13.5 V13.5 H5.5 Z M3,10.5 H2.5 V2.5 H10.5 V3"),
            VerticalAlignment = VerticalAlignment.Center
        };
        copy.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, "ObjectExplorerDetailsPaneCopyTooltip"));
        copy.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ObjectExplorerDetailsPaneCopyTooltip"));
        copy.Click += (_, _) => _ = CopyPropertiesAsync(all: false, withNames: false);
        DockPanel.SetDock(copy, DockSide.Right);

        var heading = new DockPanel
        {
            Children =
            {
                copy,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { icon, title } }
            }
        };
        DockPanel.SetDock(heading, DockSide.Top);
        DockPanel.SetDock(summary, DockSide.Top);

        list = new ListBox
        {
            Name = "ObjectExplorerDetailsPropertyList",
            Classes = { "objectExplorerDetailsPropertyList" },
            SelectionMode = SelectionMode.Single,
            ItemsSource = _properties,
            ItemTemplate = new FuncDataTemplate<PropertyRow>((row, _) => CreatePropertyVisual(), supportsRecycling: true),
            // Properties flow down, then into the next column (OE-008 §4); Left/Right move between columns.
            ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { Orientation = Orientation.Vertical }),
            Margin = new Thickness(16, 2, 0, 0)
        };
        ScrollViewer.SetVerticalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ObjectExplorerDetailsPropertyListName"));
        list.SelectionChanged += (_, _) =>
        {
            PaneCopyButton.IsEnabled = SelectedProperty != null;
            _commands.Refresh();
        };
        list.TextInput += (_, args) =>
        {
            if (args.Text is { Length: 1 } text && char.IsLetterOrDigit(text[0]) && JumpToProperty(text[0]))
                args.Handled = true;
        };
        list.ContextMenu = CreatePropertyMenu();

        var paneScope = CreateViewCommandScope();
        paneScope.Register("Copy", () => _ = CopyPropertiesAsync(all: false, withNames: false), () => SelectedProperty != null);
        paneScope.Register("CopyWithNames", () => _ = CopyPropertiesAsync(all: false, withNames: true), () => SelectedProperty != null);

        var pane = new Border
        {
            Name = "ObjectExplorerDetailsPropertyPane",
            Padding = new Thickness(6, 4, 6, 2),
            Child = new DockPanel { Children = { heading, summary, list } }
        };
        pane.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ObjectExplorerDetailsPropertyPaneName"));
        pane.SetValue(MainWindow.CommandScopeProperty, paneScope);
        return pane;
    }

    private ContextMenu CreatePropertyMenu()
    {
        var copy = CreatePaneMenuItem("ObjectExplorerDetailsPropertyCopy", KeyGesture.Parse("Ctrl+C"),
            () => CopyPropertiesAsync(all: false, withNames: false));
        var copyWithNames = CreatePaneMenuItem("ObjectExplorerDetailsPropertyCopyWithNames", KeyGesture.Parse("Ctrl+Shift+C"),
            () => CopyPropertiesAsync(all: false, withNames: true));
        var copyAll = CreatePaneMenuItem("ObjectExplorerDetailsPropertyCopyAll", null,
            () => CopyPropertiesAsync(all: true, withNames: false));
        var copyAllWithNames = CreatePaneMenuItem("ObjectExplorerDetailsPropertyCopyAllWithNames", null,
            () => CopyPropertiesAsync(all: true, withNames: true));
        var menu = new ContextMenu { Items = { copy, copyWithNames, copyAll, copyAllWithNames } };
        menu.Opening += (_, _) =>
        {
            copy.IsEnabled = copyWithNames.IsEnabled = SelectedProperty != null;
            copyAll.IsEnabled = copyAllWithNames.IsEnabled = _properties.Count > 0;
        };
        return menu;
    }

    private MenuItem CreatePaneMenuItem(string key, KeyGesture? gesture, Func<Task<bool>> action)
    {
        var item = new MenuItem { Name = key, InputGesture = gesture };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        item.Click += (_, _) => _ = action();
        return item;
    }

    private static Control CreatePropertyVisual()
    {
        var name = new TextBlock
        {
            Width = PropertyLabelWidth,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        name.Bind(TextBlock.TextProperty, new Binding(nameof(PropertyRow.Label)));
        var value = new TextBlock
        {
            Width = PropertyValueWidth,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        value.Bind(TextBlock.TextProperty, new Binding(nameof(PropertyRow.Value)));
        // Long values are trimmed; the tooltip shows the whole value (OE-008 §7.5).
        value.Bind(ToolTip.TipProperty, new Binding(nameof(PropertyRow.Tooltip)));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, value } };
        row.Bind(AutomationProperties.NameProperty, new Binding(nameof(PropertyRow.Label)));
        row.Bind(AutomationProperties.HelpTextProperty, new Binding(nameof(PropertyRow.Value)));
        return row;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        // The summary count follows the list; coalesce the many adds of a streaming folder load.
        if (_paneUpdatePending)
            return;
        _paneUpdatePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _paneUpdatePending = false;
            UpdatePane();
        });
    }

    /// <summary>Shows the pane content for the selection (OE-008 §7.5): the selected row's properties, only
    /// `n items selected` for several rows, or the folder with `n Items`.</summary>
    private void UpdatePane()
    {
        var pane = Model.PropertyPane;
        PaneIcon.IconKey = pane.Node?.IconKey;
        PaneIcon.IsVisible = pane.Node != null;
        PaneTitle.Text = pane.Kind switch
        {
            ObjectExplorerDetailsPaneKind.Single or ObjectExplorerDetailsPaneKind.Summary => pane.Node!.Text,
            ObjectExplorerDetailsPaneKind.Search => _language["ObjectExplorerDetailsSearchResults"],
            ObjectExplorerDetailsPaneKind.Multiple => _language.Format("ObjectExplorerDetailsItemsSelected", pane.Count),
            _ => string.Empty
        };
        PaneSummary.IsVisible = pane.Kind is ObjectExplorerDetailsPaneKind.Summary or ObjectExplorerDetailsPaneKind.Search;
        PaneSummary.Text = PaneSummary.IsVisible ? _language.Format("ObjectExplorerDetailsItemCount", pane.Count) : null;

        var selectedId = SelectedProperty?.Id;
        if (_properties.Select(row => row.Id).SequenceEqual(pane.Properties.Select(property => property.Id), StringComparer.Ordinal))
        {
            // Same property set (values arrived or the language changed): update in place so focus stays.
            for (var i = 0; i < _properties.Count; i++)
                _properties[i].Update(LabelText(pane.Properties[i]), _language[pane.Properties[i].LabelKey], pane.Properties[i].Value);
        }
        else
        {
            _properties.Clear();
            foreach (var property in pane.Properties)
                _properties.Add(new PropertyRow(property.Id, LabelText(property), _language[property.LabelKey], property.Value));
            PropertyList.SelectedItem = _properties.FirstOrDefault(row => row.Id == selectedId) ?? _properties.FirstOrDefault();
        }
        PropertyList.IsVisible = _properties.Count > 0;
        PaneCopyButton.IsEnabled = SelectedProperty != null;
        _commands.Refresh();
    }

    private string LabelText(ObjectExplorerDetailsProperty property) =>
        _language.Format("ObjectExplorerDetailsPropertyLabel", _language[property.LabelKey]);

    /// <summary>Typing a letter moves to the next property whose name starts with it (OE-008 §7.5).</summary>
    private bool JumpToProperty(char letter)
    {
        var count = _properties.Count;
        if (count == 0)
            return false;
        var start = PropertyList.SelectedIndex;
        for (var step = 1; step <= count; step++)
        {
            var index = (start + step + count) % count;
            if (_properties[index].Name.StartsWith(letter.ToString(), true, CultureInfo.CurrentCulture))
            {
                PropertyList.SelectedIndex = index;
                PropertyList.ScrollIntoView(index);
                PropertyList.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
                return true;
            }
        }
        return false;
    }

    /// <summary>F6 moves focus between the list and the property pane (OE-008 §8).</summary>
    private void TogglePaneFocus()
    {
        if (PropertyPane.IsKeyboardFocusWithin)
        {
            List.Focus(NavigationMethod.Directional);
            return;
        }

        var target = PropertyList.IsVisible && PropertyList.SelectedIndex >= 0
            ? PropertyList.ContainerFromIndex(PropertyList.SelectedIndex)
            : null;
        if (target?.Focus(NavigationMethod.Directional) != true)
            PaneSplitter.Focus(NavigationMethod.Directional);
    }

    /// <summary>One property line: <see cref="Label"/> is the displayed `Name:` text, <see cref="Name"/> the
    /// plain name used when copying with names.</summary>
    internal sealed class PropertyRow(string id, string label, string name, string value) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Id { get; } = id;
        public string Label { get; private set; } = label;
        public string Name { get; private set; } = name;
        public string Value { get; private set; } = value;
        public string? Tooltip => Value.Length == 0 ? null : Value;

        public void Update(string label, string name, string value)
        {
            Name = name;
            if (Label != label)
            {
                Label = label;
                Raise(nameof(Label));
            }
            if (Value != value)
            {
                Value = value;
                Raise(nameof(Value));
                Raise(nameof(Tooltip));
            }
        }

        public override string ToString() => Name;

        private void Raise([CallerMemberName] string? property = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
