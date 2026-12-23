using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class OptionsDocumentTests
{
    [AvaloniaFact]
    public void DLG010_01_ToolsOptionsOpensDocumentTabWithRequiredControlsAndTreeGroups()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("Options", tab.Title);
            var view = Assert.IsType<OptionsDocumentView>(tab.Content);

            Assert.Equal("Search Settings", view.SearchBox.PlaceholderText);
            Assert.Contains("All Settings", view.FilterCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.Contains("user", view.AppliesToCombo.Items.Cast<object>().Select(item => item.ToString()));
            Assert.Equal("Edit user settings as JSON", view.EditJsonButton.Content);

            var rootItem = Assert.Single(view.CategoryTree.ItemsSource!.Cast<TreeViewItem>());
            Assert.Equal("All Settings", rootItem.Header);
            var groupTitles = rootItem.ItemsSource!.Cast<TreeViewItem>().Select(item => item.Header?.ToString() ?? string.Empty).ToArray();
            Assert.Equal(
                [
                    "Environment",
                    "Text Editor",
                    "Query Execution",
                    "Query Results",
                    "Object Explorer",
                    "Designers",
                    "Connection Dialog",
                    "Output Window",
                    "SQL Formatter"
                ],
                groupTitles);

            // Opening Options again activates the same tab instead of opening a duplicate.
            window.Commands["Options"].Execute(null);
            Update(window);
            Assert.Single(dock.VisibleDockables!.OfType<Document>(), doc => doc.Id == "options");
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void S41_LanguagePickerSwitchesOpenWindowsAtOnceAndFollowsResets()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var running = Assert.IsType<DesktopApp>(Application.Current);
        var previous = running.Language.Culture.Name;
        // An app with real settings, sharing the running app's Localizer so its windows follow along.
        var app = new DesktopApp(settings, language: running.Language);
        app.Initialize();
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);
            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            view.SelectCategory(OptionsCatalog.EnvironmentInternationalSettingsId);
            Update(window);

            ComboBox Picker() => view.GetVisualDescendants().OfType<ComboBox>()
                .Single(box => box.Name == $"Setting_{SettingsStore.Language.Key}");
            string FileMenu() => (string)window.GetVisualDescendants().OfType<Menu>().First()
                .Items.Cast<MenuItem>().Single(item => item.Name == "FileMenu").Header!;
            string? uiCulture = null;
            void Settle()
            {
                Update(window);
                // Core messages read CurrentUICulture, so the change must outlive the dispatcher job that made it.
                Dispatcher.UIThread.Post(() => uiCulture = CultureInfo.CurrentUICulture.Name);
                Update(window);
            }

            Assert.Equal("Use system setting", Picker().SelectedItem!.ToString());
            Assert.Equal("_File", FileMenu());

            Picker().Focus();
            Picker().SelectedIndex = 2;
            Settle();
            Assert.Equal("_Arquivo", FileMenu());
            Assert.Equal("pt-BR", uiCulture);
            Assert.Equal("Português (Brasil)", Picker().SelectedItem!.ToString());
            Assert.EndsWith("Configurações Internacionais", view.BreadcrumbText, StringComparison.Ordinal);
            Assert.True(Picker().IsKeyboardFocusWithin);

            var restarted = new SettingsStore(paths, _ => { });
            restarted.Reload();
            Assert.Equal("pt-BR", restarted.Get(SettingsStore.Language));

            var gear = view.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == $"Gear_{SettingsStore.Language.Key}");
            Assert.Single(Assert.IsType<MenuFlyout>(gear.Flyout).Items.OfType<MenuItem>())
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle();
            Assert.Equal("_File", FileMenu());
            Assert.Equal("en", uiCulture);
            Assert.Equal(0, Picker().SelectedIndex);

            settings.SaveRawJson("""{ "environment.language": "pt-BR" }""");
            Settle();
            Assert.Equal("_Arquivo", FileMenu());
            Assert.Equal(2, Picker().SelectedIndex);

            settings.ResetAll();
            Settle();
            Assert.Equal("_File", FileMenu());
        }
        finally
        {
            window.Close();
            running.SelectLanguage(previous);
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_03_ChangingSettingAppliesImmediatelyAndSurvivesRestart()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        settings.Reload();

        var firstWindow = new MainWindow(settings: settings);
        firstWindow.Show();
        try
        {
            Assert.True(firstWindow.StatusBar.IsVisible);
            firstWindow.Commands["Options"].Execute(null);
            Update(firstWindow);

            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(firstWindow).ActiveDockable).Content);
            var showStatusBar = view.GetVisualDescendants().OfType<CheckBox>()
                .Single(box => box.Name == $"Setting_{SettingsStore.ShowStatusBar.Key}");
            Assert.True(showStatusBar.IsChecked);

            // Reset menu item is disabled while at default value.
            var gearButton = view.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == $"Gear_{SettingsStore.ShowStatusBar.Key}");
            var resetItem = Assert.Single(Assert.IsType<MenuFlyout>(gearButton.Flyout).Items.OfType<MenuItem>());
            Assert.False(resetItem.IsEnabled);

            // Toggling takes effect immediately without pressing any OK button.
            showStatusBar.IsChecked = false;
            Update(firstWindow);
            Assert.False(firstWindow.StatusBar.IsVisible);
            Assert.True(resetItem.IsEnabled);
        }
        finally
        {
            firstWindow.Close();
        }

        // Simulate restart with a fresh SettingsStore reading the same settings.json.
        var restartedSettings = new SettingsStore(paths, _ => { });
        restartedSettings.Reload();
        var secondWindow = new MainWindow(settings: restartedSettings);
        secondWindow.Show();
        try
        {
            Assert.False(secondWindow.StatusBar.IsVisible);
            secondWindow.Commands["Options"].Execute(null);
            Update(secondWindow);

            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(secondWindow).ActiveDockable).Content);
            var showStatusBar = view.GetVisualDescendants().OfType<CheckBox>()
                .Single(box => box.Name == $"Setting_{SettingsStore.ShowStatusBar.Key}");
            Assert.False(showStatusBar.IsChecked);

            // Gear menu Reset property to default value restores default immediately.
            var gearButton = view.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == $"Gear_{SettingsStore.ShowStatusBar.Key}");
            var resetItem = Assert.Single(Assert.IsType<MenuFlyout>(gearButton.Flyout).Items.OfType<MenuItem>());
            Assert.True(resetItem.IsEnabled);
            resetItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Update(secondWindow);
            Assert.True(showStatusBar.IsChecked);
            Assert.True(secondWindow.StatusBar.IsVisible);
            Assert.False(resetItem.IsEnabled);
        }
        finally
        {
            secondWindow.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG010_04_EditUserSettingsAsJsonUpdatesOptionsPageOnSave()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        settings.Reload();

        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var optionsTab = Assert.IsType<Document>(dock.ActiveDockable);
            var optionsView = Assert.IsType<OptionsDocumentView>(optionsTab.Content);
            var showStatusBar = optionsView.GetVisualDescendants().OfType<CheckBox>()
                .Single(box => box.Name == $"Setting_{SettingsStore.ShowStatusBar.Key}");
            Assert.True(showStatusBar.IsChecked);

            optionsView.EditJsonButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            var jsonTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("settings.json", jsonTab.Title);
            var jsonEditor = Assert.IsType<SettingsJsonEditor>(jsonTab.Content);

            jsonEditor.Text = """{"environment.showStatusBar": false}""";
            Update(window);
            Assert.True(jsonTab.IsModified);

            Assert.True(await jsonEditor.SaveAsync());
            Update(window);

            Assert.False(jsonTab.IsModified);
            Assert.False(window.StatusBar.IsVisible);
            Assert.False(showStatusBar.IsChecked);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_12_TypingFontInSearchBoxNarrowsTreeToFontsAndColors()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            view.SearchBox.Text = "font";
            Update(window);

            var rootItem = Assert.Single(view.CategoryTree.ItemsSource!.Cast<TreeViewItem>());
            var envItem = Assert.Single(rootItem.ItemsSource!.Cast<TreeViewItem>());
            Assert.Equal("Environment", envItem.Header);
            var fontsItem = Assert.Single(envItem.ItemsSource!.Cast<TreeViewItem>());
            Assert.Equal("Fonts and Colors", fontsItem.Header);
            Assert.Equal("Search results for 'font'", view.BreadcrumbText);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_13_NoOptionsPageMentionsPowerShellCloudServicesOrCompanionTool()
    {
        var language = new Localizer(CultureInfo.GetCultureInfo("en-US"), viewResources: DesktopApp.AppStrings);
        var forbidden = new[] { "powershell", "azure", "cloud", "ssms", "management studio", "data studio", "copilot" };

        foreach (var category in OptionsCatalog.EnumerateAllCategories(OptionsCatalog.BuildDefault()))
        {
            var title = language[category.TitleKey];
            AssertNoForbiddenTerms(title, category.Id, forbidden);

            foreach (var setting in category.Settings)
            {
                AssertNoForbiddenTerms(language[setting.LabelKey], setting.Key, forbidden);
                if (setting.DescriptionKey != null)
                    AssertNoForbiddenTerms(language[setting.DescriptionKey], setting.Key, forbidden);
                foreach (var choice in setting.Choices)
                    AssertNoForbiddenTerms(choice.LabelKey != null ? language[choice.LabelKey] : choice.Value, $"{setting.Key}:{choice.Value}", forbidden);
            }
        }
    }

    [AvaloniaFact]
    public void DLG010_06_ChangingTextEditorFontSizeUpdatesOpenEditorsImmediately()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings)
        {
            OpenDisconnectedNewQuery = true,
            RequestedThemeVariant = ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var queryTabs = dock.VisibleDockables!.OfType<Document>().ToArray();
            Assert.Equal(2, queryTabs.Length);
            var editorAt100 = Assert.IsType<QueryDocumentView>(queryTabs[0].Content).Editor;
            var editorAt150 = Assert.IsType<QueryDocumentView>(queryTabs[1].Content).Editor;
            editorAt150.ZoomPercent = 150;
            Update(window);

            Assert.Equal(FontsAndColorsCatalog.PointsToDips(10), editorAt100.FontSize, precision: 3);
            Assert.Equal(EditorZoom.ScaleFontSize(FontsAndColorsCatalog.PointsToDips(10), 150), editorAt150.FontSize, precision: 3);

            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.EnvironmentFontsAndColorsId);
            Update(window);

            var fontsView = Assert.Single(optionsView.GetVisualDescendants().OfType<FontsAndColorsView>());
            Assert.Equal("Showing settings for the Light theme", fontsView.ThemeCaptionText);
            Assert.Equal(10, fontsView.SizeCombo.SelectedItem);
            Assert.False(fontsView.ResetCategoryButton.IsEnabled);

            // Changing the Text Editor font size updates all open editors immediately.
            fontsView.SizeCombo.SelectedItem = 14;
            Update(window);

            Assert.Equal(FontsAndColorsCatalog.PointsToDips(14), editorAt100.FontSize, precision: 3);
            Assert.Equal(EditorZoom.ScaleFontSize(FontsAndColorsCatalog.PointsToDips(14), 150), editorAt150.FontSize, precision: 3);
            Assert.True(fontsView.ResetCategoryButton.IsEnabled);

            // Reset category to defaults restores 10 pt immediately.
            fontsView.ResetCategoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal(10, fontsView.SizeCombo.SelectedItem);
            Assert.Equal(FontsAndColorsCatalog.PointsToDips(10), editorAt100.FontSize, precision: 3);
            Assert.Equal(EditorZoom.ScaleFontSize(FontsAndColorsCatalog.PointsToDips(10), 150), editorAt150.FontSize, precision: 3);
            Assert.False(fontsView.ResetCategoryButton.IsEnabled);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_07_ChangingKeywordColorUpdatesSyntaxColoringImmediatelyAndUseDefaultsRestoresIt()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings)
        {
            OpenDisconnectedNewQuery = true,
            RequestedThemeVariant = ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var editor = Assert.IsType<QueryDocumentView>(queryTab.Content).Editor;
            editor.Text = "SELECT 1";
            Update(window);

            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);
            var initialColor = Assert.IsAssignableFrom<ISolidColorBrush>(
                highlighter.HighlightLine(1).Sections[0].Color.Foreground!.GetBrush(null)).Color;
            Assert.Equal(Color.Parse("#0000FF"), initialColor);

            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.EnvironmentFontsAndColorsId);
            Update(window);

            var fontsView = Assert.Single(optionsView.GetVisualDescendants().OfType<FontsAndColorsView>());
            fontsView.ItemSearchBox.Text = "Keyword";
            Update(window);

            var fgButton = Assert.Single(fontsView.GetVisualDescendants().OfType<Button>(), b => b.Name == "Fg_Keyword");
            var flyout = Assert.IsType<Flyout>(fgButton.Flyout);
            var flyoutRoot = Assert.IsAssignableFrom<Control>(flyout.Content);
            var purpleSwatch = Assert.Single(
                flyoutRoot.GetVisualDescendants().Concat(EnumerateLogicalControls(flyoutRoot)).OfType<Button>().Distinct(),
                b => b.Name == "Fg_Keyword_Swatch_800080");
            purpleSwatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            var styleCombo = Assert.Single(fontsView.GetVisualDescendants().OfType<ComboBox>(), c => c.Name == "Style_Keyword");
            styleCombo.SelectedIndex = 1;
            Update(window);

            var updatedSection = highlighter.HighlightLine(1).Sections[0].Color;
            var updatedColor = Assert.IsAssignableFrom<ISolidColorBrush>(updatedSection.Foreground!.GetBrush(null)).Color;
            Assert.Equal(Color.Parse("#800080"), updatedColor);
            Assert.Equal(FontWeight.Bold, updatedSection.FontWeight);
            Assert.True(fontsView.ResetCategoryButton.IsEnabled);

            // Reset category to defaults restores the Light theme keyword color immediately.
            fontsView.ResetCategoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            var restoredSection = highlighter.HighlightLine(1).Sections[0].Color;
            var restoredColor = Assert.IsAssignableFrom<ISolidColorBrush>(restoredSection.Foreground!.GetBrush(null)).Color;
            Assert.Equal(Color.Parse("#0000FF"), restoredColor);
            Assert.Null(restoredSection.FontWeight);
            Assert.False(fontsView.ResetCategoryButton.IsEnabled);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static IEnumerable<Control> EnumerateLogicalControls(Control root)
    {
        yield return root;
        if (root is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                foreach (var nested in EnumerateLogicalControls(child))
                    yield return nested;
            }
        }
        else if (root is ContentControl { Content: Control childControl })
        {
            foreach (var nested in EnumerateLogicalControls(childControl))
                yield return nested;
        }
        else if (root is Decorator { Child: Control decoratorChild })
        {
            foreach (var nested in EnumerateLogicalControls(decoratorChild))
                yield return nested;
        }
    }

    [AvaloniaFact]
    public void DLG010_Shortcuts_CtrlEFocusesSearchAndEscReturnsToPreviousDocument()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);

            window.Commands["Options"].Execute(null);
            Update(window);
            var optionsTab = Assert.IsType<Document>(dock.ActiveDockable);
            var optionsView = Assert.IsType<OptionsDocumentView>(optionsTab.Content);

            optionsView.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.E,
                KeyModifiers = KeyModifiers.Control
            });
            Update(window);
            Assert.True(optionsView.SearchBox.IsFocused);

            optionsView.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape
            });
            Update(window);
            Assert.Same(queryTab, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void SH001_7_StartupPageShowsFourCheckBoxesAndActivityMonitorFollowsObjectExplorer()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);
            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            view.SelectCategory(OptionsCatalog.EnvironmentStartupId);
            Update(window);

            var caption = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(),
                block => block.Name == $"Caption_{OptionsCatalog.EnvironmentStartupId}");
            Assert.Equal("On startup, open", caption.Text);

            CheckBox Box(Setting<bool> setting) => Assert.Single(view.GetVisualDescendants().OfType<CheckBox>(),
                box => box.Name == $"Setting_{setting.Key}");
            var expected = new (Setting<bool> Setting, string Label, string Description, bool Checked, bool Indented)[]
            {
                (SettingsStore.StartupOpenMostRecentSolution, "Open most recent solution",
                    "On startup, your most recent solution will be loaded in the solution explorer. If you had .sql files open in your previous session, they will be loaded and the connection dialog will open",
                    false, false),
                (SettingsStore.StartupOpenQueryWindow, "Open Query Window",
                    "On startup, a new Query Window and the connection dialog will open", false, false),
                (SettingsStore.StartupOpenObjectExplorer, "Open Object Explorer",
                    "On startup, Object Explorer and the connection dialog will open", true, false),
                (SettingsStore.StartupOpenActivityMonitor, "Open Activity Monitor",
                    "On startup, the Activity Monitor and the connection dialog will open", false, true)
            };
            var boxes = expected.Select(item => Box(item.Setting)).ToArray();
            for (var i = 0; i < expected.Length; i++)
            {
                var box = boxes[i];
                Assert.Equal(expected[i].Label, box.Content);
                Assert.Equal(expected[i].Checked, box.IsChecked);
                var row = Assert.IsType<Border>(box.GetVisualAncestors().OfType<Border>().First(border => border.Classes.Contains("optionsSettingRow")));
                Assert.Equal(expected[i].Indented ? 20 : 0, row.Margin.Left);
                Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == expected[i].Description);
            }
            // The check boxes appear in reference order.
            var order = view.GetVisualDescendants().OfType<CheckBox>().Where(box => boxes.Contains(box)).ToArray();
            Assert.Equal(boxes, order);

            var objectExplorer = boxes[2];
            var activityMonitor = boxes[3];
            Assert.True(activityMonitor.IsEnabled);
            objectExplorer.IsChecked = false;
            Update(window);
            Assert.False(settings.Get(SettingsStore.StartupOpenObjectExplorer));
            Assert.False(activityMonitor.IsEnabled);
            objectExplorer.IsChecked = true;
            Update(window);
            Assert.True(activityMonitor.IsEnabled);
            activityMonitor.IsChecked = true;
            Update(window);
            Assert.True(settings.Get(SettingsStore.StartupOpenActivityMonitor));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureStartupPageScreenshots(bool dark)
    {
        var screenshots = Environment.GetEnvironmentVariable("TSDM_CAPTURE_S26_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(screenshots))
            return;
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var window = new MainWindow(settings: new SettingsStore(paths, _ => { }))
        {
            Width = 1280,
            Height = 800,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);
            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            view.SelectCategory(OptionsCatalog.EnvironmentStartupId);
            Update(window);
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(screenshots, $"S-26-startup-{(dark ? "dark" : "light")}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_02_EnvironmentGeneralAndVisualExperienceShowVersion22Items()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var view = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            view.SelectCategory(OptionsCatalog.EnvironmentId);
            Update(window);

            var controlNames = view.GetVisualDescendants().OfType<Control>()
                .Select(c => c.Name)
                .Where(n => !string.IsNullOrEmpty(n))
                .ToHashSet(StringComparer.Ordinal);

            Assert.Contains($"Setting_{SettingsStore.WindowMenuItemsCount.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.RecentFilesCount.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.ShowStatusBar.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.CloseAffectsActiveToolOnly.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.AutoHideAffectsActiveToolOnly.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.StartupOpenMostRecentSolution.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.StartupOpenQueryWindow.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.StartupOpenObjectExplorer.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.StartupOpenActivityMonitor.Key}", controlNames);
            Assert.Contains($"Caption_{OptionsCatalog.EnvironmentStartupId}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.Theme.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.SystemLightTheme.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.SystemDarkTheme.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.EditorAppearance.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.UseHighContrast.Key}", controlNames);
            Assert.Contains($"Setting_{SettingsStore.TitleCaseMenuBar.Key}", controlNames);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_EnvironmentGeneral_RecentFilesCountAndCloseAffectsActiveToolOnlyApplyImmediately()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            for (var i = 1; i <= 5; i++)
                RecentFileHistory.Record(settings, $"/tmp/query{i}.sql");
            Update(window);

            var menu = window.GetVisualDescendants().OfType<ShellMenu>().Single();
            var fileMenu = menu.GetVisualDescendants().OfType<MenuItem>().First(m => m.Name == "FileMenu");
            var recentMenu = fileMenu.Items.OfType<MenuItem>().Single(m => m.Name == "RecentFiles");
            Assert.Equal(5, recentMenu.Items.Count);

            settings.Set(SettingsStore.RecentFilesCount, 2);
            Update(window);
            Assert.Equal(2, recentMenu.Items.Count);

            // Verify Close button affects active tool window only = false hides all tools in the same pane.
            var dockControl = window.GetVisualDescendants().OfType<DockControl>().Single();
            var factory = (ShellDockFactory)dockControl.Factory!;
            var root = dockControl.Layout!;
            var explorer = factory.FindDockable(root, d => d.Id == "Object Explorer")!;
            var pane = Assert.IsAssignableFrom<Dock.Model.Controls.IToolDock>(explorer.Owner);
            var secondTool = new Tool { Id = "SecondTool", Title = "Second Tool" };
            factory.AddDockable(pane, secondTool);
            Update(window);
            Assert.Equal(2, pane.VisibleDockables!.Count);

            settings.Set(SettingsStore.CloseAffectsActiveToolOnly, false);
            factory.HideDockable(explorer);
            Update(window);

            Assert.True(explorer.DockingState.HasFlag(Dock.Model.Core.DockingWindowState.Hidden));
            Assert.True(secondTool.DockingState.HasFlag(Dock.Model.Core.DockingWindowState.Hidden));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_VisualExperience_ThemeEditorAppearanceAndTitleCaseMenuBarApplyImmediately()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);

            var queryView = Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            Assert.Equal(ThemeCatalog.BaseVariant(queryView.ActualThemeVariant), queryView.EditorThemeScope.RequestedThemeVariant);

            settings.Set(SettingsStore.Theme, "Dark");
            settings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.Light);
            settings.Set(SettingsStore.TitleCaseMenuBar, false);
            Update(window);

            Assert.Equal(ThemeVariant.Dark, window.RequestedThemeVariant);
            Assert.Equal(ThemeVariant.Light, queryView.EditorThemeScope.RequestedThemeVariant);

            var fileMenu = window.GetVisualDescendants().OfType<MenuItem>().First(m => m.Name == "FileMenu");
            Assert.Equal("_FILE", fileMenu.Header?.ToString());

            // Tools -> Editor Appearance command updates setting and editor scope immediately.
            window.Commands["EditorDark"].Execute(null);
            Update(window);
            Assert.Equal(EditorAppearanceOption.Dark, settings.Get(SettingsStore.EditorAppearance));
            Assert.Equal(ThemeVariant.Dark, queryView.EditorThemeScope.RequestedThemeVariant);

            settings.Set(SettingsStore.TitleCaseMenuBar, true);
            Update(window);
            Assert.Equal("_File", fileMenu.Header?.ToString());
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_ConnectionDialog_AutoSelectMostRecentControlsConnectDialogRecall()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var history = new ConnectionHistory(paths, _ => { });
        history.Record(new ConnectionProfile("srv-recent", "sa")
        {
            Authentication = ConnectionAuthentication.SqlLogin,
            Encryption = ConnectionEncryption.Mandatory,
            TrustServerCertificate = true
        });
        var language = new Localizer(CultureInfo.GetCultureInfo("en-US"), viewResources: DesktopApp.AppStrings);

        settings.Set(SettingsStore.AutoSelectMostRecentConnection, false);
        var noRecallDialog = new ConnectDialog(language, (_, _, _, _) => Task.FromResult(false), history, settings: settings);
        noRecallDialog.Show();
        try
        {
            Update(noRecallDialog);
            var serverBox = noRecallDialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ServerName");
            Assert.True(string.IsNullOrEmpty(serverBox.Text));
        }
        finally
        {
            noRecallDialog.Close();
        }

        settings.Set(SettingsStore.AutoSelectMostRecentConnection, true);
        var recallDialog = new ConnectDialog(language, (_, _, _, _) => Task.FromResult(false), history, settings: settings);
        recallDialog.Show();
        try
        {
            Update(recallDialog);
            var serverBox = recallDialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ServerName");
            Assert.Equal("srv-recent", serverBox.Text);
        }
        finally
        {
            recallDialog.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_EnvironmentTabsAndWindows_TabStylesAndSkipLayoutConfirmationApplyImmediately()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.EnvironmentTabsId);
            Update(window);

            var tabSortingCombo = optionsView.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => c.Name == $"Setting_{SettingsStore.DocumentTabSorting.Key}");
            Assert.False(tabSortingCombo.IsEnabled);

            settings.Set(SettingsStore.DocumentTabLayout, DocumentTabLayoutOption.Left);
            Update(window);
            Assert.True(tabSortingCombo.IsEnabled);

            settings.Set(SettingsStore.BoldSelectedTab, false);
            settings.Set(SettingsStore.MinimumTabWidth, 80);
            settings.Set(SettingsStore.MaximumTabWidth, 260);
            settings.Set(SettingsStore.ShowCloseButtonOnTabs, false);
            Update(window);

            Assert.Equal(FontWeight.Normal, window.Resources["DocumentTabSelectedFontWeight"]);
            Assert.Equal(80d, window.Resources["DocumentTabMinWidth"]);
            Assert.Equal(260d, window.Resources["DocumentTabMaxWidth"]);
            Assert.Contains("hideTabCloseButton", window.Classes);

            // Skip confirmation when applying custom window layout bypasses the confirmation dialog on ResetWindowLayout.
            settings.Set(SettingsStore.SkipLayoutConfirmation, true);
            window.Commands["ResetWindowLayout"].Execute(null);
            Update(window);
            Assert.DoesNotContain(window.OwnedWindows, owned => owned.Name == "ResetWindowLayoutDialog");
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG010_05_ChangingSelectTopRowsTo500UpdatesTableContextMenuLabelAndGeneratedScript()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var (serverRoot, _) = window.Explorer.ConnectServer(new FakeTableExplorerConnection());
            var databases = serverRoot.Children[0];
            await window.Explorer.RefreshNodeAsync(databases);
            Update(window);
            var sales = Assert.Single(databases.Children, c => c.Text == "Sales");
            await window.Explorer.RefreshNodeAsync(sales);
            Update(window);
            var tables = Assert.Single(sales.Children, c => c.Text == "Tables");
            await window.Explorer.RefreshNodeAsync(tables);
            Update(window);
            var customers = Assert.Single(tables.Children, c => c.Text == "dbo.Customers");
            await window.Explorer.RefreshNodeAsync(customers);
            Update(window);
            var columns = Assert.Single(customers.Children, c => c.FolderKind == ObjectExplorerFolderKind.Columns);
            await window.Explorer.RefreshNodeAsync(columns);
            Update(window);

            window.Explorer.SelectedNode = customers;
            Update(window);

            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            var defaultMenuItems = explorerView.BuildNodeContextMenuItems(customers).OfType<MenuItem>().ToArray();
            var defaultSelectItem = Assert.Single(defaultMenuItems, item => item.Name == "ObjectExplorerSelectTopRows");
            Assert.Equal("Select Top 1000 Rows", defaultSelectItem.Header);

            // Change "Value for Select Top <n> Rows command" to 500 in Options.
            window.Commands["Options"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.ObjectExplorerCommandsTableAndViewId);
            Update(window);

            var selectTopBox = optionsView.GetVisualDescendants().OfType<TextBox>()
                .Single(box => box.Name == $"Setting_{SettingsStore.ObjectExplorerSelectTopRows.Key}");
            Assert.Equal("1000", selectTopBox.Text);
            selectTopBox.Text = "500";
            Update(window);

            var updatedMenuItems = explorerView.BuildNodeContextMenuItems(customers).OfType<MenuItem>().ToArray();
            var updatedSelectItem = Assert.Single(updatedMenuItems, item => item.Name == "ObjectExplorerSelectTopRows");
            Assert.Equal("Select Top 500 Rows", updatedSelectItem.Header);

            // Executing Select Top 500 Rows opens a query editor with SELECT TOP (500) and the table's columns.
            updatedSelectItem.Command!.Execute(null);
            Update(window);

            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            Assert.Contains("SELECT TOP (500) [CustomerId]", queryView.Editor.Text, StringComparison.Ordinal);
            Assert.Contains(",[Name]", queryView.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("FROM [Sales].[dbo].[Customers]", queryView.Editor.Text, StringComparison.Ordinal);

            // Setting the value to 0 changes the menu label to "Select All Rows" and omits TOP.
            settings.Set(SettingsStore.ObjectExplorerSelectTopRows, 0);
            Update(window);
            var allRowsMenuItems = explorerView.BuildNodeContextMenuItems(customers).OfType<MenuItem>().ToArray();
            var allRowsItem = Assert.Single(allRowsMenuItems, item => item.Name == "ObjectExplorerSelectTopRows");
            Assert.Equal("Select All Rows", allRowsItem.Header);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_10_ObjectExplorerScriptingPageListsDocumentedOptionsAndDefaults()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);
            optionsView.SelectCategory(OptionsCatalog.ObjectExplorerScriptingId);
            Update(window);

            var checkBoxes = optionsView.GetVisualDescendants().OfType<CheckBox>().ToDictionary(c => c.Name!, c => c);
            foreach (var setting in ScriptingSettings.Settings)
            {
                var box = Assert.Contains($"Setting_{setting.Key}", checkBoxes);
                Assert.Equal(setting.DefaultValue, box.IsChecked);
            }

            var matchSource = Assert.Contains($"Setting_{SettingsStore.ScriptingMatchSourceVersion.Key}", checkBoxes);
            Assert.True(matchSource.IsChecked);
            Assert.False(matchSource.IsEnabled);

            var engineType = optionsView.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => c.Name == $"Setting_{SettingsStore.ScriptingDatabaseEngineType.Key}");
            Assert.False(engineType.IsEnabled);

            // Toggling options in the UI immediately updates ScriptingSettings.FromSettings.
            checkBoxes["Setting_objectExplorer.scripting.scriptIndexes"].IsChecked = true;
            checkBoxes["Setting_objectExplorer.scripting.scriptUseDatabase"].IsChecked = false;
            Update(window);

            var effective = ScriptingSettings.FromSettings(settings);
            Assert.True(effective.ScriptIndexes);
            Assert.False(effective.ScriptUseDatabase);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void DLG010_DesignersAndOutputWindowPagesRenderAndPersistSettings()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Update(window);

            var optionsView = Assert.IsType<OptionsDocumentView>(Assert.IsType<Document>(FindDock(window).ActiveDockable).Content);

            optionsView.SelectCategory(OptionsCatalog.DesignersTableOptionsId);
            Update(window);

            var overrideBox = optionsView.GetVisualDescendants().OfType<CheckBox>()
                .Single(b => b.Name == $"Setting_{SettingsStore.DesignerOverrideConnectionTimeout.Key}");
            var timeoutBox = optionsView.GetVisualDescendants().OfType<TextBox>()
                .Single(b => b.Name == $"Setting_{SettingsStore.DesignerTransactionTimeoutSeconds.Key}");
            Assert.True(overrideBox.IsChecked);
            Assert.Equal("30", timeoutBox.Text);
            Assert.True(timeoutBox.IsEnabled);

            overrideBox.IsChecked = false;
            Update(window);
            Assert.False(timeoutBox.IsEnabled);
            Assert.False(settings.Get(SettingsStore.DesignerOverrideConnectionTimeout));

            optionsView.SelectCategory(OptionsCatalog.OutputWindowId);
            Update(window);

            var oeLogBox = optionsView.GetVisualDescendants().OfType<CheckBox>()
                .Single(b => b.Name == $"Setting_{SettingsStore.OutputWindowObjectExplorer.Key}");
            var sqlClientBox = optionsView.GetVisualDescendants().OfType<CheckBox>()
                .Single(b => b.Name == $"Setting_{SettingsStore.OutputWindowSqlClient.Key}");
            var metadataCombo = optionsView.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => c.Name == $"Setting_{SettingsStore.OutputWindowMetadataQueries.Key}");

            Assert.True(oeLogBox.IsChecked);
            Assert.False(sqlClientBox.IsChecked);
            Assert.Equal("None", metadataCombo.SelectedItem?.ToString());

            sqlClientBox.IsChecked = true;
            metadataCombo.SelectedIndex = 4; // Information
            Update(window);

            Assert.True(settings.Get(SettingsStore.OutputWindowSqlClient));
            Assert.Equal(OutputLogLevelOption.Information, settings.Get(SettingsStore.OutputWindowMetadataQueries));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private sealed class FakeTableExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<ObjectExplorerNodeDescriptor> result = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases =>
                [
                    new ObjectExplorerNodeDescriptor(
                        "Db:Sales",
                        "Sales",
                        ObjectExplorerNodeKind.Database,
                        ObjectExplorerFolderKind.Database,
                        HasLazyChildren: true,
                        DatabaseName: "Sales")
                ],
                ObjectExplorerFolderKind.Database =>
                [
                    new ObjectExplorerNodeDescriptor(
                        "Folder:Tables",
                        "Tables",
                        ObjectExplorerNodeKind.Folder,
                        ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true,
                        DatabaseName: node.DatabaseName)
                ],
                ObjectExplorerFolderKind.Tables =>
                [
                    ObjectExplorerTablesAndViews.CreateTableNode(
                        node.DatabaseName!,
                        new TableCatalogEntry("dbo", "Customers", 101, IsMsShipped: false))
                ],
                ObjectExplorerFolderKind.Table =>
                    ObjectExplorerTablesAndViews.CreateTableChildFolders(node.DatabaseName!, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Columns =>
                [
                    new ObjectExplorerNodeDescriptor("Col:CustomerId", "CustomerId (PK, int, not null)", ObjectExplorerNodeKind.Column, DatabaseName: node.DatabaseName, SchemaName: node.SchemaName, ObjectName: "CustomerId"),
                    new ObjectExplorerNodeDescriptor("Col:Name", "Name (nvarchar(100), not null)", ObjectExplorerNodeKind.Column, DatabaseName: node.DatabaseName, SchemaName: node.SchemaName, ObjectName: "Name")
                ],
                _ => []
            };
            foreach (var item in result)
                onChild(item);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void AssertNoForbiddenTerms(string text, string context, string[] forbidden)
    {
        foreach (var term in forbidden)
            Assert.DoesNotContain(term, text, StringComparison.OrdinalIgnoreCase);
    }

    private static DocumentDock FindDock(MainWindow window) =>
        (DocumentDock)((ShellDockFactory)window.GetVisualDescendants().OfType<DockControl>().Single().Factory!)
            .FindDockable(window.GetVisualDescendants().OfType<DockControl>().Single().Layout!, d => d.Id == "documents")!;

    private static void Update(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
