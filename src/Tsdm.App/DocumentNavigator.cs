using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class DocumentNavigator : Border
{
    private readonly ListBox _files;
    private readonly ListBox _tools;
    private readonly Grid _adorner;
    private readonly TextBlock _confirmHint;
    private AdornerLayer? _layer;
    private Window? _window;
    private Action<Document>? _activate;
    private bool _confirmOnControlRelease;

    public DocumentNavigator(Localizer language)
    {
        IsVisible = false;
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        MaxWidth = 560;
        MinWidth = 360;
        Margin = new Thickness(12);
        Padding = new Thickness(12);
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(4);
        Bind(BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        Bind(BorderBrushProperty, new DynamicResourceExtension("AccentBrush"));

        _tools = CreateList("NavigatorActiveToolWindows");
        _files = CreateList("ActiveFiles");
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*"), ColumnSpacing = 12 };
        columns.Children.Add(CreateColumn(_tools, "NavigatorActiveToolWindows"));
        var filesColumn = CreateColumn(_files, "ActiveFiles");
        Grid.SetColumn(filesColumn, 1);
        columns.Children.Add(filesColumn);
        _confirmHint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _confirmHint.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "NavigatorConfirmHint"));
        Child = new StackPanel { Spacing = 6, Children = { columns, _confirmHint } };
        _adorner = new Grid { IsHitTestVisible = false, Children = { this } };

        ListBox CreateList(string caption)
        {
            var list = new ListBox { Focusable = false, MinHeight = 100, MaxHeight = 300 };
            list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, caption));
            return list;
        }

        StackPanel CreateColumn(ListBox list, string caption)
        {
            var heading = new TextBlock { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            heading.Bind(TextBlock.TextProperty, LocExtension.Bind(language, caption));
            return new StackPanel { Spacing = 6, Children = { heading, list } };
        }
    }

    internal bool TryAttach(Window window, Action<Document> activate)
    {
        if (_window == window)
            return true;

        Dismiss();
        var anchor = window.Presenter ?? window.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault();
        if (anchor == null || AdornerLayer.GetAdornerLayer(anchor) is not { } layer)
            return false;

        _window = window;
        _layer = layer;
        _activate = activate;
        AdornerLayer.SetAdornedElement(_adorner, anchor);
        layer.Children.Add(_adorner);
        window.AddHandler(KeyUpEvent, ReleaseControl, RoutingStrategies.Tunnel);
        window.AddHandler<PointerPressedEventArgs>(PointerPressedEvent, DismissOnInput, RoutingStrategies.Tunnel);
        window.Deactivated += DismissOnInput;
        window.Closed += DismissOnInput;
        return true;
    }

    private void ReleaseControl(object? sender, KeyEventArgs e)
    {
        if (_confirmOnControlRelease && e.Key is (Key.LeftCtrl or Key.RightCtrl))
            Confirm();
    }

    internal bool ConfirmOnEnter()
    {
        if (_confirmOnControlRelease)
            return false;

        Confirm();
        return true;
    }

    private void Confirm()
    {
        var target = SelectedDocument;
        var activate = _activate;
        Dismiss();
        if (target != null)
            activate?.Invoke(target);
    }

    private void DismissOnInput(object? sender, EventArgs e) => Dismiss();

    internal Document? SelectedDocument => (_files.SelectedItem as ListBoxItem)?.Tag as Document;

    internal void Step(IReadOnlyList<Document> files, IEnumerable<ITool> tools, Document? active, int delta, bool confirmOnControlRelease)
    {
        _confirmOnControlRelease = confirmOnControlRelease;
        _confirmHint.IsVisible = !confirmOnControlRelease;
        var selected = IsVisible ? SelectedDocument : active;
        _tools.ItemsSource = tools.Select(CreateItem).ToArray();
        _files.ItemsSource = files.Select(CreateItem).ToArray();
        var current = -1;
        for (var i = 0; i < files.Count; i++)
        {
            if (ReferenceEquals(files[i], selected))
            {
                current = i;
                break;
            }
        }

        IsVisible = true;
        var next = current < 0 ? 0 : (current + delta + files.Count) % files.Count;
        _files.SelectedIndex = next;
        _files.ScrollIntoView(next);
    }

    internal void Dismiss()
    {
        if (_window is not { } window)
            return;

        _window = null;
        _activate = null;
        window.RemoveHandler(KeyUpEvent, ReleaseControl);
        window.RemoveHandler<PointerPressedEventArgs>(PointerPressedEvent, DismissOnInput);
        window.Deactivated -= DismissOnInput;
        window.Closed -= DismissOnInput;
        IsVisible = false;
        _files.ItemsSource = null;
        _tools.ItemsSource = null;
        _layer?.Children.Remove(_adorner);
        AdornerLayer.SetAdornedElement(_adorner, null);
        _layer = null;
    }

    private static ListBoxItem CreateItem(IDockable dockable)
    {
        var title = new TextBlock { Text = dockable.Title, TextTrimming = TextTrimming.CharacterEllipsis };
        var item = new ListBoxItem { Content = title, Tag = dockable, Focusable = false };
        AutomationProperties.SetName(item, dockable.Title);
        return item;
    }
}
