using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>D-37: Generate Scripts writes to the selected target and reports one row per action
/// (DLG-009 §4 Save Scripts, §5, §7 rules 8–11).</summary>
public partial class GenerateScriptsWizardTests
{
    private static readonly GenerateScriptsUnit[] SaveScriptsUnits =
    [
        new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "Sales", ["USE [Sales]"]),
        new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["CREATE TABLE [dbo].[Customers] ([CustomerId] int NOT NULL)"]),
        new(GenerateScriptsUnitKind.Object, "StoredProcedure", "dbo", "uspSecret", [], "The text is encrypted."),
        new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Orders", ["CREATE TABLE [dbo].[Orders] ([OrderId] int NOT NULL)"])
    ];

    [AvaloniaFact]
    public async Task DLG009_8_SaveScriptsShowsOneRowPerActionWithResultAndFinishCloses()
    {
        using var env = new IsolatedSettingsEnv();
        string dir = CreateTempDirectory();
        var (window, session, _) = CreateWindow();
        window.CreateGenerateScriptsGenerator = (_, _) => new FakeGenerateScriptsGenerator();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            string path = Path.Combine(dir, "script.sql");
            await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.SingleFile, path);

            Assert.Equal(
            [
                ("Getting the list of objects from 'Sales'.", "Success"),
                ("Preparing dbo.Customers", "Success"),
                ("Preparing dbo.Orders", "Success"),
                ("Preparing dbo.uspGetOrders", "Success"),
                ("Save to file", "Success")
            ], GetActionRows(wizard));
            Assert.True(File.Exists(path));
            Assert.StartsWith("USE [Sales]\r\nGO\r\n", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var finish = Find<Button>(wizard, "WizardFinish");
            Assert.True(finish.IsEnabled);
            Click(finish);
            Update(window);
            Assert.False(wizard.IsVisible);
            Assert.DoesNotContain(window.OwnedWindows, w => w is WizardWindow);
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG009_11_OneScriptFilePerObjectCreatesOneSqlFilePerObjectInTheDirectory()
    {
        using var env = new IsolatedSettingsEnv();
        string dir = CreateTempDirectory();
        var (window, session, _) = CreateWindow();
        window.CreateGenerateScriptsGenerator = (_, _) => new FakeGenerateScriptsGenerator();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            string target = Path.Combine(dir, "objects");
            await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.OneFilePerObject, target);

            Assert.Equal(
                ["dbo.Customers.Table.sql", "dbo.Orders.Table.sql", "dbo.uspGetOrders.StoredProcedure.sql"],
                Directory.GetFiles(target).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(
                "USE [Sales]\r\nGO\r\n\r\nCREATE PROCEDURE [dbo].[uspGetOrders] AS SELECT 1\r\nGO\r\n",
                await File.ReadAllTextAsync(Path.Combine(target, "dbo.uspGetOrders.StoredProcedure.sql"), TestContext.Current.CancellationToken));
            Assert.Contains(("Save to file", "Success"), GetActionRows(wizard));
            wizard.Close();
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG009_12_FailedObjectIsReportedAndContinueOnErrorStillGeneratesTheRest()
    {
        using var env = new IsolatedSettingsEnv();
        string dir = CreateTempDirectory();
        var (window, session, _) = CreateWindow();
        window.CreateGenerateScriptsGenerator = (_, _) => new UnitsGenerateScriptsGenerator(SaveScriptsUnits);
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            string target = Path.Combine(dir, "objects");
            await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.OneFilePerObject, target, continueOnError: true);

            Assert.Equal(
            [
                ("Getting the list of objects from 'Sales'.", "Success"),
                ("Preparing dbo.Customers", "Success"),
                ("Preparing dbo.uspSecret", "Error"),
                ("Preparing dbo.Orders", "Success"),
                ("Save to file", "Success")
            ], GetActionRows(wizard));
            Assert.Equal(
                ["dbo.Customers.Table.sql", "dbo.Orders.Table.sql"],
                Directory.GetFiles(target).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal).ToArray());
            Assert.True(Find<Button>(wizard, "WizardFinish").IsEnabled);
            wizard.Close();
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG009_12_ContinueOnErrorFalseStopsAtTheFailedObjectAndWritesNothing()
    {
        using var env = new IsolatedSettingsEnv();
        string dir = CreateTempDirectory();
        var (window, session, _) = CreateWindow();
        window.CreateGenerateScriptsGenerator = (_, _) => new UnitsGenerateScriptsGenerator(SaveScriptsUnits);
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            string path = Path.Combine(dir, "script.sql");
            await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.SingleFile, path);

            Assert.Equal(
            [
                ("Getting the list of objects from 'Sales'.", "Success"),
                ("Preparing dbo.Customers", "Success"),
                ("Preparing dbo.uspSecret", "Error")
            ], GetActionRows(wizard));
            Assert.False(File.Exists(path));
            wizard.Close();
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task D37_ExistingFileWithOverwriteOffShowsErrorOnSaveToFileRow()
    {
        using var env = new IsolatedSettingsEnv();
        string dir = CreateTempDirectory();
        var (window, session, _) = CreateWindow();
        window.CreateGenerateScriptsGenerator = (_, _) => new FakeGenerateScriptsGenerator();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            string path = Path.Combine(dir, "script.sql");
            await File.WriteAllTextAsync(path, "keep", TestContext.Current.CancellationToken);
            await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.SingleFile, path, overwrite: false);

            Assert.Equal(("Save to file", "Error"), GetActionRows(wizard)[^1]);
            Assert.Equal("keep", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            wizard.Close();
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task D37_CaptureSaveToFileScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D37_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            using var env = new IsolatedSettingsEnv();
            string dir = CreateTempDirectory();
            var (window, session, _) = CreateWindow();
            window.CreateGenerateScriptsGenerator = (_, _) => new UnitsGenerateScriptsGenerator(SaveScriptsUnits);
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                await ConnectAndSelectSalesAsync(window, session);
                var wizard = await OpenGenerateScriptsWizardAsync(window);
                wizard.RequestedThemeVariant = theme;
                await RunToSaveScriptsAsync(wizard, GenerateScriptsFileMode.OneFilePerObject, Path.Combine(dir, "objects"), continueOnError: true);

                var width = (int)Math.Ceiling(wizard.Bounds.Width > 0 ? wizard.Bounds.Width : wizard.Width);
                var height = (int)Math.Ceiling(wizard.Bounds.Height > 0 ? wizard.Bounds.Height : wizard.Height);
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(Path.Combine(outputDir, $"D-37-{name}.png"), new PngBitmapEncoderOptions());
                wizard.Close();
            }
            finally
            {
                window.Close();
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>Moves from Introduction to Save Scripts with the Save as script file target and waits
    /// until the run completes.</summary>
    private static async Task RunToSaveScriptsAsync(
        WizardWindow wizard,
        GenerateScriptsFileMode mode,
        string path,
        bool continueOnError = false,
        bool overwrite = true)
    {
        Click(Find<Button>(wizard, "WizardNext"));
        Update(wizard);
        Click(Find<Button>(wizard, "WizardNext"));
        Update(wizard);
        AssertCurrentStep(wizard, "Set Scripting Options");

        Find<RadioButton>(wizard, "GenerateScriptsTargetFile").IsChecked = true;
        Update(wizard);
        Find<RadioButton>(wizard, mode == GenerateScriptsFileMode.SingleFile
            ? "GenerateScriptsSingleFile"
            : "GenerateScriptsOneFilePerObject").IsChecked = true;
        Update(wizard);
        Find<CheckBox>(wizard, "GenerateScriptsOverwriteExistingFile").IsChecked = overwrite;
        Update(wizard);
        // TextChanged is raised asynchronously; flush it so the model holds the path.
        Find<TextBox>(wizard, "GenerateScriptsPathBox").Text = path;
        Update(wizard);
        var context = Assert.IsType<GenerateScriptsWizardContext>(wizard.Tag);
        if (continueOnError)
            context.Options.Advanced = context.Options.Advanced with { ContinueScriptingOnError = true };
        Update(wizard);
        // Never write outside the test directory.
        Assert.Equal(path, context.Options.CurrentPath);
        Assert.Equal(overwrite, context.Options.OverwriteExistingFile);

        Click(Find<Button>(wizard, "WizardNext"));
        Update(wizard);
        AssertCurrentStep(wizard, "Summary");
        Click(Find<Button>(wizard, "WizardNext"));
        await WaitUntilAsync(wizard, () => Find<Button>(wizard, "WizardFinish").IsEnabled);
        Update(wizard);
        AssertCurrentStep(wizard, "Save Scripts");
    }

    /// <summary>Reads the Save Scripts grid as (Action, Result) pairs, skipping the header row.</summary>
    private static (string Action, string Result)[] GetActionRows(WizardWindow wizard)
    {
        var view = Assert.Single(wizard.GetLogicalDescendants().OfType<WizardExecutionView>());
        var grid = view.Children.OfType<ScrollViewer>().Select(s => s.Content).OfType<Grid>().Single();
        return grid.Children
            .GroupBy(Grid.GetRow)
            .Where(row => row.Key > 0)
            .OrderBy(row => row.Key)
            .Select(row =>
            {
                string action = row.Where(c => Grid.GetColumn(c) == 0).OfType<TextBlock>().Single().Text ?? string.Empty;
                var cell = row.Single(c => Grid.GetColumn(c) == 1);
                string result = cell switch
                {
                    TextBlock text => text.Text ?? string.Empty,
                    HyperlinkButton link => link.Content?.ToString() ?? string.Empty,
                    _ => string.Empty
                };
                return (action, result.Split("  ", 2)[^1]);
            })
            .ToArray();
    }

    private static string CreateTempDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"tsdm-d37-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Reports a fixed list of units and honors Continue scripting on Error like the SMO
    /// generator: a failed unit throws when the option is off (DLG-009 §7 rule 8).</summary>
    private sealed class UnitsGenerateScriptsGenerator(IReadOnlyList<GenerateScriptsUnit> units) : IGenerateScriptsGenerator
    {
        public Task<GenerateScriptsGenerationResult> GenerateAsync(
            GenerateScriptsSelectionSnapshot selection,
            GenerateScriptsOptionsSnapshot options,
            IProgress<GenerateScriptsGenerationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            progress?.Report(new(GenerateScriptsGenerationStage.GettingObjectList, 0, 0, selection.DatabaseName, null));
            var objects = units.Where(u => u.Kind != GenerateScriptsUnitKind.DatabaseContext).ToArray();
            for (int i = 0; i < objects.Length; i++)
            {
                progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, i, objects.Length, objects[i].DisplayName, null));
                if (objects[i].Failed && !options.Advanced.ContinueScriptingOnError)
                    throw new GenerateScriptsException(objects[i].DisplayName, objects[i].Error!);
                progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, i, objects.Length, objects[i].DisplayName, objects[i]));
            }
            return Task.FromResult(new GenerateScriptsGenerationResult(selection.DatabaseName, units));
        }
    }
}
