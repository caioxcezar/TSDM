using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class GenerateScriptsWizardTests
{
    [AvaloniaFact]
    public async Task DLG009_1_DatabaseTasksGenerateScriptsOpensWizardWithFiveSteps()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, catalog) = CreateWindow();
        window.Show();
        try
        {
            var sales = await ConnectAndSelectSalesAsync(window, session);
            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var menuItems = explorerView.BuildNodeContextMenuItems(sales);
            var tasks = Assert.Single(menuItems.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks");
            var generateScripts = Assert.Single(
                tasks.Items.OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerGenerateScripts");

            Assert.True(generateScripts.IsEnabled);
            Assert.NotNull(generateScripts.Command);
            Assert.True(generateScripts.Command!.CanExecute(null));
            generateScripts.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<WizardWindow>().Any());

            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Generate Scripts", wizard.Title);
            Assert.Equal(
                ["Introduction", "Choose Objects", "Set Scripting Options", "Summary", "Save Scripts"],
                GetStepTitles(wizard));
            AssertCurrentStep(wizard, "Introduction");

            // Ensure no reference-app branding in Introduction text.
            var texts = wizard.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToArray();
            Assert.Contains(texts, t => t.Contains("Generate scripts for database objects.", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, t => t.Contains("Database Engine", StringComparison.Ordinal));

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
            Assert.Equal("Sales", catalog.RequestedDatabase);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_2_DoNotShowThisPageAgainStartsLaterRunsAtChooseObjects()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);

            // First run: starts at Introduction.
            var wizard1 = await OpenGenerateScriptsWizardAsync(window);
            AssertCurrentStep(wizard1, "Introduction");

            var skipCheck = Find<CheckBox>(wizard1, "GenerateScriptsSkipIntroduction");
            Assert.False(skipCheck.IsChecked == true);
            skipCheck.IsChecked = true;
            Update(wizard1);

            Click(Find<Button>(wizard1, "WizardCancel"));
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<WizardWindow>().Any());

            // Second run: starts at Choose Objects, with all 5 steps still listed.
            var wizard2 = await OpenGenerateScriptsWizardAsync(window);
            Assert.Equal(
                ["Introduction", "Choose Objects", "Set Scripting Options", "Summary", "Save Scripts"],
                GetStepTitles(wizard2));
            AssertCurrentStep(wizard2, "Choose Objects");

            // User can still navigate back to Introduction via Previous.
            var previous = Find<Button>(wizard2, "WizardPrevious");
            Assert.True(previous.IsEnabled);
            Click(previous);
            Update(wizard2);
            AssertCurrentStep(wizard2, "Introduction");

            Click(Find<Button>(wizard2, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_3_SpecificObjectsWithNothingCheckedDisablesNext()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Choose Objects");

            var entireRadio = Find<RadioButton>(wizard, "GenerateScriptsEntireDatabase");
            var specificRadio = Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects");
            var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
            var selectAll = Find<Button>(wizard, "GenerateScriptsSelectAll");
            var deselectAll = Find<Button>(wizard, "GenerateScriptsDeselectAll");
            var next = Find<Button>(wizard, "WizardNext");

            await WaitUntilAsync(wizard, () => tree.Items.Count == 3);

            // Entire database is default: tree and buttons disabled, Next enabled.
            Assert.True(entireRadio.IsChecked == true);
            Assert.False(tree.IsEnabled);
            Assert.False(selectAll.IsEnabled);
            Assert.False(deselectAll.IsEnabled);
            Assert.True(next.IsEnabled);

            // Switch to Select specific database objects with nothing checked: Next disabled.
            specificRadio.IsChecked = true;
            Update(wizard);
            Assert.True(tree.IsEnabled);
            Assert.True(selectAll.IsEnabled);
            Assert.True(deselectAll.IsEnabled);
            Assert.False(next.IsEnabled);

            // Select All enables Next; Deselect All disables Next again.
            Click(selectAll);
            Update(wizard);
            Assert.True(next.IsEnabled);

            Click(deselectAll);
            Update(wizard);
            Assert.False(next.IsEnabled);

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_4_CheckingTablesChecksAllAndUncheckingOneMakesParentTriState()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);

            var specificRadio = Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects");
            var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
            var next = Find<Button>(wizard, "WizardNext");
            await WaitUntilAsync(wizard, () => tree.Items.Count == 3);

            specificRadio.IsChecked = true;
            Update(wizard);
            Assert.False(next.IsEnabled);

            var tablesItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Tables");
            var tablesCheck = Assert.IsAssignableFrom<CheckBox>(tablesItem.Header);

            // Expand Tables to lazily load child table nodes.
            tablesItem.IsExpanded = true;
            await WaitUntilAsync(wizard, () =>
                tablesItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.Orders"));

            var tableChecks = tablesItem.Items.OfType<TreeViewItem>()
                .Select(i => Assert.IsAssignableFrom<CheckBox>(i.Header))
                .ToArray();
            Assert.Equal(["dbo.Customers", "dbo.Orders", "sales.Invoices"],
                tableChecks.Select(c => c.Content?.ToString() ?? string.Empty).ToArray());

            // Checking Tables checks every table and enables Next.
            ClickCheckBox(wizard, tablesCheck);
            Update(wizard);
            Assert.Equal(true, tablesCheck.IsChecked);
            Assert.All(tableChecks, c => Assert.Equal(true, c.IsChecked));
            Assert.True(next.IsEnabled);

            // Unchecking one table makes the parent tri-state (null).
            ClickCheckBox(wizard, tableChecks[1]);
            Update(wizard);
            Assert.Null(tablesCheck.IsChecked);
            Assert.Equal(true, tableChecks[0].IsChecked);
            Assert.Equal(false, tableChecks[1].IsChecked);
            Assert.Equal(true, tableChecks[2].IsChecked);
            Assert.True(next.IsEnabled);

            // Unchecking the remaining tables unchecks parent and disables Next.
            ClickCheckBox(wizard, tableChecks[0]);
            ClickCheckBox(wizard, tableChecks[2]);
            Update(wizard);
            Assert.Equal(false, tablesCheck.IsChecked);
            Assert.False(next.IsEnabled);

            // Space toggles selected tree node; * expands a category node.
            var viewsItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Views");
            tree.SelectedItem = viewsItem;
            Update(wizard);
            tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Multiply });
            await WaitUntilAsync(wizard, () =>
                viewsItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.ActiveCustomers"));

            tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space });
            Update(wizard);
            Assert.Equal(true, Assert.IsAssignableFrom<CheckBox>(viewsItem.Header).IsChecked);
            Assert.True(next.IsEnabled);

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_5_SetScriptingOptionsOffersFileClipboardNewWindowAndAdvanced()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            // Advance Introduction -> Choose Objects -> Set Scripting Options.
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Set Scripting Options");

            var fileRadio = Find<RadioButton>(wizard, "GenerateScriptsTargetFile");
            var singleFileRadio = Find<RadioButton>(wizard, "GenerateScriptsSingleFile");
            var onePerObjectRadio = Find<RadioButton>(wizard, "GenerateScriptsOneFilePerObject");
            var pathLabel = Find<TextBlock>(wizard, "GenerateScriptsPathLabel");
            var pathBox = Find<TextBox>(wizard, "GenerateScriptsPathBox");
            var browseButton = Find<Button>(wizard, "GenerateScriptsBrowse");
            var overwriteCheck = Find<CheckBox>(wizard, "GenerateScriptsOverwriteExistingFile");
            var utf8Radio = Find<RadioButton>(wizard, "GenerateScriptsEncodingUtf8");
            var unicodeRadio = Find<RadioButton>(wizard, "GenerateScriptsEncodingUnicode");
            var ansiRadio = Find<RadioButton>(wizard, "GenerateScriptsEncodingAnsi");
            var clipboardRadio = Find<RadioButton>(wizard, "GenerateScriptsTargetClipboard");
            var newQueryRadio = Find<RadioButton>(wizard, "GenerateScriptsTargetNewQueryWindow");
            var advancedButton = Find<Button>(wizard, "GenerateScriptsAdvanced");
            var nextButton = Find<Button>(wizard, "WizardNext");

            // Defaults (DLG-009 §5, §10): Save as script file preselected, single file, overwrite on, UTF-8 default.
            Assert.Equal("Save as script file", fileRadio.Content?.ToString());
            Assert.Equal("Single script file", singleFileRadio.Content?.ToString());
            Assert.Equal("One script file per object", onePerObjectRadio.Content?.ToString());
            Assert.Equal("Save to clipboard", clipboardRadio.Content?.ToString());
            Assert.Equal("Open in new query window", newQueryRadio.Content?.ToString());
            Assert.Equal("Advanced", advancedButton.Content?.ToString());

            Assert.True(fileRadio.IsChecked == true);
            Assert.True(singleFileRadio.IsChecked == true);
            Assert.Equal("File name:", pathLabel.Text);
            Assert.EndsWith("script.sql", pathBox.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.True(overwriteCheck.IsChecked == true);
            Assert.True(utf8Radio.IsChecked == true);
            Assert.True(advancedButton.IsEnabled);
            Assert.True(nextButton.IsEnabled);

            // Switch to One script file per object: label becomes "Directory name:".
            onePerObjectRadio.IsChecked = true;
            Update(wizard);
            Assert.Equal("Directory name:", pathLabel.Text);
            Assert.False((pathBox.Text ?? string.Empty).EndsWith("script.sql", StringComparison.Ordinal));

            // Clearing the path disables Next while file target is selected.
            pathBox.Text = "";
            Update(wizard);
            Assert.False(nextButton.IsEnabled);

            // Switching to Save to clipboard disables file controls, re-enables Next, keeps Advanced enabled.
            clipboardRadio.IsChecked = true;
            Update(wizard);
            Assert.False(singleFileRadio.IsEnabled);
            Assert.False(onePerObjectRadio.IsEnabled);
            Assert.False(pathBox.IsEnabled);
            Assert.False(browseButton.IsEnabled);
            Assert.False(overwriteCheck.IsEnabled);
            Assert.False(utf8Radio.IsEnabled);
            Assert.False(unicodeRadio.IsEnabled);
            Assert.False(ansiRadio.IsEnabled);
            Assert.True(advancedButton.IsEnabled);
            Assert.True(nextButton.IsEnabled);

            // Switching to Open in new query window keeps Advanced and Next enabled.
            newQueryRadio.IsChecked = true;
            Update(wizard);
            Assert.True(advancedButton.IsEnabled);
            Assert.True(nextButton.IsEnabled);

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_6_AdvancedDialogPreservesSelectionsThroughGeneration()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        var generator = new FakeGenerateScriptsGenerator();
        window.CreateGenerateScriptsGenerator = (_, _) => generator;
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            // Advance Introduction -> Choose Objects -> Set Scripting Options.
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Set Scripting Options");

            // Open modal Advanced Scripting Options dialog.
            Click(Find<Button>(wizard, "GenerateScriptsAdvanced"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>().Any());

            var advDialog = Assert.Single(wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>());
            Update(advDialog);
            Assert.Equal("Advanced Scripting Options", advDialog.Title);
            Assert.Equal("OK", Find<Button>(advDialog, "GenerateScriptsAdvancedOk").Content?.ToString());
            Assert.Equal("Cancel", Find<Button>(advDialog, "GenerateScriptsAdvancedCancel").Content?.ToString());

            var generalEntries = advDialog.Entries
                .Where(e => e.Category.Id == GenerateScriptsOptionsModel.GeneralCategoryId)
                .ToArray();
            var tableViewEntries = advDialog.Entries
                .Where(e => e.Category.Id == GenerateScriptsOptionsModel.TableViewCategoryId)
                .ToArray();

            Assert.Equal("General", generalEntries[0].Category.Label);
            Assert.Equal("Table/View Options", tableViewEntries[0].Category.Label);

            // Verify all 25 documented General option names and Entire-Database defaults (DLG-009 §5).
            var expectedGeneral = new (string Label, string DefaultValue)[]
            {
                ("ANSI Padding", "False"),
                ("Append to File", "False"),
                ("Check for object existence", "False"),
                ("Continue scripting on Error", "False"),
                ("Convert UDDTs to Base Types", "False"),
                ("Generate Script for Dependent Objects", "True"),
                ("Include Descriptive Headers", "True"),
                ("Include Scripting Parameters Header", "False"),
                ("Include system constraint names", "False"),
                ("Include unsupported statements", "False"),
                ("Schema qualify object names.", "True"),
                ("Script Bindings", "False"),
                ("Script Collation", "False"),
                ("Script Defaults", "True"),
                ("Script DROP and CREATE", nameof(GenerateScriptsDropAndCreate.ScriptCreate)),
                ("Script Extended Properties", "True"),
                ("Script for Server Version", "SQL Server 2022"),
                ("Script for the database engine edition", "Microsoft SQL Server Standard Edition"),
                ("Script for the database engine type", "Stand-alone instance"),
                ("Script Logins", "False"),
                ("Script Object-Level Permissions", "False"),
                ("Script Owner", "False"),
                ("Script Statistics", nameof(GenerateScriptsStatisticsMode.DoNotScriptStatistics)),
                ("Script USE DATABASE", "True"),
                ("Types of data to script", nameof(GenerateScriptsDataTypes.SchemaOnly))
            };
            Assert.Equal(expectedGeneral, generalEntries.Select(e => (e.Label, e.Value)).ToArray());

            // Verify all 10 documented Table/View Options names and Entire-Database defaults (DLG-009 §5).
            var expectedTableView = new (string Label, string DefaultValue)[]
            {
                ("Script Change Tracking", "False"),
                ("Script Check Constraints", "True"),
                ("Script Data Compression Options", "True"),
                ("Script Foreign Keys", "True"),
                ("Script Full-Text Indexes", "False"),
                ("Script Indexes", "True"),
                ("Script Primary Keys", "True"),
                ("Script Triggers", "False"),
                ("Script Unique Keys", "True"),
                ("Script Xml Compression Options", "True")
            };
            Assert.Equal(expectedTableView, tableViewEntries.Select(e => (e.Label, e.Value)).ToArray());

            // Edit options and click Cancel -> changes must be discarded.
            advDialog.Entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptTriggers).Value = "True";
            Click(Find<Button>(advDialog, "GenerateScriptsAdvancedCancel"));
            await WaitUntilAsync(wizard, () => !wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>().Any());

            var context = Assert.IsType<GenerateScriptsWizardContext>(wizard.Tag);
            Assert.False(context.Options.Advanced.ScriptTriggers);

            // Re-open Advanced, edit options, and click OK -> changes preserved.
            Click(Find<Button>(wizard, "GenerateScriptsAdvanced"));
            await WaitUntilAsync(wizard, () => wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>().Any());
            var advDialog2 = Assert.Single(wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>());
            Update(advDialog2);

            advDialog2.Entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptTriggers).Value = "True";
            advDialog2.Entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionTypesOfDataToScript).Value = nameof(GenerateScriptsDataTypes.SchemaAndData);
            advDialog2.Entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptDropAndCreate).Value = nameof(GenerateScriptsDropAndCreate.ScriptDropAndCreate);
            Click(Find<Button>(advDialog2, "GenerateScriptsAdvancedOk"));
            await WaitUntilAsync(wizard, () => !wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>().Any());

            Assert.True(context.Options.Advanced.ScriptTriggers);
            Assert.Equal(GenerateScriptsDataTypes.SchemaAndData, context.Options.Advanced.TypesOfDataToScript);
            Assert.Equal(GenerateScriptsDropAndCreate.ScriptDropAndCreate, context.Options.Advanced.ScriptDropAndCreate);

            // Choose Open in new query window and advance to Summary.
            Find<RadioButton>(wizard, "GenerateScriptsTargetNewQueryWindow").IsChecked = true;
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Summary");

            // Summary preserves Source, Target, and Options (General & Table/View Options collapsed by default).
            var summaryTree = Find<TreeView>(wizard, "GenerateScriptsSummaryTree");
            var rootItems = summaryTree.Items.OfType<TreeViewItem>().ToArray();
            Assert.Equal(["Source", "Target", "Options"], rootItems.Select(i => i.Header?.ToString() ?? string.Empty).ToArray());

            var targetHeaders = rootItems[1].Items.OfType<TreeViewItem>().Select(i => i.Header?.ToString() ?? string.Empty).ToArray();
            Assert.Contains("Destination: Save to new query window", targetHeaders);

            var optionCategories = rootItems[2].Items.OfType<TreeViewItem>().ToArray();
            Assert.Equal(["General", "Table/View Options"], optionCategories.Select(i => i.Header?.ToString() ?? string.Empty).ToArray());
            Assert.False(optionCategories[0].IsExpanded);
            Assert.False(optionCategories[1].IsExpanded);

            var generalSummaryRows = optionCategories[0].Items.OfType<TreeViewItem>().Select(i => i.Header?.ToString()).ToArray();
            var tableViewSummaryRows = optionCategories[1].Items.OfType<TreeViewItem>().Select(i => i.Header?.ToString()).ToArray();
            Assert.Contains("Types of data to script: Schema and data", generalSummaryRows);
            Assert.Contains("Script DROP and CREATE: Script DROP and CREATE", generalSummaryRows);
            Assert.Contains("Script Triggers: True", tableViewSummaryRows);

            Click(Find<Button>(wizard, "WizardNext"));
            await WaitUntilAsync(wizard, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any());
            Assert.Equal(GenerateScriptsDataTypes.SchemaAndData, generator.Options?.Advanced.TypesOfDataToScript);
            Click(Find<Button>(wizard, "WizardFinish"));
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<WizardWindow>().Any());

            // DLG-009 §7 rule 12: Advanced options are not persisted across wizard runs.
            var wizard2 = await OpenGenerateScriptsWizardAsync(window);
            var context2 = Assert.IsType<GenerateScriptsWizardContext>(wizard2.Tag);
            Assert.False(context2.Options.Advanced.ScriptTriggers);
            Assert.Equal(GenerateScriptsDataTypes.SchemaOnly, context2.Options.Advanced.TypesOfDataToScript);
            Click(Find<Button>(wizard2, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG009_13_NoSaveAsNotebookOptionIsShown()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);

            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Set Scripting Options");

            var page = Find<GenerateScriptsSetOptionsPage>(wizard, "GenerateScriptsSetOptionsPage");
            var radioLabels = page.GetLogicalDescendants()
                .OfType<RadioButton>()
                .Select(r => r.Content?.ToString() ?? string.Empty)
                .ToArray();
            var textLabels = page.GetLogicalDescendants()
                .OfType<TextBlock>()
                .Select(t => t.Text ?? string.Empty)
                .ToArray();

            Assert.DoesNotContain(radioLabels, label => label.Contains("notebook", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(textLabels, label => label.Contains("notebook", StringComparison.OrdinalIgnoreCase));

            Click(Find<Button>(wizard, "WizardCancel"));
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D36_CaptureSaveScriptsScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D36_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "D-36-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "D-36-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string path)
        {
            using var env = new IsolatedSettingsEnv();
            var (window, session, _) = CreateWindow();
            window.CreateGenerateScriptsGenerator = (_, _) => new FakeGenerateScriptsGenerator();
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                await ConnectAndSelectSalesAsync(window, session);
                var wizard = await OpenGenerateScriptsWizardAsync(window);
                wizard.RequestedThemeVariant = theme;
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);
                Find<RadioButton>(wizard, "GenerateScriptsTargetNewQueryWindow").IsChecked = true;
                Update(wizard);
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);
                Click(Find<Button>(wizard, "WizardNext"));
                await WaitUntilAsync(wizard, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any());
                Update(wizard);

                var width = (int)Math.Ceiling(wizard.Bounds.Width > 0 ? wizard.Bounds.Width : wizard.Width);
                var height = (int)Math.Ceiling(wizard.Bounds.Height > 0 ? wizard.Bounds.Height : wizard.Height);
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(path, new PngBitmapEncoderOptions());
                wizard.Close();
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public async Task D35_CaptureSetOptionsAndAdvancedScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D35_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "D-35-light.png"), Path.Combine(outputDir, "D-35-advanced-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "D-35-dark.png"), Path.Combine(outputDir, "D-35-advanced-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string setOptionsPath, string advancedPath)
        {
            using var env = new IsolatedSettingsEnv();
            var (window, session, _) = CreateWindow();
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                await ConnectAndSelectSalesAsync(window, session);
                var wizard = await OpenGenerateScriptsWizardAsync(window);
                wizard.RequestedThemeVariant = theme;

                // Advance to Set Scripting Options.
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);

                SaveWindowPng(wizard, setOptionsPath);

                // Open Advanced Scripting Options dialog and capture it.
                Click(Find<Button>(wizard, "GenerateScriptsAdvanced"));
                await WaitUntilAsync(wizard, () => wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>().Any());
                var advDialog = Assert.Single(wizard.OwnedWindows.OfType<GenerateScriptsAdvancedOptionsDialog>());
                advDialog.RequestedThemeVariant = theme;
                Update(advDialog);

                SaveWindowPng(advDialog, advancedPath);

                advDialog.Close();
                wizard.Close();
            }
            finally
            {
                window.Close();
            }
        }

        static void SaveWindowPng(Window target, string path)
        {
            var width = (int)Math.Ceiling(target.Bounds.Width > 0 ? target.Bounds.Width : target.Width);
            var height = (int)Math.Ceiling(target.Bounds.Height > 0 ? target.Bounds.Height : target.Height);
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(target);
            bitmap.Save(path, new PngBitmapEncoderOptions());
        }
    }

    [AvaloniaFact]
    public async Task D34_CaptureGenerateScriptsWizardScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D34_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "D-34-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "D-34-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string outputPath)
        {
            using var env = new IsolatedSettingsEnv();
            var (window, session, _) = CreateWindow();
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                await ConnectAndSelectSalesAsync(window, session);
                var wizard = await OpenGenerateScriptsWizardAsync(window);
                wizard.RequestedThemeVariant = theme;

                // Advance to Choose Objects and show tri-state Tables expanded.
                Click(Find<Button>(wizard, "WizardNext"));
                Update(wizard);

                var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
                await WaitUntilAsync(wizard, () => tree.Items.Count == 3);
                Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects").IsChecked = true;
                Update(wizard);

                var tablesItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == "GenerateScriptsCategory_Tables");
                tablesItem.IsExpanded = true;
                await WaitUntilAsync(wizard, () =>
                    tablesItem.Items.OfType<TreeViewItem>().Any(i => i.Name == "GenerateScriptsObject_dbo.Orders"));

                ClickCheckBox(wizard, Assert.IsAssignableFrom<CheckBox>(tablesItem.Header));
                Update(wizard);
                var ordersCheck = Assert.IsAssignableFrom<CheckBox>(
                    tablesItem.Items.OfType<TreeViewItem>().Single(i => i.Name == "GenerateScriptsObject_dbo.Orders").Header);
                ClickCheckBox(wizard, ordersCheck);
                Update(wizard);

                var width = (int)Math.Ceiling(wizard.Bounds.Width > 0 ? wizard.Bounds.Width : wizard.Width);
                var height = (int)Math.Ceiling(wizard.Bounds.Height > 0 ? wizard.Bounds.Height : wizard.Height);
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
                bitmap.Render(wizard);
                bitmap.Save(outputPath, new PngBitmapEncoderOptions());

                wizard.Close();
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static (MainWindow Window, FakeServerSession Session, FakeGenerateScriptsCatalog Catalog) CreateWindow()
    {
        var session = new FakeServerSession();
        var catalog = new FakeGenerateScriptsCatalog();
        var window = new MainWindow
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            CreateGenerateScriptsCatalog = (_, databaseName) =>
            {
                catalog.RequestedDatabase = databaseName;
                return catalog;
            }
        };
        return (window, session, catalog);
    }

    private static async Task<ObjectExplorerNode> ConnectAndSelectSalesAsync(MainWindow window, FakeServerSession session)
    {
        Update(window);
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        Update(window);

        var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
        window.Explorer.SelectedNode = sales;
        Update(window);
        return sales;
    }

    [AvaloniaFact]
    public async Task DLG009_7_SummaryListsSourceTargetAndObjectsAndNextStartsGeneration()
    {
        using var env = new IsolatedSettingsEnv();
        var (window, session, _) = CreateWindow();
        var generator = new FakeGenerateScriptsGenerator();
        window.CreateGenerateScriptsGenerator = (_, _) => generator;
        window.Show();
        try
        {
            await ConnectAndSelectSalesAsync(window, session);
            var wizard = await OpenGenerateScriptsWizardAsync(window);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);

            // Choose two tables and a procedure.
            var tree = Find<TreeView>(wizard, "GenerateScriptsObjectTree");
            await WaitUntilAsync(wizard, () => tree.Items.Count == 3);
            Find<RadioButton>(wizard, "GenerateScriptsSpecificObjects").IsChecked = true;
            Update(wizard);
            foreach (var (category, names) in new[]
            {
                ("GenerateScriptsCategory_Tables", new[] { "dbo.Customers", "dbo.Orders" }),
                ("GenerateScriptsCategory_StoredProcedures", new[] { "dbo.uspGetOrders" })
            })
            {
                var categoryItem = Assert.Single(tree.Items.OfType<TreeViewItem>(), i => i.Name == category);
                categoryItem.IsExpanded = true;
                await WaitUntilAsync(wizard, () =>
                    categoryItem.Items.OfType<TreeViewItem>().Any(i => i.Name == $"GenerateScriptsObject_{names[0]}"));
                foreach (var name in names)
                {
                    var item = Assert.Single(categoryItem.Items.OfType<TreeViewItem>(), i => i.Name == $"GenerateScriptsObject_{name}");
                    ClickCheckBox(wizard, Assert.IsAssignableFrom<CheckBox>(item.Header));
                }
            }
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);

            Find<RadioButton>(wizard, "GenerateScriptsTargetNewQueryWindow").IsChecked = true;
            Update(wizard);
            Click(Find<Button>(wizard, "WizardNext"));
            Update(wizard);
            AssertCurrentStep(wizard, "Summary");

            // Summary lists the source database, the target and the selected objects.
            var summaryTree = Find<TreeView>(wizard, "GenerateScriptsSummaryTree");
            var rootItems = summaryTree.Items.OfType<TreeViewItem>().ToArray();
            var sourceRows = rootItems[0].Items.OfType<TreeViewItem>().Select(i => i.Header?.ToString() ?? string.Empty).ToArray();
            Assert.Contains("Database: Sales", sourceRows);
            var selectedObjects = Assert.Single(sourceRows, r => r.StartsWith("Selected Objects:", StringComparison.Ordinal));
            Assert.Contains("dbo.Customers", selectedObjects, StringComparison.Ordinal);
            Assert.Contains("dbo.Orders", selectedObjects, StringComparison.Ordinal);
            Assert.Contains("dbo.uspGetOrders", selectedObjects, StringComparison.Ordinal);
            var targetRows = rootItems[1].Items.OfType<TreeViewItem>().Select(i => i.Header?.ToString() ?? string.Empty).ToArray();
            Assert.Contains("Destination: Save to new query window", targetRows);
            Assert.Null(generator.Selection);

            // Next from Summary starts generation and moves to Save Scripts.
            Click(Find<Button>(wizard, "WizardNext"));
            await WaitUntilAsync(wizard, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any());
            Update(wizard);
            AssertCurrentStep(wizard, "Save Scripts");
            Assert.False(Find<Button>(wizard, "WizardNext").IsEnabled);
            Assert.False(Find<Button>(wizard, "WizardPrevious").IsEnabled);

            Assert.NotNull(generator.Selection);
            Assert.Equal("Sales", generator.Selection!.DatabaseName);
            Assert.Equal(GenerateScriptsSelectionMode.SpecificObjects, generator.Selection.Mode);
            Assert.Equal(
                ["dbo.Customers", "dbo.Orders", "dbo.uspGetOrders"],
                generator.Selection.CheckedObjects.Select(o => o.DisplayName).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal(GenerateScriptsTargetKind.NewQueryWindow, generator.Options!.Target);

            var texts = wizard.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).ToArray();
            Assert.Contains("Getting the list of objects from 'Sales'.", texts);
            Assert.Contains("Preparing dbo.Customers", texts);
            Assert.Contains("Preparing dbo.Orders", texts);
            Assert.Contains("Preparing dbo.uspGetOrders", texts);
            Assert.Contains("Save to new query window", texts);

            var query = Assert.Single(window.GetVisualDescendants().OfType<QueryDocumentView>());
            Assert.Equal(generator.Result.ToScript(), query.Editor.Text.ReplaceLineEndings("\n"));
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<WizardWindow> OpenGenerateScriptsWizardAsync(MainWindow window)
    {
        var command = window.Commands["GenerateScripts"];
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<WizardWindow>().Any());
        var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
        Update(wizard);
        return wizard;
    }

    private static string[] GetStepTitles(WizardWindow wizard)
    {
        var sidebar = Find<StackPanel>(wizard, "WizardSteps");
        return sidebar.Children.Select(child => child switch
        {
            HyperlinkButton link => link.Content?.ToString() ?? string.Empty,
            Border { Child: TextBlock text } => text.Text ?? string.Empty,
            _ => string.Empty
        }).ToArray();
    }

    private static void AssertCurrentStep(WizardWindow wizard, string title)
    {
        var row = Find<Border>(wizard, "WizardCurrentStep");
        var text = Assert.IsType<TextBlock>(row.Child);
        Assert.Equal(title, text.Text);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void ClickCheckBox(Window window, CheckBox checkBox)
    {
        Update(window);
        var pos = checkBox.TranslatePoint(new Point(8, Math.Max(4, checkBox.Bounds.Height / 2)), window)!.Value;
        window.MouseDown(pos, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(pos, MouseButton.Left, RawInputModifiers.None);
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 60 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private sealed class IsolatedSettingsEnv : IDisposable
    {
        private readonly string _dir;
        private readonly string? _previousConfigHome;

        public IsolatedSettingsEnv()
        {
            _dir = Path.Combine(Path.GetTempPath(), $"tsdm-d34-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
            _previousConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _dir);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _previousConfigHome);
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }
    }

    private sealed class FakeGenerateScriptsCatalog : IGenerateScriptsObjectCatalog
    {
        public string? RequestedDatabase { get; set; }

        public Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectCategory>>(
            [
                GenerateScriptsObjectCategory.Tables,
                GenerateScriptsObjectCategory.Views,
                GenerateScriptsObjectCategory.StoredProcedures
            ]);

        public Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
            GenerateScriptsObjectCategory category,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectItem>>(category switch
            {
                GenerateScriptsObjectCategory.Tables =>
                [
                    new(category, "dbo", "Orders"),
                    new(category, "dbo", "Customers"),
                    new(category, "sales", "Invoices")
                ],
                GenerateScriptsObjectCategory.Views =>
                [
                    new(category, "dbo", "ActiveCustomers")
                ],
                GenerateScriptsObjectCategory.StoredProcedures =>
                [
                    new(category, "dbo", "uspGetOrders"),
                    new(category, "dbo", "uspLogError")
                ],
                _ => []
            });
    }

    private sealed class FakeGenerateScriptsGenerator : IGenerateScriptsGenerator
    {
        public GenerateScriptsSelectionSnapshot? Selection { get; private set; }

        public GenerateScriptsOptionsSnapshot? Options { get; private set; }

        public GenerateScriptsGenerationResult Result { get; } = new("Sales",
        [
            new(GenerateScriptsUnitKind.DatabaseContext, "Database", null, "Sales", ["USE [Sales]"]),
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Customers", ["CREATE TABLE [dbo].[Customers] ([CustomerId] int NOT NULL)"]),
            new(GenerateScriptsUnitKind.Object, "Table", "dbo", "Orders", ["CREATE TABLE [dbo].[Orders] ([OrderId] int NOT NULL)"]),
            new(GenerateScriptsUnitKind.Object, "StoredProcedure", "dbo", "uspGetOrders", ["CREATE PROCEDURE [dbo].[uspGetOrders] AS SELECT 1"])
        ]);

        public Task<GenerateScriptsGenerationResult> GenerateAsync(
            GenerateScriptsSelectionSnapshot selection,
            GenerateScriptsOptionsSnapshot options,
            IProgress<GenerateScriptsGenerationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Selection = selection;
            Options = options;
            progress?.Report(new(GenerateScriptsGenerationStage.GettingObjectList, 0, 0, selection.DatabaseName, null));
            var objects = Result.Units.Where(u => u.Kind != GenerateScriptsUnitKind.DatabaseContext).ToArray();
            for (int i = 0; i < objects.Length; i++)
            {
                progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, i, objects.Length, objects[i].DisplayName, null));
                progress?.Report(new(GenerateScriptsGenerationStage.PreparingObject, i, objects.Length, objects[i].DisplayName, objects[i]));
            }
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeQuerySession : IQuerySession
    {
        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 57;
        public string Database => "master";

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession());

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeServerSession : IServerSession
    {
        private static readonly DatabaseCatalogEntry[] Catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(Catalog))
                    onChild(child);
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession());

        public Task<IQuerySession> OpenQuerySessionAsync(string databaseName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession());

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
