using System.IO.Enumeration;

namespace Tsdm.Core;

public sealed record ServerFileSystemEntry(string Name, bool IsDirectory);

/// <summary>An absolute path split according to the server's filesystem syntax.</summary>
public sealed class ServerPath
{
    private ServerPath(string root, char separator, string[] components)
    {
        Root = root;
        Separator = separator;
        Components = components;
    }

    public string Root { get; }
    public char Separator { get; }
    public IReadOnlyList<string> Components { get; }
    public StringComparer NameComparer => Separator == '/' ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public static ServerPath? Parse(string path)
    {
        if (path.StartsWith('/'))
            return new ServerPath("/", '/', path.Split('/', StringSplitOptions.RemoveEmptyEntries));

        var windowsPath = path.Replace('/', '\\');
        var parts = windowsPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (windowsPath.Length >= 3 && char.IsAsciiLetter(windowsPath[0]) &&
            windowsPath[1] == ':' && windowsPath[2] == '\\')
            return new ServerPath($@"{char.ToUpperInvariant(windowsPath[0])}:\", '\\', parts[1..]);

        if (windowsPath.StartsWith(@"\\", StringComparison.Ordinal) && parts.Length >= 2)
            return new ServerPath($@"\\{parts[0]}\{parts[1]}\", '\\', parts[2..]);

        return null;
    }

    public string Append(string directory, string name) =>
        directory.EndsWith(Separator) ? directory + name : directory + Separator + name;

    public bool IsEntryName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name is not "." and not ".." &&
        name.IndexOf(Separator, StringComparison.Ordinal) < 0 && (Separator == '/' || name.IndexOfAny(['/', ':', '*', '?', '"', '<', '>', '|']) < 0);

    /// <summary>Matches <paramref name="name"/> against a filter; <c>;</c> separates alternatives (for example <c>*.bak;*.trn</c>).</summary>
    public bool Matches(string pattern, string name) =>
        pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(part =>
            part == "*.*" || FileSystemName.MatchesSimpleExpression(part, name, ignoreCase: Separator == '\\'));
}
