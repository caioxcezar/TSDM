using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class TaskDialogWindowTests
{
    private static readonly TaskDialogConnection Facts =
        new("test-server", "test-login", "17.0", "Developer", 53, "SQL", "TRUE", "Latin1_General_CI_AS");

    private static readonly Uri DialogHelp = new("https://example.com/dialog");

    [AvaloniaFact]
    public async Task DLG002_1_FramePlacesNavigationConnectionProgressToolbarAndFooter()
    {
        using var fixture = new Fixture();
        await IdleAsync();
        var window = fixture.Window;
        var sidebar = Find<Grid>(window, "TaskSidebar");
        Assert.Equal(0, Grid.GetColumn(sidebar));
        Assert.Collection(sidebar.Children,
            child => AssertPanel(child, "TaskSelectPage", 0),
            child => AssertPanel(child, "TaskConnection", 1),
            child => AssertPanel(child, "TaskProgress", 2));
        var toolbar = Find<StackPanel>(window, "TaskToolbar");
        Assert.Equal(1, Grid.GetColumn(Assert.IsType<Grid>(toolbar.Parent)));
        Assert.Equal(0, Grid.GetRow(toolbar));
        Assert.Equal(new[] { "TaskScript", "TaskHelp" }, toolbar.Children.Select(child => child.Name));
        var footer = Find<StackPanel>(window, "TaskFooter");
        Assert.Equal(HorizontalAlignment.Right, footer.HorizontalAlignment);
        Assert.Equal(1, Grid.GetRow(footer));
        Assert.Equal(new[] { "TaskOK", "TaskCancel" }, footer.Children.Select(child => child.Name));
        Assert.Equal("test-server", Find<TextBlock>(window, "TaskServerValue").Text);
        Assert.Equal("test-login", Find<TextBlock>(window, "TaskLoginValue").Text);
        Assert.Equal("Ready", Find<TextBlock>(window, "TaskStatus").Text);

        Click(Find<HyperlinkButton>(window, "TaskConnectionDetails"));
        var details = Assert.Single(window.OwnedWindows);
        Assert.Single(details.GetLogicalDescendants().OfType<PropertyGrid>());
        details.Close();
    }

    [AvaloniaFact]
    public async Task DLG002_4_InvalidInputSelectsAndFocusesOffendingPageWithoutApplying()
    {
        var first = new TextBox { Text = "Unsaved text" };
        var invalid = new TextBox();
        using var fixture = new Fixture(pages:
        [
            new("General", first),
            new("Options", invalid, Validate: () => invalid.Text is null ? "Enter a value." : null,
                FocusInvalid: () => invalid.Focus())
        ]);
        await IdleAsync();
        Click(Find<Button>(fixture.Window, "TaskOK"));
        await IdleAsync();

        var list = Find<ListBox>(fixture.Window, "TaskPages");
        Assert.Equal(1, list.SelectedIndex);
        Assert.Same(invalid, Find<ContentControl>(fixture.Window, "TaskPageContent").Content);
        Assert.Same(invalid, fixture.Window.FocusManager!.GetFocusedElement());
        var validation = Find<TextBlock>(fixture.Window, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("Enter a value.", validation.Text);
        Assert.Equal(0, fixture.Applies);

        list.SelectedIndex = 0;
        Assert.Equal("Unsaved text", first.Text);
        invalid.Text = "Now valid";
        Click(Find<Button>(fixture.Window, "TaskOK"));
        await IdleAsync();
        Assert.Equal(1, fixture.Applies);
        Assert.Equal(1, fixture.Refreshes);
        Assert.False(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG002_7_3_OkWithValidUnchangedValuesClosesWithoutLoadingUnvisitedDataOrApplying()
    {
        var loads = 0;
        var validations = 0;
        using var fixture = new Fixture(pages:
        [
            new("General", new TextBlock(), Validate: () =>
            {
                validations++;
                return null;
            }),
            new("Options", new TextBlock(), (_, _) =>
            {
                loads++;
                return Task.CompletedTask;
            }, Validate: () =>
            {
                validations++;
                return "Page data is not loaded.";
            })
        ], hasChanges: false);
        await IdleAsync();

        Click(Find<Button>(fixture.Window, "TaskOK"));
        await IdleAsync();

        Assert.Equal(0, loads);
        Assert.Equal(1, validations);
        Assert.Equal(0, fixture.Applies);
        Assert.Equal(0, fixture.Refreshes);
        Assert.False(fixture.Window.IsVisible);
        Assert.True(fixture.Connection.Disposed);
    }

    [AvaloniaFact]
    public async Task DLG002_4_OkWithInvalidInitialInputShowsValidationWithoutApplying()
    {
        var name = new TextBox();
        using var fixture = new Fixture(pages:
        [
            new("General", new TextBlock()),
            new("Options", name, Validate: () => string.IsNullOrEmpty(name.Text) ? "Enter a name." : null,
                FocusInvalid: () => name.Focus())
        ], hasChanges: false);
        await IdleAsync();

        Click(Find<Button>(fixture.Window, "TaskOK"));
        await IdleAsync();

        Assert.True(fixture.Window.IsVisible);
        Assert.Equal(1, Find<ListBox>(fixture.Window, "TaskPages").SelectedIndex);
        Assert.Same(name, fixture.Window.FocusManager!.GetFocusedElement());
        var validation = Find<TextBlock>(fixture.Window, "TaskValidation");
        Assert.True(validation.IsVisible);
        Assert.Equal("Enter a name.", validation.Text);
        Assert.Equal(0, fixture.Applies);
        Assert.Equal(0, fixture.Refreshes);
    }

    [AvaloniaFact]
    public async Task DLG002_HelpStaysEnabledAndUsesTheSelectedPageOrDialogDestination()
    {
        var optionsHelp = new Uri("https://example.com/options");
        using var fixture = new Fixture(pages:
        [
            new("General", new TextBlock()),
            new("Options", new TextBlock(), HelpUri: optionsHelp)
        ]);
        await IdleAsync();

        var help = Find<HyperlinkButton>(fixture.Window, "TaskHelp");
        var pages = Find<ListBox>(fixture.Window, "TaskPages");
        Assert.True(help.IsEffectivelyEnabled);
        Assert.Equal(DialogHelp, help.NavigateUri);

        pages.SelectedIndex = 1;
        await IdleAsync();
        Assert.True(help.IsEffectivelyEnabled);
        Assert.Equal(optionsHelp, help.NavigateUri);

        pages.SelectedIndex = 0;
        await IdleAsync();
        Assert.True(help.IsEffectivelyEnabled);
        Assert.Equal(DialogHelp, help.NavigateUri);
    }

    [AvaloniaFact]
    public async Task DLG002_7_CancelClosesWithoutApplyingAndDisposesTheConnection()
    {
        var edit = new TextBox { Text = "Original value" };
        using var fixture = new Fixture(pages: [new("General", edit)]);
        await IdleAsync();
        edit.Text = "Unsaved value";
        Click(Find<Button>(fixture.Window, "TaskCancel"));

        Assert.False(fixture.Window.IsVisible);
        Assert.Equal(0, fixture.Applies);
        Assert.Equal(0, fixture.Refreshes);
        Assert.True(fixture.Connection.Disposed);
    }

    [AvaloniaFact]
    public async Task DLG002_8_OwnerRemainsInteractiveWhileTaskDialogIsOpen()
    {
        using var fixture = new Fixture();
        await IdleAsync();
        var ownerButton = Assert.IsType<Button>(fixture.Owner.Content);
        Assert.True(ownerButton.Focus());
        Assert.Same(ownerButton, fixture.Owner.FocusManager!.GetFocusedElement());
        Assert.Same(fixture.Window, Assert.Single(fixture.Owner.OwnedWindows));
        Assert.True(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG002_10_LoginWithoutAlterCanViewValuesAndCannotApply()
    {
        var value = new TextBox { Text = "Visible value" };
        using var fixture = new Fixture(canAlter: false, pages: [new("General", value)]);
        await IdleAsync();

        Assert.Same(value, Find<ContentControl>(fixture.Window, "TaskPageContent").Content);
        Assert.Equal("Visible value", value.Text);
        Assert.True(value.IsVisible);
        Assert.False(value.IsEffectivelyEnabled);
        var ok = Find<Button>(fixture.Window, "TaskOK");
        Assert.False(ok.IsEnabled);
        Click(ok);
        Assert.Equal(0, fixture.Applies);
        Assert.True(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG002_PageLoadsOnceAndAcceptShowsProgressUntilApplyCompletes()
    {
        var visits = 0;
        var finish = new TaskCompletionSource();
        using var fixture = new Fixture(pages:
        [
            new("General", new TextBlock()),
            new("Options", new TextBlock(), (_, _) =>
            {
                visits++;
                return Task.CompletedTask;
            })
        ], apply: (progress, _) =>
        {
            progress.Report(42);
            return finish.Task;
        });
        await IdleAsync();
        Assert.Equal(0, visits);
        var list = Find<ListBox>(fixture.Window, "TaskPages");
        list.SelectedIndex = 1;
        list.SelectedIndex = 0;
        list.SelectedIndex = 1;
        Assert.Equal(1, visits);

        var ok = Find<Button>(fixture.Window, "TaskOK");
        Click(ok);
        await IdleAsync();
        Assert.False(ok.IsEnabled);
        Assert.Equal(42, Find<ProgressBar>(fixture.Window, "TaskProgressBar").Value);
        Assert.True(Find<HyperlinkButton>(fixture.Window, "TaskStop").IsVisible);
        finish.SetResult();
        await IdleAsync();
        Assert.False(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG002_2_ScriptToNewQueryWindow_OpensEditorWithSqlAndLeavesDialogOpenUnapplied()
    {
        var tracker = new TaskDialogChangeTracker();
        tracker.SetInitial("Recovery", "FULL");
        var recovery = new TextBox { Text = "FULL" };
        recovery.TextChanged += (_, _) => tracker.SetValue("Recovery", recovery.Text);

        var owner = new MainWindow { OpenDisconnectedNewQuery = true };
        using var fixture = new Fixture(
            owner: owner,
            pages: [new("Options", recovery)],
            changes: tracker,
            script: (_, _) => Task.FromResult<string?>($"ALTER DATABASE [Sales] SET RECOVERY {recovery.Text};"));
        await IdleAsync();

        recovery.Text = "SIMPLE";
        await IdleAsync();
        Assert.True(tracker.HasChanges);
        var scriptButton = Find<SplitButton>(fixture.Window, "TaskScript");
        Assert.True(scriptButton.IsEnabled);

        var menu = Assert.IsType<MenuFlyout>(scriptButton.Flyout);
        var toNewQuery = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "TaskScriptNewQuery");
        toNewQuery.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await IdleAsync();

        var editor = Assert.Single(owner.GetVisualDescendants().OfType<SqlEditor>());
        Assert.Equal("ALTER DATABASE [Sales] SET RECOVERY SIMPLE;", editor.Text);
        Assert.True(fixture.Window.IsVisible);
        Assert.Equal(0, fixture.Applies);
        Assert.Equal(0, fixture.Refreshes);
        Assert.False(fixture.Connection.Disposed);

        // Clicking the primary SplitButton area also triggers Script Action to New Query Window.
        recovery.Text = "BULK_LOGGED";
        scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        var editors = owner.GetVisualDescendants().OfType<SqlEditor>().ToList();
        Assert.Contains(editors, item => item.Text == "ALTER DATABASE [Sales] SET RECOVERY BULK_LOGGED;");
        Assert.True(fixture.Window.IsVisible);
        Assert.Equal(0, fixture.Applies);
    }

    [AvaloniaFact]
    public async Task DLG002_3_ScriptToClipboard_PutsSameSqlOnClipboardAndLeavesDialogOpenUnapplied()
    {
        var tracker = new TaskDialogChangeTracker();
        tracker.SetInitial("MaxMemory", "2147483647");
        var memory = new TextBox { Text = "2147483647" };
        memory.TextChanged += (_, _) => tracker.SetValue("MaxMemory", memory.Text);

        string? queryWindowSql = null;
        using var fixture = new Fixture(
            pages: [new("Memory", memory)],
            changes: tracker,
            script: (_, _) => Task.FromResult<string?>($"EXEC sp_configure N'max server memory (MB)', {memory.Text};\nRECONFIGURE;"));
        fixture.Window.OpenScriptInQueryWindow = (sql, _) =>
        {
            queryWindowSql = sql;
            return Task.CompletedTask;
        };
        await IdleAsync();

        memory.Text = "4096";
        await IdleAsync();
        Assert.True(tracker.HasChanges);
        var scriptButton = Find<SplitButton>(fixture.Window, "TaskScript");
        var menu = Assert.IsType<MenuFlyout>(scriptButton.Flyout);
        var toNewQuery = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "TaskScriptNewQuery");
        var toClipboard = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "TaskScriptClipboard");

        toNewQuery.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await IdleAsync();
        toClipboard.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await IdleAsync();

        var clipboardSql = await fixture.Window.Clipboard!.TryGetTextAsync();
        Assert.Equal("EXEC sp_configure N'max server memory (MB)', 4096;\nRECONFIGURE;", queryWindowSql);
        Assert.Equal(queryWindowSql, clipboardSql);
        Assert.True(fixture.Window.IsVisible);
        Assert.Equal(0, fixture.Applies);
        Assert.Equal(0, fixture.Refreshes);
    }

    [AvaloniaFact]
    public async Task DLG002_6_ScriptToFile_WritesSameSqlAndLeavesDialogOpenUnapplied()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-dlg002-file-");
        var targetPath = Path.Combine(tempDir.FullName, "script.sql");
        File.WriteAllBytes(targetPath, []);
        try
        {
            var tracker = new TaskDialogChangeTracker();
            tracker.SetInitial("Name", "Sales");
            var name = new TextBox { Text = "Sales" };
            name.TextChanged += (_, _) => tracker.SetValue("Name", name.Text);

            FilePickerSaveOptions? capturedOptions = null;
            using var fixture = new Fixture(
                pages: [new("General", name)],
                changes: tracker,
                script: (_, _) => Task.FromResult<string?>($"CREATE DATABASE [{name.Text}];"));
            fixture.Window.PickScriptFile = async options =>
            {
                capturedOptions = options;
                return await fixture.Window.StorageProvider.TryGetFileFromPathAsync(targetPath);
            };
            await IdleAsync();

            name.Text = "Reporting";
            await IdleAsync();
            Assert.True(tracker.HasChanges);
            var menu = Assert.IsType<MenuFlyout>(Find<SplitButton>(fixture.Window, "TaskScript").Flyout);
            var toFile = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "TaskScriptFile");
            toFile.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            Assert.NotNull(capturedOptions);
            Assert.Equal("Sample task.sql", capturedOptions.SuggestedFileName);
            var bytes = await File.ReadAllBytesAsync(targetPath);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            Assert.Equal("CREATE DATABASE [Reporting];", Encoding.UTF8.GetString(bytes[3..]));
            Assert.True(fixture.Window.IsVisible);
            Assert.Equal(0, fixture.Applies);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG002_6_ScriptMenuListsThreeTargetsWithIconsAndShortcutsWork()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-dlg002-shortcuts-");
        var targetPath = Path.Combine(tempDir.FullName, "shortcut.sql");
        File.WriteAllBytes(targetPath, []);
        try
        {
            var delivered = new List<(string Target, string Sql)>();
            using var fixture = new Fixture(
                hasChanges: true,
                script: (_, _) => Task.FromResult<string?>("SELECT 42;"));
            fixture.Window.OpenScriptInQueryWindow = (sql, _) =>
            {
                delivered.Add(("NewQuery", sql));
                return Task.CompletedTask;
            };
            fixture.Window.PickScriptFile = async _ =>
            {
                delivered.Add(("File", "picked"));
                return await fixture.Window.StorageProvider.TryGetFileFromPathAsync(targetPath);
            };
            fixture.Window.CopyScriptToClipboard = sql =>
            {
                delivered.Add(("Clipboard", sql));
                return Task.CompletedTask;
            };
            await IdleAsync();

            var scriptButton = Find<SplitButton>(fixture.Window, "TaskScript");
            // The dialog ignores shortcuts while it is busy, and saving the file finishes on another thread.
            await WaitUntilAsync(() => scriptButton.IsEnabled);
            var menu = Assert.IsType<MenuFlyout>(scriptButton.Flyout);
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(
                new[] { "Script Action to New Query Window", "Script Action to File", "Script Action to Clipboard" },
                items.Select(item => item.Header?.ToString()));
            Assert.All(items, item => Assert.IsType<PathIcon>(item.Icon));

            fixture.Window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.N,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift
            });
            await WaitUntilAsync(() => scriptButton.IsEnabled);
            fixture.Window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.F,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift
            });
            await WaitUntilAsync(() => scriptButton.IsEnabled);
            fixture.Window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.C,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift
            });
            await WaitUntilAsync(() => scriptButton.IsEnabled);

            Assert.Equal([("NewQuery", "SELECT 42;"), ("File", "picked"), ("Clipboard", "SELECT 42;")], delivered);
            var bytes = await File.ReadAllBytesAsync(targetPath);
            Assert.Equal("SELECT 42;", Encoding.UTF8.GetString(bytes[3..]));
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task DLG002_7_4_ScriptWithNoChangesShowsStatusWithoutOpeningOrCopying()
    {
        var opened = 0;
        var copied = 0;
        using var fixture = new Fixture(
            hasChanges: false,
            script: (_, _) => Task.FromResult<string?>("SELECT 1;"));
        fixture.Window.OpenScriptInQueryWindow = (_, _) =>
        {
            opened++;
            return Task.CompletedTask;
        };
        fixture.Window.CopyScriptToClipboard = _ =>
        {
            copied++;
            return Task.CompletedTask;
        };
        await IdleAsync();

        Find<SplitButton>(fixture.Window, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.Equal("There is no action to be scripted.", Find<TextBlock>(fixture.Window, "TaskStatus").Text);
        Assert.Equal(0, opened);
        Assert.Equal(0, copied);
        Assert.True(fixture.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task DLG002_5_ScriptDisabledWhenDialogCannotGenerateSql()
    {
        using var fixture = new Fixture(script: null);
        await IdleAsync();

        Assert.False(Find<SplitButton>(fixture.Window, "TaskScript").IsEnabled);
    }

    [AvaloniaFact]
    public async Task DLG002_ScriptWithInvalidInputSelectsOffendingPageWithoutScripting()
    {
        var invalid = new TextBox();
        var scriptCalls = 0;
        using var fixture = new Fixture(
            pages:
            [
                new("General", new TextBlock()),
                new("Options", invalid, Validate: () => string.IsNullOrEmpty(invalid.Text) ? "Enter a value." : null,
                    FocusInvalid: () => invalid.Focus())
            ],
            hasChanges: true,
            script: (_, _) =>
            {
                scriptCalls++;
                return Task.FromResult<string?>("SELECT 1;");
            });
        await IdleAsync();

        Find<SplitButton>(fixture.Window, "TaskScript").RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.Equal(1, Find<ListBox>(fixture.Window, "TaskPages").SelectedIndex);
        Assert.Same(invalid, fixture.Window.FocusManager!.GetFocusedElement());
        Assert.Equal("Enter a value.", Find<TextBlock>(fixture.Window, "TaskValidation").Text);
        Assert.Equal(0, scriptCalls);
        Assert.Equal(0, fixture.Applies);
        Assert.True(fixture.Window.IsVisible);
    }

    private static async Task IdleAsync() =>
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
            await IdleAsync();
        }
        Assert.True(condition());
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void AssertPanel(Control child, string name, int row)
    {
        Assert.IsType<Border>(child);
        Assert.Equal(name, child.Name);
        Assert.Equal(row, Grid.GetRow(child));
    }

    private sealed class Fixture : IDisposable
    {
        public Fixture(bool canAlter = true, TaskDialogPage<FakeConnection>[]? pages = null,
            Func<IProgress<int>, CancellationToken, Task>? apply = null, bool hasChanges = true,
            TaskDialogChangeTracker? changes = null,
            Func<FakeConnection, CancellationToken, Task<string?>>? script = null,
            Window? owner = null)
        {
            var workflow = changes is not null
                ? new TaskDialogWorkflow<FakeConnection>(
                    _ => Task.FromResult(new TaskDialogSession<FakeConnection>(Connection, Facts, canAlter)),
                    (_, progress, token) =>
                    {
                        Applies++;
                        return apply?.Invoke(progress, token) ?? Task.CompletedTask;
                    }, changes, () => Refreshes++, script)
                : new TaskDialogWorkflow<FakeConnection>(
                    _ => Task.FromResult(new TaskDialogSession<FakeConnection>(Connection, Facts, canAlter)),
                    (_, progress, token) =>
                    {
                        Applies++;
                        return apply?.Invoke(progress, token) ?? Task.CompletedTask;
                    }, () => hasChanges, () => Refreshes++, script);
            Owner = owner ?? new Window { Content = new Button() };
            Window = new TaskDialogWindow<FakeConnection>("Sample task", Facts.Server, Facts.Login,
                pages ?? [new("General", new TextBlock())], workflow, DialogHelp);
            Owner.Show();
            Window.Show(Owner);
        }

        public FakeConnection Connection { get; } = new();
        public Window Owner { get; }
        public TaskDialogWindow<FakeConnection> Window { get; }
        public int Applies { get; private set; }
        public int Refreshes { get; private set; }

        public void Dispose()
        {
            Window.Close();
            Owner.Close();
        }
    }

    private sealed class FakeConnection : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
