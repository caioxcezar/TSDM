using System.Globalization;

namespace Tsdm.Core;

/// <summary>DLG-010 Text Editor ▸ General ▸ Display "Line spacing" (default 1.0).</summary>
public enum EditorLineSpacingOption
{
    Single,
    OnePointOneFive,
    OnePointFive,
    Double,
    TwoPointFive,
    Triple
}

/// <summary>DLG-010 Text Editor ▸ Transact-SQL ▸ Tabs "Indenting" (default Block; QE-002 §5).</summary>
public enum EditorIndentingOption
{
    None,
    Block,
    Smart
}

/// <summary>DLG-010 Text Editor ▸ Transact-SQL ▸ Tabs "Tab character" (default Keep tabs).</summary>
public enum EditorTabCharacterOption
{
    KeepTabs,
    InsertSpaces
}

/// <summary>DLG-010 Text Editor ▸ Transact-SQL ▸ Scroll Bars "Vertical scroll bar mode" (default Bar mode).</summary>
public enum VerticalScrollBarModeOption
{
    BarMode,
    MapMode
}

/// <summary>DLG-010 Text Editor ▸ Transact-SQL ▸ Scroll Bars "Source overview width" (default Medium).</summary>
public enum SourceOverviewWidthOption
{
    Off,
    Narrow,
    Medium,
    Wide
}

/// <summary>DLG-010 Text Editor ▸ Transact-SQL ▸ IntelliSense "Casing for built-in function names" (default Upper case).</summary>
public enum BuiltInFunctionCasingOption
{
    UpperCase,
    LowerCase
}

/// <summary>DLG-010 Text Editor ▸ Editor Tab and Status Bar "Display execution time" (default Elapsed).</summary>
public enum StatusBarExecutionTimeOption
{
    Elapsed,
    End
}

/// <summary>DLG-010 Text Editor ▸ Editor Tab and Status Bar "Status bar location" (default Bottom).</summary>
public enum StatusBarLocationOption
{
    Bottom,
    Top
}

/// <summary>DLG-010 Text Editor ▸ File Defaults "Default encoding for new files" (default UTF-8 with signature).</summary>
public enum DefaultFileEncodingOption
{
    Utf8Bom,
    Utf8,
    Utf16Le,
    Utf16Be,
    Windows1252
}

/// <summary>DLG-010 Text Editor ▸ File Defaults "Default line endings for new files" (default Unix (LF)).</summary>
public enum DefaultLineEndingOption
{
    Lf,
    CrLf
}

/// <summary>DLG-010 Text Editor ▸ File Defaults "Fallback encoding when opening files without BOM" (default Windows-1252).</summary>
public enum FallbackFileEncodingOption
{
    Windows1252,
    Utf8,
    Iso88591,
    Utf16Le,
    Utf16Be
}

/// <summary>Helpers for converting <see cref="EditorLineSpacingOption"/> to AvaloniaEdit line-height multipliers.</summary>
public static class EditorLineSpacing
{
    public static double ToFactor(EditorLineSpacingOption option) => option switch
    {
        EditorLineSpacingOption.OnePointOneFive => 1.15,
        EditorLineSpacingOption.OnePointFive => 1.5,
        EditorLineSpacingOption.Double => 2.0,
        EditorLineSpacingOption.TwoPointFive => 2.5,
        EditorLineSpacingOption.Triple => 3.0,
        _ => 1.0
    };
}

/// <summary>Named default colors for Text Editor ▸ Editor Tab and Status Bar (DLG-010 §5, QE-007 §5).</summary>
public static class StatusBarColorPalette
{
    public const string DefaultSingleServerColor = "Khaki";
    public const string DefaultGroupConnectionsColor = "Pink";

    public static IReadOnlyList<(string Name, string Hex)> Choices { get; } =
    [
        ("Khaki", "#F0E68C"),
        ("Pink", "#FFC0CB"),
        ("LightBlue", "#ADD8E6"),
        ("LightGreen", "#90EE90"),
        ("LightCoral", "#F08080"),
        ("LightYellow", "#FFFFE0"),
        ("Lavender", "#E6E6FA"),
        ("Silver", "#C0C0C0"),
        ("Gold", "#FFD700"),
        ("PaleTurquoise", "#AFEEEE")
    ];

