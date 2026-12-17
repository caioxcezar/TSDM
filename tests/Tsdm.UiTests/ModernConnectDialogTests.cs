using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ModernConnectDialogTests
{
    [AvaloniaFact]
    public async Task P2017_FirstOpenShowsSavedFavoritesAndRecentConnections()
    {
        using var temp = new TemporaryState();
        var savedHistory = temp.OpenHistory();
        savedHistory.Pin(new ConnectionProfile("favorite.example", "sa") { Database = "Sales" });
        savedHistory.Record(new ConnectionProfile("recent.example", "analyst") { Database = "Reporting" });

        var attempts = 0;
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) =>
                {
                    attempts++;
                    return Task.FromResult(false);
                }, history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Assert.Equal(["favorite.example, Sales (sa)"], RowTexts(Find<StackPanel>(dialog, "FavoritesList")));
            Assert.Equal(["recent.example, Reporting (analyst)"], RowTexts(Find<StackPanel>(dialog, "RecentList")));
            Assert.Equal("recent.example", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("analyst", Find<TextBox>(dialog, "UserName").Text);
            Assert.Equal("Reporting", Find<TextBox>(dialog, "DatabaseName").Text);
            Assert.Equal(0, attempts);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_02_SuccessfulConnectionAppearsInRecentAndPinningMovesToFavorites()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var owner = new Window();
        owner.Show();
        try
        {
            var first = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(true), history: history, settings: temp.OpenSettings());
            var dismissed = first.ShowDialog(owner);
            Find<TextBox>(first, "ServerName").Text = "prod.example,1433";
            Find<TextBox>(first, "UserName").Text = "sa";
            Find<TextBox>(first, "Password").Text = "secret";
            Find<TextBox>(first, "DatabaseName").Text = "Orders";
            await FlushAsync();

            Click(Find<Button>(first, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            var second = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            dismissed = second.ShowDialog(owner);
            await FlushAsync();

            Assert.Equal("Favorites", Find<TextBlock>(second, "FavoritesHeaderText").Text);
            Assert.Equal("Recent Connections (1)", Find<TextBlock>(second, "RecentHeaderText").Text);
            Assert.Equal("prod.example,1433, Orders (sa)",
                Assert.Single(RowTexts(Find<StackPanel>(second, "RecentList"))));

            var pinButton = Assert.Single(Find<StackPanel>(second, "RecentList").GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PinButton");
            Click(pinButton);
            await FlushAsync();

            Assert.Equal("Favorites (1)", Find<TextBlock>(second, "FavoritesHeaderText").Text);
            Assert.Equal("Recent Connections", Find<TextBlock>(second, "RecentHeaderText").Text);
            Assert.Equal("prod.example,1433, Orders (sa)",
                Assert.Single(RowTexts(Find<StackPanel>(second, "FavoritesList"))));
            Assert.Empty(RowTexts(Find<StackPanel>(second, "RecentList")));

            // Unpin moves it back to Recent Connections.
            var unpinButton = Assert.Single(Find<StackPanel>(second, "FavoritesList").GetVisualDescendants().OfType<Button>(),
                button => button.Name == "PinButton");
            Click(unpinButton);
            await FlushAsync();

            Assert.Equal("Favorites", Find<TextBlock>(second, "FavoritesHeaderText").Text);
            Assert.Equal("Recent Connections (1)", Find<TextBlock>(second, "RecentHeaderText").Text);

            second.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_03_TypingInFilterNarrowsBothFavoritesAndRecentGroups()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        history.Record(new ConnectionProfile("prod-orders", "sa") { Database = "Sales" });
        history.Pin(new ConnectionProfile("prod-orders", "sa") { Database = "Sales" });
        history.Record(new ConnectionProfile("prod-billing", "sa") { Database = "Billing" });
        history.Pin(new ConnectionProfile("prod-billing", "sa") { Database = "Billing" });
        history.Record(new ConnectionProfile("dev-orders", "dev") { Database = "Sales" });
        history.Record(new ConnectionProfile("dev-archive", "dev") { Database = "Archive" });

        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: history, settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Assert.Equal(2, RowTexts(Find<StackPanel>(dialog, "FavoritesList")).Length);
            Assert.Equal(2, RowTexts(Find<StackPanel>(dialog, "RecentList")).Length);

            Find<TextBox>(dialog, "HistoryFilter").Text = "orders";
            await FlushAsync();

            Assert.Equal("Favorites (1)", Find<TextBlock>(dialog, "FavoritesHeaderText").Text);
            Assert.Equal("Recent Connections (1)", Find<TextBlock>(dialog, "RecentHeaderText").Text);
            Assert.Equal(["prod-orders, Sales (sa)"], RowTexts(Find<StackPanel>(dialog, "FavoritesList")));
            Assert.Equal(["dev-orders, Sales (dev)"], RowTexts(Find<StackPanel>(dialog, "RecentList")));

            Find<TextBox>(dialog, "HistoryFilter").Text = "";
            await FlushAsync();

            Assert.Equal(2, RowTexts(Find<StackPanel>(dialog, "FavoritesList")).Length);
            Assert.Equal(2, RowTexts(Find<StackPanel>(dialog, "RecentList")).Length);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_04_SelectingEntryFillsFormAndDoubleClickingConnects()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var first = new ConnectionProfile("first.example,1433", "alice")
        {
            Database = "Inventory",
            Encryption = ConnectionEncryption.Strict,
            HostNameInCertificate = "cert.first.example"
        };
        var second = new ConnectionProfile("second.example,1433", "bob")
        {
            Database = "Reporting",
            Encryption = ConnectionEncryption.Mandatory,
            TrustServerCertificate = true
        };
        history.Record(first);
        history.Record(second);

        var connected = new List<ConnectionProfile>();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (profile, _, _, _) =>
                {
                    connected.Add(profile);
                    return Task.FromResult(true);
                }, history: history, settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            // Select the second row ("first.example,1433") with a single click: fills the form without connecting.
            var rows = Find<StackPanel>(dialog, "RecentList").Children.OfType<Border>().ToArray();
            Assert.Equal(2, rows.Length);
            PressRow(rows[1], clickCount: 1);
            await FlushAsync();

            Assert.Empty(connected);
            Assert.Equal("first.example,1433", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("alice", Find<TextBox>(dialog, "UserName").Text);
            Assert.Equal("Inventory", Find<TextBox>(dialog, "DatabaseName").Text);
            Assert.Equal(ConnectionEncryption.Strict,
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(dialog, "Encrypt").SelectedItem).Tag);
            Assert.False(Find<CheckBox>(dialog, "TrustServerCertificate").IsChecked);
            Assert.Equal("cert.first.example", Find<TextBox>(dialog, "HostNameInCertificate").Text);

            // Double-clicking the first row ("second.example,1433") fills the form and connects immediately.
            rows = Find<StackPanel>(dialog, "RecentList").Children.OfType<Border>().ToArray();
            PressRow(rows[0], clickCount: 2);
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            var attempt = Assert.Single(connected);
            Assert.Equal("second.example,1433", attempt.Server);
            Assert.Equal("bob", attempt.Login);
            Assert.Equal("Reporting", attempt.Database);
            Assert.True(attempt.TrustServerCertificate);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_04_DoubleClickSqlLoginPreservesAndAwaitsRememberedPassword()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var first = new ConnectionProfile("first.example,1433", "alice") { Database = "Inventory" };
        var second = new ConnectionProfile("second.example,1433", "bob") { Database = "Reporting" };
        history.Record(first);
        history.Record(second);

        var passwordStore = new AsyncTestPasswordStore();
        var firstKey = ConnectionPasswordKey.Create(first.Server, first.Authentication, first.Login);
        var secondKey = ConnectionPasswordKey.Create(second.Server, second.Authentication, second.Login);
        passwordStore.Seed(firstKey, "alice-secret");
        passwordStore.Seed(secondKey, "bob-secret");

        var attempts = new List<(ConnectionProfile Profile, string Password)>();
        var owner = new Window();
        owner.Show();
        try
        {
            // Part 1: double-clicking an unselected entry awaits async keyring lookup before connecting.
            var firstDialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (profile, password, _, _) =>
                {
                    attempts.Add((profile, password));
                    return Task.FromResult(true);
                }, history: history, passwordStore: passwordStore, settings: temp.OpenSettings());
            var dismissed = firstDialog.ShowDialog(owner);
            await FlushAsync();

            var rows = Find<StackPanel>(firstDialog, "RecentList").Children.OfType<Border>().ToArray();
            Assert.Equal(2, rows.Length);
            PressRow(rows[1], clickCount: 2);
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            var firstAttempt = Assert.Single(attempts);
            Assert.Equal("first.example,1433", firstAttempt.Profile.Server);
            Assert.Equal("alice-secret", firstAttempt.Password);
            Assert.Equal("alice-secret", passwordStore.GetStored(firstKey));

            // Part 2: double-clicking an already-selected entry preserves its loaded password across click 1 + click 2.
            attempts.Clear();
            var secondDialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (profile, password, _, _) =>
                {
                    attempts.Add((profile, password));
                    return Task.FromResult(true);
                }, history: history, passwordStore: passwordStore, settings: temp.OpenSettings());
            dismissed = secondDialog.ShowDialog(owner);
            await FlushAsync();
            await Task.Delay(50, TestContext.Current.CancellationToken);
            await FlushAsync();

            Assert.Equal("alice-secret", Find<TextBox>(secondDialog, "Password").Text);
            Assert.True(Find<CheckBox>(secondDialog, "RememberPassword").IsChecked);

            rows = Find<StackPanel>(secondDialog, "RecentList").Children.OfType<Border>().ToArray();
            PressRow(rows[0], clickCount: 1);
            rows = Find<StackPanel>(secondDialog, "RecentList").Children.OfType<Border>().ToArray();
            PressRow(rows[0], clickCount: 2);
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            var secondAttempt = Assert.Single(attempts);
            Assert.Equal("first.example,1433", secondAttempt.Profile.Server);
            Assert.Equal("alice-secret", secondAttempt.Password);
            Assert.Equal("alice-secret", passwordStore.GetStored(firstKey));
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_09_LayoutToggleSwitchesHorizontalAndVerticalAndIsRemembered()
    {
        using var temp = new TemporaryState();
        var settings = temp.OpenSettings();
        var owner = new Window();
        owner.Show();
        try
        {
            var first = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: settings);
            var dismissed = first.ShowDialog(owner);
            await FlushAsync();

            Assert.Equal(ConnectionDialogLayoutOption.Vertical, first.CurrentLayout);

            Click(Find<Button>(first, "LayoutToggle"));
            await FlushAsync();

            Assert.Equal(ConnectionDialogLayoutOption.Horizontal, first.CurrentLayout);
            Assert.Equal(ConnectionDialogLayoutOption.Horizontal, settings.Get(SettingsStore.ConnectionDialogLayout));

            first.Close();
            await dismissed;

            var reopened = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            dismissed = reopened.ShowDialog(owner);
            await FlushAsync();

            Assert.Equal(ConnectionDialogLayoutOption.Horizontal, reopened.CurrentLayout);

            Click(Find<Button>(reopened, "LayoutToggle"));
            await FlushAsync();
            Assert.Equal(ConnectionDialogLayoutOption.Vertical, reopened.CurrentLayout);

            reopened.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_BrowseTabShowsLinuxRootsAndHidesMoreButton()
    {
        using var temp = new TemporaryState();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Assert.True(Find<ScrollViewer>(dialog, "HistoryPanel").IsVisible);
            Assert.True(Find<Button>(dialog, "MoreOptions").IsVisible);
            Assert.False(Find<TreeView>(dialog, "BrowseTree").IsVisible);

            Click(Find<Button>(dialog, "BrowseTab"));
            await FlushAsync();

            Assert.False(Find<ScrollViewer>(dialog, "HistoryPanel").IsVisible);
            Assert.False(Find<Button>(dialog, "MoreOptions").IsVisible);
            var browseTree = Find<TreeView>(dialog, "BrowseTree");
            Assert.True(browseTree.IsVisible);
            var roots = browseTree.Items.OfType<TreeViewItem>().ToArray();
            Assert.Equal(["Local", "Network", "Registered Servers"], roots.Select(r => r.Header as string));
            Assert.All(roots, root => Assert.False(root.IsExpanded));

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_CtrlFFocusesFilterAndDeleteRemovesSelectedEntry()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var favorite = new ConnectionProfile("shared.example", "analyst") { Database = "Sales" };
        history.Pin(favorite);
        history.Record(new ConnectionProfile("shared.example", "developer") { Database = "TempDb" });
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: history, settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            var favorites = Find<StackPanel>(dialog, "FavoritesList");
            var recent = Find<StackPanel>(dialog, "RecentList");
            Assert.Equal(["shared.example, Sales (analyst)"], RowTexts(favorites));
            Assert.Equal(["shared.example, TempDb (developer)"], RowTexts(recent));
            Assert.False(Assert.Single(favorites.GetVisualDescendants().OfType<Border>(),
                border => border.Name == "SelectionAccentBar").IsVisible);
            Assert.True(Assert.Single(recent.GetVisualDescendants().OfType<Border>(),
                border => border.Name == "SelectionAccentBar").IsVisible);

            dialog.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            await FlushAsync();
            Assert.True(Find<TextBox>(dialog, "HistoryFilter").IsFocused);

            // Move focus away from TextBox and press Delete to remove the selected history entry.
            Find<Button>(dialog, "Connect").Focus();
            await FlushAsync();
            dialog.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            await FlushAsync();

            Assert.Equal([favorite], history.Entries);
            Assert.Equal(["shared.example, Sales (analyst)"], RowTexts(favorites));
            Assert.Empty(RowTexts(recent));

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_DeleteShortcutIsIgnoredWhileConnecting()
    {
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        history.Record(new ConnectionProfile("busy.example", "sa") { Database = "TempDb" });
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                async (_, _, _, ct) =>
                {
                    started.TrySetResult();
                    await Task.Delay(Timeout.Infinite, ct);
                    return false;
                }, history: history, settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Click(Find<Button>(dialog, "Connect"));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await FlushAsync();

            Find<Button>(dialog, "Cancel").Focus();
            await FlushAsync();
            dialog.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            await FlushAsync();

            Assert.Single(history.Entries);
            Assert.Single(RowTexts(Find<StackPanel>(dialog, "RecentList")));

            Click(Find<Button>(dialog, "Cancel"));
            await FlushAsync();
            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_05_ConnectionStringTabShowsMaskedPasswordAndAppliesEdits()
    {
        using var temp = new TemporaryState();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Find<TextBox>(dialog, "ServerName").Text = "prod.example,1433";
            Find<TextBox>(dialog, "UserName").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "SuperSecret!42";
            Find<TextBox>(dialog, "DatabaseName").Text = "Orders";
            await FlushAsync();

            Click(Find<Button>(dialog, "ConnectionStringTab"));
            await FlushAsync();

            var editor = Find<TextBox>(dialog, "ConnectionStringEditor");
            Assert.True(Find<StackPanel>(dialog, "ConnectionStringPanel").IsVisible);
            Assert.Contains("prod.example,1433", editor.Text, StringComparison.Ordinal);
            Assert.Contains("********", editor.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("SuperSecret!42", editor.Text, StringComparison.Ordinal);

            editor.Text = editor.Text!.Replace("Initial Catalog=Orders", "Initial Catalog=Analytics", StringComparison.Ordinal);
            Click(Find<Button>(dialog, "ApplyConnectionString"));
            await FlushAsync();

            Assert.Equal("Analytics", Find<TextBox>(dialog, "DatabaseName").Text);
            Assert.Equal("SuperSecret!42", Find<TextBox>(dialog, "Password").Text);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_06_ChoosingColorRedGivesQueryStatusBarRedBackground()
    {
        using var temp = new TemporaryState();
        ConnectionProfile? connected = null;
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (profile, _, _, _) =>
                {
                    connected = profile;
                    return Task.FromResult(true);
                }, history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Find<TextBox>(dialog, "ServerName").Text = "prod.example,1433";
            Find<TextBox>(dialog, "UserName").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "secret";
            var colorCombo = Find<ComboBox>(dialog, "ColorPreset");
            colorCombo.SelectedIndex = 1; // Red
            await FlushAsync();

            var swatch = Find<Border>(dialog, "CustomColorSwatch");
            var swatchBrush = Assert.IsType<SolidColorBrush>(swatch.Background);
            Assert.Equal(Color.Parse(ModernConnectionColorCatalog.RedHex), swatchBrush.Color);

            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.NotNull(connected);
            Assert.Equal(ModernConnectionColorCatalog.RedHex, connected!.CustomColor);

            // Verify editors opened from this connection receive a red status bar background.
            var view = new QueryDocumentView(((DesktopApp)Application.Current!).Language, temp.OpenSettings());
            view.UpdateConnectionStatus(connected.Server, "16.0.4000.1", "RTM", connected.Login, "master", connected.CustomColor);
            Assert.Equal(ModernConnectionColorCatalog.RedHex, view.ActiveCustomColor);
            var statusBar = Assert.Single(view.GetLogicalDescendants().OfType<Border>(), b => b.Name == "QueryStatusBar");
            var barBrush = Assert.IsType<SolidColorBrush>(statusBar.Background);
            Assert.Equal(Color.Parse(ModernConnectionColorCatalog.RedHex), barBrush.Color);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_07_ChangingServerAuthUserOrDatabaseClearsCustomName()
    {
        using var temp = new TemporaryState();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            var customName = Find<TextBox>(dialog, "CustomName");
            Find<TextBox>(dialog, "ServerName").Text = "srv1";
            await FlushAsync();
            customName.Text = "ToyStore";
            await FlushAsync();
            Assert.Equal("ToyStore", customName.Text);

            Find<TextBox>(dialog, "ServerName").Text = "srv2";
            await FlushAsync();
            Assert.Equal("", customName.Text);

            customName.Text = "ToyStore";
            Find<TextBox>(dialog, "DatabaseName").Text = "Sales";
            await FlushAsync();
            Assert.Equal("", customName.Text);

            customName.Text = "ToyStore";
            Find<TextBox>(dialog, "UserName").Text = "alice";
            await FlushAsync();
            Assert.Equal("", customName.Text);

            customName.Text = "ToyStore";
            Find<ComboBox>(dialog, "Authentication").SelectedIndex = 0;
            await FlushAsync();
            Assert.Equal("", customName.Text);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_08_ResetClearsTheForm()
    {
        using var temp = new TemporaryState();
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Find<TextBox>(dialog, "ServerName").Text = "prod.example";
            Find<TextBox>(dialog, "UserName").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "secret";
            Find<TextBox>(dialog, "DatabaseName").Text = "Orders";
            Find<ComboBox>(dialog, "Encrypt").SelectedIndex = 2; // Strict
            Find<TextBox>(dialog, "HostNameInCertificate").Text = "cert.example";
            Find<TextBox>(dialog, "CustomName").Text = "Prod";
            Find<ComboBox>(dialog, "ColorPreset").SelectedIndex = 1; // Red
            await FlushAsync();

            Click(Find<Button>(dialog, "ResetButton"));
            await FlushAsync();

            Assert.Equal("", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("", Find<TextBox>(dialog, "UserName").Text);
            Assert.Equal("", Find<TextBox>(dialog, "Password").Text);
            Assert.Equal("<default>", Find<TextBox>(dialog, "DatabaseName").Text);
            Assert.Equal(ConnectionEncryption.Mandatory,
                Assert.IsType<ComboBoxItem>(Find<ComboBox>(dialog, "Encrypt").SelectedItem).Tag);
            Assert.False(Find<CheckBox>(dialog, "TrustServerCertificate").IsChecked);
            Assert.Equal("", Find<TextBox>(dialog, "HostNameInCertificate").Text);
            Assert.Equal("", Find<TextBox>(dialog, "CustomName").Text);
            Assert.Equal(0, Find<ComboBox>(dialog, "ColorPreset").SelectedIndex);
            Assert.Null(Find<Border>(dialog, "CustomColorSwatch").Background);
            Assert.False(Find<Button>(dialog, "Connect").IsEnabled);

            dialog.Close();
            await dismissed;
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_AdvancedPropertiesDialogEditsCarryOverToConnection()
    {
        using var temp = new TemporaryState();
        ConnectionProfile? connected = null;
        var owner = new Window();
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (profile, _, _, _) =>
                {
                    connected = profile;
                    return Task.FromResult(true);
                }, history: temp.OpenHistory(), settings: temp.OpenSettings());
            var dismissed = dialog.ShowDialog(owner);
            await FlushAsync();

            Find<TextBox>(dialog, "ServerName").Text = "prod.example";
            Find<TextBox>(dialog, "UserName").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "secret";
            await FlushAsync();

            Click(Find<Button>(dialog, "AdvancedButton"));
            var advanced = await WaitForWindow<ModernAdvancedPropertiesDialog>(dialog);
            Find<TextBox>(advanced, "ConnectTimeout").Text = "45";
            Find<TextBox>(advanced, "PacketSize").Text = "8192";
            Find<ComboBox>(advanced, "ApplicationIntent").SelectedIndex = 1; // ReadOnly
            await FlushAsync();
            Click(Find<Button>(advanced, "AdvancedOk"));
            await FlushAsync();

            Click(Find<Button>(dialog, "Connect"));
            await dismissed.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

            Assert.NotNull(connected);
            Assert.Equal(45, connected!.ConnectionTimeoutSeconds);
            Assert.Equal(8192, connected.PacketSize);
            Assert.Contains("ApplicationIntent=ReadOnly", connected.AdditionalParameters, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_01_DefaultSettingOpensModernDialogForEveryConnectCommand()
    {
        using var temp = new TemporaryState();
        var settings = temp.OpenSettings();
        Assert.Equal(ConnectionExperienceOption.Modern, settings.Get(SettingsStore.ConnectionExperience));
        var window = new MainWindow(settings: settings, history: temp.OpenHistory())
        {
            OpenDisconnectedNewQuery = false,
            ConnectionExperienceOverride = null
        };
        window.Show();
        try
        {
            await FlushAsync();

            // Connect Object Explorer opens ModernConnectDialog.
            window.Commands["ConnectObjectExplorer"].Execute(null);
            var oeModern = await WaitForWindow<ModernConnectDialog>(window);
            oeModern.Close(false);
            await FlushAsync();

            // New Query without an active connection opens ModernConnectDialog.
            window.Commands["NewQuery"].Execute(null);
            var queryModern = await WaitForWindow<ModernConnectDialog>(window);
            queryModern.Close(false);
            await FlushAsync();

            // Switching setting back to Classic opens ConnectDialog instead.
            settings.Set(SettingsStore.ConnectionExperience, ConnectionExperienceOption.Classic);
            window.Commands["ConnectObjectExplorer"].Execute(null);
            var classic = await WaitForWindow<ConnectDialog>(window);
            classic.Close(false);
            await FlushAsync();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2017_ImportAndExportMenuItemsRoundTripHistoryFiles()
    {
        using var sourceState = new TemporaryState();
        using var targetState = new TemporaryState();
        var exportFile = Path.Combine(Path.GetTempPath(), $"tsdm-p61-{Guid.NewGuid():N}.json");
        var owner = new Window();
        owner.Show();
        try
        {
            var sourceHistory = sourceState.OpenHistory();
            var fav = new ConnectionProfile("fav.example,1433", "sa") { CustomName = "ProdFav", Database = "Sales" };
            var rec = new ConnectionProfile("rec.example,1433", "dev") { Database = "Orders" };
            sourceHistory.Record(fav);
            sourceHistory.Pin(fav);
            sourceHistory.Record(rec);

            var exporter = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: sourceHistory, settings: sourceState.OpenSettings())
            {
                PickExportFilePath = () => Task.FromResult<string?>(exportFile)
            };
            var dismissed = exporter.ShowDialog(owner);
            await FlushAsync();

            var more = Find<Button>(exporter, "MoreOptions");
            var flyout = Assert.IsType<MenuFlyout>(more.Flyout);
            flyout.ShowAt(more);
            await FlushAsync();
            var exportItem = Assert.Single(flyout.Items.OfType<MenuItem>(), item => item.Name == "ExportMenuItem");
            Assert.True(exportItem.IsEnabled);
            exportItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(() => File.Exists(exportFile));
            flyout.Hide();
            exporter.Close(false);
            await dismissed;

            Assert.True(File.Exists(exportFile));

            var targetHistory = targetState.OpenHistory();
            var importer = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: targetHistory, settings: targetState.OpenSettings())
            {
                PickImportFilePath = () => Task.FromResult<string?>(exportFile)
            };
            dismissed = importer.ShowDialog(owner);
            await FlushAsync();

            var targetMore = Find<Button>(importer, "MoreOptions");
            var targetFlyout = Assert.IsType<MenuFlyout>(targetMore.Flyout);
            targetFlyout.ShowAt(targetMore);
            await FlushAsync();
            var importItem = Assert.Single(targetFlyout.Items.OfType<MenuItem>(), item => item.Name == "ImportMenuItem");
            Assert.True(importItem.IsEnabled);
            importItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(() => Find<TextBlock>(importer, "FavoritesHeaderText").Text == "Favorites (1)");
            targetFlyout.Hide();

            Assert.Equal("Favorites (1)", Find<TextBlock>(importer, "FavoritesHeaderText").Text);
            Assert.Equal("Recent Connections (1)", Find<TextBlock>(importer, "RecentHeaderText").Text);
            Assert.Equal(["ProdFav - fav.example,1433, Sales (sa)"], RowTexts(Find<StackPanel>(importer, "FavoritesList")));
            Assert.Equal(["rec.example,1433, Orders (dev)"], RowTexts(Find<StackPanel>(importer, "RecentList")));

            importer.Close(false);
            await dismissed;
        }
        finally
        {
            owner.Close();
            if (File.Exists(exportFile))
                File.Delete(exportFile);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await FlushAsync();
            await Task.Delay(10, timeout.Token);
        }
    }

    [AvaloniaFact]
    public async Task P60_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var fav = new ConnectionProfile("prod.corp.example,1433", "sa")
        {
            CustomName = "ToyStore",
            Database = "ToyStore",
            CustomColor = ModernConnectionColorCatalog.RedHex
        };
        history.Record(fav);
        history.Pin(fav);

        var settings = temp.OpenSettings();
        settings.Set(SettingsStore.ConnectionDialogLayout, ConnectionDialogLayoutOption.Horizontal);

        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        var owner = new Window();
        owner.Show();
        try
        {
            foreach (var (variant, themeName) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                var dialog = new ModernConnectDialog(app.Language, (_, _, _, _) => Task.FromResult(false),
                    history: history, settings: settings);
                var dismissed = dialog.ShowDialog(owner);
                await FlushAsync();
                Find<TextBox>(dialog, "Password").Text = "SuperSecret!42";
                await FlushAsync();
                CaptureWindow(dialog, Path.Combine(outputDir, $"P-60-properties-{themeName}.png"));

                Click(Find<Button>(dialog, "ConnectionStringTab"));
                await FlushAsync();
                CaptureWindow(dialog, Path.Combine(outputDir, $"P-60-connstr-{themeName}.png"));

                Click(Find<Button>(dialog, "ConnectionPropertiesTab"));
                await FlushAsync();
                Click(Find<Button>(dialog, "AdvancedButton"));
                var advanced = await WaitForWindow<ModernAdvancedPropertiesDialog>(dialog);
                await FlushAsync();
                CaptureWindow(advanced, Path.Combine(outputDir, $"P-60-advanced-{themeName}.png"));
                Click(Find<Button>(advanced, "AdvancedCancel"));
                await FlushAsync();

                dialog.Close();
                await dismissed;
            }
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    private static void CaptureWindow(Window window, string path)
    {
        window.UpdateLayout();
        var size = new PixelSize((int)Math.Ceiling(window.Bounds.Width), (int)Math.Ceiling(window.Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static async Task<T> WaitForWindow<T>(Window owner) where T : Window
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            if (owner.OwnedWindows.OfType<T>().SingleOrDefault() is { } window)
                return window;
            await Task.Delay(10, timeout.Token);
        }
    }

    [AvaloniaFact]
    public async Task P59_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        using var temp = new TemporaryState();
        var history = temp.OpenHistory();
        var fav1 = new ConnectionProfile("prod.corp.example,1433", "sa") { CustomName = "ToyStore", Database = "ToyStore" };
        var fav2 = new ConnectionProfile("analytics.corp.example", "analyst") { CustomName = "WideWorldImporters", Database = "WideWorldImporters" };
        var rec1 = new ConnectionProfile("staging.corp.example,1433", "dev") { Database = "Orders" };
        var rec2 = new ConnectionProfile("127.0.0.1,15422", "sa") { Database = "" };
        history.Record(fav2);
        history.Record(fav1);
        history.Pin(fav2);
        history.Pin(fav1);
        history.Record(rec2);
        history.Record(rec1);

        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;
        var owner = new Window();
        owner.Show();
        try
        {
            foreach (var (layout, layoutName) in new[]
            {
                (ConnectionDialogLayoutOption.Horizontal, "horizontal"),
                (ConnectionDialogLayoutOption.Vertical, "vertical")
            })
            {
                var settings = temp.OpenSettings();
                settings.Set(SettingsStore.ConnectionDialogLayout, layout);
                foreach (var (variant, themeName) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    app.RequestedThemeVariant = variant;
                    var dialog = new ModernConnectDialog(app.Language, (_, _, _, _) => Task.FromResult(false),
                        history: temp.OpenHistory(), settings: settings);
                    var dismissed = dialog.ShowDialog(owner);
                    await FlushAsync();
                    dialog.UpdateLayout();
                    var size = new PixelSize((int)Math.Ceiling(dialog.Bounds.Width), (int)Math.Ceiling(dialog.Bounds.Height));
                    using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                    bitmap.Render(dialog);
                    bitmap.Save(Path.Combine(outputDir, $"P-59-{layoutName}-{themeName}.png"), new PngBitmapEncoderOptions());
                    dialog.Close();
                    await dismissed;
                }
            }
        }
        finally
        {
            owner.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task S39_HeadingRowIsTheTitleBarWithOnlyMaximizeAndClose(bool dark)
    {
        using var temp = new TemporaryState();
        var owner = new Window { RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
        owner.Show();
        try
        {
            var dialog = new ModernConnectDialog(((DesktopApp)Application.Current!).Language,
                (_, _, _, _) => Task.FromResult(false), history: temp.OpenHistory(), settings: temp.OpenSettings(),
                nativeTitleBar: false)
            {
                RequestedThemeVariant = owner.RequestedThemeVariant
            };
            var dismissed = dialog.ShowDialog<bool?>(owner);
            await FlushAsync();

            var titleBar = dialog.TitleBar;
            Assert.False(titleBar.IsNative);
            Assert.True(dialog.ExtendClientAreaToDecorationsHint);
            Assert.Equal(WindowDecorations.BorderOnly, dialog.WindowDecorations);
            var heading = Find<TextBlock>(dialog, "ModernConnectHeading");
            Assert.Equal("Connect", heading.Text);
            Assert.Same(titleBar, heading.FindAncestorOfType<ShellTitleBar>());
            Assert.DoesNotContain(titleBar.GetVisualDescendants().OfType<Control>(),
                control => control.Name is "PART_TitleBarIcon" or "PART_TitleText");
            Assert.False(titleBar.MinimizeButton!.IsVisible);
            Assert.True(titleBar.MaximizeButton!.IsVisible);
            Assert.True(titleBar.CloseButton!.IsVisible);
            CaptureS39Dialog(dialog, dark);

            titleBar.MaximizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(WindowState.Maximized, dialog.WindowState);
            titleBar.MaximizeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(WindowState.Normal, dialog.WindowState);

            titleBar.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.NotEqual(true, await dismissed);
        }
        finally
        {
            owner.Close();
        }
    }

    private static void CaptureS39Dialog(Window window, bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_S39_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"S-39-connect-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }

    private static string[] RowTexts(StackPanel host) =>
        host.Children.OfType<Border>()
            .Select(row => row.GetLogicalDescendants().OfType<TextBlock>()
                .Single(block => block.Name == "HistoryEntryText").Text ?? "")
            .ToArray();

    private static void PressRow(Border row, int clickCount)
    {
        var pointer = new Avalonia.Input.Pointer(1, PointerType.Mouse, isPrimary: true);
        var properties = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var args = new PointerPressedEventArgs(row, pointer, row, new Point(12, 12), 0, properties, KeyModifiers.None, clickCount);
        row.RaiseEvent(args);
    }

    private static async Task FlushAsync() =>
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>().Distinct(), control => control.Name == name);

    private sealed class TemporaryState : IDisposable
    {
        private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory();

        public ConnectionHistory OpenHistory() => new(new AppPaths(_dir.FullName, "", "", ""), _ => { });

        public SettingsStore OpenSettings()
        {
            var settings = new SettingsStore(new AppPaths(_dir.FullName, "", "", ""), _ => { });
            settings.Reload();
            return settings;
        }

        public void Dispose() => _dir.Delete(recursive: true);
    }

    private sealed class AsyncTestPasswordStore : IConnectionPasswordStore
    {
        private readonly Dictionary<ConnectionPasswordKey, string> _secrets = [];

        public void Seed(ConnectionPasswordKey key, string password) =>
            _secrets[Normalize(key)] = password;

        public string? GetStored(ConnectionPasswordKey key) =>
            _secrets.TryGetValue(Normalize(key), out var value) ? value : null;

        public async Task<bool> IsAvailableAsync()
        {
            await Task.Yield();
            return true;
        }

        public async Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken)
        {
            await Task.Delay(15, cancellationToken);
            return _secrets.TryGetValue(Normalize(key), out var value) ? value : null;
        }

        public async Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
            CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            var normalized = Normalize(key);
            if (password is null)
                _secrets.Remove(normalized);
            else
                _secrets[normalized] = password;
            return true;
        }

        private static ConnectionPasswordKey Normalize(ConnectionPasswordKey key) =>
            ConnectionPasswordKey.Create(key.Server, key.Authentication, key.Login);
    }
}
