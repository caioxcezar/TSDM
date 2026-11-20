using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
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

    [AvaloniaFact]
    public void SH001_FirstLaunchShowsDefaultSizeMenuStandardToolbarExplorerAndReady()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(new Size(1280, 800), window.ClientSize);
            Assert.Equal(800, window.MinWidth);
            Assert.Equal(500, window.MinHeight);
            var controls = window.GetVisualDescendants().OfType<Control>().ToArray();
            Assert.Contains(controls, control => control is Menu);
            Assert.Contains(controls, control => AutomationProperties.GetName(control) == "Standard toolbar");
            Assert.Contains(controls.OfType<TextBlock>(), text => text.Text == "Ready");
            var explorer = Assert.Single(controls.OfType<TreeView>());
            Assert.InRange(explorer.Bounds.Width, 290, 310);
            Assert.InRange(explorer.TranslatePoint(default, window)!.Value.X, 0, 5);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH001_ActiveDockDocumentUpdatesTitleOnSelectionModificationAndClose()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var product = window.Title;
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = host.Factory!;
            var dock = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, item => item.Id == "documents"));
            var query = new Document { Id = "query", Title = "SQLQuery1.sql" };
            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("srv01", "Sales", false));
            factory.AddDockable(dock, query);
            factory.SetActiveDockable(query);
            Assert.Equal($"SQLQuery1.sql - srv01.Sales - {product}", window.Title);

            query.SetValue(MainWindow.QueryTitleProperty, new QueryWindowTitle("srv01", "Sales", true));
            Assert.Equal($"SQLQuery1.sql - srv01.Sales* - {product}", window.Title);

            var other = new Document { Id = "other", Title = "Options" };
            factory.AddDockable(dock, other);
            factory.SetActiveDockable(other);
            Assert.Equal($"Options - {product}", window.Title);

            factory.RemoveDockable(other, collapse: true);
            factory.RemoveDockable(query, collapse: true);
            Assert.Equal(product, window.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SH001_WindowSizePositionAndMaximizedStateSurviveRestart(bool maximized)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
            var settings = new SettingsStore(paths, _ => { });
            var window = new MainWindow(settings: settings) { Width = 960, Height = 620 };
            window.Show();
            window.Position = new PixelPoint(64, 48);
            if (maximized)
                window.WindowState = WindowState.Maximized;
            window.Close();

            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(new WindowPlacement(960, 620, 64, 48, maximized),
                reloaded.Get(SettingsStore.MainWindowPlacement));
            var restored = new MainWindow(settings: reloaded);
            restored.Show();
            try
            {
                Assert.Equal(maximized ? WindowState.Maximized : WindowState.Normal, restored.WindowState);
                restored.WindowState = WindowState.Normal;
                Assert.Equal(new Size(960, 620), restored.ClientSize);
                Assert.Equal(new PixelPoint(64, 48), restored.Position);
            }
            finally { restored.Close(); }
        }
        finally { directory.Delete(recursive: true); }
    }
}
