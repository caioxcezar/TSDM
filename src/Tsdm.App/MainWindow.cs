using Avalonia;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Data.Common;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Dock.Model.Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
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

    internal static readonly AttachedProperty<bool> IsTableDesignerProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, bool>("IsTableDesigner");

    internal static readonly AttachedProperty<bool> IsTextEditorProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, bool>("IsTextEditor");

    internal static readonly AttachedProperty<CommandScope?> CommandScopeProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, AvaloniaObject, CommandScope?>("CommandScope");

    internal System.Collections.ObjectModel.ObservableCollection<string> RecentFiles { get; } = [];

    public MainWindow(WindowLayoutStore? store = null, SettingsStore? settings = null,
        ConnectionHistory? history = null)
    {
        var app = Application.Current as DesktopApp;
        var language = app?.Language ?? new Localizer(CultureInfo.CurrentUICulture, viewResources: DesktopApp.AppStrings);
        var title = OperatingSystem.IsLinux() && GetEffectiveUserId() == 0 ? "AdministratorTitle" : "ProductName";
        Title = language[title];
        Classes.Add("mainShell");

        var factory = new ShellDockFactory(language) { Settings = settings };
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
        var host = new DockControl { Factory = factory, Layout = layout, InitializeFactory = true, Focusable = true };
        host.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DocumentWorkspace"));
        var shell = new DockPanel();
        var entra = new EntraSignIn();
        Commands.Global.Register("ConnectObjectExplorer", OpenConnectMenu);
        Commands.Global.Register("ClearEntraCache", ClearEntraCache);
        Commands.Global.Register("Exit", Close);
        Commands.Global.Register("ObjectExplorer", () => factory.ShowObjectExplorer(layout));
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F8), Command = Commands["ObjectExplorer"] });
        AddHandler(KeyDownEvent, (_, e) => e.Handled = ToolPositionMenu.HandleShortcut(e),
            RoutingStrategies.Tunnel);
        var previousWindowState = WindowState.Normal;
        Commands.Global.Register("FullScreen", () =>
        {
            if (WindowState == WindowState.FullScreen)
                WindowState = previousWindowState;
            else
            {
                previousWindowState = WindowState;
                WindowState = WindowState.FullScreen;
            }
        });
        Commands.Global.Register("CloseIdleConnections", SqlConnections.ClearIdlePools);
        Commands.Global.Register("About", async () => await new AboutDialog(language).ShowDialog(this));
        const string project = "https://github.com/caioxcezar/TSDM";
        RegisterHelpLink("ViewHelp", project + "/blob/main/docs/README.md");
        RegisterHelpLink("GettingStarted", project + "/blob/main/docs/README.md#getting-started");
        RegisterHelpLink("TipsAndTricks", project + "/blob/main/docs/README.md#tips-and-tricks");
        RegisterHelpLink("ReleaseNotes", project + "/releases");
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.F1, KeyModifiers.Control),
            Command = Commands["ViewHelp"]
        });
        var toolbar = new ShellToolbar(language, Commands, settings);
        var menuBar = new ShellMenu(language, app, Commands, toolbar);
        DockPanel.SetDock(menuBar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(menuBar);
        RecentFiles.CollectionChanged += (_, _) => menuBar.SetRecentFiles(RecentFiles);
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
        var queryNumber = 0;
        if (documents != null)
        {
            Commands.Global.Register("NewQuery", () =>
            {
                var number = ++queryNumber;
                var editor = new SqlEditor(language);
                var query = new Document
                {
                    Id = FormattableString.Invariant($"query-{number}"),
                    Content = editor
                };
                var commands = new CommandScope();
                query.SetValue(CommandScopeProperty, commands);
                new QueryDocument(this, language, query, editor).Initialize(number, commands);
                editor.KeyDown += async (_, args) =>
                {
                    if (args.Key != Key.F1 || args.KeyModifiers != KeyModifiers.None
                        || editor.SelectedText.Trim() is not { Length: > 0 and <= 128 } keyword
                        || keyword.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
                        return;

                    args.Handled = true;
                    var search = Uri.EscapeDataString($"Transact-SQL {keyword}");
                    await Launcher.LaunchUriAsync(new Uri($"https://learn.microsoft.com/search/?terms={search}"));
                };
                editor.Loaded += FocusEditor;
                if (factory.InsertNewTabsToRight)
                    factory.AddDockable(documents, query);
                else
                    factory.InsertDockable(documents, query, 0);
                factory.SetActiveDockable(query);

                void FocusEditor(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
                {
                    editor.Loaded -= FocusEditor;
                    editor.TextArea.Focus();
                }
            });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.N, KeyModifiers.Control), Command = Commands["NewQuery"] });
            Commands.Global.Register("CloseDocument", () => factory.CloseDockable(documents.ActiveDockable!),
                () => documents.ActiveDockable is Document);
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F4, KeyModifiers.Control), Command = Commands["CloseDocument"] });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control), Command = Commands["SaveDocument"] });
            host.AddHandler(PointerPressedEvent, (_, args) =>
            {
                if (args.GetCurrentPoint(host).Properties.PointerUpdateKind == PointerUpdateKind.MiddleButtonPressed &&
                    args.Source is Control source &&
                    source.FindAncestorOfType<DocumentTabStripItem>(includeSelf: true)?.DataContext is Document tab)
                {
                    args.Handled = true;
                    factory.CloseDockable(tab);
                }
            }, RoutingStrategies.Tunnel);
        }

        AvaloniaObject? activeDocument = null;
        Control? focusedControl = null;
        AddHandler(GotFocusEvent, (_, args) =>
        {
            if (args.Source is Control control && control is not MenuItem and not Menu
                && control.FindAncestorOfType<MenuItem>() == null)
            {
                focusedControl = control;
                UpdateMenu();
            }
        }, handledEventsToo: true);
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
            if (args.Property == QueryTitleProperty || args.Property == IsTableDesignerProperty
                || args.Property == CommandScopeProperty || args.Property == Document.TitleProperty
                || args.Property == Document.IsModifiedProperty)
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

            UpdateMenu();
            var product = language[title];
            var documentTitle = documents?.ActiveDockable?.Title;
            Title = activeDocument is Document document && document.GetValue(QueryTitleProperty) is { } query
                ? language.Format(query.Modified || document.IsModified ? "ModifiedQueryWindowTitle" : "QueryWindowTitle",
                    documentTitle!, query.Server, query.Database, product)
                : string.IsNullOrEmpty(documentTitle) ? product : language.Format("DocumentWindowTitle",
                    activeDocument is Document { IsModified: true }
                        ? language.Format("ModifiedDocumentName", documentTitle) : documentTitle, product);
        }

        void UpdateMenu()
        {
            var document = activeDocument as Document;
            var designer = document?.GetValue(IsTableDesignerProperty) == true;
            var query = !designer && document?.GetValue(QueryTitleProperty) != null;
            var focusPath = TopLevel.GetTopLevel(focusedControl) == this
                ? focusedControl!.GetSelfAndVisualAncestors().OfType<Control>().ToArray()
                : [];
            var editorFocused = focusPath.Any(control => control is TextBox || control.GetValue(IsTextEditorProperty));
            var editorActive = query || editorFocused ||
                document?.Content is Control editor && (editor is TextBox || editor.GetValue(IsTextEditorProperty));
            var focusScope = focusPath.Select(control => control.GetValue(CommandScopeProperty))
                .FirstOrDefault(scope => scope != null);
            Commands.SetContext(focusScope, document?.GetValue(CommandScopeProperty));
            menuBar.UpdateContext(document?.Title, query, designer, editorActive, editorFocused);
        }

        Control? documentFocus = null;
        host.AddHandler(GotFocusEvent, (_, e) =>
        {
            if (e.Source is Control control && control.FindAncestorOfType<DocumentDockControl>() != null)
                documentFocus = control;
        }, handledEventsToo: true);
        void FocusDocument()
        {
            if (documentFocus?.Focus() == true)
                return;
            if (documents?.ActiveDockable is Document { Content: SqlEditor editor } &&
                editor.TextArea.Focus())
                return;
            host.Focus();
        }

        var restoreFocusAfterTool = false;
        void RestoreToolReturnFocus()
        {
            if (restoreFocusAfterTool && IsVisible && IsActive)
            {
                restoreFocusAfterTool = false;
                FocusDocument();
            }
        }

        void RequestToolReturnFocus()
        {
            if (restoreFocusAfterTool)
                return;
            restoreFocusAfterTool = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible)
                {
                    Activate();
                    RestoreToolReturnFocus();
                }
            }, DispatcherPriority.Input);
        }

        Activated += (_, _) => Dispatcher.UIThread.Post(RestoreToolReturnFocus, DispatcherPriority.Input);
        factory.ToolReturned += RequestToolReturnFocus;
        factory.WindowRemoved += (_, e) =>
        {
            if (e.Window?.Id == ShellDockFactory.NativeToolWindowId)
                RequestToolReturnFocus();
        };
        factory.DockablePinned += (_, _) => Dispatcher.UIThread.Post(FocusDocument, DispatcherPriority.Input);
        IDockable? hoveredTool = null;
        var pointerOverAutoHide = false;
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Mouse || e.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
                return;
            var source = e.Source as Visual;
            var edgeTab = source?.FindAncestorOfType<ToolPinItemControl>(includeSelf: true);
            var tool = edgeTab?.DataContext as IDockable;
            pointerOverAutoHide = edgeTab != null ||
                source?.FindAncestorOfType<PinnedDockControl>(includeSelf: true) != null;
            if (tool != hoveredTool && tool?.Owner?.Factory is { } ownerFactory)
                ownerFactory.PreviewPinnedDockable(tool);
            hoveredTool = tool;
            HideUnfocusedPreview();
        }, RoutingStrategies.Tunnel);
        PointerExited += (_, _) =>
        {
            hoveredTool = null;
            pointerOverAutoHide = false;
            HideUnfocusedPreview();
        };
        AddHandler(GotFocusEvent, (_, _) => HideUnfocusedPreview());

        void HideUnfocusedPreview()
        {
            if (!pointerOverAutoHide && layout.PinnedDock != null &&
                (FocusManager?.GetFocusedElement() is not Visual focused ||
                focused.FindAncestorOfType<PinnedDockControl>(includeSelf: true) == null))
                factory.HidePreviewingDockables(layout);
        }

        host.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                factory.HidePreviewingDockables(layout);
                FocusDocument();
                e.Handled = true;
            }
        };
        Closed += (_, _) =>
        {
            layout.ExitWindows.Execute(null);
            _connection?.Dispose();
        };
        Closing += (_, e) =>
        {
            if (e.Cancel || store == null)
                return;
            try
            {
                if (layout.Windows != null)
                {
                    foreach (var floating in layout.Windows)
                        floating.Save();
                }
                store.Save(factory.Serialize(layout));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(language.Format("LayoutSaveError", ex.Message));
            }
        };

        void RegisterHelpLink(string command, string address)
        {
            var uri = new Uri(address);
            Commands.Global.Register(command, async () => await Launcher.LaunchUriAsync(uri));
        }

        async void OpenConnectMenu() => await ShowConnectDialog();

        async void ClearEntraCache()
        {
            try
            {
                await entra.ClearAsync();
            }
            catch (EntraSignInException error)
            {
                var failure = new ErrorDialog(language["ClearEntraCache"],
                    language["ConnectionEntraCacheError"], OperationErrors.Capture(error));
                await failure.ShowDialog(this);
            }
        }

        Task ShowConnectDialog() =>
            new ConnectDialog(language, OpenConnection, history: history).ShowDialog(this);

        async Task<bool> OpenConnection(ConnectionProfile profile, string password,
            Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken)
        {
            var connection = profile.Authentication == ConnectionAuthentication.EntraMfa
                ? await SqlConnections.OpenEntraAsync(profile, entra, showDeviceCode, cancellationToken)
                : await SqlConnections.OpenAsync(profile, password, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                await connection.DisposeAsync();
                return false;
            }
            _connection?.Dispose();
            _connection = connection;
            return true;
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
