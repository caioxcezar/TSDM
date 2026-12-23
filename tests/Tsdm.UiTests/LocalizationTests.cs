using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class LocalizationTests
{
    internal static ResourceManager FixtureStrings { get; } =
        new("Tsdm.UiTests.Fixtures.Strings", typeof(LocalizationTests).Assembly);

    [AvaloniaFact]
    public void F25_OpenShellUpdatesLabelsAndBuiltInControls()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var window = new MainWindow();
        window.Show();
        try
        {
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var tools = Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == "ToolsMenu");
            var theme = Assert.Single(tools.Items.OfType<MenuItem>(), item => item.Name == "ThemeMenu");
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var explorer = Assert.IsType<Tool>(factory.FindDockable(host.Layout!, d => d.Id == "Object Explorer"));
            var documents = Assert.IsType<DocumentDock>(factory.FindDockable(host.Layout!, d => d.Id == "documents"));
            var editor = new TextBox { Classes = { "sqlEditor" } };
            var dayPicker = new DatePicker();
            var results = new Border { Classes = { "resultsGrid" } };
            var messages = new TextBlock { Classes = { "messagesText" } };
            var document = new Document
            {
                Id = "test-document",
                Content = new StackPanel { Children = { editor, dayPicker, results, messages } }
            };
            factory.BindTitle(document, "ObjectExplorer");
            factory.AddDockable(documents, document);
            factory.SetActiveDockable(document);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Equal("_Tools", tools.Header);
            Assert.Equal("Object Explorer", explorer.Title);
            Assert.Equal("Object Explorer", document.Title);
            var tree = Assert.IsType<ObjectExplorerView>(explorer.Content).Tree;
            var leftPosition = tree.TranslatePoint(default, window)!.Value.X;
            var flyout = Assert.IsType<MenuFlyout>(editor.ContextFlyout);
            flyout.ShowAt(editor);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Cut", Assert.IsType<MenuItem>(flyout.Items[0]).Header);

            var regional = CultureInfo.CurrentCulture;
            app.SelectLanguage("pt-BR");
            Dispatcher.UIThread.RunJobs();
            Assert.StartsWith("Test Explorer - TSDM Test Window", window.Title, StringComparison.Ordinal);
            Assert.Equal("_Test Tools", tools.Header);
            Assert.Equal("_Test Theme", theme.Header);
            Assert.Equal("Test Explorer", explorer.Title);
            Assert.Equal("Test Explorer", document.Title);
            Assert.Equal("Test Explorer", AutomationProperties.GetName(tree));
            Assert.Equal("Test Cut", Assert.IsType<MenuItem>(flyout.Items[0]).Header);
            Assert.Equal("Test Copy", Assert.IsType<MenuItem>(flyout.Items[1]).Header);
            Assert.Equal("Test Paste", Assert.IsType<MenuItem>(flyout.Items[2]).Header);
            Assert.True(dayPicker.TryFindResource("StringDatePickerDayText", out var day));
            Assert.Equal("Test Day", day);
            Assert.Equal(regional, CultureInfo.CurrentCulture);
            flyout.Hide();

            app.SelectLanguage("ar-SA");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(tree.TranslatePoint(default, window)!.Value.X > leftPosition);
            Assert.Equal(FlowDirection.RightToLeft, window.FlowDirection);
            Assert.Equal(FlowDirection.RightToLeft, host.FlowDirection);
            Assert.All(new Control[] { editor, results, messages },
                surface => Assert.Equal(FlowDirection.LeftToRight, surface.FlowDirection));
            Assert.Equal("أدوات", tools.Header);
            Assert.Equal("Object Explorer", document.Title);
        }
        finally
        {
            app.SelectLanguage("en");
            window.Close();
        }
    }

    [Fact]
    public void F25_SystemCultureFallsBackAndUnknownLanguageIsLogged()
    {
        var saved = CultureInfo.CurrentUICulture;
        var regional = CultureInfo.CurrentCulture;
        var brazilian = CultureInfo.GetCultureInfo("pt-BR");
        List<string> log = [];
        try
        {
            var language = new Localizer(brazilian, log.Add, FixtureStrings, DesktopApp.AppStrings);
            language.SelectLanguage("system");
            Assert.Equal(brazilian, CultureInfo.CurrentUICulture);
            Assert.Equal("_Test Tools", language["ToolsMenu"]);

            var englishOnly = new Localizer(CultureInfo.GetCultureInfo("fi-FI"), log.Add, DesktopApp.AppStrings);
            englishOnly.SelectLanguage("system");
            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("_Tools", englishOnly["ToolsMenu"]);
            Assert.Empty(log);

            language.SelectLanguage("invalid/setting");
            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("_Tools", language["ToolsMenu"]);
            Assert.Contains("invalid/setting", Assert.Single(log), StringComparison.Ordinal);
            Assert.Equal(regional, CultureInfo.CurrentCulture);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void F25_AxamlContainsNoLiteralUiLabels()
    {
        string[] properties = ["Text", "Header", "Title", "Content", "ToolTip.Tip", "AutomationProperties.Name"];
        var files = AuditFiles(".axaml").ToArray();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var root = Read(file).Root!;
            var attributes = root.DescendantsAndSelf().Attributes().Where(a => properties.Contains(a.Name.LocalName))
                .Concat(root.Descendants().Where(e => properties.Contains((string?)e.Attribute("Property")))
                    .Select(e => e.Attribute("Value")).OfType<XAttribute>());
            foreach (var attribute in attributes)
                Assert.True(string.IsNullOrWhiteSpace(attribute.Value) || attribute.Value.StartsWith('{'),
                    $"{file} contains a literal UI label: {attribute}");
            foreach (var element in root.Descendants().Where(e => properties.Any(p =>
                e.Name.LocalName.EndsWith("." + p, StringComparison.Ordinal))))
                Assert.True(element.Nodes().OfType<XText>().All(t => string.IsNullOrWhiteSpace(t.Value)),
                    $"{file} contains a literal UI label: {element}");
        }
    }

    [Fact]
    public void F25_SatelliteKeysAndFormatArgumentsMatchNeutralResources()
    {
        var neutral = AuditFiles(Path.DirectorySeparatorChar + "Strings.resx").ToDictionary(
            file => file[..file.LastIndexOf(Path.DirectorySeparatorChar)], file => Entries(Read(file)), StringComparer.Ordinal);
        Assert.Equal(2, neutral.Count);
        foreach (var folder in neutral.Keys)
            Assert.All(Read(Path.Combine(folder, "Strings.resx")).Root!.Elements("data"),
                entry => Assert.False(string.IsNullOrWhiteSpace((string?)entry.Element("comment"))));
        var satellites = AuditFiles(".resx").Where(file => Path.GetFileName(file) != "Strings.resx")
            .Concat(Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "Strings.*.resx")).ToArray();
        Assert.NotEmpty(satellites);
        foreach (var file in satellites)
        {
            var folder = file[..file.LastIndexOf(Path.DirectorySeparatorChar)];
            var source = neutral[Path.GetFileName(folder) == "Fixtures" ? Path.Combine(AuditRoot, "Tsdm.App") : folder];
            foreach (var (key, value) in Entries(Read(file)))
            {
                Assert.True(source.TryGetValue(key, out var original), $"{file} has unknown key {key}.");
                Assert.Equal(Arguments(original!), Arguments(value));
            }
        }
    }

    // ADR-0002: the shipped Brazilian Portuguese translation.
    private static readonly string[] TranslatedProjects = ["Tsdm.App", "Tsdm.Core"];

    [Fact]
    public void ADR0002_BrazilianPortugueseCoversEveryNeutralKey()
    {
        foreach (var project in TranslatedProjects)
        {
            var neutral = Entries(Read(Path.Combine(AuditRoot, project, "Strings.resx")));
            var translated = Entries(Read(Path.Combine(AuditRoot, project, "Strings.pt-BR.resx")));
            Assert.Empty(neutral.Keys.Except(translated.Keys, StringComparer.Ordinal));
            Assert.Empty(translated.Keys.Except(neutral.Keys, StringComparer.Ordinal));
            foreach (var (key, value) in neutral)
            {
                Assert.True(string.IsNullOrWhiteSpace(value) == string.IsNullOrWhiteSpace(translated[key]), $"{key} is empty.");
                Assert.True(Arguments(value).SequenceEqual(Arguments(translated[key])), $"{key} changes the format arguments.");
            }
        }
    }

    [Fact]
    public void ADR0002_BrazilianPortugueseKeepsAccessKeysAndBranding()
    {
        foreach (var project in TranslatedProjects)
        {
            var neutral = Entries(Read(Path.Combine(AuditRoot, project, "Strings.resx")));
            foreach (var (key, value) in Entries(Read(Path.Combine(AuditRoot, project, "Strings.pt-BR.resx"))))
            {
                var original = neutral[key];
                Assert.True(original.Count(c => c == '_') == value.Count(c => c == '_'), $"{key} changes its underscores.");
                Assert.True(!AccessKey().IsMatch(original) || AccessKey().IsMatch(value), $"{key} loses its access key.");
                Assert.True(original.Contains("TSDM", StringComparison.Ordinal) == value.Contains("TSDM", StringComparison.Ordinal),
                    $"{key} changes the product name.");
                foreach (var name in new[] { "SQL Server Management Studio", "SSMS" })
                    Assert.DoesNotContain(name, value, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Theory]
    [InlineData("pt-BR", "en-US")]
    [InlineData("system", "pt-BR")]
    public void ADR0002_BrazilianPortugueseResolvesThroughLocalizer(string selection, string systemCulture)
    {
        var saved = CultureInfo.CurrentUICulture;
        List<string> log = [];
        try
        {
            var language = new Localizer(CultureInfo.GetCultureInfo(systemCulture), log.Add, DesktopApp.AppStrings);
            language.SelectLanguage(selection);
            Assert.Equal("pt-BR", language.Culture.Name);
            Assert.Equal("_Ferramentas", language["ToolsMenu"]);
            Assert.Equal("Desfazer 3 ações", language.Format("UndoStepsMany", 3));
            Assert.Equal("Insira um nome de projeto.", language["NewProjectNameRequired"]);
            Assert.Equal("Insira um nome de projeto.", Localizer.CoreText("NewProjectNameRequired"));
            Assert.Empty(log);
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [AvaloniaFact]
    public void ADR0002_ShellShowsBrazilianPortuguese()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previous = app.Language.Culture.Name;
        var window = new MainWindow();
        window.Show();
        try
        {
            app.SelectLanguage("pt-BR");
            Dispatcher.UIThread.RunJobs();
            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            string Header(string name) => (string)Assert.Single(menu.Items.Cast<MenuItem>(), item => item.Name == name).Header!;
            Assert.Equal("_Arquivo", Header("FileMenu"));
            Assert.Equal("_Editar", Header("EditMenu"));
            Assert.Equal("E_xibir", Header("ViewMenu"));
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "Pronto");

            // The menu bar must stay reachable with Alt: every top-level access key is unique.
            var accessKeys = new[] { "FileMenu", "EditMenu", "ViewMenu", "QueryMenu", "TableDesignerMenu", "ToolsMenu", "WindowMenu", "HelpMenu" }
                .Select(key => DesktopApp.AppStrings.GetString(key, app.Language.Culture)!)
                .Select(text => char.ToUpperInvariant(text[text.IndexOf('_', StringComparison.Ordinal) + 1])).ToArray();
            Assert.Equal(accessKeys.Length, accessKeys.Distinct().Count());
        }
        finally
        {
            window.Close();
            app.SelectLanguage(previous);
        }
    }

    [Fact]
    public void S41_ShippedLanguagesMatchTheResourceFiles()
    {
        foreach (var project in TranslatedProjects)
        {
            var translations = AuditFiles(".resx").Where(file => Path.GetFileName(Path.GetDirectoryName(file)) == project)
                .Select(file => Path.GetFileNameWithoutExtension(file)).Where(name => name != "Strings")
                .Select(name => name["Strings.".Length..]);
            Assert.Equal(translations.Append("en").Order(StringComparer.Ordinal),
                Localizer.ShippedLanguages.Order(StringComparer.Ordinal));
        }
    }

    [GeneratedRegex(@"(^|\s|\p{L})_\p{L}")]
    private static partial Regex AccessKey();

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex BracedToken();

    private static string[] Arguments(string value)
    {
        CompositeFormat format;
        try
        {
            format = CompositeFormat.Parse(value);
        }
        catch (FormatException)
        {
            // Labels such as "Semicolon {;}" are never formatted; their braced tokens must still match.
            return BracedToken().Matches(value).Select(match => match.Value).Order(StringComparer.Ordinal).ToArray();
        }
        object[] markers = Enumerable.Range(0, format.MinimumArgumentCount)
            .Select(index => (object)new ArgumentMarker(index)).ToArray();
        string.Format(CultureInfo.InvariantCulture, format, markers);
        return markers.Cast<ArgumentMarker>().SelectMany(marker => marker.Uses)
            .Order(StringComparer.Ordinal).ToArray();
    }

    private sealed class ArgumentMarker(int index) : IFormattable
    {
        public List<string> Uses { get; } = [];

        public string ToString(string? format, IFormatProvider? provider)
        {
            Uses.Add(FormattableString.Invariant($"{index}:{format}"));
            return string.Empty;
        }
    }

    private static Dictionary<string, string> Entries(XDocument document) =>
        document.Root!.Elements("data").ToDictionary(
            item => (string)item.Attribute("name")!,
            item => (string)item.Element("value")!, StringComparer.Ordinal);

    private static string AuditRoot => Path.Combine(AppContext.BaseDirectory, "LocalizationAudit");

    private static IEnumerable<string> AuditFiles(string suffix) =>
        Directory.EnumerateFiles(AuditRoot, "*", SearchOption.AllDirectories)
            .Where(name => name.EndsWith(suffix, StringComparison.Ordinal));

    private static XDocument Read(string path) => XDocument.Load(path);
}
