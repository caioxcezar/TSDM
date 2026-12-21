using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_1_TasksExportDataOpensWizardWithThatDatabaseAsSource(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var session = new AvailabilityFakeSession();
        var requests = new List<(ImportExportServerOptions Options, string Password)>();
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (options, password, _) =>
            {
                requests.Add((options, password));
                return Task.FromResult<IReadOnlyList<string>>(["master", "Archive", "Sales"]);
            }
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            var archive = Assert.Single(databases.Children, node => node.DatabaseName == "Archive");
            window.Explorer.SelectedNode = archive;
            Assert.False(Assert.Single(GetTasksMenuItems(view, archive), item => item.Name == "ObjectExplorerExportData").IsEnabled);
            window.Explorer.SelectedNode = sales;
            var export = Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerExportData");
            Assert.True(export.IsEnabled);
            export.Command!.Execute(null);

            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Import and Export Wizard", wizard.Title);
            Assert.Equal(["Welcome to the Import and Export Wizard", "Choose a Data Source", "Choose a Destination",
                "Specify Table Copy or Query", "Configure Flat File Destination", "Save and Run Package",
                "Complete the Wizard", "Performing Operation"], StepTitles(wizard));
            Capture(wizard, theme, "welcome");
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);

            // P2-010 #1: the database the wizard was started from is the SQL Server source.
            var provider = Find<ComboBox>(wizard, "ImportExportSourceProvider");
            Assert.Equal("SQL Server", Assert.IsType<ComboBoxItem>(provider.SelectedItem).Content);
            Assert.Equal("srv01", Find<TextBox>(wizard, "ImportExportSourceServerName").Text);
            Assert.Equal("SQL Server Authentication",
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(wizard, "ImportExportSourceAuthentication").SelectedItem).Content);
            Assert.Equal("sa", Find<TextBox>(wizard, "ImportExportSourceUserName").Text);
            var database = Find<ComboBox>(wizard, "ImportExportSourceDatabase");
            await WaitUntilAsync(wizard, () => database.SelectedItem is "Sales");
            Assert.Contains((new ImportExportServerOptions("srv01", ConnectionAuthentication.SqlLogin, "sa"), ""), requests);
            Assert.True(next.IsEnabled);
            Capture(wizard, theme, "source");

            // Editing the login drops the list until Refresh reads it again with the new credentials.
            Find<TextBox>(wizard, "ImportExportSourcePassword").Text = "secret";
            Update(wizard);
            Assert.False(next.IsEnabled);
            Assert.Null(database.ItemsSource);
            Click(Find<Button>(wizard, "ImportExportSourceRefresh"));
            await WaitUntilAsync(wizard, () => database.SelectedItem is "Sales");
            Assert.Equal("secret", requests[^1].Password);
            Assert.True(next.IsEnabled);

            Click(next);
            var destination = Find<ComboBox>(wizard, "ImportExportDestinationProvider");
            Assert.Equal("Flat File Destination", Assert.IsType<ComboBoxItem>(destination.SelectedItem).Content);
            Assert.False(Find<TextBlock>(wizard, "ImportExportPairStatus").IsVisible);
            Assert.True(Find<CheckBox>(wizard, "ImportExportDestinationColumnNames").IsChecked);
            Find<TextBox>(wizard, "ImportExportDestinationFileName").Text =
                Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N"), "out.csv");
            Update(wizard);
            Assert.Equal("Enter a file name in an existing folder.",
                Find<TextBlock>(wizard, "ImportExportDestinationFileStatus").Text);
            Find<TextBox>(wizard, "ImportExportDestinationFileName").Text = Path.Combine(Path.GetTempPath(), "customers.csv");
            Update(wizard);
            Assert.False(Find<TextBlock>(wizard, "ImportExportDestinationFileStatus").IsVisible);
            var unicode = Find<CheckBox>(wizard, "ImportExportDestinationUnicode");
            unicode.IsChecked = true;
            Assert.False(Find<ComboBox>(wizard, "ImportExportDestinationCodePage").IsEnabled);
            unicode.IsChecked = false;
            Capture(wizard, theme, "destination");
            wizard.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2010_6_TasksImportDataOpensWizardWithThatDatabaseAsDestination_WelcomeCanBeSkipped()
    {
        using var settings = new ImportExportSettingsScope();
        var directory = Directory.CreateTempSubdirectory("tsdm-import-export-");
        var path = Path.Combine(directory.FullName, "customers.csv");
        await File.WriteAllTextAsync(path, "Id,Name\n1,Ada\n", TestContext.Current.CancellationToken);
        var session = new AvailabilityFakeSession();
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Archive", "Sales"])
        };
        window.PickFlatFile = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            var import = Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData");
            Assert.True(import.IsEnabled);
            import.Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Welcome to the Import and Export Wizard", CurrentStep(wizard));
            Find<CheckBox>(wizard, "ImportExportSkipWelcome").IsChecked = true;
            var next = Find<Button>(wizard, "WizardNext");
            Click(next);

            Assert.Equal("Flat File Source",
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(wizard, "ImportExportSourceProvider").SelectedItem).Content);
            Assert.False(next.IsEnabled);
            Find<TextBox>(wizard, "ImportExportSourceFileName").Text = path + ".missing";
            Update(wizard);
            Assert.False(next.IsEnabled);
            Assert.Equal("The file does not exist or cannot be read.",
                Find<TextBlock>(wizard, "ImportExportSourceFileStatus").Text);
            Click(Find<Button>(wizard, "ImportExportSourceBrowse"));
            await WaitUntilAsync(wizard, () => Find<TextBox>(wizard, "ImportExportSourceFileName").Text == path);
            Assert.True(next.IsEnabled);

            Click(next);
            var destination = Find<ComboBox>(wizard, "ImportExportDestinationProvider");
            Assert.Equal("SQL Server", Assert.IsType<ComboBoxItem>(destination.SelectedItem).Content);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");

            // File-to-file is not offered.
            var pair = Find<TextBlock>(wizard, "ImportExportPairStatus");
            Assert.False(pair.IsVisible);
            destination.SelectedIndex = 0;
            Update(wizard);
            Assert.True(pair.IsVisible);
            wizard.Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            // The next run starts at Choose a Data Source with the Welcome page still listed.
            import.Command.Execute(null);
            var second = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Choose a Data Source", CurrentStep(second));
            Assert.Equal(["Welcome to the Import and Export Wizard", "Choose a Data Source", "Choose a Destination",
                "Select Source Tables and Views", "Save and Run Package", "Complete the Wizard",
                "Performing Operation"], StepTitles(second));
            second.Close();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static string[] StepTitles(WizardWindow wizard) =>
        Find<StackPanel>(wizard, "WizardSteps").Children.Select(child => child switch
        {
            Border { Child: TextBlock text } => text.Text ?? string.Empty,
            HyperlinkButton link => link.Content?.ToString() ?? string.Empty,
            _ => string.Empty
        }).ToArray();

    private static string? CurrentStep(WizardWindow wizard) =>
        Assert.IsType<TextBlock>(Find<Border>(wizard, "WizardCurrentStep").Child).Text;

    private static T Find<T>(WizardWindow wizard, string name) where T : Control =>
        Assert.Single(wizard.GetLogicalDescendants().OfType<T>().Distinct(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Capture(WizardWindow wizard, string theme, string page, string key = "P-27")
    {
        if (Environment.GetEnvironmentVariable($"TSDM_CAPTURE_{key.Replace("-", string.Empty, StringComparison.Ordinal)}_DIR")
            is not { Length: > 0 } outputDir)
            return;

        Directory.CreateDirectory(outputDir);
        Update(wizard);
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)wizard.Width, (int)wizard.Height), new Vector(96, 96));
        bitmap.Render(wizard);
        bitmap.Save(Path.Combine(outputDir, $"{key}-{page}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
    }

    private sealed class ImportExportSettingsScope : IDisposable
    {
        private readonly string _dir = Directory.CreateTempSubdirectory("tsdm-p27-settings-").FullName;
        private readonly string? _previous = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");

        public ImportExportSettingsScope() => Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _dir);

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _previous);
            Directory.Delete(_dir, recursive: true);
        }
    }
}
