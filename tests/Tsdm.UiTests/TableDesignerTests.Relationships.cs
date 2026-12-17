using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task D32_RelationshipDialogChangesTheDraftAndWaitsForSave()
    {
        var connection = new TableDesignerFakeConnection();
        var session = RelationshipsSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var dialog = OpenRelationships(window);
            Assert.False(tab.IsModified);
            var name = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>(), box => box.Name == "RelationshipName");
            Assert.Equal("FK_Customers_Accounts", name.Text);

            name.Text = "FK_Customers_Account";
            var rule = Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>(), comboBox =>
                Equals(comboBox.SelectedItem, "No Action") &&
                Avalonia.Automation.AutomationProperties.GetName(comboBox) == "Delete Rule");
            rule.SelectedIndex = 1;
            ClickButton(dialog, "CloseRelationships");
            await WaitUntilAsync(window, () => tab.IsModified);

            var pending = Assert.Single(view.Model.RelationshipChanges);
            Assert.Equal("FK_Customers_Account", pending.Draft?.Name);
            Assert.Equal("CASCADE", pending.Draft?.DeleteAction);
            Assert.Equal("Accounts", pending.Draft?.ReferencedTable);
            Assert.Equal(["AccountId"], pending.Draft?.ReferencedColumns);
            Assert.Empty(session.Batches);
            Assert.Collection(TableDesignerScript.PlanChanges(view.Model).Batches,
                batch => Assert.Contains("DROP CONSTRAINT FK_Customers_Accounts", batch, StringComparison.Ordinal),
                batch => Assert.Contains("REFERENCES dbo.Accounts (AccountId) ON DELETE CASCADE", batch, StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D32_CaptureRelationshipsWhenRequested()
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D32_DIR");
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
                await OpenExistingDesignerAsync(window, connection, RelationshipsSession());
                var dialog = OpenRelationships(window);
                dialog.RequestedThemeVariant = theme;
                SaveDialogScreenshot(dialog, Path.Combine(output, $"D-32-relationships-{suffix}.png"));
                ClickButton(dialog, "RelationshipColumns");
                var columns = Assert.Single(dialog.OwnedWindows.OfType<TableDesignerRelationshipColumnsDialog>());
                columns.RequestedThemeVariant = theme;
                SaveDialogScreenshot(columns, Path.Combine(output, $"D-32-columns-{suffix}.png"));
                ClickButton(columns, "CancelRelationshipColumns");
                ClickButton(dialog, "CloseRelationships");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static TableDesignerRelationshipsDialog OpenRelationships(MainWindow window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>()).Items.OfType<MenuItem>()
            .Single(item => item.Name == "TableDesignerMenu");
        var command = menu.Items.OfType<MenuItem>().Single(item => item.Name == "Relationships").Command!;
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Update(window);
        return Assert.Single(window.OwnedWindows.OfType<TableDesignerRelationshipsDialog>());
    }

    private static ExistingDesignerSession RelationshipsSession() => new()
    {
        Source = new(ForeignKeys: [new("FK_Customers_Accounts", "dbo", "Customers", ["CustomerId"],
            "dbo", "Accounts", ["AccountId"])]),
        RelationshipTables = [new("dbo", "Accounts", ["AccountId"])]
    };
}
