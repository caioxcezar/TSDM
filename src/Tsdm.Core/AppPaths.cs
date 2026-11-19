namespace Tsdm.Core;

public sealed record AppPaths(string Config, string Data, string Cache, string State)
{
    public static AppPaths Resolve(string home, Func<string, string?> environment)
    {
        string DirectoryFor(string variable, string fallback)
        {
            var value = environment(variable);
            var root = Path.IsPathFullyQualified(value ?? "") ? value! : Path.Combine(home, fallback);
            return Path.Combine(root, "tsdm");
        }

        return new AppPaths(
            DirectoryFor("XDG_CONFIG_HOME", ".config"),
            DirectoryFor("XDG_DATA_HOME", ".local/share"),
            DirectoryFor("XDG_CACHE_HOME", ".cache"),
            DirectoryFor("XDG_STATE_HOME", ".local/state"));
    }
}
