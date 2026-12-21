using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>One display row in a Find Results tool window (header, match line, or summary footer).</summary>
internal sealed record FindResultsLine(string Text, FindInFilesMatch? Match = null, bool IsSummary = false);

/// <summary>Find Results 1 / 2 bottom tool window (P2-006 §4, §6, §7.6). Displays streamed
/// <c>path(line): text</c> matches, opens the file at the line on double-click or Enter, and
/// provides the Go To Location / Copy / Clear All context menu.</summary>
internal sealed class FindResultsView : DockPanel
{
    private const string ClearIconData = "M3,4 H13 M5,4 V12.5 H11 V4 M6.5,2.5 H9.5 M7,6.5 V10.5 M9,6.5 V10.5";
    private static readonly FontFamily MonoFont = new("JetBrains Mono, DejaVu Sans Mono, Liberation Mono, Consolas, monospace");

    private readonly Localizer _language;
    private readonly ObservableCollection<FindResultsLine> _lines = [];
    private readonly TextBlock _statusLabel;
    private readonly MenuItem _goToItem;
    private readonly MenuItem _copyItem;
    private readonly MenuItem _clearItem;

    internal FindResultsView(Localizer language, FindResultsTarget target)
    {
        _language = language;
        Target = target;
        Name = target == FindResultsTarget.FindResults1 ? "FindResults1View" : "FindResults2View";
        var titleKey = target == FindResultsTarget.FindResults1 ? "FindResults1" : "FindResults2";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, titleKey));

        var toolbarBorder = new Border { Classes = { "toolbar" } };
        var toolbarPanel = new DockPanel
        {
            Margin = new Thickness(6, 3)
        };

        ClearButton = new Button
        {
            Name = $"{Name}ClearButton",
            Classes = { "toolButton" },
            Content = CreateToolbarIcon(ClearIconData)
        };
        ClearButton.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "FindResultsClearAll"));
        ClearButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "FindResultsClearAll"));
        ClearButton.Click += (_, _) => ClearAll();
        SetDock(ClearButton, DockSide.Left);
        toolbarPanel.Children.Add(ClearButton);

        _statusLabel = new TextBlock
        {
            Name = $"{Name}StatusText",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        toolbarPanel.Children.Add(_statusLabel);
        toolbarBorder.Child = toolbarPanel;
        SetDock(toolbarBorder, DockSide.Top);
        Children.Add(toolbarBorder);

        List = new ListBox
        {
            Name = $"{Name}List",
            ItemsSource = _lines,
            ItemTemplate = new FuncDataTemplate<FindResultsLine>((line, _) => line == null ? null : CreateRow(line))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, titleKey));

        _goToItem = new MenuItem { Name = $"{Name}GoToLocation" };
        _goToItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "FindResultsGoToLocation"));
        _goToItem.Click += (_, _) => NavigateSelected();

        _copyItem = new MenuItem { Name = $"{Name}Copy" };
        _copyItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "Copy"));
        _copyItem.Click += async (_, _) => await CopySelectedAsync();

        _clearItem = new MenuItem { Name = $"{Name}ClearAll" };
        _clearItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "FindResultsClearAll"));
        _clearItem.Click += (_, _) => ClearAll();

        var menu = new ContextMenu
        {
            Items = { _goToItem, _copyItem, new Separator(), _clearItem }
        };
        menu.Opening += (_, _) => UpdateMenuStates();
        List.ContextMenu = menu;

        List.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if (e.Source is Visual source &&
                (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>())?.Content is FindResultsLine { Match: { } match })
            {
                NavigateRequested?.Invoke(match);
                e.Handled = true;
            }
        }, handledEventsToo: true);

        List.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && List.SelectedItem is FindResultsLine { Match: { } match })
            {
                NavigateRequested?.Invoke(match);
                e.Handled = true;
            }
            else if (e.Key == Key.C && e.KeyModifiers.HasFlag(KeyModifiers.Control) && List.SelectedItem is FindResultsLine)
            {
                _ = CopySelectedAsync();
                e.Handled = true;
            }
        });

        Children.Add(List);
        UpdateMenuStates();
    }

    internal FindResultsTarget Target { get; }
    internal ListBox List { get; }
    internal Button ClearButton { get; }
    internal IReadOnlyList<FindResultsLine> Lines => _lines;
    internal MenuItem GoToLocationMenuItem => _goToItem;
    internal MenuItem CopyMenuItem => _copyItem;
    internal MenuItem ClearAllMenuItem => _clearItem;

    internal event Action<FindInFilesMatch>? NavigateRequested;

    internal void BeginSearch(string headerLine)
    {
        _lines.Clear();
        _lines.Add(new FindResultsLine(headerLine, Match: null, IsSummary: true));
        _statusLabel.Text = headerLine;
        UpdateMenuStates();
    }

    internal void AddMatch(FindInFilesMatch match)
    {
        _lines.Add(new FindResultsLine(match.FormatLine(), match, IsSummary: false));
    }

    internal void CompleteSearch(string summaryLine)
    {
        _lines.Add(new FindResultsLine(summaryLine, Match: null, IsSummary: true));
        _statusLabel.Text = summaryLine;
        UpdateMenuStates();
    }

    internal void ClearAll()
    {
        _lines.Clear();
        _statusLabel.Text = string.Empty;
        UpdateMenuStates();
    }

    internal void FocusList() => List.Focus();

    internal void NavigateSelected()
    {
        if (List.SelectedItem is FindResultsLine { Match: { } match })
            NavigateRequested?.Invoke(match);
    }

    internal async Task CopySelectedAsync()
    {
        if (List.SelectedItem is not FindResultsLine line)
            return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(line.Text);
    }

    private void UpdateMenuStates()
    {
        var selected = List.SelectedItem as FindResultsLine;
        _goToItem.IsEnabled = selected?.Match != null;
        _copyItem.IsEnabled = selected != null;
        _clearItem.IsEnabled = _lines.Count > 0;
    }

    private static Control CreateRow(FindResultsLine line)
    {
        var text = new TextBlock
        {
            Text = line.Text,
            FontFamily = MonoFont,
            FontWeight = line.IsSummary ? FontWeight.SemiBold : FontWeight.Normal,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        text.Bind(TextBlock.FontSizeProperty, new DynamicResourceExtension("UiFontSize"));
        ToolTip.SetTip(text, line.Text);
        AutomationProperties.SetName(text, line.Text);
        return text;
    }

    private static Avalonia.Controls.Shapes.Path CreateToolbarIcon(string data)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.4,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }
}
