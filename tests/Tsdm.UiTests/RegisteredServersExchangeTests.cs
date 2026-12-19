using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-004 §7.5, §7.6 Export / Import and §6 Register... from Object Explorer (issue #128).</summary>
public sealed partial class RegisteredServersTests
{
    private RegisteredServerStore OtherProfileStore()
    {
        var directory = Path.Combine(_root.FullName, "other-profile");
        Directory.CreateDirectory(directory);
        return new RegisteredServerStore(new AppPaths(directory, "", "", ""), _ => { });
    }

    [AvaloniaFact]
    public async Task P2004_05_ExportThenImportOnAnotherProfileRecreatesGroupsAndServersWithoutPasswords()
    {
        var store = NewStore();
        var production = store.AddGroup(store.Root, "Production", "prod");
        store.AddServer(production, "Accounts Payable", "AP", new ConnectionProfile("srv01", "ap_user")
        {
            AdditionalParameters = "Application Name=ap;Password=secret"
        });
        store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "dev"));
        var file = Path.Combine(_root.FullName, "servers");
        var window = CreateWindow(store, [], null);
        window.Show();
        try
        {
            var export = window.RegisteredServerActions!.ExportAsync(store.Root.Id);
            var dialog = await WaitForDialogAsync<ExportRegisteredServersDialog>(window);
            Assert.Equal("Export Registered Servers", dialog.Title);
            Assert.Equal(store.Root.Id, dialog.SelectedId);
            Assert.True(dialog.ExcludeUserNames.IsChecked);
            Assert.False(dialog.OkButton.IsEnabled);
            dialog.ExcludeUserNames.IsChecked = false;
            dialog.FileInput.Text = file;
            Flush(dialog);
            Click(dialog.OkButton);
            await export;
        }
        finally { window.Close(); }

        var json = File.ReadAllText(file + ".json");
        Assert.DoesNotContain("secret", json, StringComparison.Ordinal);

        var other = OtherProfileStore();
        var existing = other.AddServer(other.Root, "dev-local", "", new ConnectionProfile("old-host", "x"));
        window = CreateWindow(other, [], null);
        window.Show();
        try
        {
            window.Commands["RegisteredServers"].Execute(null);
            Flush(window);
            var asked = new List<string>();
            window.RegisteredServerActions!.ConfirmOverwrite = message =>
            {
                asked.Add(message);
                return Task.FromResult(true);
            };
            var import = window.RegisteredServerActions.ImportAsync(other.Root.Id);
            var dialog = await WaitForDialogAsync<ImportRegisteredServersDialog>(window);
            Assert.Equal("Import Registered Servers", dialog.Title);
            Assert.Same(other.Root, dialog.SelectedGroup);
            dialog.FileInput.Text = file + ".json";
            Flush(dialog);
            Click(dialog.OkButton);
            await import;

            Assert.Equal(["A server named 'dev-local' is already registered in 'Local Server Groups'. Overwrite it?"], asked);
            var imported = Assert.Single(other.Root.Groups);
            Assert.Equal(("Production", "prod"), (imported.Name, imported.Description));
            var payable = Assert.Single(imported.Servers);
            Assert.Equal(("Accounts Payable", "srv01", "ap_user"), (payable.Name, payable.Profile.Server, payable.Profile.Login));
            Assert.DoesNotContain("Password", payable.Profile.AdditionalParameters, StringComparison.OrdinalIgnoreCase);
            var local = Assert.Single(other.Root.Servers);
            Assert.Equal((existing.Id, "localhost"), (local.Id, local.Profile.Server));
            Assert.NotNull(View(window).FindItem(RegisteredServerNodeKind.Server, "Accounts Payable"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_05_ImportReportsAFileThatIsNotAnExport()
    {
        var store = NewStore();
        var file = Path.Combine(_root.FullName, "notes.json");
        File.WriteAllText(file, "{\"hello\":1}");
        var window = CreateWindow(store, [], null);
        window.Show();
        try
        {
            var import = window.RegisteredServerActions!.ImportAsync(store.Root.Id);
            var dialog = await WaitForDialogAsync<ImportRegisteredServersDialog>(window);
            dialog.FileInput.Text = file;
            Flush(dialog);
            Click(dialog.OkButton);
            var error = await WaitForDialogAsync<ErrorDialog>(window);
            Assert.Contains(error.GetLogicalDescendantsText(), text => text.Contains("not a TSDM registered servers export", StringComparison.Ordinal));
            error.Close();
            await import;
            Assert.True(store.Root.IsEmpty);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2004_06_RegisterOnAnObjectExplorerServerPrefillsTheDialog()
    {
        var store = NewStore();
        var window = CreateWindow(store, [], null);
        window.Show();
        try
        {
            var (root, _) = window.Explorer.ConnectServer(new RegisterExplorerConnection());
            window.Explorer.SelectedNode = root;
            Flush(window);
            Assert.True(window.Commands["RegisterServer"].CanExecute(null));
            window.Commands["RegisterServer"].Execute(null);
            var dialog = await WaitForDialogAsync<ConnectDialog>(window);
            Assert.Equal("New Server Registration", dialog.Title);
            Assert.Equal("srv07,1444", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("report_user", Find<TextBox>(dialog, "Login").Text);
            Assert.Equal("srv07,1444", Find<TextBox>(dialog, "RegisteredServerName").Text);
            Find<TextBox>(dialog, "RegisteredServerName").Text = "Reporting";
            Flush(window);
            Click(Find<Button>(dialog, "SaveRegistration"));
            await WaitUntilAsync(window, () => !dialog.IsVisible);

            var saved = Assert.Single(store.Root.Servers);
            Assert.Equal(("Reporting", "srv07,1444", "report_user", "Sales"),
                (saved.Name, saved.Profile.Server, saved.Profile.Login, saved.Profile.Database));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureExchangeScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P14_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var store = NewStore();
        var production = store.AddGroup(store.Root, "Production");
        store.AddServer(production, "Accounts Payable", "AP ledger", new ConnectionProfile("srv01", "sa"));
        store.AddServer(production, "srv02,1444", "", new ConnectionProfile("srv02,1444", "sa"));
        store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "sa"));
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = CreateWindow(store, [], null);
        window.Show();
        try
        {
            Directory.CreateDirectory(directory);
            _ = window.RegisteredServerActions!.ExportAsync(production.Id);
            var export = await WaitForDialogAsync<ExportRegisteredServersDialog>(window);
            export.FileInput.Text = "/home/me/registered-servers.json";
            Flush(export);
            Save(export, Path.Combine(directory, dark ? "P-14-export-dark.png" : "P-14-export-light.png"));
            export.Close();

            _ = window.RegisteredServerActions.ImportAsync(production.Id);
            var import = await WaitForDialogAsync<ImportRegisteredServersDialog>(window);
            import.FileInput.Text = "/home/me/registered-servers.json";
            Flush(import);
            Save(import, Path.Combine(directory, dark ? "P-14-import-dark.png" : "P-14-import-light.png"));
            import.Close();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private sealed class RegisterExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv07,1444", "report_user") { Database = "Sales", TrustServerCertificate = true };

        public ServerFacts Facts { get; } = new("srv07,1444", "16.0.1000.6", "report_user");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal static class ErrorDialogText
{
    internal static IEnumerable<string> GetLogicalDescendantsText(this Window window) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .Concat(Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<TextBox>().Select(box => box.Text ?? string.Empty));
}
