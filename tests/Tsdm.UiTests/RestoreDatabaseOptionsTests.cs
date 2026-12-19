using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class RestoreDatabaseDialogTests
{
    private static async Task ShowPageAsync(Window dialog, int index)
    {
        Find<ListBox>(dialog, "TaskPages").SelectedIndex = index;
        await IdleAsync();
        dialog.UpdateLayout();
        await IdleAsync();
    }

    private static TextBox[] RestoreAsBoxes(Window dialog) =>
        dialog.GetVisualDescendants().OfType<TextBox>().Where(box => box.Name == "RestoreAsPath").ToArray();

    [AvaloniaFact]
    public async Task P2012_3_NewNameAndRelocatedFilesReachTheRestoreStatement()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);
        Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text = "Sales_copy";
        await IdleAsync();

        await ShowPageAsync(dialog, 1);
        Assert.Equal(["/var/opt/mssql/data/Sales_copy.mdf", "/var/opt/mssql/log/Sales_copy_log.ldf"],
            RestoreAsBoxes(dialog).Select(box => box.Text));
        Assert.False(Find<TextBox>(dialog, "RestoreDataFolder").IsEnabled);
        Assert.False(Find<TextBlock>(dialog, "RestoreFilesBanner").IsVisible);

        Find<CheckBox>(dialog, "RestoreRelocateAll").IsChecked = true;
        await IdleAsync();
        Find<TextBox>(dialog, "RestoreDataFolder").Text = "/srv/copies";
        Find<TextBox>(dialog, "RestoreLogFolder").Text = "/srv/copies/log";
        await IdleAsync();
        Assert.Equal(["/srv/copies/Sales_copy.mdf", "/srv/copies/log/Sales_copy_log.ldf"],
            RestoreAsBoxes(dialog).Select(box => box.Text));

        // An edited Restore As wins; using the source's own file raises the banner.
        RestoreAsBoxes(dialog)[0].Text = "/var/opt/mssql/data/Sales.mdf";
        await IdleAsync();
        Assert.False(Find<TextBlock>(dialog, "RestoreFilesBanner").IsVisible); // the fake server has no Sales database
        RestoreAsBoxes(dialog)[0].Text = "/srv/copies/Sales_copy_data.mdf";
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Equal(
            $"RESTORE DATABASE [Sales_copy] FROM DISK = N'{Device}' WITH FILE = 1,{Environment.NewLine}" +
            $"    MOVE N'Sales' TO N'/srv/copies/Sales_copy_data.mdf',{Environment.NewLine}" +
            $"    MOVE N'Sales_log' TO N'/srv/copies/log/Sales_copy_log.ldf', NORECOVERY, STATS = 5;",
            harness.Session.Executed[0]);
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "RestoreDatabaseSucceededNoticeOK"));
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task P2012_4_5_6_ReplaceCloseConnectionsAndNoRecoveryReachTheStatements()
    {
        using var harness = new Harness();
        var database = harness.DatabasesFolder;
        database.IsExpanded = true;
        await IdleAsync();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb"));
        await harness.SelectDeviceAsync(dialog);
        Assert.Equal("ExistingDb", Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text);

        await ShowPageAsync(dialog, 2);
        Assert.False(Find<CheckBox>(dialog, "RestoreTailLog").IsEnabled);
        Assert.False(Find<TextBox>(dialog, "RestoreStandbyFile").IsEnabled);
        Find<CheckBox>(dialog, "RestoreReplace").IsChecked = true;
        Find<CheckBox>(dialog, "RestoreCloseConnections").IsChecked = true;
        Find<ComboBox>(dialog, "RestoreRecoveryState").SelectedIndex = 1;
        await IdleAsync();
        Assert.False(Find<CheckBox>(dialog, "RestoreKeepReplication").IsEnabled);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        var executed = harness.Session.Executed;
        Assert.Equal(5, executed.Count);
        Assert.Equal("USE [master];" + Environment.NewLine + "ALTER DATABASE [ExistingDb] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;",
            executed[0]);
        Assert.EndsWith(", NORECOVERY, REPLACE, STATS = 5;", executed[1], StringComparison.Ordinal);
        Assert.EndsWith("WITH FILE = 3, NORECOVERY, STATS = 5;", executed[3], StringComparison.Ordinal);
        Assert.EndsWith("ALTER DATABASE [ExistingDb] SET MULTI_USER;", executed[4], StringComparison.Ordinal);
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "RestoreDatabaseSucceededNoticeOK"));
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task P2012_7_3_PromptBeforeEachBackupAsksBetweenStepsAndNoStops()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);
        await ShowPageAsync(dialog, 2);
        Find<CheckBox>(dialog, "RestorePromptEachBackup").IsChecked = true;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Single(harness.Session.Executed); // the full backup ran, then the prompt
        var prompt = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestorePromptNextDialog");
        Assert.Equal("Restore backup set 'Sales-Differential' (position 2) from /var/opt/mssql/backup/Sales.bak?",
            Find<TextBlock>(prompt, "RestorePromptNextText").Text);
        Click(Find<Button>(prompt, "RestorePromptNextConfirm"));
        await IdleAsync();
        Assert.Equal(2, harness.Session.Executed.Count);

        prompt = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestorePromptNextDialog" && window.IsVisible);
        Click(prompt.GetVisualDescendants().OfType<Button>().Single(button => button.IsCancel));
        await IdleAsync();
        Assert.Equal(2, harness.Session.Executed.Count);
        var notice = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreDatabaseStoppedNotice" && window.IsVisible);
        Assert.Equal("The restore of database 'Sales' stopped before backup set 'Sales-TransactionLog' (position 3). " +
            "The database is left in the Restoring state.", Find<SelectableTextBlock>(notice, "RestoreDatabaseStoppedNoticeText").Text);
        Click(Find<Button>(notice, "RestoreDatabaseStoppedNoticeOK"));
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task P2012_StandbyNeedsAFileBeforeOk()
    {
        using var harness = new Harness();
        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        await harness.SelectDeviceAsync(dialog);
        await ShowPageAsync(dialog, 2);
        Find<ComboBox>(dialog, "RestoreRecoveryState").SelectedIndex = 2;
        await IdleAsync();
        Assert.True(Find<TextBox>(dialog, "RestoreStandbyFile").IsEnabled);
        await ShowPageAsync(dialog, 0);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Empty(harness.Session.Executed);
        Assert.Equal(2, Find<ListBox>(dialog, "TaskPages").SelectedIndex);

        Find<TextBox>(dialog, "RestoreStandbyFile").Text = "/var/opt/mssql/backup/Sales_undo.tuf";
        await IdleAsync();
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.EndsWith(", STANDBY = N'/var/opt/mssql/backup/Sales_undo.tuf', STATS = 5;",
            harness.Session.Executed[^1], StringComparison.Ordinal);
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "RestoreDatabaseSucceededNoticeOK"));
        await IdleAsync();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2012_CaptureFilesAndOptionsScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P31_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new Harness();
            var dialog = await harness.OpenAsync(harness.DatabasesFolder);
            await harness.SelectDeviceAsync(dialog);
            Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text = "Sales_copy";
            await IdleAsync();
            Directory.CreateDirectory(directory);
            await ShowPageAsync(dialog, 1);
            Find<CheckBox>(dialog, "RestoreRelocateAll").IsChecked = true;
            await IdleAsync();
            Save(dialog, Path.Combine(directory, $"P-31-files-{(dark ? "dark" : "light")}.png"));
            await ShowPageAsync(dialog, 2);
            Find<CheckBox>(dialog, "RestoreCloseConnections").IsChecked = true;
            Find<ComboBox>(dialog, "RestoreRecoveryState").SelectedIndex = 1;
            await IdleAsync();
            Save(dialog, Path.Combine(directory, $"P-31-options-{(dark ? "dark" : "light")}.png"));
            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }

        static void Save(Window dialog, string path)
        {
            dialog.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(dialog);
            bitmap.Save(path, new PngBitmapEncoderOptions());
        }
    }
}
