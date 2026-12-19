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

public partial class BackupDatabaseDialogTests
{
    [AvaloniaFact]
    public async Task P2011_5_6_OverwriteAndCompressionChoicesReachTheScript()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        string? script = null;
        dialog.CopyScriptToClipboard = sql =>
        {
            script = sql;
            return Task.CompletedTask;
        };

        dialog.SelectPage(1);
        await IdleAsync();
        // P2011 #5: Overwrite all existing backup sets adds INIT.
        Assert.True(Find<RadioButton>(dialog, "BackupMediaAppend").IsChecked);
        Find<RadioButton>(dialog, "BackupMediaOverwrite").IsChecked = true;
        Find<CheckBox>(dialog, "BackupChecksum").IsChecked = true;
        Assert.False(Find<RadioButton>(dialog, "BackupLogTail").IsEnabled);
        dialog.SelectPage(2);
        await IdleAsync();
        // P2011 #6: the compression choice adds COMPRESSION or NO_COMPRESSION.
        var compression = Find<ComboBox>(dialog, "BackupCompression");
        Assert.Equal(["Use the default server setting", "Compress backup", "Do not compress backup"],
            compression.Items.Select(item => item!.ToString()));
        compression.SelectedIndex = 1;
        Find<TextBox>(dialog, "BackupSetDescription").Text = "Before the upgrade";
        Assert.False(Find<CheckBox>(dialog, "BackupEncrypt").IsEnabled);
        await IdleAsync();

        await CopyScriptAsync(dialog);
        Assert.Equal(
            "BACKUP DATABASE [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak'\n" +
            "WITH NOFORMAT, INIT, NAME = N'Sales-Full Database Backup', DESCRIPTION = N'Before the upgrade', SKIP, " +
            "COMPRESSION, CHECKSUM, STATS = 10;",
            script?.ReplaceLineEndings("\n"));

        compression.SelectedIndex = 2;
        dialog.SelectPage(1);
        await IdleAsync();
        Find<RadioButton>(dialog, "BackupMediaAppend").IsChecked = true;
        await IdleAsync();
        await CopyScriptAsync(dialog);
        Assert.Contains("WITH NOFORMAT, NOINIT,", script, StringComparison.Ordinal);
        Assert.Contains(", NO_COMPRESSION,", script, StringComparison.Ordinal);
        Assert.Empty(harness.Session.Statements);
        dialog.Close();

