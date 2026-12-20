using Avalonia;
using Avalonia.Controls;

namespace Tsdm.App;

/// <summary>
/// 32×32 execution plan operator icon that follows the effective theme (P2-001 §4): the light or dark
/// artwork is chosen from <see cref="StyledElement.ActualThemeVariant"/> and swapped when it changes.
/// </summary>
internal sealed class ExecutionPlanOperatorIconImage : Image
{
    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<ExecutionPlanOperatorIconImage, string?>(nameof(IconKey));

    public ExecutionPlanOperatorIconImage()
    {
        Width = ExecutionPlanIconAssets.IconSize;
        Height = ExecutionPlanIconAssets.IconSize;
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

    private void UpdateSource() => Source = ExecutionPlanIconAssets.ImageForKey(IconKey, ActualThemeVariant);
}
