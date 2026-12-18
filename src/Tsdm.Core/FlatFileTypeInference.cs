using System.Globalization;

namespace Tsdm.Core;

internal static class FlatFileTypeInference
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "M/d/yyyy"];
    private static readonly string[] DateTimeFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd HH:mm", "M/d/yyyy H:mm:ss", "M/d/yyyy H:mm"
    ];
    private static readonly string[] TimeFormats = ["H:mm", "H:mm:ss.FFFFFFF", "h:mm tt", "h:mm:ss tt"];

    public static bool IsHeaderLabel(string value) =>
        !string.IsNullOrWhiteSpace(value) && Infer([value]).StartsWith("nvarchar", StringComparison.Ordinal);

    public static string Infer(string[] values)
    {
        var populated = values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToArray();
        if (populated.Length == 0)
            return "nvarchar(50)";

        if (populated.All(value => value is "0" or "1" || bool.TryParse(value, out _)))
            return "bit";

        if (populated.All(value => long.TryParse(value, NumberStyles.Integer, Invariant, out _)))
        {
            var numbers = populated.Select(value => long.Parse(value, NumberStyles.Integer, Invariant)).ToArray();
            long min = numbers.Min();
            long max = numbers.Max();
            if (min >= byte.MinValue && max <= byte.MaxValue)
                return "tinyint";
            if (min >= short.MinValue && max <= short.MaxValue)
                return "smallint";
            if (min >= int.MinValue && max <= int.MaxValue)
                return "int";
            return "bigint";
        }

        if (TryInferDecimal(populated, out int precision, out int scale))
            return FormattableString.Invariant($"decimal({precision},{scale})");

        if (populated.All(value => double.TryParse(value, NumberStyles.Float, Invariant, out double number)
            && double.IsFinite(number)))
            return "float";

        if (populated.All(IsDate))
            return "date";
        if (populated.All(value => TimeOnly.TryParseExact(value, TimeFormats, Invariant, DateTimeStyles.None, out _)))
            return "time";
        if (populated.All(value => IsDate(value) ||
            DateTime.TryParseExact(value, DateTimeFormats, Invariant, DateTimeStyles.None, out _)))
            return "datetime2";
        if (populated.All(value => Guid.TryParseExact(value, "D", out _)))
            return "uniqueidentifier";

        int length = values.Max(value => value.Length);
        return length switch
        {
            <= 50 => "nvarchar(50)",
            <= 100 => "nvarchar(100)",
            <= 255 => "nvarchar(255)",
            <= 4000 => "nvarchar(4000)",
            _ => "nvarchar(MAX)"
        };
    }

    private static bool IsDate(string value) =>
        DateOnly.TryParseExact(value, DateFormats, Invariant, DateTimeStyles.None, out _);

    private static bool TryInferDecimal(string[] values, out int precision, out int scale)
    {
        int wholeDigits = 0;
        scale = 0;
        precision = 0;
        foreach (var value in values)
        {
            var digits = value.AsSpan(value[0] is '+' or '-' ? 1 : 0);
            int point = digits.IndexOf('.');
            var whole = point < 0 ? digits : digits[..point];
            var fraction = point < 0 ? ReadOnlySpan<char>.Empty : digits[(point + 1)..];
            if ((whole.IsEmpty && fraction.IsEmpty) ||
                whole.ContainsAnyExceptInRange('0', '9') || fraction.ContainsAnyExceptInRange('0', '9'))
                return false;

            wholeDigits = Math.Max(wholeDigits, whole.TrimStart('0').Length);
            scale = Math.Max(scale, fraction.Length);
        }

        precision = Math.Max(1, wholeDigits + scale);
        return precision <= 38;
    }
}
