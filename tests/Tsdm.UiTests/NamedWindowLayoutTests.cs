using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class NamedWindowLayoutTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task S35_WindowMenuSavesAppliesAndManagesLayoutsAcrossRestart(bool dark)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = directory.FullName;
        var paths = new AppPaths(path, path, path, path);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.StandardToolbarPlacement, new ToolbarPlacement(true, 90));
        settings.Set(SettingsStore.ShowTextEditorToolbar, true);
        double savedProportion;
        try
        {
            var first = OpenWindow(settings);
            try
            {
                var apply = ApplyMenu(first);
                Assert.False(Assert.IsType<MenuItem>(Assert.Single(apply.Items)).Command!.CanExecute(null));

                var host = Host(first);
                var factory = Assert.IsType<ShellDockFactory>(host.Factory);
                var explorer = Explorer(host);
                var documents = factory.FindPrimaryDocumentDock(Assert.IsAssignableFrom<IRootDock>(host.Layout))!;
                var right = new ToolDock { Id = "workspace-right", Alignment = Alignment.Right, Proportion = 0.35 };
                factory.SplitToDock(documents, right, DockOperation.Right);
                factory.MoveDockable((IDock)explorer.Owner!, right, explorer, null);
                right.Proportion = 0.35;
                Update(first);
                savedProportion = right.Proportion;
                first.Commands["SqlEditorToolbar"].Execute(null);
                Save(first, " Review ");
                Save(first, "Writing");

                Open(first, "SaveWindowLayout");
                var duplicate = Owned(first, "SaveWindowLayoutDialog");
                Find<TextBox>(duplicate, "WindowLayoutName").Text = "review";
                Click(duplicate, "NamedLayoutSave");
                Assert.True(Find<TextBlock>(duplicate, "WindowLayoutError").IsVisible);
                Click(duplicate, "Cancel");
                Update(first);
                Assert.Equal(new[] { "Review", "Writing" }, ApplyMenu(first).Items.OfType<MenuItem>().Select(item => item.Header));
            }
            finally
            {
                first.Close();
            }

            settings.Set(SettingsStore.StandardToolbarPlacement, null);
            settings.Set(SettingsStore.ShowTextEditorToolbar, false);
            var restartedSettings = new SettingsStore(paths, _ => { });
            restartedSettings.Reload();
            var window = OpenWindow(restartedSettings);
            Document? query = null;
            try
            {
                var host = Host(window);
                var factory = Assert.IsType<ShellDockFactory>(host.Factory);
                Assert.Equal(Alignment.Left, Assert.IsType<ToolDock>(Explorer(host).Owner).Alignment);
                window.Commands["NewQuery"].Execute(null);
                Update(window);
                query = Assert.IsType<Document>(factory.FindPrimaryDocumentDock(Assert.IsAssignableFrom<IRootDock>(host.Layout))!.ActiveDockable);
                var editor = Assert.IsType<QueryDocumentView>(query.Content).Editor;
                editor.Text = "SELECT 42;";
                Assert.True(query.IsModified);

                var review = Assert.IsType<MenuItem>(ApplyMenu(window).Items[0]);
                review.Command!.Execute(review.CommandParameter);
                Update(window);
                var confirmation = Owned(window, "ApplyWindowLayoutDialog");
                Click(confirmation, "No");
                await WaitForClose(window, confirmation);
                Assert.Equal(Alignment.Left, Assert.IsType<ToolDock>(Explorer(host).Owner).Alignment);

                review.Command.Execute(review.CommandParameter);
                Update(window);
                confirmation = Owned(window, "ApplyWindowLayoutDialog");
                Click(confirmation, "Yes");
                await WaitForClose(window, confirmation);

                var restoredPane = Assert.IsType<ToolDock>(Explorer(host).Owner);
                Assert.Equal(Alignment.Right, restoredPane.Alignment);
                Assert.Equal(savedProportion, restoredPane.Proportion, precision: 3);
                Assert.Same(query, factory.FindPrimaryDocumentDock(Assert.IsAssignableFrom<IRootDock>(host.Layout))!.ActiveDockable);
                Assert.Same(editor, Assert.IsType<QueryDocumentView>(query.Content).Editor);
                Assert.Equal("SELECT 42;", editor.Text);
                Assert.True(query.IsModified);
                Assert.Equal(new ToolbarPlacement(true, 90), restartedSettings.Get(SettingsStore.StandardToolbarPlacement));
                Assert.True(restartedSettings.Get(SettingsStore.ShowTextEditorToolbar));
                Assert.True(Assert.Single(window.GetVisualDescendants().OfType<SqlEditorToolbar>()).VisibilityOverride);

                Open(window, "ManageWindowLayouts");
                var manage = Owned(window, "ManageWindowLayoutsDialog");
                var list = Find<ListBox>(manage, "SavedWindowLayouts");
                Find<TextBox>(manage, "WindowLayoutName").Text = "Review SQL";
                Click(manage, "RenameNamedLayout");
                Click(manage, "MoveNamedLayoutDown");
                Assert.Equal(new[] { "Writing", "Review SQL" }, list.Items.OfType<string>());
                if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_S35_SCREENSHOTS") is { } screenshots)
                {
                    Update(manage);
                    using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(
                        PixelSize.FromSize(manage.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(manage);
                    bitmap.Save(Path.Combine(screenshots, $"S-35-{(dark ? "dark" : "light")}.png"),
                        new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }
                list.SelectedIndex = 0;
                Click(manage, "DeleteNamedLayout");
                Click(manage, "NamedLayoutSave");
                await WaitForClose(window, manage);
                Assert.Equal("Review SQL", Assert.IsType<MenuItem>(Assert.Single(ApplyMenu(window).Items)).Header);

                Open(window, "ManageWindowLayouts");
                manage = Owned(window, "ManageWindowLayoutsDialog");
                Click(manage, "DeleteNamedLayout");
                Click(manage, "Cancel");
                await WaitForClose(window, manage);
                Assert.Equal("Review SQL", Assert.Single(restartedSettings.CreateNamedWindowLayouts().Read()).Name);
            }
            finally
            {
                if (query != null)
                    query.IsModified = false;
                window.Close();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        MainWindow OpenWindow(SettingsStore store)
        {
            var window = new MainWindow(settings: store)
            {
                Width = 1100,
                Height = 700,
                OpenDisconnectedNewQuery = true,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
            };
            window.Show();
            Update(window);
            return window;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void S35_ApplyRestoresFloatingOrAutoHiddenToolsAfterReset(bool floating)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = directory.FullName;
        var settings = new SettingsStore(new AppPaths(path, path, path, path), _ => { });
        settings.Set(SettingsStore.SkipLayoutConfirmation, true);
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            Update(window);
            var host = Host(window);
            var factory = Assert.IsType<ShellDockFactory>(host.Factory);
            var explorer = Explorer(host);
            if (floating)
            {
                factory.FloatDockable(explorer);
                Update(window);
                var root = Assert.IsType<RootDock>(host.Layout);
                var toolWindow = Assert.IsType<FloatingToolWindow>(Assert.Single(root.Windows!).Host);
                toolWindow.Width = 350;
                toolWindow.Height = 420;
            }
            else
            {
                factory.AutoHideTool(explorer);
                Update(window);
            }
            Save(window, "Tools");

            Open(window, "ResetWindowLayout");
            Assert.Equal(Alignment.Left, Assert.IsType<ToolDock>(Explorer(host).Owner).Alignment);
            var entry = Assert.IsType<MenuItem>(Assert.Single(ApplyMenu(window).Items));
            entry.Command!.Execute(entry.CommandParameter);
            Update(window);
            Assert.DoesNotContain(window.OwnedWindows, owned => owned.Name == "ApplyWindowLayoutDialog");

            var restored = Assert.IsType<RootDock>(host.Layout);
            if (floating)
            {
                var toolWindow = Assert.IsType<FloatingToolWindow>(Assert.Single(restored.Windows!).Host);
                Assert.True(toolWindow.IsVisible);
                Assert.Equal(350, toolWindow.Width);
                Assert.Equal(420, toolWindow.Height);
                Assert.Single(toolWindow.GetVisualDescendants().OfType<TreeView>());
            }
            else
            {
                Assert.Single(restored.LeftPinnedDockables!, tool => tool.Id == "Object Explorer");
            }
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static DockControl Host(Window window) => Assert.Single(window.GetVisualDescendants().OfType<DockControl>());

    private static Tool Explorer(DockControl host) =>
        Assert.IsType<Tool>(host.Factory!.FindDockable(host.Layout!, dockable => dockable.Id == "Object Explorer"));

    private static MenuItem ApplyMenu(Window window) =>
        WindowMenu(window).Items.OfType<MenuItem>().Single(item => item.Name == "ApplyWindowLayoutMenu");

    private static MenuItem WindowMenu(Window window) => window.GetVisualDescendants().OfType<Menu>()
        .Single(menu => menu.Classes.Contains("shell")).Items.OfType<MenuItem>().Single(item => item.Name == "WindowMenu");

    private static void Open(Window window, string command)
    {
        var item = WindowMenu(window).Items.OfType<MenuItem>().Single(item => item.Name == command);
        Assert.True(item.Command!.CanExecute(null));
        item.Command.Execute(null);
        Update(window);
    }

    private static void Save(Window window, string name)
    {
        Open(window, "SaveWindowLayout");
        var dialog = Owned(window, "SaveWindowLayoutDialog");
        Find<TextBox>(dialog, "WindowLayoutName").Text = name;
        Click(dialog, "NamedLayoutSave");
        Update(window);
        Assert.DoesNotContain(dialog, window.OwnedWindows);
    }

    private static Window Owned(Window window, string name) => Assert.Single(window.OwnedWindows, owned => owned.Name == name);

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Window window, string name) =>
        Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitForClose(Window owner, Window dialog)
    {
        await Dispatcher.UIThread.InvokeAsync(() => Update(owner), DispatcherPriority.Background);
        Assert.DoesNotContain(dialog, owner.OwnedWindows);
    }
}