        async Task CopyScriptAsync(TaskDialogWindow<IBackupDatabaseSession> window)
        {
            var menu = (MenuFlyout)Find<SplitButton>(window, "TaskScript").Flyout!;
            Click(menu.Items.OfType<MenuItem>().Single(item => item.Name == "TaskScriptClipboard"));
            await IdleAsync();
        }
    }

    [AvaloniaFact]
    public async Task P2011_7_VerifyBackupWhenFinishedRunsAVerificationAfterTheBackup()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        dialog.SelectPage(1);
        await IdleAsync();
        Find<CheckBox>(dialog, "BackupVerify").IsChecked = true;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w.Name == "BackupCompletedNotice"));

        Assert.Equal(2, harness.Session.Statements.Count);
        Assert.StartsWith("BACKUP DATABASE [Sales]", harness.Session.Statements[0], StringComparison.Ordinal);
        Assert.Contains("RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/Sales.bak' WITH FILE = @backupSetId;",
            harness.Session.Statements[1], StringComparison.Ordinal);
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "BackupCompletedOK"));
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task P2011_7_AFailedVerificationIsReportedSeparatelyFromTheBackup()
    {
        using var harness = await Harness.CreateAsync((statement, _, _) =>
            statement.Contains("RESTORE VERIFYONLY", StringComparison.Ordinal)
                ? Task.FromException(new InvalidOperationException("The media family is damaged."))
                : Task.CompletedTask);
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        dialog.SelectPage(1);
        await IdleAsync();
        Find<CheckBox>(dialog, "BackupVerify").IsChecked = true;

        Click(Find<Button>(dialog, "TaskOK"));
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w is ErrorDialog));

        var error = Assert.IsType<ErrorDialog>(Assert.Single(dialog.OwnedWindows));
        var text = string.Join("\n", error.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text));
        Assert.Contains("The backup of database 'Sales' completed, but its verification failed: The media family is damaged.",
            text, StringComparison.Ordinal);
        Assert.Single(harness.Session.Statements);
        error.Close();
        await IdleAsync();
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_8_NoTapeOrUrlOptionsExist()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        var texts = new List<string>();
        for (var page = 0; page < 3; page++)
        {
            dialog.SelectPage(page);
            await IdleAsync();
            texts.AddRange(dialog.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty));
            texts.AddRange(dialog.GetLogicalDescendants().OfType<ContentControl>().Select(control => control.Content as string ?? string.Empty));
        }

        dialog.SelectPage(0);
        await IdleAsync();
        Assert.Equal(["Disk"], Find<ComboBox>(dialog, "BackupTo").Items.Cast<string>());
        Assert.DoesNotContain(texts, text => text.Contains("Tape", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("URL", StringComparison.Ordinal) || text.Contains("Unload", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Rewind", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Verify backup when finished", texts);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2011_NewMediaSetEnablesEncryptionAndTailLogAsksFirst()
    {
        using var harness = await Harness.CreateAsync();
        var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
        Find<ComboBox>(dialog, "BackupType").SelectedIndex = 2;
        dialog.SelectPage(1);
        await IdleAsync();
        Find<RadioButton>(dialog, "BackupMediaNew").IsChecked = true;
        Find<TextBox>(dialog, "BackupNewMediaSetName").Text = "Nightly";
        Assert.False(Find<CheckBox>(dialog, "BackupMediaCheck").IsEnabled);
        var tail = Find<RadioButton>(dialog, "BackupLogTail");
        Assert.True(tail.IsEnabled);
        tail.IsChecked = true;
        dialog.SelectPage(2);
        await WaitUntilAsync(() => dialog.GetLogicalDescendants().OfType<ComboBox>()
            .Any(combo => combo.Name == "BackupEncryptor" && combo.IsEffectivelyVisible && combo.ItemCount == 2));
        dialog.UpdateLayout();
        await IdleAsync();
        var encrypt = Find<CheckBox>(dialog, "BackupEncrypt");
        Assert.True(encrypt.IsEnabled);
        encrypt.IsChecked = true;
        Find<ComboBox>(dialog, "BackupEncryptor").SelectedIndex = 1;
        await IdleAsync();

        // Declining the tail-log warning runs nothing and keeps the dialog open.
        Click(Find<Button>(dialog, "TaskOK"));
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w.Name == "BackupTailLogDialog"));
        var confirm = Assert.Single(dialog.OwnedWindows);
        Assert.Contains("restoring state", Find<TextBlock>(confirm, "BackupTailLogMessage").Text, StringComparison.Ordinal);
        confirm.Close();
        await WaitUntilAsync(() => Find<Button>(dialog, "TaskOK").IsEnabled);
        Assert.Empty(harness.Session.Statements);

        Click(Find<Button>(dialog, "TaskOK"));
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w.Name == "BackupTailLogDialog"));
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "BackupTailLogConfirmYes"));
        await WaitUntilAsync(() => harness.Session.Statements.Count == 1);
        Assert.Equal(
            "BACKUP LOG [Sales] TO DISK = N'/var/opt/mssql/backup/Sales.bak'\n" +
            "WITH FORMAT, INIT, MEDIANAME = N'Nightly', NAME = N'Sales-Transaction Log Database Backup', SKIP, " +
            "ENCRYPTION(ALGORITHM = AES_256, SERVER ASYMMETRIC KEY = [BackupKey]), NORECOVERY, STATS = 10;",
            harness.Session.Statements[0].ReplaceLineEndings("\n"));
        await WaitUntilAsync(() => dialog.OwnedWindows.Any(w => w.Name == "BackupCompletedNotice"));
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "BackupCompletedOK"));
        await IdleAsync();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2011_CaptureOptionsScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P29_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = await Harness.CreateAsync();
            var dialog = (TaskDialogWindow<IBackupDatabaseSession>)await harness.OpenDialogAsync();
            dialog.SelectPage(1);
            await IdleAsync();
            Find<RadioButton>(dialog, "BackupMediaOverwrite").IsChecked = true;
            Find<CheckBox>(dialog, "BackupVerify").IsChecked = true;
            await IdleAsync();
            Save(dialog, directory, "media", dark);
            dialog.SelectPage(2);
            await IdleAsync();
            Find<ComboBox>(dialog, "BackupCompression").SelectedIndex = 1;
            await IdleAsync();
            Save(dialog, directory, "options", dark);
            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }

        static void Save(Window dialog, string directory, string page, bool dark)
        {
            Directory.CreateDirectory(directory);
            dialog.UpdateLayout();
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(dialog);
            bitmap.Save(Path.Combine(directory, $"P-29-{page}-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
    }
}
