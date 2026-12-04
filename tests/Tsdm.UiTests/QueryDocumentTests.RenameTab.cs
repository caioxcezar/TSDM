using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE001_07_RenameTab_ValidatesForbiddenChars_UpdatesTitle_PrefillsSaveAs_AndRemovesMenuItemAfterSave()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-qe001-07-");
        var targetPath = Path.Combine(tempDir.FullName, "Monthly_Sales.sql");
        await File.WriteAllBytesAsync(targetPath, []);
        FilePickerSaveOptions? capturedSaveOptions = null;

        var executionStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finishExecution = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeQuerySession
        {
            Spid = 57,
            RunBatch = async (emit, _) =>
            {
                executionStarted.TrySetResult();
                await finishExecution.Task;
                emit(new BatchEvent.RowCount(0, 1));
                emit(new BatchEvent.BatchEnd(true));
                return new BatchResult(BatchOutcome.Succeeded, true);
            }
        };

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.PickSaveFile = async options =>
        {
            capturedSaveOptions = options;
            return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(targetPath));
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var query = State(tab);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("SQLQuery1.sql - srv01.Sales - TSDM", window.Title);

            // Open tab context menu and invoke Rename Tab.
            var initialMenu = OpenDocumentTabMenuItems(window, tab);
            var renameItem = Assert.Single(initialMenu, item => item.Name == "RenameTab");
            Assert.Equal("Rename Tab", renameItem.Header);
            Assert.True(renameItem.Command!.CanExecute(null));

            renameItem.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameTabDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<RenameTabDialog>());

            Assert.Equal("Rename Tab", dialog.Title);
            Assert.Equal("SQLQuery1.sql", dialog.TabNameInput.Text);
            Assert.True(dialog.OkButton.IsEnabled);
            Assert.False(dialog.ValidationMessage.IsVisible);

            // A name containing '?' is rejected and keeps OK disabled.
            dialog.TabNameInput.Text = "Sales?Report";
            Update(window);
            Assert.False(dialog.OkButton.IsEnabled);
            Assert.True(dialog.ValidationMessage.IsVisible);

            dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Update(window);
            Assert.Contains(dialog, window.OwnedWindows);

            // Other forbidden characters and whitespace-only names are also rejected.
            foreach (var invalid in new[] { "a\\b", "a/b", "a:b", "a*b", "a\"b", "a<b", "a>b" })
            {
                dialog.TabNameInput.Text = invalid;
                Update(window);
                Assert.False(dialog.OkButton.IsEnabled);
                Assert.True(dialog.ValidationMessage.IsVisible);
            }

            dialog.TabNameInput.Text = "   ";
            Update(window);
            Assert.False(dialog.OkButton.IsEnabled);
            Assert.False(dialog.ValidationMessage.IsVisible);

            // Entering a valid custom name enables OK and updates the tab and window titles.
            dialog.TabNameInput.Text = "AW_Top5_Customers";
            Update(window);
            Assert.True(dialog.OkButton.IsEnabled);
            Assert.False(dialog.ValidationMessage.IsVisible);

            ClickDialogButton(dialog, "Ok");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<RenameTabDialog>().Any());

            Assert.Equal("AW_Top5_Customers - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("AW_Top5_Customers - srv01.Sales - TSDM", window.Title);
            Assert.False(tab.IsModified);
            Assert.Null(MainWindow.GetDocumentTooltip(tab));

            var saveMenu = window.GetLogicalDescendants().OfType<MenuItem>().First(m => m.Name == "SaveDocument");
            Assert.Equal("Save AW__Top5__Customers", saveMenu.Header);

            // Can be renamed again while still unsaved; Cancel leaves the previous custom name intact.
            var renameAgain = Assert.Single(OpenDocumentTabMenuItems(window, tab), item => item.Name == "RenameTab");
            renameAgain.Command!.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameTabDialog>().Any());
            var secondDialog = Assert.Single(window.OwnedWindows.OfType<RenameTabDialog>());
            Assert.Equal("AW_Top5_Customers", secondDialog.TabNameInput.Text);
            secondDialog.TabNameInput.Text = "Monthly_Sales";
            Update(window);
            ClickDialogButton(secondDialog, "Ok");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<RenameTabDialog>().Any());
            Assert.Equal("Monthly_Sales - srv01.Sales (sa (57))", tab.Title);

            var renameCancel = Assert.Single(OpenDocumentTabMenuItems(window, tab), item => item.Name == "RenameTab");
            renameCancel.Command!.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameTabDialog>().Any());
            var cancelDialog = Assert.Single(window.OwnedWindows.OfType<RenameTabDialog>());
            cancelDialog.TabNameInput.Text = "ShouldNotApply";
            Update(window);
            ClickDialogButton(cancelDialog, "Cancel");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<RenameTabDialog>().Any());
            Assert.Equal("Monthly_Sales - srv01.Sales (sa (57))", tab.Title);

            // Executing a query preserves the custom name both during and after execution (QE-001 §4, 22.8 fix).
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;";
            Update(window);
            Assert.True(tab.IsModified);
            Assert.Equal("Monthly_Sales - srv01.Sales* - TSDM", window.Title);

            var executeTask = query.ExecuteAsync();
            await executionStarted.Task;
            Update(window);
            Assert.Equal("Monthly_Sales - Executing...", tab.Title);

            finishExecution.TrySetResult();
            await executeTask;
            Update(window);
            Assert.Equal("Monthly_Sales - srv01.Sales (sa (57))", tab.Title);

            // Saving pre-fills File name with the custom name, updates the title to the saved file name,
            // and removes Rename Tab from the tab context menu.
            Assert.True(await query.SaveAsync());
            Update(window);

            Assert.NotNull(capturedSaveOptions);
            Assert.Equal("Monthly_Sales", capturedSaveOptions!.SuggestedFileName);
            Assert.Equal("sql", capturedSaveOptions.DefaultExtension);
            Assert.Equal("Monthly_Sales.sql - srv01.Sales (sa (57))", tab.Title);
            Assert.Equal("Monthly_Sales.sql - srv01.Sales - TSDM", window.Title);
            Assert.False(tab.IsModified);
            Assert.False(query.CanRename);
            Assert.False(window.Commands["RenameTab"].CanExecute(tab));

            var savedMenu = OpenDocumentTabMenuItems(window, tab);
            Assert.DoesNotContain(savedMenu, item => item.Name == "RenameTab");
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_07_RenameTab_WorksForInactiveDisconnectedTab()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var first = OpenQuery(window, dock);
            var second = OpenQuery(window, dock);
            Assert.Same(second, dock.ActiveDockable);
            Assert.Equal("SQLQuery1.sql - not connected", first.Title);

            // Rename inactive first tab via its context menu without activating it.
            var renameFirst = Assert.Single(OpenDocumentTabMenuItems(window, first), item => item.Name == "RenameTab");
            Assert.True(renameFirst.Command!.CanExecute(null));
            renameFirst.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameTabDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<RenameTabDialog>());
            dialog.TabNameInput.Text = "ScratchPad";
            Update(window);
            ClickDialogButton(dialog, "Ok");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<RenameTabDialog>().Any());

            Assert.Equal("ScratchPad - not connected", first.Title);
            Assert.Equal("SQLQuery2.sql - not connected", second.Title);
            Assert.Same(second, dock.ActiveDockable);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE001_07_RenameTab_RendersInLightAndDarkThemes(bool dark)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q39_CAPTURE_DIR");
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { Spid = 57 })
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT TOP (5) CustomerId, Name\nFROM dbo.Customer\nORDER BY Name;";
            Update(window);

            var renameItem = Assert.Single(OpenDocumentTabMenuItems(window, tab), item => item.Name == "RenameTab");
            renameItem.Command!.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameTabDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<RenameTabDialog>());
            dialog.TabNameInput.Text = "AW_Top5_Customers";
            dialog.TabNameInput.SelectionStart = dialog.TabNameInput.Text.Length;
            dialog.TabNameInput.SelectionEnd = dialog.TabNameInput.Text.Length;
            Update(window);

            var dialogSize = PixelSize.FromSize(dialog.Bounds.Size, 1);
            Assert.True(dialogSize.Width > 0 && dialogSize.Height > 0);
            using var dialogBitmap = new RenderTargetBitmap(dialogSize, new Vector(96, 96));
            dialogBitmap.Render(dialog);

            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                dialogBitmap.Save(Path.Combine(captureDir, $"Q-39-{(dark ? "dark" : "light")}.png"),
                    new PngBitmapEncoderOptions());
            }

            ClickDialogButton(dialog, "Ok");
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<RenameTabDialog>().Any());
            Assert.Equal("AW_Top5_Customers - srv01.Sales (sa (57))", tab.Title);
        }
        finally
        {
            if (window.OwnedWindows.OfType<RenameTabDialog>().FirstOrDefault() is { } openDialog)
                openDialog.Close();
            if (FindDock(window).ActiveDockable is Document active)
                active.IsModified = false;
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static MenuItem[] OpenDocumentTabMenuItems(MainWindow window, Document document)
    {
        Update(window);
        var tab = Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(),
            item => ReferenceEquals(item.DataContext, document));
        var menu = Assert.IsAssignableFrom<ContextMenu>(tab.DocumentContextMenu);
        menu.Open();
        Update(window);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        menu.Close();
        Update(window);
        return items;
    }
}
