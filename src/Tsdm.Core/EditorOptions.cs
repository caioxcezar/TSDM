using System.Globalization;

namespace Tsdm.Core;

/// <summary>Query editor view options with the QE-002 §5 defaults (captured 22.12). The Options
/// pages and view commands replace the record; editors apply it as a whole.</summary>
public sealed record EditorOptions
{
    public static EditorOptions Default { get; } = new();

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Line numbers.</summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Word wrap (QE-002 §5, §7).</summary>
    public bool WordWrap { get; init; }

    /// <summary>Text Editor ▸ General ▸ Display ▸ Show whitespace (QE-002 §7).</summary>
    public bool ShowWhitespace { get; init; }

    /// <summary>Off: the caret wraps from the end of a line to the start of the next.</summary>
    public bool VirtualSpace { get; init; }

    public int TabSize { get; init; } = 4;

    public int IndentSize { get; init; } = 4;

    /// <summary>Tab character <c>Keep tabs</c> (false) or <c>Insert spaces</c> (true).</summary>
    public bool InsertSpaces { get; init; }

    /// <summary>Text Editor ▸ General ▸ Cut or Copy the current line without selection.</summary>
    public bool CutCopyWholeLine { get; init; } = true;

    public bool DragDropEditing { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Track changes (the change bar).</summary>
    public bool TrackChanges { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Highlight current line.</summary>
    public bool HighlightCurrentLine { get; init; } = true;

    public static EditorOptions Normalize(EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options == Default ? Default : options;
    }

    public static EditorOptions FromSettings(SettingsStore? settings) =>
        settings == null ? Default : Default.WithSettings(settings);

    /// <summary>QE-002 §4.1: infer the style from the first indented nonblank line,
    /// using the editor's tab option when the document has no indentation.</summary>
    public bool UsesSpaceIndentation(string text)
    {
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var tabs = false;
            var prefixLength = 0;
            while (prefixLength < line.Length && line[prefixLength] is ' ' or '\t')
            {
                tabs |= line[prefixLength] == '\t';
                prefixLength++;
            }
            if (prefixLength > 0 && !line[prefixLength..].IsWhiteSpace())
                return !tabs;
        }
        return InsertSpaces;
    }

    public EditorOptions WithSettings(SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Normalize(this with
        {
            LineNumbers = settings.Get(SettingsStore.EditorLineNumbers),
            WordWrap = settings.Get(SettingsStore.EditorWordWrap),
            ShowWhitespace = settings.Get(SettingsStore.EditorShowWhitespace)
        });
    }
}

/// <summary>Per-editor zoom model (QE-002 §4.1): 20 % – 400 % with 100 % default and Ctrl+wheel stepping.</summary>
public static class EditorZoom
{
    public const int DefaultPercent = 100;
    public const int MinPercent = 20;
    public const int MaxPercent = 400;
    public const int WheelStepPercent = 10;

    /// <summary>QE-002 §4 default 10 pt editor font size in Avalonia DIPs (10 * 96 / 72).</summary>
    public const double DefaultFontSizeDip = 10.0 * 96.0 / 72.0;

    /// <summary>QE-002 §4.1 margin-bar zoom drop-down percentages.</summary>
    public static IReadOnlyList<int> Presets { get; } = [20, 50, 70, 100, 150, 200, 400];

    public static int Clamp(int percent) => Math.Clamp(percent, MinPercent, MaxPercent);

    public static int StepWheel(int currentPercent, double wheelDeltaY)
    {
        var clamped = Clamp(currentPercent);
        if (double.IsNaN(wheelDeltaY) || double.IsInfinity(wheelDeltaY) || wheelDeltaY == 0)
            return clamped;

        var steps = (int)Math.Round(wheelDeltaY, MidpointRounding.AwayFromZero);
        if (steps == 0)
            steps = Math.Sign(wheelDeltaY);
        return Clamp(clamped + steps * WheelStepPercent);
    }

    public static double ScaleFontSize(double baseFontSize, int zoomPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseFontSize);
        return baseFontSize * (Clamp(zoomPercent) / 100.0);
    }

    public static string FormatPercent(int zoomPercent) =>
        FormattableString.Invariant($"{Clamp(zoomPercent)} %");
}

/// <summary>Pure validation helpers for editor navigation dialogs (QE-002 §7 Navigation).</summary>
public static class EditorNavigation
{
    /// <summary>Validates a 1-based line number entered in Go To Line against <c>1..<paramref name="maxLine"/></c>.</summary>
    public static bool TryParseGoToLine(string? input, int maxLine, out int lineNumber)
    {
        lineNumber = 0;
        if (maxLine < 1 || string.IsNullOrWhiteSpace(input))
            return false;

        var trimmed = input.AsSpan().Trim();
        if (!int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
            parsed < 1 || parsed > maxLine)
            return false;

        lineNumber = parsed;
        return true;
    }
}
