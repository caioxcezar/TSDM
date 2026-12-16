using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;
using IndexDialog = Tsdm.App.TableDesignerDefinitionsDialog<Tsdm.Core.TableDesignerIndexDefinition>;
using CheckDialog = Tsdm.App.TableDesignerDefinitionsDialog<Tsdm.Core.TableDesignerCheckConstraint>;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task D33_IndexAndCheckDialogsPutDefinitionsInThePendingScript()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var indexes = OpenDefinitionDialog<IndexDialog>(window, "IndexesKeys");
            ClickButton(indexes, "DesignerAddDefinition");
            FindDefinitionField<TextBox>(indexes, "DesignerDefinitionName").Text = "IX_Customers_Name";
            var columnOrder = FindDefinitionField<ComboBox>(indexes, "DesignerIndexOrder");
            columnOrder.SelectedIndex = 1;
            ClickButton(indexes, "DesignerCloseDefinitions");
            await WaitUntilAsync(window, () => view.Model.IndexChanges.Count == 1);

            var checks = OpenDefinitionDialog<CheckDialog>(window, "CheckConstraints");
            ClickButton(checks, "DesignerAddDefinition");
            FindDefinitionField<TextBox>(checks, "DesignerCheckExpression").Text = "CustomerId > 0";
            ClickButton(checks, "DesignerCloseDefinitions");
            await WaitUntilAsync(window, () => view.Model.CheckChanges.Count == 1);

            Assert.True(tab.IsModified);
            var batches = TableDesignerScript.PlanChanges(view.Model).Batches;
            Assert.Contains(batches, batch => batch.Contains("CREATE NONCLUSTERED INDEX IX_Customers_Name", StringComparison.Ordinal)
                && batch.Contains("CustomerId DESC", StringComparison.Ordinal));
            Assert.Contains(batches, batch => batch.Contains("CHECK (CustomerId > 0)", StringComparison.Ordinal));
            Assert.Empty(session.Batches);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D33_CaptureDesignerDefinitionDialogsWhenRequested()
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D33_DIR");
        if (string.IsNullOrWhiteSpace(output))
            return;
        Directory.CreateDirectory(output);
        foreach (var (theme, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            var connection = new TableDesignerFakeConnection();
            var window = CreateWindow(connection);
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                var session = new ExistingDesignerSession
                {
                    Source = new(Indexes: [new("PK_Customers", [new("CustomerId")], IsPrimaryKey: true,
                        IsUnique: true, IsClustered: true, DataSpace: "PRIMARY")],
                        CheckConstraints: [new("CK_Customers_CustomerId", "([CustomerId]>(0))")])
                };
                await OpenExistingDesignerAsync(window, connection, session);
                var indexes = OpenDefinitionDialog<IndexDialog>(window, "IndexesKeys");
                indexes.RequestedThemeVariant = theme;
                SaveDialogScreenshot(indexes, Path.Combine(output, $"D-33-indexes-{suffix}.png"));
                ClickButton(indexes, "DesignerCloseDefinitions");
                await WaitUntilAsync(window, () => window.Commands["CheckConstraints"].CanExecute(null));
                var checks = OpenDefinitionDialog<CheckDialog>(window, "CheckConstraints");
                checks.RequestedThemeVariant = theme;
                SaveDialogScreenshot(checks, Path.Combine(output, $"D-33-checks-{suffix}.png"));
                ClickButton(checks, "DesignerCloseDefinitions");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static T OpenDefinitionDialog<T>(MainWindow window, string commandName) where T : Window
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>()).Items.OfType<MenuItem>()
            .Single(item => item.Name == "TableDesignerMenu");
        var command = menu.Items.OfType<MenuItem>().Single(item => item.Name == commandName).Command!;
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Update(window);
        return Assert.Single(window.OwnedWindows.OfType<T>());
    }

    private static T FindDefinitionField<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);
}
