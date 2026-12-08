using Xunit;

namespace Tsdm.Core.Tests;

public class StartupTests
{
    [Theory]
    [InlineData(null, null, ConnectionAuthentication.Kerberos)]
    [InlineData(null, "sa", ConnectionAuthentication.SqlLogin)]
    [InlineData("SqlPassword", "sa", ConnectionAuthentication.SqlLogin)]
    [InlineData("Kerberos", "sa", ConnectionAuthentication.Kerberos)]
    [InlineData("EntraInteractive", null, ConnectionAuthentication.EntraMfa)]
    public void SH001_StartupArgumentsApplyAuthenticationDefaultsAndPreserveFileOrder(
        string? method, string? login, ConnectionAuthentication expected)
    {
        var args = new List<string> { "-S", "srv01,1433", "a.sql,b.sql", "-d", "Sales", "Team report.sql", "-nosplash" };
        if (method != null)
            args.AddRange(["-A", method]);
        if (login != null)
            args.AddRange(["-U", login]);
        args.AddRange(["-log", "run.log"]);

        var startup = StartupArguments.Parse(args.ToArray());

        Assert.Equal(["a.sql", "b.sql", "Team report.sql"], startup.Files);
        var profile = Assert.IsType<ConnectionProfile>(startup.Connection);
        Assert.Equal("srv01,1433", profile.Server);
        Assert.Equal(login ?? "", profile.Login);
        Assert.Equal("Sales", profile.Database);
        Assert.Equal(expected, profile.Authentication);
        Assert.Equal(["-log", "run.log"], startup.LogArguments);
        Assert.False(startup.ShowHelp);
    }

    [Theory]
    [InlineData("-?")]
    [InlineData("--help")]
    public void SH001_StartupArgumentsRecognizeHelpWithoutConnection(string option)
    {
        var startup = StartupArguments.Parse([option]);
        Assert.True(startup.ShowHelp);
        Assert.Null(startup.Connection);
    }

    [Theory]
    [InlineData("-S")]
    [InlineData("-U", "-d")]
    [InlineData("-A", "invalid")]
    [InlineData("-P", "password")]
    public void SH001_StartupArgumentsRejectInvalidOptions(params string[] args) =>
        Assert.Throws<ArgumentException>(() => StartupArguments.Parse(args));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/path")]
    public void XdgPaths_UseHomeDefaultsForMissingOrRelativeValues(string? value)
    {
        var paths = AppPaths.Resolve("/home/test", _ => value);
        Assert.Equal(new AppPaths("/home/test/.config/tsdm", "/home/test/.local/share/tsdm",
            "/home/test/.cache/tsdm", "/home/test/.local/state/tsdm"), paths);
    }

