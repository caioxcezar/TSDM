using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>P2-007 §4 inline snippet picker: <c>Insert Snippet: Folder &gt; filter</c> above a list of
/// folders or snippets, positioned below the caret. It renders a <see cref="CodeSnippetPicker"/>;
/// keyboard focus stays in the editor, which forwards keys and typed text.</summary>
internal sealed class SnippetPickerPopup
{
    private const double RowHeight = 22;
    private const int MaxVisibleRows = 9;

    // Original line-art icons: a folder and a page with a folded corner.
    private static readonly Geometry FolderIcon = Geometry.Parse("M1.5,3.5 H6 L7.5,5 H14.5 V13.5 H1.5 Z");
    private static readonly Geometry SnippetIcon = Geometry.Parse("M3.5,1.5 H10 L12.5,4 V14.5 H3.5 Z M10,1.5 V4 H12.5 M5.5,7.5 H10.5 M5.5,10 H10.5");

    private readonly ListBox _list;
    private readonly TextBlock _breadcrumb;
    private readonly TextBlock _filter;
    private readonly TextBlock _prompt;
    private readonly Localizer _language;
    private CodeSnippetPicker? _picker;
    private bool _syncing;

    public SnippetPickerPopup(Localizer language, Control placementTarget)
    {
        _language = language;
        var prompt = new TextBlock { Name = "SnippetPickerPromptText", VerticalAlignment = VerticalAlignment.Center };
        prompt.Text = language["SnippetPickerPrompt"];
        _prompt = prompt;
        _breadcrumb = new TextBlock { Name = "SnippetPickerBreadcrumb", VerticalAlignment = VerticalAlignment.Center };
        _filter = new TextBlock { Name = "SnippetPickerFilter", VerticalAlignment = VerticalAlignment.Center };
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(6, 3),
            Children = { prompt, _breadcrumb, _filter }
        };

        _list = new ListBox
        {
            Name = "SnippetPickerList",
            Focusable = false,
            SelectionMode = SelectionMode.Single,
            MaxHeight = MaxVisibleRows * RowHeight + 4,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2),
            ItemTemplate = new FuncDataTemplate<CodeSnippetPickerItem>((item, _) => BuildRow(item))
        };
        _list.Bind(TemplatedControl.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SnippetPickerName"));
        _list.Styles.Add(BuildItemStyle());
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _picker != null && _list.SelectedIndex >= 0)
                _picker.Select(_list.SelectedIndex);
        };
        _list.DoubleTapped += (_, e) =>
        {
            e.Handled = true;
            ItemActivated?.Invoke(this, EventArgs.Empty);
        };

        var panel = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        panel.Children.Add(header);
        panel.Children.Add(_list);

        var container = new Border
        {
            Name = "SnippetPickerBorder",
            MinWidth = 250,
            MaxWidth = 500,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Child = panel
        };
        container.Bind(Border.BackgroundProperty, new DynamicResourceExtension("SurfaceBrush"));
        container.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        Popup = new Popup
        {
            Name = "SnippetPickerPopup",
            PlacementTarget = placementTarget,
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            IsLightDismissEnabled = false,
            ShouldUseOverlayLayer = true,
            Child = container
        };
    }

    public Popup Popup { get; }
    public ListBox ListBox => _list;
    public bool IsOpen => Popup.IsOpen;
    public string BreadcrumbText => _breadcrumb.Text ?? string.Empty;
    public string FilterText => _filter.Text ?? string.Empty;

    /// <summary>Raised when an item is double-clicked.</summary>
    public event EventHandler? ItemActivated;

    public void Show(CodeSnippetPicker picker, Rect caretRect)
    {
        if (_picker != null)
            _picker.Changed -= OnPickerChanged;
        _picker = picker;
        _picker.Changed += OnPickerChanged;
        Sync();
        Popup.PlacementRect = caretRect;
        if (!Popup.IsOpen)
            Popup.IsOpen = true;
    }

    public void Hide()
    {
        if (_picker != null)
            _picker.Changed -= OnPickerChanged;
        _picker = null;
        if (Popup.IsOpen)
            Popup.IsOpen = false;
        _list.ItemsSource = null;
    }

    private void OnPickerChanged(object? sender, EventArgs e) => Sync();

    private void Sync()
    {
        if (_picker is not { } picker)
            return;
        _syncing = true;
        try
        {
            // P2-007 §6: the same popup reads "Insert Snippet:" or "Surround With:".
            _prompt.Text = _language[picker.IsSurroundWith ? "SnippetSurroundPrompt" : "SnippetPickerPrompt"];
            _breadcrumb.Text = picker.Breadcrumb;
            _filter.Text = picker.Filter;
            if (!ReferenceEquals(_list.ItemsSource, picker.Items))
                _list.ItemsSource = picker.Items;
            _list.SelectedIndex = picker.SelectedIndex;
            if (picker.SelectedItem is { } selected)
                _list.ScrollIntoView(selected);
        }
        finally
        {
            _syncing = false;
        }
    }

    private static Control BuildRow(CodeSnippetPickerItem? item)
    {
        if (item == null)
            return new TextBlock();

        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = item.IsFolder ? FolderIcon : SnippetIcon,
            Width = 16,
            Height = 16,
            StrokeThickness = 1,
            Stretch = Stretch.None,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.Bind(Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        var label = new TextBlock
        {
            Text = item.Label,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { icon, label }
        };
        AutomationProperties.SetName(row, item.Label);
        if (item.Snippet is { Description.Length: > 0 } snippet)
            ToolTip.SetTip(row, snippet.Description);
        return row;
    }

    private static Style BuildItemStyle()
    {
        var style = new Style(x => x.OfType<ListBoxItem>());
        style.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(6, 2)));
        style.Setters.Add(new Setter(Layoutable.MinHeightProperty, RowHeight));
        style.Setters.Add(new Setter(InputElement.FocusableProperty, false));
        return style;
    }
}
