using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Application status bar (SH-005): state text on the left and the notification bell
/// with an unread badge on the right. Its background always comes from the theme.</summary>
internal sealed class ShellStatusBar : Border
{
    // Original glyphs drawn for TSDM on a 16×16 grid.
    private const string StateGlyph = "M2 3 H14 V11 H7 L4 14 V11 H2 Z";
    private const string BellGlyph =
        "M8 1.5 C10.6 1.5 12 3.4 12 6 V9.5 L13.5 11.5 V12.5 H2.5 V11.5 L4 9.5 V6 C4 3.4 5.4 1.5 8 1.5 Z " +
        "M6.3 13.5 H9.7 C9.5 14.4 8.8 15 8 15 C7.2 15 6.5 14.4 6.3 13.5 Z";

    private readonly Localizer _language;
    private readonly NotificationCenter _notifications;
    private readonly TextBlock _text = new() { Name = "StatusBarText", VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _gridExportProgress = new()
    {
        IsVisible = false,
        IsIndeterminate = true,
        Width = 80,
        Height = 4,
        Margin = new Thickness(0, 0, 8, 0),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button _bell;
    private readonly Border _badge;
    private readonly TextBlock _badgeText = new() { Name = "NotificationBadgeText" };
    private readonly ItemsControl _list = new() { Name = "NotificationList" };
    private readonly TextBlock _empty = new() { Name = "NotificationsEmpty", Margin = new Thickness(0, 8) };
    private readonly HyperlinkButton _clearAll = new() { Name = "NotificationsClearAll", Padding = new Thickness(0) };

    public ShellStatusBar(Localizer language, NotificationCenter notifications)
    {
        _language = language;
        _notifications = notifications;
        Name = "AppStatusBar";
        Classes.Add("appStatusBar");

        var stateIcon = new PathIcon { Width = 12, Height = 12, Data = Geometry.Parse(StateGlyph), Margin = new Thickness(0, 0, 6, 0) };
        _badge = new Border
        {
            Name = "NotificationBadge",
            Classes = { "notificationBadge" },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Child = _badgeText,
            IsVisible = false
        };
        _bell = new Button
        {
            Name = "StatusBarNotifications",
            Classes = { "statusBarButton" },
            // The badge overlaps the bell's top-right corner but stays inside the button, so the
            // status bar never clips it.
            Content = new Panel
            {
                Children =
                {
                    new PathIcon
                    {
                        Width = 13,
                        Height = 13,
                        Data = Geometry.Parse(BellGlyph),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Bottom
                    },
                    _badge
                }
            },
            Flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedRight, Content = CreatePanel() }
        };
        ToolTip.SetTip(_bell, language["StatusBarNotifications"]);
        ((Flyout)_bell.Flyout).Opened += (_, _) => _notifications.MarkAllRead();
        _clearAll.Click += (_, _) => _notifications.ClearAll();

        _gridExportProgress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "GridExportSaving"));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
        row.Children.Add(stateIcon);
        row.Children.Add(_text);
        row.Children.Add(_gridExportProgress);
        row.Children.Add(_bell);
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(_gridExportProgress, 2);
        Grid.SetColumn(_bell, 3);
        Child = row;

        AttachedToVisualTree += (_, _) =>
        {
            _notifications.Changed += NotificationsChanged;
            language.PropertyChanged += LanguageChanged;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _notifications.Changed -= NotificationsChanged;
            language.PropertyChanged -= LanguageChanged;
        };
        Refresh();
    }

    // Keep matching the theme's "Border.appStatusBar" style.
    protected override Type StyleKeyOverride => typeof(Border);

    internal string Text
    {
        get => _text.Text ?? string.Empty;
        set => _text.Text = value;
    }

    internal Button Bell => _bell;

    internal void ShowGridExportProgress(bool visible) => _gridExportProgress.IsVisible = visible;

    /// <summary>Formats the state text: a pending chord message wins over the shell message.</summary>
    internal static string Format(Localizer language, KeyBindingStatus keys, ShellStatusMessage message)
    {
        if (keys.Kind != KeyBindingStatusKind.Ready)
            return KeyStrokeAdapter.FormatStatus(language, keys);
        return message.Kind switch
        {
            ShellStatusKind.IncrementalSearch => language.Format(
                message.Reverse
                    ? (message.NotFound ? "ReverseIncrementalSearchNotFoundStatus" : "ReverseIncrementalSearchStatus")
                    : (message.NotFound ? "IncrementalSearchNotFoundStatus" : "IncrementalSearchStatus"),
                message.SearchText ?? string.Empty),
            ShellStatusKind.ItemsSaved => language["ItemsSavedStatus"],
            ShellStatusKind.ScriptingObject => language.Format("ScriptAsStatusScripting", message.SearchText ?? string.Empty),
            ShellStatusKind.ScriptCopied => language["ScriptAsStatusCopied"],
            ShellStatusKind.SavingGridResults => language["GridExportSaving"],
            ShellStatusKind.FormatSqlSyntaxErrors => language["FormatSqlSyntaxErrorsStatus"],
            ShellStatusKind.FindNotFound => language.Format("FindNotFoundStatus", message.SearchText ?? string.Empty),
            ShellStatusKind.FindWrapped => language["FindWrappedStatus"],
            ShellStatusKind.FindReplaced => language.Format("FindReplacedStatus", message.Count),
            ShellStatusKind.FindInvalidPattern => language.Format("FindInvalidPatternStatus", message.SearchText ?? string.Empty),
            ShellStatusKind.FindInFilesStatus => message.SearchText ?? language["ReadyStatus"],
            _ => language["ReadyStatus"]
        };
    }

    private Control CreatePanel()
    {
        var heading = new TextBlock { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        heading.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "StatusBarNotifications"));
        _clearAll.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, "NotificationsClearAll"));
        _empty.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, "NotificationsEmpty"));
        var header = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_clearAll, Avalonia.Controls.Dock.Right);
        header.Children.Add(_clearAll);
        header.Children.Add(heading);
        _list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<AppNotification>((item, _) =>
        {
            if (item == null)
                return new TextBlock();
            var time = new TextBlock
            {
                Classes = { "notificationTime" },
                Text = item.Time.ToString("g", CultureInfo.CurrentCulture)
            };
            var title = new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            var message = new TextBlock { Text = item.Message, TextWrapping = TextWrapping.Wrap };
            var entry = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6), Children = { title, message, time } };
            AutomationProperties.SetName(entry, $"{item.Title}. {item.Message} {time.Text}");
            return entry;
        });
        _list.ItemsSource = _notifications.Items;
        return new StackPanel
        {
            Name = "NotificationPanel",
            Width = 320,
            Spacing = 4,
            Children =
            {
                header,
                _empty,
                new ScrollViewer { MaxHeight = 360, Content = _list }
            }
        };
    }

    private void NotificationsChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Refresh();
        else
            Dispatcher.UIThread.Post(Refresh);
    }

    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        var unread = _notifications.UnreadCount;
        _badge.IsVisible = unread > 0;
        _badgeText.Text = unread > 99 ? "99+" : unread.ToString(CultureInfo.CurrentCulture);
        AutomationProperties.SetName(_bell, unread > 0
            ? _language.Format("StatusBarNotificationsUnread", unread)
            : _language["StatusBarNotifications"]);
        var empty = _notifications.Items.Count == 0;
        _empty.IsVisible = empty;
        _clearAll.IsEnabled = !empty;
    }
}
