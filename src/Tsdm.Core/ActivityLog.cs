namespace Tsdm.Core;

public static class ActivityLog
{
    public static StreamWriter? Open(string[] args, AppPaths paths)
    {
        var index = Array.FindIndex(args, arg => arg.Equals("-log", StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return null;

        if (args.Length > index + 2 || (index + 1 < args.Length && args[index + 1].StartsWith('-')))
            throw new ArgumentException("Use -log [filename] as the final option.");

        var file = index + 1 == args.Length
            ? Path.Combine(paths.State, "activity.log")
            : Path.GetFullPath(args[index + 1]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return new StreamWriter(new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            AutoFlush = true
        };
    }
}
