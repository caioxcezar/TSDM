using Avalonia;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Data.Common;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dock.Model.Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

public sealed class MainWindow : Window
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    private DbConnection? _connection;

    public CommandRegistry Commands { get; } = new();

    internal static readonly AttachedProperty<QueryWindowTitle?> QueryTitleProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, QueryWindowTitle?>("QueryTitle");

    public MainWindow(WindowLayoutStore? store = null, SettingsStore? settings = null)
    {
        var app = Application.Current as DesktopApp;
        var language = app?.Language ?? new Localizer(CultureInfo.CurrentUICulture, viewResources: DesktopApp.AppStrings);
        var title = OperatingSystem.IsLinux() && GetEffectiveUserId() == 0 ? "AdministratorTitle" : "ProductName";
        Title = language[title];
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
            var menuBar = new ThemeMenu(app, ShowConnectDialog);
            DockPanel.SetDock(menuBar, Avalonia.Controls.Dock.Top);
            shell.Children.Add(menuBar);
        }
        var connect = new Button();
        connect.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectAction"));
        connect.Click += async (_, _) => await ShowConnectDialog();
        var toolbar = new Border { Classes = { "toolbar" }, Child = connect };
        toolbar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "StandardToolbar"));
        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(toolbar);

        if (settings?.Get(SettingsStore.ShowStatusBar) != false)
        {
            var ready = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            ready.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ReadyStatus"));
            var status = new Border { Classes = { "appStatusBar" }, Child = ready };
            DockPanel.SetDock(status, Avalonia.Controls.Dock.Bottom);
            shell.Children.Add(status);
        }
        shell.Children.Add(host);
        Content = shell;

        var documents = (DocumentDock?)factory.FindDockable(layout, dockable => dockable.Id == "documents");
        AvaloniaObject? activeDocument = null;
        if (documents != null)
            documents.PropertyChanged += DocumentSelectionChanged;
        language.PropertyChanged += LanguageChanged;
        UpdateTitle();

        Closed += (_, _) =>
        {
            language.PropertyChanged -= LanguageChanged;
            if (documents != null)
                documents.PropertyChanged -= DocumentSelectionChanged;
            if (activeDocument != null)
                activeDocument.PropertyChanged -= DocumentTitleChanged;
        };

        if (settings != null)
            TrackPlacement(settings, language);

        void DocumentSelectionChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == DocumentDock.ActiveDockableProperty)
                UpdateTitle();
        }

        void DocumentTitleChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == QueryTitleProperty || args.Property == Dock.Model.Avalonia.Core.DockableBase.TitleProperty)
                UpdateTitle();
        }

        void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "Item[]")
                UpdateTitle();
        }

        void UpdateTitle()
        {
            var selected = documents?.ActiveDockable as AvaloniaObject;
            if (selected != activeDocument)
            {
                if (activeDocument != null)
                    activeDocument.PropertyChanged -= DocumentTitleChanged;
                activeDocument = selected;
                if (activeDocument != null)
                    activeDocument.PropertyChanged += DocumentTitleChanged;
            }

            var product = language[title];
            var documentTitle = documents?.ActiveDockable?.Title;
            Title = activeDocument is Document document && document.GetValue(QueryTitleProperty) is { } query
                ? language.Format(query.Modified ? "ModifiedQueryWindowTitle" : "QueryWindowTitle",
                    documentTitle!, query.Server, query.Database, product)
                : string.IsNullOrEmpty(documentTitle) ? product : language.Format("DocumentWindowTitle", documentTitle, product);
        }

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
        Closed += (_, _) => _connection?.Dispose();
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

        Task ShowConnectDialog()
        {
            ConnectDialog? dialog = null;
            dialog = new ConnectDialog(language, OpenConnection);
            return dialog.ShowDialog(this);

            async Task<bool> OpenConnection(ConnectionProfile profile, string password, CancellationToken cancellationToken)
            {
                try
                {
                    var connection = await SqlConnections.OpenAsync(profile, password, cancellationToken);
                    if (cancellationToken.IsCancellationRequested)
                    {
                        await connection.DisposeAsync();
                        return false;
                    }
                    _connection?.Dispose();
                    _connection = connection;
                    return true;
                }
                catch (Exception error) when (error is DbException or CertificateValidationException or ArgumentException)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        var failure = new ErrorDialog(language["ConnectDialogTitle"],
                            language.Format("ConnectionFailed", profile.Server), OperationErrors.Capture(error));
                        await failure.ShowDialog(dialog!);
                    }
                    return false;
                }
            }
        }
    }

    private void TrackPlacement(SettingsStore settings, Localizer language)
    {
        var saved = settings.Get(SettingsStore.MainWindowPlacement);
        var position = saved == null ? default : new PixelPoint(saved.X, saved.Y);
        if (saved is { Width: > 0, Height: > 0 })
        {
            Width = saved.Width;
            Height = saved.Height;
            if (Screens.All.Any(screen => screen.WorkingArea.Contains(position)))
                Position = position;
        }

        WindowPlacement? normal = null;
        var maximized = false;
        Opened += (_, _) =>
        {
            RememberNormalBounds();
            if (saved?.Maximized == true)
                WindowState = WindowState.Maximized;
        };
        Resized += (_, _) => RememberNormalBounds();
        PositionChanged += (_, _) => RememberNormalBounds();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty && WindowState is WindowState.Normal or WindowState.Maximized)
                maximized = WindowState == WindowState.Maximized;
        };
        Closed += (_, _) =>
        {
            if (normal == null)
                return;
            try
            {
                settings.Set(SettingsStore.MainWindowPlacement, normal with { Maximized = maximized });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(language.Format("PlacementSaveError", ex.Message));
            }
        };

        void RememberNormalBounds()
        {
            var size = ClientSize;
            if (WindowState == WindowState.Normal && size.Width >= MinWidth && size.Height >= MinHeight)
                normal = new WindowPlacement(size.Width, size.Height, Position.X, Position.Y, false);
        }
    }
}
