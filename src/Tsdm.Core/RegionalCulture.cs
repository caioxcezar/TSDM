using System.Globalization;

namespace Tsdm.Core;

/// <summary>The culture whose number format results use for money and floating-point values
/// (RS-001 §5, §10; ADR-0002). On Linux the decimal separator is a numeric-locale setting:
/// POSIX resolves it from <c>LC_ALL</c>, then <c>LC_NUMERIC</c>, then <c>LANG</c>. .NET's own
/// <see cref="CultureInfo.CurrentCulture"/> does not read <c>LC_NUMERIC</c>, so a desktop with
/// an English UI and regional formats from another country would get the wrong separator.</summary>
public static class RegionalCulture
{
    private static readonly string[] Variables = ["LC_ALL", "LC_NUMERIC", "LANG"];

    /// <summary>Returns <paramref name="current"/> with the number format of the numeric
    /// locale, leaving dates, text and collation as they were. <paramref name="current"/> is
    /// returned unchanged when no locale variable is set or the name is unknown.</summary>
    public static CultureInfo Apply(CultureInfo current, Func<string, string?> environment)
    {
        if (NumericLocale(environment) is not { } numeric || numeric.Name == current.Name)
            return current;
        var culture = (CultureInfo)current.Clone();
        culture.NumberFormat = (NumberFormatInfo)numeric.NumberFormat.Clone();
        return culture;
    }

    /// <summary>The culture named by the first set locale variable; <c>C</c> and <c>POSIX</c>
    /// select the invariant culture.</summary>
    public static CultureInfo? NumericLocale(Func<string, string?> environment)
    {
        foreach (var variable in Variables)
        {
            var value = environment(variable);
            // The first non-empty variable decides, as in setlocale(LC_NUMERIC, "").
            if (!string.IsNullOrEmpty(value))
                return FromPosixName(value);
        }
        return null;
    }

    /// <summary>Maps a POSIX locale name such as <c>pt_BR.UTF-8@euro</c> to a predefined culture.</summary>
    public static CultureInfo? FromPosixName(string name)
    {
        int end = name.IndexOfAny(['.', '@']);
        var language = (end < 0 ? name : name[..end]).Replace('_', '-');
        if (language is "C" or "POSIX")
            return CultureInfo.InvariantCulture;
        if (language.Length == 0)
            return null;
        try
        {
            return CultureInfo.GetCultureInfo(language, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
