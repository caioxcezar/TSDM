using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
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
    public async Task P2010_3_9_ExportTableWritesFileWithChosenDelimiters_SaveAndRunShowsRunImmediatelyOnly(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-ui-export-");
        var outPath = Path.Combine(dir.FullName, "customers.csv");
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new(
                [new("Sales", "Customer")],
                new Dictionary<string, IReadOnlyList<ImportExportColumn>>
                {
                    ["SELECT * FROM [Sales].[Customer];"] =
                        [new("Name", "nvarchar(50)", false), new("Total", "int", true)]
                })
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var wizard = await OpenExportWizardAsync(window, new AvailabilityFakeSession());
            var next = Find<Button>(wizard, "WizardNext");
            var finish = Find<Button>(wizard, "WizardFinish");
            Click(next); // Welcome -> Choose a Data Source
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportSourceDatabase").SelectedItem is "Sales");
            Click(next); // Choose a Data Source -> Choose a Destination

            Find<TextBox>(wizard, "ImportExportDestinationFileName").Text = outPath;
            Update(wizard);
            Click(next); // Choose a Destination -> Specify Table Copy or Query
            Click(next); // Specify Table Copy or Query -> Configure Flat File Destination

            var sourceTable = Find<ComboBox>(wizard, "ImportExportDestSourceTable");
            await WaitUntilAsync(wizard, () => sourceTable.SelectedItem is ComboBoxItem);
            // Choose Semicolon {;} as column delimiter and {LF} as row delimiter.
            Find<ComboBox>(wizard, "ImportExportDestColumnDelimiter").SelectedIndex = 3; // Semicolon {;}
            Update(wizard);
            Click(next); // Configure Flat File Destination -> Save and Run Package (no conversion warnings)

            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Save and Run Package");
            // P2-010 #9: Save and Run Package shows Run immediately only.
            var runImmediately = Find<CheckBox>(wizard, "ImportExportRunImmediately");
            Assert.True(runImmediately.IsChecked);
            Assert.False(runImmediately.IsEnabled);
            Assert.Single(Find<StackPanel>(wizard, "ImportExportSaveAndRunPage").Children.OfType<CheckBox>());
            Capture(wizard, theme, "save-and-run", "P-53");

            Click(next); // Save and Run Package -> Complete the Wizard
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Complete the Wizard");
            var summary = Find<TextBox>(wizard, "ImportExportSummaryText").Text ?? string.Empty;
            Assert.Contains("[Sales].[Customer]", summary, StringComparison.Ordinal);
            Assert.Contains(outPath, summary, StringComparison.Ordinal);
            Assert.Contains("Run immediately", summary, StringComparison.Ordinal);
            Capture(wizard, theme, "complete", "P-53");

            Assert.True(finish.IsEnabled);
            Click(finish); // Complete the Wizard -> Performing Operation
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Performing Operation");
            var reportButton = Find<Button>(wizard, "ImportExportReport");
            await WaitUntilAsync(wizard, () => reportButton.IsEnabled);

            // P2-010 #3: Exporting a table writes a header row and one line per row using the chosen delimiters.
            var text = await File.ReadAllTextAsync(outPath, TestContext.Current.CancellationToken);
            Assert.Equal("Name;Total\nAda;12\nGrace;\n", text);
            Assert.Contains("2 rows transferred", Find<TextBlock>(wizard, "ImportExportOperationSummary").Text,
                StringComparison.Ordinal);
            Capture(wizard, theme, "performing-success", "P-53");

            wizard.Close();
        }
        finally
        {
            window.Close();
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task P2010_5_7_ImportCsvStringToIntShowsWarningAndFailStopsLeavingNoRows(string theme)
    {
        using var settings = new ImportExportSettingsScope();
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-ui-import-");
        var csvPath = Path.Combine(dir.FullName, "items.csv");
        await File.WriteAllTextAsync(csvPath, "Code,Name\n10,Alpha\nbad,Beta\n", TestContext.Current.CancellationToken);

        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([])
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark,
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, new AvailabilityFakeSession());
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData").Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var next = Find<Button>(wizard, "WizardNext");
            var finish = Find<Button>(wizard, "WizardFinish");

            Click(next); // Welcome -> Choose a Data Source
            Find<TextBox>(wizard, "ImportExportSourceFileName").Text = csvPath;
            Update(wizard);
            Click(next); // Choose a Data Source -> Choose a Destination
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");
            Click(next); // Choose a Destination -> Select Source Tables and Views

            await WaitUntilAsync(wizard, () => Rows(wizard).Count == 1);
            // Open Column Mappings and change Code from varchar(50) to int.
            Click(Find<Button>(wizard, "ImportExportEditMappings"));
            var mappingsDialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            MappingCells<ComboBox>(mappingsDialog, "ImportExportMapType")[0].SelectedItem = "int";
            Update(mappingsDialog);
            Click(FindIn<Button>(mappingsDialog, "ImportExportMappingOk"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);

            // P2-010 #7: Next lands on Review Data Type Mapping showing a warning for string -> int.
            Click(next);
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Review Data Type Mapping");
            var severities = wizard.GetLogicalDescendants().OfType<TextBlock>()
                .Where(tb => tb.Name == "ImportExportReviewColumnSeverity")
                .Select(tb => tb.Text ?? string.Empty)
                .ToArray();
            Assert.Equal(["⚠", "✓"], severities);
            Assert.Equal("Fail",
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(wizard, "ImportExportGlobalOnError").SelectedItem).Content);
            Capture(wizard, theme, "review-mapping", "P-53");

            // Double-click the warning row to open Column Conversion Details.
            var warningBadge = wizard.GetLogicalDescendants().OfType<TextBlock>()
                .First(tb => tb.Name == "ImportExportReviewColumnSeverity");
            warningBadge.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent,
                new PointerPressedEventArgs(warningBadge, new Pointer(0, PointerType.Mouse, true), warningBadge,
                    new Point(0, 0), 0, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                    KeyModifiers.None)));
            var detailsDialog = await WaitForAsync(wizard, () => wizard.OwnedWindows.OfType<Window>().SingleOrDefault());
            Assert.Equal("Column Conversion Details", detailsDialog.Title);
            Click(FindIn<Button>(detailsDialog, "ImportExportDetailsCancel"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.Count == 0);

            Click(next); // Review Data Type Mapping -> Save and Run Package
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Save and Run Package");
            Click(next); // Save and Run Package -> Complete the Wizard
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Complete the Wizard");
            Click(finish); // Complete the Wizard -> Performing Operation

            await WaitUntilAsync(wizard, () => Find<Button>(wizard, "ImportExportReport").IsEnabled);
            var messages = wizard.GetLogicalDescendants().OfType<TextBlock>()
                .Where(tb => tb.Name == "ImportExportStepMessage")
                .Select(tb => tb.Text ?? string.Empty)
                .ToArray();
            Assert.Contains(messages, m => m.Contains("Row 2", StringComparison.Ordinal));
            var session = Assert.Single(catalogs["Sales"].Sessions);
            Assert.True(session.RolledBack);
            Assert.False(session.Committed);
            Capture(wizard, theme, "performing-error", "P-53");

            wizard.Close();
        }
        finally
        {
            window.Close();
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2010_8_PerformingOperationShowsActionStatusMessageAndStopInterruptsRun()
    {
        using var settings = new ImportExportSettingsScope();
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-ui-stop-");
        var csvPath = Path.Combine(dir.FullName, "items.csv");
        await File.WriteAllTextAsync(csvPath, "Id,Name\n1,Ada\n2,Grace\n", TestContext.Current.CancellationToken);

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([])
            {
                OnBeforeWriteBatch = async token =>
                {
                    started.TrySetResult();
                    await Task.Delay(TimeSpan.FromSeconds(30), token);
                }
            }
        };
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, new AvailabilityFakeSession());
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData").Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var next = Find<Button>(wizard, "WizardNext");
            var finish = Find<Button>(wizard, "WizardFinish");

            Click(next);
            Find<TextBox>(wizard, "ImportExportSourceFileName").Text = csvPath;
            Update(wizard);
            Click(next);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");
            Click(next);
            await WaitUntilAsync(wizard, () => Rows(wizard).Count == 1);
            Click(next); // Select Source Tables -> Save and Run Package
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Save and Run Package");
            Click(next); // Save and Run Package -> Complete the Wizard
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Complete the Wizard");
            Click(finish); // Complete the Wizard -> Performing Operation

            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var stop = Find<Button>(wizard, "ImportExportStop");
            Assert.True(stop.IsEnabled);

            // P2-010 #8: Stop interrupts the run and keeps Performing Operation open with Stopped status.
            Click(stop);
            await WaitUntilAsync(wizard, () => Find<Button>(wizard, "ImportExportReport").IsEnabled);
            Assert.True(wizard.IsVisible);
            Assert.False(stop.IsEnabled);
            var session = Assert.Single(catalogs["Sales"].Sessions);
            Assert.True(session.RolledBack);
            Assert.False(session.Committed);

            var headers = Find<Grid>(wizard, "ImportExportOperationGrid").Children.OfType<TextBlock>()
                .Take(3).Select(tb => tb.Text ?? string.Empty).ToArray();
            Assert.Equal(["Action", "Status", "Message"], headers);
            Assert.Contains("stopped", Find<TextBlock>(wizard, "ImportExportOperationSummary").Text,
                StringComparison.OrdinalIgnoreCase);

            // Footer Cancel button is now Close.
            Assert.Equal("Close", Find<Button>(wizard, "WizardCancel").Content?.ToString());
            wizard.Close();
        }
        finally
        {
            window.Close();
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task P2010_8_PerformingOperationShowsErrorStepWhenOpenDestinationOrExecuteFails()
    {
        using var settings = new ImportExportSettingsScope();
        var dir = Directory.CreateTempSubdirectory("tsdm-p53-ui-open-err-");
        var csvPath = Path.Combine(dir.FullName, "items.csv");
        await File.WriteAllTextAsync(csvPath, "Id,Name\n1,Ada\n", TestContext.Current.CancellationToken);

        var openError = "Destination server unreachable.";
        var catalogs = new Dictionary<string, FakeImportExportCatalog>
        {
            ["Sales"] = new([])
            {
                OnOpenDestination = _ => Task.FromException<IImportExportDestinationSession>(
                    new InvalidOperationException(openError))
            }
        };
        var window = new MainWindow
        {
            ListImportExportDatabases = (_, _, _) => Task.FromResult<IReadOnlyList<string>>(["Sales"]),
            OpenImportExportCatalog = (options, _) => catalogs[options.Database]
        };
        window.Show();
        try
        {
            var (view, databases) = await ConnectAndExpandDatabasesAsync(window, new AvailabilityFakeSession());
            var sales = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData").Command!.Execute(null);
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var next = Find<Button>(wizard, "WizardNext");
            var finish = Find<Button>(wizard, "WizardFinish");

            Click(next);
            Find<TextBox>(wizard, "ImportExportSourceFileName").Text = csvPath;
            Update(wizard);
            Click(next);
            await WaitUntilAsync(wizard, () => Find<ComboBox>(wizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");
            Click(next);
            await WaitUntilAsync(wizard, () => Rows(wizard).Count == 1);
            Click(next); // Select Source Tables -> Save and Run Package
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Save and Run Package");
            Click(next); // Save and Run Package -> Complete the Wizard
            await WaitUntilAsync(wizard, () => CurrentStep(wizard) == "Complete the Wizard");
            Click(finish); // Complete the Wizard -> Performing Operation

            await WaitUntilAsync(wizard, () => Find<Button>(wizard, "ImportExportReport").IsEnabled);
            var messages = wizard.GetLogicalDescendants().OfType<TextBlock>()
                .Where(tb => tb.Name == "ImportExportStepMessage")
                .Select(tb => tb.Text ?? string.Empty)
                .ToArray();
            Assert.Contains(openError, messages);
            Assert.Contains(wizard.GetLogicalDescendants().OfType<HyperlinkButton>(),
                link => link.Name == "ImportExportStepStatus");
            Assert.Contains("failed", Find<TextBlock>(wizard, "ImportExportOperationSummary").Text,
                StringComparison.OrdinalIgnoreCase);
            wizard.Close();

            // Also verify an unexpected exception thrown out of ExecuteAsync before ImportExportRunner runs
            // is surfaced by WizardWindow rather than swallowed.
            var openCalls = 0;
            window.OpenImportExportCatalog = (options, _) =>
            {
                if (++openCalls >= 2)
                    throw new InvalidOperationException("Catalog factory failed.");
                return catalogs[options.Database];
            };
            Assert.Single(GetTasksMenuItems(view, sales), item => item.Name == "ObjectExplorerImportData").Command!.Execute(null);
            var secondWizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            var secondNext = Find<Button>(secondWizard, "WizardNext");
            var secondFinish = Find<Button>(secondWizard, "WizardFinish");

            Click(secondNext);
            Find<TextBox>(secondWizard, "ImportExportSourceFileName").Text = csvPath;
            Update(secondWizard);
            Click(secondNext);
            await WaitUntilAsync(secondWizard, () => Find<ComboBox>(secondWizard, "ImportExportDestinationDatabase").SelectedItem is "Sales");
            Click(secondNext);
            await WaitUntilAsync(secondWizard, () => Rows(secondWizard).Count == 1);
            Click(secondNext);
            await WaitUntilAsync(secondWizard, () => CurrentStep(secondWizard) == "Save and Run Package");
            Click(secondNext);
            await WaitUntilAsync(secondWizard, () => CurrentStep(secondWizard) == "Complete the Wizard");
            Click(secondFinish);

            await WaitUntilAsync(secondWizard, () => Find<Button>(secondWizard, "ImportExportReport").IsEnabled);
            var secondMessages = secondWizard.GetLogicalDescendants().OfType<TextBlock>()
                .Where(tb => tb.Name == "ImportExportStepMessage")
                .Select(tb => tb.Text ?? string.Empty)
                .ToArray();
            Assert.Contains("Catalog factory failed.", secondMessages);
            Assert.Contains(secondWizard.GetLogicalDescendants().OfType<HyperlinkButton>(),
                link => link.Name == "ImportExportStepStatus");
            secondWizard.Close();
        }
        finally
        {
            window.Close();
            dir.Delete(recursive: true);
        }
    }
}
