using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Tsdm.UiTests.MainWindowTests))]

namespace Tsdm.UiTests;

public class MainWindowTests
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure(() => new DesktopApp(null, language: new Localizer(
                CultureInfo.GetCultureInfo("en"), viewResources: [LocalizationTests.FixtureStrings, DesktopApp.AppStrings])))
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());

    [AvaloniaFact]
    public void SH001_EmptyWindow_DisplaysOnlyTsdmBranding()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Assert.Contains(window.Title, new[] { "TSDM", "TSDM (Administrator)" });
            var text = window.GetVisualDescendants().OfType<Control>().SelectMany(control =>
                new[] { AutomationProperties.GetName(control), (control as TextBlock)?.Text,
                    (control as ContentControl)?.Content as string }).Append(window.Title);
            foreach (var value in text.OfType<string>())
            {
                foreach (var name in new[] { "Microsoft", "SQL Server Management Studio", "SSMS" })
                    Assert.DoesNotContain(name, value, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