    [Fact]
    public void XdgPaths_HonorEachAbsoluteOverride()
    {
        var paths = AppPaths.Resolve("/home/test", key => "/" + key);
        Assert.Equal(new AppPaths("/XDG_CONFIG_HOME/tsdm", "/XDG_DATA_HOME/tsdm",
            "/XDG_CACHE_HOME/tsdm", "/XDG_STATE_HOME/tsdm"), paths);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActivityLog_AppendsToDefaultOrExplicitFile(bool explicitFile)
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            var file = explicitFile ? Path.Combine(home.FullName, "custom.log") : Path.Combine(paths.State, "activity.log");
            string[] args = explicitFile ? ["-log", file] : ["-log"];
            Assert.Null(ActivityLog.Open([], paths));
            using (var log = ActivityLog.Open(args, paths))
                log!.WriteLine("first");
            using (var log = ActivityLog.Open(args, paths))
                log!.WriteLine("second");
            Assert.Equal(["first", "second"], File.ReadAllLines(file));
        }
        finally
        {
            home.Delete(true);
        }
    }

    [Fact]
    public void SH001_StartupCheckBoxesDefaultToOpenObjectExplorerAndPersist()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            var store = new SettingsStore(paths, _ => { });
            store.Reload();
            Assert.Equal(new StartupPlan(false, false, true, false), StartupPlan.From(store));
            Assert.Equal(StartupPlan.Default, StartupPlan.From(store));

            store.Set(SettingsStore.StartupOpenMostRecentSolution, true);
            store.Set(SettingsStore.StartupOpenQueryWindow, true);
            store.Set(SettingsStore.StartupOpenActivityMonitor, true);
            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(new StartupPlan(true, true, true, true), StartupPlan.From(reloaded));
        }
        finally
        {
            home.Delete(true);
        }
    }

    [Fact]
    public void SH001_OpenActivityMonitor_AppliesOnlyWhileOpenObjectExplorerIsChecked()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var store = new SettingsStore(AppPaths.Resolve(home.FullName, _ => null), _ => { });
            store.Set(SettingsStore.StartupOpenActivityMonitor, true);
            store.Set(SettingsStore.StartupOpenObjectExplorer, false);

            var plan = StartupPlan.From(store);
            Assert.False(plan.OpenActivityMonitor);
            Assert.False(plan.ShowsConnectDialog);
        }
        finally
        {
            home.Delete(true);
        }
    }

    [Theory]
    [InlineData("\"OpenObjectExplorer\"", false, false, true, false)]
    [InlineData("\"OpenNewQueryWindow\"", false, true, false, false)]
    [InlineData("\"Open Object Explorer and query window\"", false, true, true, false)]
    [InlineData("\"OpenObjectExplorerAndActivityMonitor\"", false, false, true, true)]
    [InlineData("\"EmptyEnvironment\"", false, false, false, false)]
    [InlineData("\"Open empty environment\"", false, false, false, false)]
    [InlineData("\"unknown-option\"", false, false, true, false)]
    [InlineData("42", false, false, true, false)]
    public void SH001_LegacyStartupValue_MapsToEquivalentCheckBoxes(
        string legacy, bool solution, bool query, bool explorer, bool monitor)
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            Directory.CreateDirectory(paths.Config);
            var settingsFile = Path.Combine(paths.Config, "settings.json");
            File.WriteAllText(settingsFile, $$"""{"environment.startup":{{legacy}},"environment.showStatusBar":false}""");
            var store = new SettingsStore(paths, _ => { });
            store.Reload();

            Assert.Equal(new StartupPlan(solution, query, explorer, monitor), StartupPlan.From(store));
            Assert.False(store.Get(SettingsStore.ShowStatusBar));

            // The store keeps working: the next write drops the legacy key and keeps the mapping.
            store.Set(SettingsStore.RecentFilesCount, 5);
            var text = File.ReadAllText(settingsFile);
            Assert.DoesNotContain("\"environment.startup\"", text, StringComparison.Ordinal);
            var reloaded = new SettingsStore(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(new StartupPlan(solution, query, explorer, monitor), StartupPlan.From(reloaded));
            Assert.Equal(5, reloaded.Get(SettingsStore.RecentFilesCount));

            // Raw JSON edits are mapped the same way.
            store.SaveRawJson($$"""{"environment.startup":{{legacy}}}""");
            Assert.Equal(new StartupPlan(solution, query, explorer, monitor), StartupPlan.From(store));
        }
        finally
        {
            home.Delete(true);
        }
    }

    [Fact]
    public void SH001_LegacyStartupValue_DoesNotOverrideCheckBoxesAlreadySaved()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            Directory.CreateDirectory(paths.Config);
            File.WriteAllText(Path.Combine(paths.Config, "settings.json"),
                """{"environment.startup":"EmptyEnvironment","environment.startup.openQueryWindow":true}""");
            var store = new SettingsStore(paths, _ => { });
            store.Reload();

            Assert.Equal(new StartupPlan(false, true, false, false), StartupPlan.From(store));
        }
        finally
        {
            home.Delete(true);
        }
    }
}
