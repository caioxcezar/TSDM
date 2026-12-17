using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task DLG008_10_GenerateChangeScriptPreviewsPendingChangesWithoutSaving()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var command = GetDesignerMenu(window).Items.OfType<MenuItem>()
                .Single(item => item.Name == "GenerateChangeScript").Command!;
            Assert.False(command.CanExecute(null));

            view.Model.CommitColumnName(view.RowCount - 1, "Email");
            Assert.True(command.CanExecute(null));
            command.Execute(null);

            var dialog = Assert.Single(window.OwnedWindows.OfType<TableDesignerChangeScriptDialog>());
            var preview = Assert.Single(dialog.GetVisualDescendants().OfType<TextBox>());
            Assert.True(preview.IsReadOnly);
            Assert.Contains(dialog.GetVisualDescendants().OfType<PathIcon>(),
                icon => icon.Name == "ChangeScriptWarning" && icon.IsVisible && icon.Data != null);
            Assert.StartsWith("/* To prevent any potential data loss issues, you should review this script in detail before running it. */",
                preview.Text, StringComparison.Ordinal);
            Assert.Contains("ALTER TABLE dbo.Customers ADD Email nchar(10) NULL", preview.Text, StringComparison.Ordinal);
            Assert.Empty(session.Batches);
            Assert.True(tab.IsModified);
            ClickButton(dialog, "No");
            await WaitUntilAsync(window, () => command.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_13_DesignerMenuAndToolbarFollowTheActiveDocument()
    {
        var connection = new TableDesignerFakeConnection();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var menu = GetDesignerMenu(window);
            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<TableDesignerToolbar>());
            Assert.False(menu.IsVisible);
            Assert.False(toolbar.IsVisible);

            var (tab, _) = await OpenExistingDesignerAsync(window, connection, new ExistingDesignerSession());
            Assert.True(menu.IsVisible);
            Assert.True(toolbar.IsVisible);

            window.Commands["Options"].Execute(null);
            Update(window);
            Assert.False(menu.IsVisible);
            Assert.False(toolbar.IsVisible);

            Assert.IsType<Document>(GetDocumentDock(window).ActiveDockable);
            window.Commands["CloseDocument"].Execute(null);
            await WaitUntilAsync(window, () => ReferenceEquals(tab, GetDocumentDock(window).ActiveDockable));
            Assert.True(menu.IsVisible);
            Assert.True(toolbar.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task D31_CaptureDesignerCommandsWhenRequested()
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D31_DIR");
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
                var (_, view) = await OpenExistingDesignerAsync(window, connection, new ExistingDesignerSession());
                view.Model.CommitColumnName(view.RowCount - 1, "Email");
                SaveDialogScreenshot(window, Path.Combine(output, $"D-31-designer-{suffix}.png"));
                window.Commands["GenerateChangeScript"].Execute(null);
                var dialog = Assert.Single(window.OwnedWindows.OfType<TableDesignerChangeScriptDialog>());
                dialog.RequestedThemeVariant = theme;
                SaveDialogScreenshot(dialog, Path.Combine(output, $"D-31-preview-{suffix}.png"));
                ClickButton(dialog, "No");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static MenuItem GetDesignerMenu(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<Menu>()).Items.OfType<MenuItem>()
            .Single(item => item.Name == "TableDesignerMenu");
}
