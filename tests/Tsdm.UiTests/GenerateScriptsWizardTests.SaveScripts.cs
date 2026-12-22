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

    [Theory]
    [InlineData(GenerateScriptsTargetKind.Clipboard)]
    [InlineData(GenerateScriptsTargetKind.NewQueryWindow)]
    public async Task DLG009_7_InMemoryTargetEnforcesLimitAndShowsLocalizedErrorDirectingToFileTarget(
        GenerateScriptsTargetKind target)
    {
        const long testLimit = 1024;
        var language = new Localizer(System.Globalization.CultureInfo.GetCultureInfo("en-US"), viewResources: DesktopApp.AppStrings);
        var selection = new GenerateScriptsSelectionSnapshot(
            "Sales", GenerateScriptsSelectionMode.EntireDatabase, [], []);
        var baseOptions = new GenerateScriptsOptionsModel(selection.Mode)
        {
            Target = target
        }.CreateSnapshot();

        string? delivered = null;
        var atLimitUpdates = new List<WizardProgress>();
        // "SELECT '<payload>'" (9 + payload) + "\nGO\n" (4) = testLimit exactly.
        string exactBatch = $"SELECT '{new string('X', (int)(testLimit - 13))}'";
        var exactGenerator = new StreamingFakeGenerateScriptsGenerator("dbo", "Items", [exactBatch]);

        await GenerateScriptsExecution.RunAsync(
            language,
            exactGenerator,
            selection,
            baseOptions,
            openInQueryWindow: (sql, _) => { delivered = sql; return Task.CompletedTask; },
            copyToClipboard: sql => { delivered = sql; return Task.CompletedTask; },
            progress: new SynchronousWizardProgress(atLimitUpdates),
            cancellationToken: TestContext.Current.CancellationToken,
            maxInMemoryScriptBytes: testLimit);

        Assert.Equal(exactBatch + "\nGO\n", delivered);
        string expectedTargetAction = target == GenerateScriptsTargetKind.Clipboard
            ? language["GenerateScriptsActionSaveToClipboard"]
            : language["GenerateScriptsActionSaveToNewQueryWindow"];
        Assert.Contains(atLimitUpdates, u => u.Action.Name == expectedTargetAction && u.Action.Status == WizardActionStatus.Success);

        // One byte over the limit must fail with the localized message and deliver nothing.
        delivered = null;
        var overLimitUpdates = new List<WizardProgress>();
        string overBatch = $"SELECT '{new string('X', (int)(testLimit - 12))}'";
        var overGenerator = new StreamingFakeGenerateScriptsGenerator("dbo", "Items", [overBatch]);

        await GenerateScriptsExecution.RunAsync(
            language,
            overGenerator,
            selection,
            baseOptions,
            openInQueryWindow: (sql, _) => { delivered = sql; return Task.CompletedTask; },
            copyToClipboard: sql => { delivered = sql; return Task.CompletedTask; },
            progress: new SynchronousWizardProgress(overLimitUpdates),
            cancellationToken: TestContext.Current.CancellationToken,
            maxInMemoryScriptBytes: testLimit);

        Assert.Null(delivered);
        var targetError = Assert.Single(overLimitUpdates, u => u.Action.Name == expectedTargetAction && u.Action.Status == WizardActionStatus.Error);
        var error = Assert.Single(targetError.Action.Errors!);
        Assert.Contains("Save as script file", error.Message, StringComparison.Ordinal);
        // No row should remain stuck in InProgress after failing.
        var finalStates = overLimitUpdates.GroupBy(u => u.ActionId).Select(g => g.Last().Action.Status).ToArray();
        Assert.DoesNotContain(WizardActionStatus.InProgress, finalStates);
    }

    [Fact]
    public async Task DLG009_7_StreamedFileTargetWritesOutputExceedingInMemoryCap()
    {
        string dir = CreateTempDirectory();
        try
        {
            const long testLimit = 1024;
            string outputPath = Path.Combine(dir, "large.sql");
            var language = new Localizer(System.Globalization.CultureInfo.GetCultureInfo("en-US"), viewResources: DesktopApp.AppStrings);
            var selection = new GenerateScriptsSelectionSnapshot(
                "Sales", GenerateScriptsSelectionMode.EntireDatabase, [], []);
            var options = new GenerateScriptsOptionsModel(selection.Mode)
            {
                Target = GenerateScriptsTargetKind.ScriptFile,
                FileMode = GenerateScriptsFileMode.SingleFile,
                SingleFilePath = outputPath
            }.CreateSnapshot();

            var batches = Enumerable.Range(0, 10)
                .Select(i => $"INSERT [dbo].[Big] VALUES ({i}, N'{new string('Z', 200)}')")
                .ToArray();
            var generator = new StreamingFakeGenerateScriptsGenerator("dbo", "Big", batches);
            var updates = new List<WizardProgress>();

            await GenerateScriptsExecution.RunAsync(
                language,
                generator,
                selection,
                options,
                openInQueryWindow: null,
                copyToClipboard: _ => Task.CompletedTask,
                progress: new SynchronousWizardProgress(updates),
                cancellationToken: TestContext.Current.CancellationToken,
                maxInMemoryScriptBytes: testLimit);

            Assert.Contains(updates, u => u.Action.Name == language["GenerateScriptsActionSaveToFile"] && u.Action.Status == WizardActionStatus.Success);
            Assert.True(new FileInfo(outputPath).Length > testLimit);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class SynchronousWizardProgress(List<WizardProgress> updates) : IProgress<WizardProgress>
    {
        public void Report(WizardProgress value) => updates.Add(value);
    }

    private sealed class StreamingFakeGenerateScriptsGenerator(string schema, string table, IReadOnlyList<string> batches)
        : IGenerateScriptsGenerator
    {
        public Task<GenerateScriptsGenerationResult> GenerateAsync(
            GenerateScriptsSelectionSnapshot selection,
            GenerateScriptsOptionsSnapshot options,
            IProgress<GenerateScriptsGenerationProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Streaming path should be used.");

        public Task GenerateToSinkAsync(
            GenerateScriptsSelectionSnapshot selection,
            GenerateScriptsOptionsSnapshot options,
            IGenerateScriptsSink sink,
            IProgress<GenerateScriptsGenerationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var header = new GenerateScriptsUnitHeader(GenerateScriptsUnitKind.Object, "Table", schema, table);
            progress?.Report(new(GenerateScriptsGenerationStage.GettingObjectList, 0, 0, selection.DatabaseName, null));
            sink.BeginPlan([header]);
            progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, 0, 1, header.DisplayName, null));
            foreach (var batch in batches)
            {
                cancellationToken.ThrowIfCancellationRequested();
                sink.WriteBatch(header, batch);
            }
            sink.CompleteUnit(header);
            progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, 0, 1, header.DisplayName,
                new GenerateScriptsUnit(header.Kind, header.TypeName, header.SchemaName, header.ObjectName, [])));
            return Task.CompletedTask;
        }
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
