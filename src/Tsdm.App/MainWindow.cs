using Avalonia;
using System.Runtime.InteropServices;
using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

public sealed class MainWindow : Window
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    public CommandRegistry Commands { get; } = new();

    public MainWindow(WindowLayoutStore? store = null)
    {
        var app = Application.Current as DesktopApp;
        var language = app?.Language ?? new Localizer(CultureInfo.CurrentUICulture, viewResources: DesktopApp.AppStrings);
        var title = OperatingSystem.IsLinux() && GetEffectiveUserId() == 0 ? "AdministratorTitle" : "ProductName";
        this.Bind(TitleProperty, LocExtension.Bind(language, title));
        Classes.Add("mainShell");

        var factory = new ShellDockFactory(language);
        var layout = factory.CreateLayout();
        try
        {
            layout = store?.Load(factory.Restore) ?? layout;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(language.Format("LayoutReadError", ex.Message));
        }
        factory.BindContent(layout);
        var host = new DockControl { Factory = factory, Layout = layout, Focusable = true };
        host.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DocumentWorkspace"));
        var shell = new DockPanel();
        if (app != null)
        {
            var menuBar = new ThemeMenu(app);
            DockPanel.SetDock(menuBar, Avalonia.Controls.Dock.Top);
            shell.Children.Add(menuBar);
        }
        shell.Children.Add(host);
        Content = shell;

        Control? documentFocus = null;
        host.GotFocus += (_, e) =>
        {
            if (e.Source is Control control && control.FindAncestorOfType<DocumentDockControl>() != null)
                documentFocus = control;
        };
        void FocusDocument()
        {
            if (documentFocus?.Focus() != true)
                host.Focus();
        }
        factory.DockablePinned += (_, _) => Dispatcher.UIThread.Post(FocusDocument, DispatcherPriority.Input);
        host.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                factory.HidePreviewingDockables(layout);
                FocusDocument();
                e.Handled = true;
            }
        };
        Closing += (_, e) =>
        {
            if (e.Cancel || store == null)
                return;
            try
            {
                store.Save(factory.Serialize(layout));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(language.Format("LayoutSaveError", ex.Message));
            }
        };
    }
}