    public static string? TryResolveHex(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return null;
        var trimmed = color.Trim();
        foreach (var (name, hex) in Choices)
        {
            if (string.Equals(name, trimmed, StringComparison.OrdinalIgnoreCase))
                return hex;
        }
        return ConnectionProfile.NormalizeCustomColor(trimmed);
    }
}

/// <summary>Query editor view options with the QE-002 §5 / DLG-010 §5 defaults (captured 22.12).
/// The Options pages and view commands replace the record; editors apply it as a whole.</summary>
public sealed record EditorOptions
{
    public const int MinTabSize = 1;
    public const int MaxTabSize = 60;
    public const string SettingPrefix = "textEditor.";

    public static EditorOptions Default { get; } = new();

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Line numbers.</summary>
    public bool LineNumbers { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Word wrap (QE-002 §5, §7).</summary>
    public bool WordWrap { get; init; }

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Show visual glyphs for word wrap.</summary>
    public bool WordWrapGlyphs { get; init; }

    /// <summary>Text Editor ▸ General ▸ Display ▸ Show whitespace (QE-002 §7).</summary>
    public bool ShowWhitespace { get; init; }

    /// <summary>Off: the caret wraps from the end of a line to the start of the next.</summary>
    public bool VirtualSpace { get; init; }

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Enable single-click URL navigation.</summary>
    public bool SingleClickUrlNavigation { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Show Quick Info on hover.</summary>
    public bool ShowQuickInfoOnHover { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Apply Cut or Copy to blank lines when there is no selection.</summary>
    public bool CutCopyBlankLines { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Statement Completion ▸ Auto list members.</summary>
    public bool AutoListMembers { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ General ▸ Statement Completion ▸ Parameter information.</summary>
    public bool ParameterInformation { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ Tabs ▸ Indenting (default Block).</summary>
    public EditorIndentingOption Indenting { get; init; } = EditorIndentingOption.Block;

    public int TabSize { get; init; } = 4;

    public int IndentSize { get; init; } = 4;

    /// <summary>Tab character <c>Keep tabs</c> (false) or <c>Insert spaces</c> (true).</summary>
    public bool InsertSpaces { get; init; }

    /// <summary>Text Editor ▸ General ▸ Cut or Copy the current line without selection.</summary>
    public bool CutCopyWholeLine { get; init; } = true;

    public bool DragDropEditing { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Automatic delimiter highlighting.</summary>
    public bool AutomaticDelimiterHighlighting { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Track changes (the change bar).</summary>
    public bool TrackChanges { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Highlight current line.</summary>
    public bool HighlightCurrentLine { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Show error squiggles.</summary>
    public bool ShowErrorSquiggles { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Show selection matches.</summary>
    public bool ShowSelectionMatches { get; init; } = true;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Line spacing (default 1.0).</summary>
    public EditorLineSpacingOption LineSpacing { get; init; } = EditorLineSpacingOption.Single;

    /// <summary>Text Editor ▸ General ▸ Display ▸ Show editing context in the editor.</summary>
    public bool ShowEditingContext { get; init; } = true;
    public bool ShowZoomControl { get; init; } = true;
    public bool ShowFileHealthIndicator { get; init; } = true;
    public bool ShowLineCol { get; init; } = true;
    public bool ShowSelectionInfo { get; init; } = true;
    public bool ShowSelectionState { get; init; } = true;
    public bool ShowInsertOverwrite { get; init; } = true;
    public bool ShowTabSpace { get; init; } = true;
    public bool ShowLineEndings { get; init; } = true;
    public bool ShowEncoding { get; init; } = true;

    /// <summary>Languages ▸ Transact-SQL ▸ Scroll Bars.</summary>
    public bool ShowHorizontalScrollBar { get; init; } = true;
    public bool ShowVerticalScrollBar { get; init; } = true;
    public bool ShowScrollBarAnnotations { get; init; } = true;
    public bool ShowScrollBarChanges { get; init; } = true;
    public bool ShowScrollBarMarks { get; init; } = true;
    public bool ShowScrollBarErrors { get; init; } = true;
    public bool ShowScrollBarCaretPosition { get; init; } = true;
    public VerticalScrollBarModeOption VerticalScrollBarMode { get; init; } = VerticalScrollBarModeOption.BarMode;
    public bool ShowScrollBarPreviewTooltip { get; init; } = true;
    public SourceOverviewWidthOption SourceOverviewWidth { get; init; } = SourceOverviewWidthOption.Medium;

    public static bool IsEditorSettingKey(string? key) =>
        key == null || key.StartsWith(SettingPrefix, StringComparison.Ordinal);

    public static EditorOptions Normalize(EditorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var normalized = options with
        {
            TabSize = Math.Clamp(options.TabSize, MinTabSize, MaxTabSize),
            IndentSize = Math.Clamp(options.IndentSize, MinTabSize, MaxTabSize)
        };
        return normalized == Default ? Default : normalized;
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
            WordWrapGlyphs = settings.Get(SettingsStore.EditorWordWrapGlyphs),
            ShowWhitespace = settings.Get(SettingsStore.EditorShowWhitespace),
            VirtualSpace = settings.Get(SettingsStore.EditorVirtualSpace),
            SingleClickUrlNavigation = settings.Get(SettingsStore.EditorSingleClickUrlNavigation),
            ShowQuickInfoOnHover = settings.Get(SettingsStore.EditorShowQuickInfoOnHover),
            CutCopyBlankLines = settings.Get(SettingsStore.EditorCutCopyBlankLines),
            AutoListMembers = settings.Get(SettingsStore.EditorAutoListMembers),
            ParameterInformation = settings.Get(SettingsStore.EditorParameterInformation),
            Indenting = settings.Get(SettingsStore.EditorIndenting),
            TabSize = settings.Get(SettingsStore.EditorTabSize),
            IndentSize = settings.Get(SettingsStore.EditorIndentSize),
            InsertSpaces = settings.Get(SettingsStore.EditorTabCharacter) == EditorTabCharacterOption.InsertSpaces,
            CutCopyWholeLine = settings.Get(SettingsStore.EditorCutCopyWholeLine),
            DragDropEditing = settings.Get(SettingsStore.EditorDragDropEditing),
            AutomaticDelimiterHighlighting = settings.Get(SettingsStore.EditorAutomaticDelimiterHighlighting),
            TrackChanges = settings.Get(SettingsStore.EditorTrackChanges),
            HighlightCurrentLine = settings.Get(SettingsStore.EditorHighlightCurrentLine),
            ShowErrorSquiggles = settings.Get(SettingsStore.EditorShowErrorSquiggles),
            ShowSelectionMatches = settings.Get(SettingsStore.EditorShowSelectionMatches),
            LineSpacing = settings.Get(SettingsStore.EditorLineSpacing),
            ShowEditingContext = settings.Get(SettingsStore.EditorShowEditingContext),
            ShowZoomControl = settings.Get(SettingsStore.EditorShowZoomControl),
            ShowFileHealthIndicator = settings.Get(SettingsStore.EditorShowFileHealthIndicator),
            ShowLineCol = settings.Get(SettingsStore.EditorShowLineCol),
            ShowSelectionInfo = settings.Get(SettingsStore.EditorShowSelectionInfo),
            ShowSelectionState = settings.Get(SettingsStore.EditorShowSelectionState),
            ShowInsertOverwrite = settings.Get(SettingsStore.EditorShowInsertOverwrite),
            ShowTabSpace = settings.Get(SettingsStore.EditorShowTabSpace),
            ShowLineEndings = settings.Get(SettingsStore.EditorShowLineEndings),
            ShowEncoding = settings.Get(SettingsStore.EditorShowEncoding),
            ShowHorizontalScrollBar = settings.Get(SettingsStore.EditorShowHorizontalScrollBar),
            ShowVerticalScrollBar = settings.Get(SettingsStore.EditorShowVerticalScrollBar),
            ShowScrollBarAnnotations = settings.Get(SettingsStore.EditorShowScrollBarAnnotations),
            ShowScrollBarChanges = settings.Get(SettingsStore.EditorShowScrollBarChanges),
            ShowScrollBarMarks = settings.Get(SettingsStore.EditorShowScrollBarMarks),
            ShowScrollBarErrors = settings.Get(SettingsStore.EditorShowScrollBarErrors),
            ShowScrollBarCaretPosition = settings.Get(SettingsStore.EditorShowScrollBarCaretPosition),
            VerticalScrollBarMode = settings.Get(SettingsStore.EditorVerticalScrollBarMode),
            ShowScrollBarPreviewTooltip = settings.Get(SettingsStore.EditorShowScrollBarPreviewTooltip),
            SourceOverviewWidth = settings.Get(SettingsStore.EditorSourceOverviewWidth)
        });
    }
}

/// <summary>Snapshot of DLG-010 Text Editor ▸ Editor Tab and Status Bar status-bar settings.</summary>
public sealed record EditorStatusBarOptions
{
    public const string SettingPrefix = "textEditor.statusBar.";

    public static EditorStatusBarOptions Default { get; } = new();

    public StatusBarExecutionTimeOption DisplayExecutionTime { get; init; } = StatusBarExecutionTimeOption.Elapsed;
    public bool IncludeDatabaseName { get; init; } = true;
    public bool IncludeLoginName { get; init; } = true;
    public bool IncludeRowCount { get; init; } = true;
    public bool IncludeSelectedRowAndColumn { get; init; } = true;
    public bool IncludeServerName { get; init; } = true;
    public string GroupConnectionsColor { get; init; } = StatusBarColorPalette.DefaultGroupConnectionsColor;
    public string SingleServerConnectionsColor { get; init; } = StatusBarColorPalette.DefaultSingleServerColor;
    public StatusBarLocationOption Location { get; init; } = StatusBarLocationOption.Bottom;

    public static bool IsStatusBarSettingKey(string? key) =>
        key == null || key.StartsWith(SettingPrefix, StringComparison.Ordinal);

    public static EditorStatusBarOptions FromSettings(SettingsStore? settings)
    {
        if (settings == null)
            return Default;
        var resolved = new EditorStatusBarOptions
        {
            DisplayExecutionTime = settings.Get(SettingsStore.EditorStatusBarExecutionTime),
            IncludeDatabaseName = settings.Get(SettingsStore.EditorStatusBarIncludeDatabaseName),
            IncludeLoginName = settings.Get(SettingsStore.EditorStatusBarIncludeLoginName),
            IncludeRowCount = settings.Get(SettingsStore.EditorStatusBarIncludeRowCount),
            IncludeSelectedRowAndColumn = settings.Get(SettingsStore.EditorStatusBarIncludeSelectedRowAndColumn),
            IncludeServerName = settings.Get(SettingsStore.EditorStatusBarIncludeServerName),
            GroupConnectionsColor = settings.Get(SettingsStore.EditorStatusBarGroupConnectionsColor),
            SingleServerConnectionsColor = settings.Get(SettingsStore.EditorStatusBarSingleServerColor),
            Location = settings.Get(SettingsStore.EditorStatusBarLocation)
        };
        return resolved == Default ? Default : resolved;
    }

    public static string FormatExecutionTime(TimeSpan elapsed, DateTimeOffset? completedAt, StatusBarExecutionTimeOption mode)
    {
        if (mode == StatusBarExecutionTimeOption.End && completedAt is { } end)
            return end.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

        return FormattableString.Invariant($"{elapsed.Ticks / TimeSpan.TicksPerHour:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}");
    }

    /// <summary>Converts a 0-based grid cell to 1-based status-bar coordinates (QE-007 §5:
    /// <c>Row: 0, Col: 0</c> before any result or when no cell is active).</summary>
    public static (int Row, int Column) ToOneBasedGridPosition(GridCell? cell) =>
        cell is { Row: >= 0, Column: >= 0 } current
            ? (current.Row + 1, current.Column + 1)
            : (0, 0);

    /// <summary>Determines whether a connected query session should show the QE-007 §5 lock icon.
    /// Uses the server-reported <c>encrypt_option</c> when available. Without that fact,
    /// Mandatory and Strict guarantee encryption, while Optional or a missing setting leaves it unknown.</summary>
    public static bool IsConnectionEncrypted(bool? sessionEncrypted, ConnectionEncryption? requestedEncryption) =>
        sessionEncrypted ?? requestedEncryption is ConnectionEncryption.Mandatory or ConnectionEncryption.Strict;
}

/// <summary>Snapshot of DLG-010 Text Editor ▸ Editor Tab and Status Bar ▸ Tab Text settings.</summary>
public sealed record EditorTabTextOptions
{
    public const string SettingPrefix = "textEditor.tabText.";

    public static EditorTabTextOptions Default { get; } = new();

    public bool IncludeDatabaseName { get; init; } = true;
    public bool IncludeFileName { get; init; } = true;
    public bool IncludeLoginName { get; init; } = true;
    public bool IncludeServerName { get; init; } = true;

    public bool AllIncluded => IncludeDatabaseName && IncludeFileName && IncludeLoginName && IncludeServerName;

    public static bool IsTabTextSettingKey(string? key) =>
        key == null || key.StartsWith(SettingPrefix, StringComparison.Ordinal);

    public static EditorTabTextOptions FromSettings(SettingsStore? settings)
    {
        if (settings == null)
            return Default;
        var resolved = new EditorTabTextOptions
        {
            IncludeDatabaseName = settings.Get(SettingsStore.EditorTabIncludeDatabaseName),
            IncludeFileName = settings.Get(SettingsStore.EditorTabIncludeFileName),
            IncludeLoginName = settings.Get(SettingsStore.EditorTabIncludeLoginName),
            IncludeServerName = settings.Get(SettingsStore.EditorTabIncludeServerName)
        };
        return resolved == Default ? Default : resolved;
    }
}

/// <summary>Formats query editor tab titles according to <see cref="EditorTabTextOptions"/> (DLG-010 §5, QE-001 §4).</summary>
public static class QueryTabTitleFormatter
{
    public static string FormatConnected(
        string fileName,
        string server,
        string database,
        string login,
        int spid,
        EditorTabTextOptions options,
        Func<string, object[], string> formatDefault)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(formatDefault);

        if (options.AllIncluded)
            return formatDefault("QueryTabConnected", [fileName, server, database, login, spid]);

        var serverDb = (options.IncludeServerName, options.IncludeDatabaseName) switch
        {
            (true, true) => $"{server}.{database}",
            (true, false) => server,
            (false, true) => database,
            _ => string.Empty
        };
        var loginPart = options.IncludeLoginName
            ? FormattableString.Invariant($"({login} ({spid}))")
            : string.Empty;
        var connectionPart = (serverDb.Length > 0, loginPart.Length > 0) switch
        {
            (true, true) => $"{serverDb} {loginPart}",
            (true, false) => serverDb,
            (false, true) => loginPart,
            _ => string.Empty
        };

        if (options.IncludeFileName)
            return connectionPart.Length > 0 ? $"{fileName} - {connectionPart}" : fileName;

        return connectionPart.Length > 0 ? connectionPart : fileName;
    }

    public static string FormatDisconnected(
        string fileName,
        EditorTabTextOptions options,
        Func<string, string> localize,
        Func<string, object[], string> formatDefault)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(formatDefault);

        return options.IncludeFileName
            ? formatDefault("QueryTabDisconnected", [fileName])
            : localize("QueryTabDisconnectedNoFile");
    }

    public static string FormatExecuting(
        string fileName,
        EditorTabTextOptions options,
        Func<string, string> localize,
        Func<string, object[], string> formatDefault)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(formatDefault);

        return options.IncludeFileName
            ? formatDefault("QueryTabExecuting", [fileName])
            : localize("QueryTabExecutingNoFile");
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
