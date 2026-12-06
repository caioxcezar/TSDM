using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-004 §4 Parameter info tooltip: the call's declaration with the current parameter in bold, shown
/// above the caret line, with an overload counter when the function has several signatures.</summary>
internal sealed class ParameterInfoPopup
{
    private readonly Localizer _language;
    private readonly TextBlock _signature;
    private readonly TextBlock _overload;

    public ParameterInfoPopup(Localizer language, Control placementTarget)
    {
        _language = language;
        _signature = new TextBlock
        {
            Name = "ParameterInfoSignature",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 700
        };
        _signature.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("QuickInfoForegroundBrush"));
        _overload = new TextBlock
        {
            Name = "ParameterInfoOverload",
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false
        };
        _overload.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("QuickInfoForegroundBrush"));

        var container = new Border
        {
            Name = "ParameterInfoBorder",
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 3),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _overload, _signature } }
        };
        container.Bind(Border.BackgroundProperty, new DynamicResourceExtension("QuickInfoBackgroundBrush"));
        container.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("QuickInfoBorderBrush"));
        container.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ParameterInfoPopupName"));

        Popup = new Popup
        {
            Name = "ParameterInfoPopup",
            PlacementTarget = placementTarget,
            Placement = PlacementMode.TopEdgeAlignedLeft,
            IsLightDismissEnabled = false,
            IsHitTestVisible = false,
            ShouldUseOverlayLayer = true,
            Child = container
        };
    }

    public Popup Popup { get; }
    public bool IsOpen => Popup.IsOpen;
    public SqlParameterInfo? Info { get; private set; }

    /// <summary>Index of the overload on display.</summary>
    public int SignatureIndex { get; private set; }

    /// <summary>The declaration as plain text.</summary>
    public string Text => string.Concat(Segments.Select(s => s.Text));

    /// <summary>The parameter shown in bold, or null when the caret is past the last parameter.</summary>
    public string? CurrentParameter => Segments.FirstOrDefault(s => s.IsCurrent).Text;

    /// <summary>The overload counter (for example <c>1 of 2</c>), or null for a single signature.</summary>
    public string? OverloadText => _overload.IsVisible ? _overload.Text : null;

    private IReadOnlyList<SqlSignatureSegment> Segments { get; set; } = [];

    public void Show(SqlParameterInfo info, int signatureIndex, Rect anchor)
    {
        Info = info;
        SignatureIndex = Math.Clamp(signatureIndex, 0, info.Signatures.Count - 1);
        Segments = info.Signatures[SignatureIndex].Format(info.ArgumentIndex);

        var inlines = new InlineCollection();
        foreach (var segment in Segments)
        {
            var run = new Run(segment.Text);
            if (segment.IsCurrent)
                run.FontWeight = FontWeight.Bold;
            inlines.Add(run);
        }
        _signature.Inlines = inlines;

        _overload.IsVisible = info.Signatures.Count > 1;
        _overload.Text = _overload.IsVisible
            ? _language.Format("ParameterInfoOverload", SignatureIndex + 1, info.Signatures.Count)
            : null;

        Popup.PlacementRect = anchor;
        if (!Popup.IsOpen)
            Popup.IsOpen = true;
    }

    public void Hide()
    {
        Info = null;
        Segments = [];
        if (Popup.IsOpen)
            Popup.IsOpen = false;
    }
}
