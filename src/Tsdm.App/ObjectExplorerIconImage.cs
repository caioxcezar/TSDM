using Avalonia;
using Avalonia.Controls;

namespace Tsdm.App;

/// <summary>
/// 16×16 Object Explorer icon that follows the effective theme (OE-003 §4): the light or dark
/// artwork is chosen from <see cref="StyledElement.ActualThemeVariant"/> and swapped when it changes.
/// </summary>
internal sealed class ObjectExplorerIconImage : Image
{
    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<ObjectExplorerIconImage, string?>(nameof(IconKey));

    public ObjectExplorerIconImage()
    {
        Width = 16;
        Height = 16;
        ActualThemeVariantChanged += (_, _) =>
        {
            if (IconKey is not null || Source is not null)
                UpdateSource();
        };
    }

    public string? IconKey
    {
        get => GetValue(IconKeyProperty);
        set => SetValue(IconKeyProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Image);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IconKey is not null || Source is not null)
            UpdateSource();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconKeyProperty)
            UpdateSource();
    }

    private void UpdateSource() => Source = ObjectExplorerIconAssets.ImageForKey(IconKey, ActualThemeVariant);
}
