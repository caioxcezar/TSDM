using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class TableDesignerTests
{
    [AvaloniaFact]
    public async Task DLG008_9_InsertInMiddleWithPreventOptionOnRefusesAndNamesTheOption()
    {
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = CreateWindow(connection);
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var dialog = await SaveWithMiddleColumnAsync(window, view);
            Assert.Equal("Table Designer", dialog.Title);
            Assert.Contains(Messages(dialog), text => text.Contains(
                "The option “Prevent saving changes that require table re-creation” is enabled.", StringComparison.Ordinal));
            Assert.False(session.RecreationSourceLoaded);
            Assert.Empty(session.Batches);
            ClickButton(dialog, "ErrorOk");
            Assert.True(tab.IsModified);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DLG008_9_InsertInMiddleWithPreventOptionOffRebuildsTheTable()
    {
        var temp = Directory.CreateTempSubdirectory("tsdm-d30-");
        var settings = new SettingsStore(AppPaths.Resolve(temp.FullName, _ => null), _ => { });
        settings.Set(SettingsStore.DesignerPreventSavingChangesRequiringTableRecreation, false);
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession();
        var window = new MainWindow(settings: settings) { Width = 1120, Height = 720 };
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            InsertMiddleColumn(window, view);
            window.Commands["SaveDocument"].Execute(null);
            await WaitUntilAsync(window, () => !tab.IsModified);

            Assert.Empty(window.OwnedWindows);
            Assert.True(session.RecreationSourceLoaded);
            Assert.Equal([
                "CREATE TABLE dbo.Tmp_Customers\n\t(\n\tCustomerId int NOT NULL IDENTITY (1, 1),\n\tEmail nvarchar(256) NULL,\n" +
                    "\tName nvarchar(100) NULL\n\t)  ON [PRIMARY]\n",
                "SET IDENTITY_INSERT dbo.Tmp_Customers ON\nINSERT INTO dbo.Tmp_Customers (CustomerId, Name)\n" +
                    "\tSELECT CustomerId, Name FROM dbo.Customers WITH (HOLDLOCK TABLOCKX)\n" +
                    "SET IDENTITY_INSERT dbo.Tmp_Customers OFF\n",
                "DROP TABLE dbo.Customers\n",
                "EXECUTE sys.sp_rename N'[dbo].[Tmp_Customers]', N'Customers', N'OBJECT'\n",
                "ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (CustomerId ASC)\n"
            ], session.Batches);
            Assert.Equal("Email", view.Model.Rows[1].ColumnName);
        }
        finally
        {
            window.Close();
            temp.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG008_9_RecreationRefusesTablesItCannotReproduce()
    {
        var temp = Directory.CreateTempSubdirectory("tsdm-d30-");
        var settings = new SettingsStore(AppPaths.Resolve(temp.FullName, _ => null), _ => { });
        settings.Set(SettingsStore.DesignerPreventSavingChangesRequiringTableRecreation, false);
        var connection = new TableDesignerFakeConnection();
        var session = new ExistingDesignerSession { Source = new(TableDesignerRecreationBlocker.FullTextIndex) };
        var window = new MainWindow(settings: settings) { Width = 1120, Height = 720 };
        window.Show();
        try
        {
            var (tab, view) = await OpenExistingDesignerAsync(window, connection, session);
            var dialog = await SaveWithMiddleColumnAsync(window, view);
            Assert.Contains(Messages(dialog), text => text.Contains("because it has a full-text index", StringComparison.Ordinal));
            Assert.Empty(session.Batches);
            ClickButton(dialog, "ErrorOk");
            Assert.True(tab.IsModified);
        }
        finally
        {
            window.Close();
            temp.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task D30_CaptureRecreationMessagesWhenRequested()
    {
        var output = Environment.GetEnvironmentVariable("TSDM_CAPTURE_D30_DIR");
        if (string.IsNullOrWhiteSpace(output))
            return;

        Directory.CreateDirectory(output);
        foreach (var (theme, suffix) in new[]
        {
            (Avalonia.Styling.ThemeVariant.Light, "light"), (Avalonia.Styling.ThemeVariant.Dark, "dark")
        })
        {
            var connection = new TableDesignerFakeConnection();
            var window = CreateWindow(connection);
            window.RequestedThemeVariant = theme;
            window.Show();
            try
            {
                var (_, view) = await OpenExistingDesignerAsync(window, connection, new ExistingDesignerSession());
                var dialog = await SaveWithMiddleColumnAsync(window, view);
                dialog.RequestedThemeVariant = theme;
                SaveDialogScreenshot(dialog, Path.Combine(output, $"D-30-prevented-{suffix}.png"));
                ClickButton(dialog, "ErrorOk");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static void SaveDialogScreenshot(Window target, string path)
    {
        Update(target);
        var size = new Avalonia.PixelSize((int)target.Bounds.Width, (int)target.Bounds.Height);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size, new Avalonia.Vector(96, 96));
        bitmap.Render(target);
        bitmap.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static void InsertMiddleColumn(MainWindow window, TableDesignerView view)
    {
        view.Model.SelectRow(1);
        Update(window);
        window.Commands["InsertColumn"].Execute(null);
        Update(window);
        const int row = 1;
        Assert.True(view.Model.CommitColumnName(row, "Email").Succeeded);
        Assert.True(view.Model.CommitDataType(row, "nvarchar(256)").Succeeded);
    }

    private static async Task<ErrorDialog> SaveWithMiddleColumnAsync(MainWindow window, TableDesignerView view)
    {
        InsertMiddleColumn(window, view);
        window.Commands["SaveDocument"].Execute(null);
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
        return Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
    }

    private static string[] Messages(Window dialog) =>
        dialog.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? "").ToArray();
}
