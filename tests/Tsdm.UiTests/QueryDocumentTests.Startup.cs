using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SH001_StartupSqlFileUsesSuppliedConnectionAfterPromptOrKeyring(bool remembered)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s27-");
        var path = Path.Combine(directory.FullName, "q.sql");
        File.WriteAllText(path, "SELECT 1;");
        var startup = StartupArguments.Parse(["-S", "srv01", "-U", "sa", "-d", "Sales", path]);
        var session = new FakeQuerySession();
        var calls = 0;
        var window = new MainWindow(runStartup: true, startupArguments: startup)
        {
            PasswordStore = new StartupPasswordStore(remembered ? "fixture-password" : null),
            OpenQuerySession = (profile, password, _, _) =>
            {
                calls++;
                Assert.Equal("srv01", profile.Server);
                Assert.Equal("sa", profile.Login);
                Assert.Equal("Sales", profile.Database);
                Assert.Equal(ConnectionAuthentication.SqlLogin, profile.Authentication);
                Assert.Equal("fixture-password", password);
                return Task.FromResult<IQuerySession>(session);
            }
        };

        window.Show();
        try
        {
            if (!remembered)
            {
                var dialog = await WaitForStartupConnectAsync(window);
                Assert.Equal(0, calls);
                Assert.Equal("srv01", StartupControl<TextBox>(dialog, "ServerName").Text);
                Assert.Equal("sa", StartupControl<TextBox>(dialog, "Login").Text);
                StartupControl<TextBox>(dialog, "Password").Text = "fixture-password";
                StartupControl<Button>(dialog, "Connect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            var dock = FindDock(window);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 1);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("q.sql", State(tab).FileName);
            Assert.Same(session, State(tab).Session);
            Assert.Equal(1, calls);
            Assert.Empty(session.Sent);
            Assert.Empty(window.OwnedWindows);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task SH001_StartupOpensTwoNamedSqlTabsAfterCancelingTheirConnectionPrompts()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-s27-");
        var first = Path.Combine(directory.FullName, "a.sql");
        var second = Path.Combine(directory.FullName, "b.sql");
        File.WriteAllText(first, "SELECT 1;");
        File.WriteAllText(second, "SELECT 2;");
        var window = new MainWindow(runStartup: true, startupArguments: StartupArguments.Parse([Path.GetRelativePath(Environment.CurrentDirectory, first), second]))
        {
            PasswordStore = new StartupPasswordStore(null),
            Width = 1280,
            Height = 800
        };

        window.Show();
        try
        {
            var firstDialog = await WaitForStartupConnectAsync(window);
            firstDialog.Close();
            var dock = FindDock(window);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 1);
            Assert.Equal("a.sql", State(Assert.IsType<Document>(Assert.Single(dock.VisibleDockables!))).FileName);
            var secondDialog = await WaitForStartupConnectAsync(window);
            Assert.NotSame(firstDialog, secondDialog);
            secondDialog.Close();
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 2);
            var tabs = dock.VisibleDockables!.OfType<Document>().Select(State).ToArray();
            Assert.Equal(["a.sql", "b.sql"], tabs.Select(tab => tab.FileName).Order(StringComparer.Ordinal));
            Assert.All(tabs, tab => Assert.Null(tab.Session));

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_S27_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = theme;
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(screenshots, $"S-27-{name}.png"), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static async Task<ConnectDialog> WaitForStartupConnectAsync(MainWindow window)
    {
        await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
        return Assert.Single(window.OwnedWindows.OfType<ConnectDialog>());
    }

    private static T StartupControl<T>(Window dialog, string name) where T : Control =>
        Assert.Single(dialog.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private sealed class StartupPasswordStore(string? password) : IConnectionPasswordStore
    {
        public Task<bool> IsAvailableAsync() => Task.FromResult(password != null);

        public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
            Task.FromResult(password);

        public Task<bool> SaveAsync(ConnectionPasswordKey key, string? value, string label, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }
}
