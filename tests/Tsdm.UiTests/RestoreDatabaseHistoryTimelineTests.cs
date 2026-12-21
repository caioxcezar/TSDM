using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public partial class RestoreDatabaseDialogTests
{
    private static readonly RestoreBackupSet[] HistoryChain =
    [
        new("/var/opt/mssql/backup/ExistingDb_full1.bak", 1, "ExistingDb-Full-1", RestoreBackupType.Full,
            "srv01", "ExistingDb", 90, 110, 100, 0,
            new DateTime(2026, 11, 15, 1, 0, 0), new DateTime(2026, 11, 15, 1, 0, 4), 3_145_728, "sa", null),
        new("/var/opt/mssql/backup/ExistingDb_diff1.bak", 1, "ExistingDb-Diff-1", RestoreBackupType.Differential,
            "srv01", "ExistingDb", 150, 160, 150, 100,
            new DateTime(2026, 11, 15, 2, 0, 0), new DateTime(2026, 11, 15, 2, 0, 4), 1_048_576, "sa", null),
        new("/var/opt/mssql/backup/ExistingDb_log1.trn", 1, "ExistingDb-Log-1", RestoreBackupType.TransactionLog,
            "srv01", "ExistingDb", 150, 200, 150, 100,
            new DateTime(2026, 11, 15, 3, 0, 0), new DateTime(2026, 11, 15, 3, 0, 4), 524_288, "sa", null),
        new("/var/opt/mssql/backup/ExistingDb_log2.trn", 1, "ExistingDb-Log-2", RestoreBackupType.TransactionLog,
            "srv01", "ExistingDb", 200, 250, 150, 100,
            new DateTime(2026, 11, 15, 4, 0, 0), new DateTime(2026, 11, 15, 4, 0, 4), 524_288, "sa", null)
    ];

    [AvaloniaFact]
    public async Task P2012_4_5_HistorySourceDefaultsToDatabaseAndLoadsInitialDatabasePlan()
    {
        using var harness = new Harness();
        harness.Session.HistorySets["ExistingDb"] = HistoryChain;
        harness.Session.HistorySets["Sales"] = Sets;

        harness.DatabasesFolder.IsExpanded = true;
        await IdleAsync();
        var database = harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb");
        var dialog = await harness.OpenAsync(database);

        Assert.True(Find<RadioButton>(dialog, "RestoreSourceFromDatabase").IsChecked);
        Assert.False(Find<RadioButton>(dialog, "RestoreSourceFromDevice").IsChecked);
        Assert.True(Find<ComboBox>(dialog, "RestoreHistoryDatabase").IsEnabled);
        Assert.False(Find<Button>(dialog, "RestoreDeviceBrowse").IsEnabled);
        Assert.False(Find<ComboBox>(dialog, "RestoreSourceDatabase").IsEnabled);

        Assert.Equal(["ExistingDb", "Sales"], Find<ComboBox>(dialog, "RestoreHistoryDatabase").ItemsSource!.Cast<string>());
        Assert.Equal("ExistingDb", Find<ComboBox>(dialog, "RestoreHistoryDatabase").SelectedItem);
        Assert.Equal(["ExistingDb"], harness.Session.HistoryRead);
        Assert.True(Find<Button>(dialog, "RestoreTimeline").IsEnabled);
        Assert.True(Find<Button>(dialog, "RestoreVerifyMedia").IsEnabled);

        var checks = Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().OrderBy(Grid.GetRow).ToArray();
        Assert.Equal(4, checks.Length);
        Assert.All(checks, check => Assert.True(check.IsChecked));
        Assert.Equal(("/var/opt/mssql/backup/ExistingDb_full1.bak", 1), harness.Session.FileListRead);

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2012_5_SwitchingHistoryDatabaseAndSourceModeUpdatesControlsAndPlan()
    {
        using var harness = new Harness();
        harness.Session.HistorySets["ExistingDb"] = HistoryChain;
        harness.Session.HistorySets["Sales"] = Sets;

        var dialog = await harness.OpenAsync(harness.DatabasesFolder);
        Assert.True(Find<RadioButton>(dialog, "RestoreSourceFromDatabase").IsChecked);
        Assert.False(Find<Button>(dialog, "RestoreTimeline").IsEnabled);

        Find<ComboBox>(dialog, "RestoreHistoryDatabase").SelectedItem = "Sales";
        await IdleAsync();

        Assert.Equal(["Sales"], harness.Session.HistoryRead);
        Assert.Equal("Sales", Find<ComboBox>(dialog, "RestoreDestinationDatabase").Text);
        Assert.True(Find<Button>(dialog, "RestoreTimeline").IsEnabled);
        Assert.Equal(3, Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().Count());

        // Switching to Device enables Device controls and disables the history combo.
        Find<RadioButton>(dialog, "RestoreSourceFromDevice").IsChecked = true;
        await IdleAsync();
        Assert.False(Find<ComboBox>(dialog, "RestoreHistoryDatabase").IsEnabled);
        Assert.True(Find<Button>(dialog, "RestoreDeviceBrowse").IsEnabled);
        Assert.False(Find<Button>(dialog, "RestoreTimeline").IsEnabled);

        // Switching back to Database restores the history plan.
        Find<RadioButton>(dialog, "RestoreSourceFromDatabase").IsChecked = true;
        await IdleAsync();
        Assert.True(Find<ComboBox>(dialog, "RestoreHistoryDatabase").IsEnabled);
        Assert.True(Find<Button>(dialog, "RestoreTimeline").IsEnabled);
        Assert.Equal(3, Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().Count());

        dialog.Close();
    }

    [AvaloniaFact]
    public async Task P2012_5_TimelineDialogSliderAndDateTimeUpdatePlanAndStopAtScript()
    {
        using var harness = new Harness();
        harness.Session.HistorySets["ExistingDb"] = HistoryChain;

        harness.DatabasesFolder.IsExpanded = true;
        await IdleAsync();
        var database = harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb");
        var dialog = await harness.OpenAsync(database);

        Click(Find<Button>(dialog, "RestoreTimeline"));
        await IdleAsync();
        var timeline = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreTimelineDialog");
        Assert.Equal("Backup Timeline - ExistingDb", timeline.Title);
        Assert.True(Find<RadioButton>(timeline, "RestoreTimelineLastBackup").IsChecked);
        Assert.False(Find<TextBox>(timeline, "RestoreTimelineDate").IsEnabled);

        // Moving the slider selects Specific date and time and updates Date/Time fields + summary.
        var slider = Find<Slider>(timeline, "RestoreTimelineSlider");
        slider.Value = 5400; // 01:00:00 + 1h30m = 02:30:00 (between Diff1 at 02:00:04 and Log1 at 03:00:04)
        await IdleAsync();
        Assert.True(Find<RadioButton>(timeline, "RestoreTimelineSpecificTime").IsChecked);
        Assert.Equal("2026-11-15", Find<TextBox>(timeline, "RestoreTimelineDate").Text);
        Assert.Equal("02:30:00", Find<TextBox>(timeline, "RestoreTimelineTime").Text);
        Assert.Equal("3 backup set(s) will be restored.", Find<TextBlock>(timeline, "RestoreTimelineSummary").Text);

        Click(Find<Button>(timeline, "RestoreTimelineOK"));
        await IdleAsync();

        // Log2 (04:00:04) is unchecked; Restore to shows Specific date and time; OK emits STOPAT.
        var checks = Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().OrderBy(Grid.GetRow).ToArray();
        Assert.Equal([true, true, true, false], checks.Select(check => check.IsChecked == true));
        Assert.StartsWith("Specific date and time (", Find<TextBlock>(dialog, "RestoreToValue").Text, StringComparison.Ordinal);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();
        Assert.Equal(3, harness.Session.Executed.Count);
        Assert.DoesNotContain("STOPAT", harness.Session.Executed[0], StringComparison.Ordinal);
        Assert.DoesNotContain("STOPAT", harness.Session.Executed[1], StringComparison.Ordinal);
        Assert.Contains("STOPAT = N'2026-11-15T02:30:00'", harness.Session.Executed[2], StringComparison.Ordinal);
        Click(Find<Button>(Assert.Single(dialog.OwnedWindows), "RestoreDatabaseSucceededNoticeOK"));
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task P2012_5_TimelineDialogValidatesInvalidAndOutOfRangeInputAndCancelKeepsPrevious()
    {
        using var harness = new Harness();
        harness.Session.HistorySets["ExistingDb"] = HistoryChain;

        harness.DatabasesFolder.IsExpanded = true;
        await IdleAsync();
        var database = harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb");
        var dialog = await harness.OpenAsync(database);

        Click(Find<Button>(dialog, "RestoreTimeline"));
        await IdleAsync();
        var timeline = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreTimelineDialog");
        Find<RadioButton>(timeline, "RestoreTimelineSpecificTime").IsChecked = true;
        await IdleAsync();

        var dateBox = Find<TextBox>(timeline, "RestoreTimelineDate");
        var timeBox = Find<TextBox>(timeline, "RestoreTimelineTime");
        var error = Find<TextBlock>(timeline, "RestoreTimelineError");
        var ok = Find<Button>(timeline, "RestoreTimelineOK");

        dateBox.Text = "not-a-date";
        await IdleAsync();
        Assert.True(error.IsVisible);
        Assert.False(ok.IsEnabled);

        dateBox.Text = "2026-11-15";
        timeBox.Text = "99:99:99";
        await IdleAsync();
        Assert.True(error.IsVisible);
        Assert.False(ok.IsEnabled);

        timeBox.Text = "23:00:00"; // outside [01:00:00, 04:00:04]
        await IdleAsync();
        Assert.True(error.IsVisible);
        Assert.False(ok.IsEnabled);

        timeBox.Text = "02:30:00";
        await IdleAsync();
        Assert.False(error.IsVisible);
        Assert.True(ok.IsEnabled);

        // Cancel leaves Restore to at "The last backup taken".
        Click(Find<Button>(timeline, "RestoreTimelineCancel"));
        await IdleAsync();
        Assert.StartsWith("The last backup taken (", Find<TextBlock>(dialog, "RestoreToValue").Text, StringComparison.Ordinal);
        var checks = Find<Grid>(dialog, "RestoreBackupSets").Children.OfType<CheckBox>().OrderBy(Grid.GetRow).ToArray();
        Assert.All(checks, check => Assert.True(check.IsChecked));

        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2012_32_CaptureScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_P32_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Assert.IsType<DesktopApp>(Application.Current);
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            using var harness = new Harness();
            harness.Session.HistorySets["ExistingDb"] = HistoryChain;
            harness.Session.HistorySets["Sales"] = Sets;
            harness.DatabasesFolder.IsExpanded = true;
            await IdleAsync();
            var database = harness.DatabasesFolder.Children.Single(child => child.DatabaseName == "ExistingDb");
            var dialog = await harness.OpenAsync(database);

            Directory.CreateDirectory(directory);
            var suffix = dark ? "dark" : "light";

            // Capture Timeline dialog over the history-based plan.
            Click(Find<Button>(dialog, "RestoreTimeline"));
            await IdleAsync();
            var timeline = Assert.Single(dialog.OwnedWindows, window => window.Name == "RestoreTimelineDialog");
            Find<Slider>(timeline, "RestoreTimelineSlider").Value = 5400;
            await IdleAsync();
            timeline.UpdateLayout();
            await IdleAsync();
            using (var bitmap = new RenderTargetBitmap(PixelSize.FromSize(timeline.ClientSize, 1), new Vector(96, 96)))
            {
                bitmap.Render(timeline);
                bitmap.Save(Path.Combine(directory, $"P-32-timeline-{suffix}.png"), new PngBitmapEncoderOptions());
            }

            Click(Find<Button>(timeline, "RestoreTimelineOK"));
            await IdleAsync();
            dialog.UpdateLayout();
            await IdleAsync();
            using (var bitmap = new RenderTargetBitmap(PixelSize.FromSize(dialog.ClientSize, 1), new Vector(96, 96)))
            {
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(directory, $"P-32-history-{suffix}.png"), new PngBitmapEncoderOptions());
            }

            dialog.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
    }
}
