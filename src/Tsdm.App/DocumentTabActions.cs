using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Dock.Model.Avalonia.Controls;

namespace Tsdm.App;

public sealed class DocumentTabActions : StackPanel
{
    public static readonly AttachedProperty<bool> UseDocumentTooltipProperty =
        AvaloniaProperty.RegisterAttached<DocumentTabActions, Control, bool>("UseDocumentTooltip");

    static DocumentTabActions()
    {
        UseDocumentTooltipProperty.Changed.AddClassHandler<Control>((control, args) =>
        {
            if (args.NewValue is not true)
                return;
            Document? current = null;
            void UpdateTip() => ToolTip.SetTip(control, current == null
                ? null
                : MainWindow.GetDocumentTooltip(current) is { Length: > 0 } path ? path : current.Title);
            void OnDocumentPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == MainWindow.DocumentTooltipProperty || e.Property == Document.TitleProperty)
                    UpdateTip();
            }
            void Attach(Document? next)
            {
                if (current != null)
                    current.PropertyChanged -= OnDocumentPropertyChanged;
                current = next;
                if (current != null)
                    current.PropertyChanged += OnDocumentPropertyChanged;
                UpdateTip();
            }
            control.DataContextChanged += (_, _) => Attach(control.DataContext as Document);
            control.DetachedFromVisualTree += (_, _) => Attach(null);
            control.AttachedToVisualTree += (_, _) => Attach(control.DataContext as Document);
            Attach(control.DataContext as Document);
        });
    }

    public static bool GetUseDocumentTooltip(Control control) => control.GetValue(UseDocumentTooltipProperty);

    public static void SetUseDocumentTooltip(Control control, bool value) =>
        control.SetValue(UseDocumentTooltipProperty, value);
    public DocumentTabActions()
    {
        Orientation = Orientation.Horizontal;
        var files = AddMenu("ActiveFiles", "M3,8 A1,1 0 1 0 5,8 A1,1 0 1 0 3,8 M7,8 A1,1 0 1 0 9,8 A1,1 0 1 0 7,8 M11,8 A1,1 0 1 0 13,8 A1,1 0 1 0 11,8",
            PopulateFiles);
        AddMenu("TabLayoutSettings", "M6,2 L10,2 L10,4 L12,5 L14,4 L16,8 L14,9 L14,11 L16,12 L14,16 L12,15 L10,16 L10,18 L6,18 L6,16 L4,15 L2,16 L0,12 L2,11 L2,9 L0,8 L2,4 L4,5 L6,4 Z M8,7 A3,3 0 1 0 8,13 A3,3 0 1 0 8,7",
            PopulateSettings);
        files.Bind(IsEnabledProperty, new Binding("VisibleDockables.Count")
        {
            Converter = new FuncValueConverter<int, bool>(count => count > 0),
            FallbackValue = false
        });
    }

    private Button AddMenu(string key, string geometry, Action<MenuFlyout, DocumentDock, ShellDockFactory> populate)
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform
        };
        var button = new Button { Content = icon, Flyout = flyout, Padding = new Thickness(6, 3) };
        icon.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, button.GetObservable(Button.ForegroundProperty));
        var label = new LocExtension(key);
        button.Bind(AutomationProperties.NameProperty, label.ProvideValue());
        button.Bind(ToolTip.TipProperty, label.ProvideValue());
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            if (DataContext is DocumentDock { Factory: ShellDockFactory factory } dock)
                populate(flyout, dock, factory);
        };
        Children.Add(button);
        return button;
    }

    private static void PopulateFiles(MenuFlyout flyout, DocumentDock dock, ShellDockFactory factory)
    {
        foreach (var document in (dock.VisibleDockables ?? []).OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new MenuItem
            {
                Header = new TextBlock { Text = document.Title },
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = document == dock.ActiveDockable
            };
            item.Click += (_, _) =>
            {
                factory.SetActiveDockable(document);
                factory.SetFocusedDockable(dock, document);
                if (document is Document { Content: QueryDocumentView { ActiveEditor: var editor } })
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => editor.TextArea.Focus());
            };
            flyout.Items.Add(item);
        }
    }

    private static void PopulateSettings(MenuFlyout flyout, DocumentDock dock, ShellDockFactory factory)
    {
        var item = new MenuItem { ToggleType = MenuItemToggleType.CheckBox, IsChecked = factory.InsertNewTabsToRight };
        item.Bind(MenuItem.HeaderProperty, factory.Localize("InsertNewTabsToRight"));
        item.Click += (_, _) =>
        {
            factory.InsertNewTabsToRight = !factory.InsertNewTabsToRight;
            item.IsChecked = factory.InsertNewTabsToRight;
        };
        flyout.Items.Add(item);
    }
}
