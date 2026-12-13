using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>QE-004 §4 Quick info tooltip: one line such as <c>column Name(nvarchar(50), not null)</c> in a
/// pale-yellow pop-up below the hovered identifier.</summary>
internal sealed class QuickInfoPopup
{
    private readonly Localizer _language;
    private readonly TextBlock _text;

    public QuickInfoPopup(Localizer language, Control placementTarget)
    {
        _language = language;
        _text = new TextBlock
        {
            Name = "QuickInfoText",
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 600
        };
        _text.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("QuickInfoForegroundBrush"));

        var container = new Border
        {
            Name = "QuickInfoBorder",
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 3),
            Child = _text
        };
        container.Bind(Border.BackgroundProperty, new DynamicResourceExtension("QuickInfoBackgroundBrush"));
        container.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("QuickInfoBorderBrush"));
        container.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QuickInfoPopupName"));

        Popup = new Popup
        {
            Name = "QuickInfoPopup",
            PlacementTarget = placementTarget,
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            IsLightDismissEnabled = false,
            IsHitTestVisible = false,
            ShouldUseOverlayLayer = true,
            Child = container
        };
    }

    public Popup Popup { get; }
    public bool IsOpen => Popup.IsOpen;
    public string? Text => _text.Text;
    public SqlQuickInfo? Info { get; private set; }

    internal SqlSyntaxDiagnostic? Diagnostic { get; private set; }

    internal bool ContainsOffset(int offset) =>
        Info is { } info && offset >= info.Start && offset < info.Start + info.Length ||
        Diagnostic is { } diagnostic && offset >= diagnostic.Start && offset < diagnostic.Start + diagnostic.Length;

    internal void ShowDiagnostic(SqlSyntaxDiagnostic diagnostic, Rect anchor)
    {
        Diagnostic = diagnostic;
        Info = null;
        ShowText(diagnostic.Message, anchor);
    }

    public void Show(SqlQuickInfo info, Rect anchor)
    {
        Diagnostic = null;
        Info = info;
        ShowText(Format(_language, info), anchor);
    }

    private void ShowText(string text, Rect anchor)
    {
        _text.Text = text;
        Popup.PlacementRect = anchor;
        if (!Popup.IsOpen)
            Popup.IsOpen = true;
    }

    public void Hide()
    {
        Diagnostic = null;
        Info = null;
        if (Popup.IsOpen)
            Popup.IsOpen = false;
    }

    /// <summary>Composes the tooltip line from resources (QE-004 §7 Quick info examples).</summary>
    internal static string Format(Localizer language, SqlQuickInfo info) => info.Kind switch
    {
        SqlQuickInfoKind.Column when info.DataType != null && info.IsNullable is { } nullable =>
            language.Format("QuickInfoColumnTyped", info.Name, info.DataType,
                language[nullable ? "QuickInfoNull" : "QuickInfoNotNull"]),
        SqlQuickInfoKind.Column when info.DataType != null =>
            language.Format("QuickInfoColumnTypeOnly", info.Name, info.DataType),
        SqlQuickInfoKind.Column => language.Format("QuickInfoColumn", info.Name),
        SqlQuickInfoKind.Table => language.Format("QuickInfoTable", info.Name),
        SqlQuickInfoKind.View => language.Format("QuickInfoView", info.Name),
        SqlQuickInfoKind.Synonym => language.Format("QuickInfoSynonym", info.Name),
        SqlQuickInfoKind.Procedure => language.Format("QuickInfoProcedure", info.Name + info.DataType),
        SqlQuickInfoKind.Function => language.Format("QuickInfoFunction", info.Name + info.DataType),
        SqlQuickInfoKind.Schema => language.Format("QuickInfoSchema", info.Name),
        SqlQuickInfoKind.Database => language.Format("QuickInfoDatabase", info.Name),
        SqlQuickInfoKind.Variable => language.Format("QuickInfoVariable", info.Name, info.DataType ?? string.Empty),
        _ => info.Name
    };
}
