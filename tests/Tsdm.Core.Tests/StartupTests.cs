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
    public void SH001_StartupSettingDefaultsToOpenObjectExplorerAndPersistsEachOption()
    {
        var home = Directory.CreateTempSubdirectory();
        try
        {
            var paths = AppPaths.Resolve(home.FullName, _ => null);
            var settingsFile = Path.Combine(paths.Config, "settings.json");
            var store = new SettingsStore(paths, _ => { });
            store.Reload();
            Assert.Equal(StartupOption.OpenObjectExplorer, store.Get(SettingsStore.Startup));

            foreach (var option in new[]
            {
                StartupOption.OpenNewQueryWindow,
                StartupOption.OpenObjectExplorerAndQueryWindow,
                StartupOption.OpenObjectExplorerAndActivityMonitor,
                StartupOption.EmptyEnvironment
            })
            {
                store.Set(SettingsStore.Startup, option);
                var reloaded = new SettingsStore(paths, _ => { });
                reloaded.Reload();
                Assert.Equal(option, reloaded.Get(SettingsStore.Startup));
            }

            store.Set(SettingsStore.Startup, StartupOption.OpenObjectExplorer);
            Assert.DoesNotContain(SettingsStore.Startup.Key, File.ReadAllText(settingsFile), StringComparison.Ordinal);

            File.WriteAllText(settingsFile, """{"environment.startup":"Open empty environment"}""");
            store.Reload();
            Assert.Equal(StartupOption.EmptyEnvironment, store.Get(SettingsStore.Startup));

            File.WriteAllText(settingsFile, """{"environment.startup":"unknown-option"}""");
            store.Reload();
            Assert.Equal(StartupOption.OpenObjectExplorer, store.Get(SettingsStore.Startup));
        }
        finally
        {
            home.Delete(true);
        }
    }
}
