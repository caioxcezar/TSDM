using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The non-modal "TSDM &lt;version&gt; is available." bar above the status bar (S-38 rule 2),
/// with View release, Skip this version and Dismiss.</summary>
internal sealed class UpdateNoticeBar : Border
{
    private readonly Localizer _language;
    private readonly TextBlock _message = new() { Name = "UpdateNoticeText", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private UpdateNotice? _notice;

    public UpdateNoticeBar(Localizer language, Action<UpdateNotice> skip, Action<Uri> openPage)
    {
        _language = language;
        Name = "UpdateNotice";
        IsVisible = false;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Padding = new Thickness(8, 4);
        Bind(BackgroundProperty, new DynamicResourceExtension("InfoBannerBackgroundBrush"));
        Bind(BorderBrushProperty, new DynamicResourceExtension("InfoBannerBorderBrush"));
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);

        var view = CreateButton("UpdateNoticeView", "UpdateNoticeViewRelease", () =>
        {
            if (_notice is { } notice)
                openPage(notice.Page);
        });
        var skipButton = CreateButton("UpdateNoticeSkip", "UpdateNoticeSkipVersion", () =>
        {
            if (_notice is { } notice)
                skip(notice);
            Hide();
        });
        var dismiss = CreateButton("UpdateNoticeDismiss", "UpdateNoticeDismiss", Hide);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { view, skipButton, dismiss } };
        var layout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        layout.Children.Add(buttons);
        layout.Children.Add(_message);
        Child = layout;

        language.PropertyChanged += (_, _) => UpdateText();
    }

    public UpdateNotice? Notice => _notice;

    public void Show(UpdateNotice notice)
    {
        _notice = notice;
        UpdateText();
        IsVisible = true;
    }

    public void Hide() => IsVisible = false;

    private void UpdateText()
    {
        if (_notice is { } notice)
        {
            _message.Text = _language.Format("UpdateNoticeAvailable", notice.Version);
            AutomationProperties.SetName(this, _message.Text);
        }
    }

    private Button CreateButton(string name, string key, Action click)
    {
        var button = new Button { Name = name, Padding = new Thickness(8, 2) };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => click();
        return button;
    }
}
