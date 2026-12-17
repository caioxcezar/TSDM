using System.Globalization;

namespace Tsdm.Core;

/// <summary>A TSDM release version compared by SemVer 2.0 precedence (S-38). Parsing accepts a
/// leading <c>v</c> (release tags are <c>vX.Y.Z</c>), a missing minor or patch number (read as 0),
/// a prerelease suffix after <c>-</c> and ignores build metadata after <c>+</c>.</summary>
public sealed class ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
{
    private readonly string[] _preRelease;

    private ReleaseVersion(int major, int minor, int patch, string[] preRelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        _preRelease = preRelease;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    /// <summary>The prerelease identifiers joined with dots, or empty for a stable release.</summary>
    public string PreRelease => string.Join('.', _preRelease);

    public bool IsPreRelease => _preRelease.Length > 0;

    /// <summary>MinVer's fallback without a release tag, optionally followed by the commit count.</summary>
    internal bool IsUnversionedBuild => Major == 0 && Minor == 0 && Patch == 0 &&
        (_preRelease is ["dev", "0"] || _preRelease is ["dev", "0", var height] && height.All(char.IsAsciiDigit));

    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = null!;
        var value = text?.Trim() ?? string.Empty;
        if (value.StartsWith('v') || value.StartsWith('V'))
            value = value[1..];
        var plus = value.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
            value = value[..plus];
        var dash = value.IndexOf('-', StringComparison.Ordinal);
        var core = dash >= 0 ? value[..dash] : value;
        string[] preRelease = dash >= 0 ? value[(dash + 1)..].Split('.') : [];
        if (preRelease.Any(identifier => identifier.Length == 0 || !identifier.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
            return false;

        var parts = core.Split('.');
        if (parts.Length is < 1 or > 3)
            return false;
        var numbers = new int[3];
        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0 || !parts[index].All(char.IsAsciiDigit) ||
                !int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
                return false;
        }

        version = new ReleaseVersion(numbers[0], numbers[1], numbers[2], preRelease);
        return true;
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null)
            return 1;
        var core = Major != other.Major ? Major.CompareTo(other.Major)
            : Minor != other.Minor ? Minor.CompareTo(other.Minor)
            : Patch.CompareTo(other.Patch);
        if (core != 0)
            return core;

        // A stable release ranks above any prerelease of the same X.Y.Z.
        if (_preRelease.Length == 0)
            return other._preRelease.Length == 0 ? 0 : 1;
        if (other._preRelease.Length == 0)
            return -1;

        for (var index = 0; index < Math.Min(_preRelease.Length, other._preRelease.Length); index++)
        {
            var compared = CompareIdentifier(_preRelease[index], other._preRelease[index]);
            if (compared != 0)
                return compared;
        }

        return _preRelease.Length.CompareTo(other._preRelease.Length);
    }

    public bool Equals(ReleaseVersion? other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is ReleaseVersion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, _preRelease.Length);

    public override string ToString() =>
        IsPreRelease ? $"{Major}.{Minor}.{Patch}-{PreRelease}" : $"{Major}.{Minor}.{Patch}";

    public static bool operator ==(ReleaseVersion? left, ReleaseVersion? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(ReleaseVersion? left, ReleaseVersion? right) => !(left == right);

    public static bool operator >(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) > 0;

    public static bool operator <(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) < 0;

    public static bool operator >=(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) >= 0;

    public static bool operator <=(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) <= 0;

    private static int CompareIdentifier(string left, string right)
    {
        var leftNumeric = left.All(char.IsAsciiDigit);
        var rightNumeric = right.All(char.IsAsciiDigit);
        if (leftNumeric && rightNumeric)
        {
            var length = left.TrimStart('0').Length.CompareTo(right.TrimStart('0').Length);
            return length != 0 ? length : string.CompareOrdinal(left.TrimStart('0'), right.TrimStart('0'));
        }

        // Numeric identifiers rank below alphanumeric ones.
        if (leftNumeric != rightNumeric)
            return leftNumeric ? -1 : 1;
        return Math.Sign(string.CompareOrdinal(left, right));
    }
}
