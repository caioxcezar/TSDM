using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace Tsdm.App;

/// <summary>Pin toggle and close buttons displayed on document tabs in the document well
/// (SH-006 §4, §5; S-17).</summary>
public sealed class DocumentTabButtons : StackPanel
{
    private static readonly Geometry PinnedGeometry =
        Geometry.Parse("M4,1.5 H8 V3 L7,4 V6.5 L8.5,8 H3.5 L5,6.5 V4 L4,3 Z M6,8 V11");

    private static readonly Geometry UnpinnedGeometry =
        Geometry.Parse("M10.5,4 V8 H9 L8,7 H5.5 L4,8.5 V3.5 L5.5,5 H8 L9,4 Z M4,6 H1");

    private static readonly Geometry CloseGeometry =
        Geometry.Parse("M2,2 L8,8 M8,2 L2,8");

    public static readonly AttachedProperty<bool> TrackPinStateProperty =
        AvaloniaProperty.RegisterAttached<DocumentTabButtons, DocumentTabStripItem, bool>("TrackPinState");

    private readonly ToggleButton _pinButton;
    private readonly Avalonia.Controls.Shapes.Path _pinIcon;
    private readonly Button _closeButton;
    private IDockable? _dockable;

    static DocumentTabButtons()
    {
        TrackPinStateProperty.Changed.AddClassHandler<DocumentTabStripItem>((tab, args) =>
        {
            if (args.NewValue is not true)
                return;

            Document? current = null;

            void SyncClasses()
            {
                var isDoc = current != null && current is not ITool;
                tab.Classes.Set("isDocumentTab", isDoc);
                tab.Classes.Set("pinned", isDoc && MainWindow.GetIsDocumentPinned(current!));
            }

            void OnDocPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == MainWindow.IsDocumentPinnedProperty)
                    SyncClasses();
            }

            void Attach(Document? next)
            {
                if (current != null)
                    current.PropertyChanged -= OnDocPropertyChanged;
                current = next;
                if (current != null)
                    current.PropertyChanged += OnDocPropertyChanged;
                SyncClasses();
            }

            tab.DataContextChanged += (_, _) => Attach(tab.DataContext as Document);
            tab.AttachedToVisualTree += (_, _) => Attach(tab.DataContext as Document);
            tab.DetachedFromVisualTree += (_, _) => Attach(null);
            Attach(tab.DataContext as Document);
        });
    }

    public static bool GetTrackPinState(DocumentTabStripItem tab) =>
        tab.GetValue(TrackPinStateProperty);

    public static void SetTrackPinState(DocumentTabStripItem tab, bool value) =>
        tab.SetValue(TrackPinStateProperty, value);

    public DocumentTabButtons()
    {
        Orientation = Avalonia.Layout.Orientation.Horizontal;
        Spacing = 2;
        VerticalAlignment = VerticalAlignment.Center;

        _pinIcon = new Avalonia.Controls.Shapes.Path
        {
            Data = UnpinnedGeometry,
            Width = 11,
            Height = 11,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.1,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };
        _pinButton = new ToggleButton
        {
            Name = "PART_TabPinButton",
            Content = _pinIcon,
            Focusable = false,
            Padding = new Thickness(2),
            MinWidth = 18,
            MinHeight = 18,
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center
        };
        _pinButton.Classes.Add("documentTabPinButton");
        var pinTip = new LocExtension("TogglePinStatus");
        _pinButton.Bind(AutomationProperties.NameProperty, pinTip.ProvideValue());
        _pinButton.Bind(ToolTip.TipProperty, pinTip.ProvideValue());
        _pinButton.Click += OnPinClick;

        var closeIcon = new Avalonia.Controls.Shapes.Path
        {
            Name = "PART_ClosePath",
            Data = CloseGeometry,
            Width = 9,
            Height = 9,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.4,
            StrokeLineCap = PenLineCap.Round
        };
        _closeButton = new Button
        {
            Name = "PART_TabCloseButton",
            Content = closeIcon,
            Focusable = false,
            Padding = new Thickness(2),
            MinWidth = 18,
            MinHeight = 18,
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center
        };
        _closeButton.Classes.Add("documentTabCloseButton");
        var closeTip = new LocExtension("TabCloseTooltip");
        _closeButton.Bind(AutomationProperties.NameProperty, closeTip.ProvideValue());
        _closeButton.Bind(ToolTip.TipProperty, closeTip.ProvideValue());
        _closeButton.Click += OnCloseClick;

        Children.Add(_pinButton);
        Children.Add(_closeButton);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Attach(DataContext as IDockable);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Attach(DataContext as IDockable);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Attach(null);
    }

    private void Attach(IDockable? next)
    {
        if (ReferenceEquals(_dockable, next))
        {
            SyncState();
            return;
        }
        if (_dockable is AvaloniaObject oldObject)
            oldObject.PropertyChanged -= OnDockablePropertyChanged;
        _dockable = next;
        if (_dockable is AvaloniaObject newObject)
            newObject.PropertyChanged += OnDockablePropertyChanged;
        SyncState();
    }

    private void OnDockablePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MainWindow.IsDocumentPinnedProperty ||
            e.Property == Dock.Model.Avalonia.Core.DockableBase.CanCloseProperty)
        {
            SyncState();
        }
    }

    private void SyncState()
    {
        var isPinned = _dockable is Document doc && doc is not ITool && MainWindow.GetIsDocumentPinned(doc);
        _pinButton.IsChecked = isPinned;
        _pinButton.Classes.Set("pinned", isPinned);
        _pinIcon.Data = isPinned ? PinnedGeometry : UnpinnedGeometry;
        _closeButton.Classes.Set("canClose", _dockable?.CanClose == true);
    }

    private void OnPinClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_dockable is Document { Factory: ShellDockFactory factory } document && document is not ITool)
            factory.InvokeDocumentCommand("PinTab", document);
        SyncState();
        e.Handled = true;
    }

    private void OnCloseClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_dockable is { CanClose: true } dockable)
            dockable.Owner?.Factory?.CloseDockable(dockable);
        e.Handled = true;
    }
}
