using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>S-40: the TSDM license, read from the copy embedded in the app so it opens offline.</summary>
internal sealed class LicenseWindow : Window
{
    /// <summary>The manifest name of the repository's LICENSE file (see Tsdm.App.csproj).</summary>
    internal const string ResourceName = "Tsdm.App.LICENSE.txt";

    public LicenseWindow(Localizer language)
    {
        Bind(TitleProperty, LocExtension.Bind(language, "LicenseTitle"));
        Width = 640;
        Height = 560;
        MinWidth = 400;
        MinHeight = 300;
        CanMinimize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var text = new TextBox
        {
            Name = "LicenseText",
            Text = LicenseText,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("avares://Tsdm.App/Assets/Fonts/CascadiaMono#Cascadia Mono")
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(text, ScrollBarVisibility.Auto);
        text.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "LicenseTitle"));

        var close = new Button
        {
            Name = "LicenseClose",
            IsDefault = true,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        close.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "LicenseClose"));
        close.Click += (_, _) => Close();

        var layout = new DockPanel { Margin = new Avalonia.Thickness(12) };
        DockPanel.SetDock(close, Avalonia.Controls.Dock.Bottom);
        close.Margin = new Avalonia.Thickness(0, 12, 0, 0);
        layout.Children.Add(close);
        layout.Children.Add(text);
        Content = layout;
    }

    /// <summary>The license text exactly as shipped in the repository's LICENSE file.</summary>
    internal static string LicenseText
    {
        get
        {
            using var stream = typeof(LicenseWindow).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"The {ResourceName} resource is missing.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
