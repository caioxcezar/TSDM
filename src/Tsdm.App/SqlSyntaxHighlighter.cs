using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Resolved highlighting colors for a theme variant plus any per-theme overrides from
/// <see cref="SettingsStore"/> (QE-002 §5, DLG-010 §5).</summary>
internal sealed class SqlColorPalette
{
    private readonly Dictionary<SqlTokenKind, HighlightingColor> _namedColors;
    private readonly Dictionary<SqlTokenKind, HighlightingColor> _emittedColors;
    private readonly Dictionary<string, HighlightingColor> _byName;

    private SqlColorPalette(
        Dictionary<SqlTokenKind, HighlightingColor> namedColors,
        Dictionary<SqlTokenKind, HighlightingColor> emittedColors,
        Dictionary<string, HighlightingColor> byName,
        IBrush? lineNumberBrush,
        IBrush? plainTextForegroundBrush,
        IBrush? plainTextBackgroundBrush,
        bool? plainTextBold,
        IBrush? selectedTextBackgroundBrush)
    {
        _namedColors = namedColors;
        _emittedColors = emittedColors;
        _byName = byName;
        LineNumberBrush = lineNumberBrush;
        PlainTextForegroundBrush = plainTextForegroundBrush;
        PlainTextBackgroundBrush = plainTextBackgroundBrush;
        PlainTextBold = plainTextBold;
        SelectedTextBackgroundBrush = selectedTextBackgroundBrush;
    }

    public IBrush? LineNumberBrush { get; }
    public IBrush? PlainTextForegroundBrush { get; }
    public IBrush? PlainTextBackgroundBrush { get; }
    public bool? PlainTextBold { get; }
    public IBrush? SelectedTextBackgroundBrush { get; }

    public HighlightingColor? GetEmittedColor(SqlTokenKind kind) =>
        _emittedColors.TryGetValue(kind, out var color) ? color : null;

    public HighlightingColor? GetNamedColor(string name) =>
        _byName.TryGetValue(name, out var color) ? color : null;

    public HighlightingColor? GetColor(SqlTokenKind kind) =>
        _namedColors.TryGetValue(kind, out var color) ? color : null;

    public static SqlColorPalette Resolve(IResourceHost host, ThemeVariant variant, SettingsStore? settings)
    {
        var overrides = LoadOverrides(settings, variant);
        var named = new Dictionary<SqlTokenKind, HighlightingColor>();
        var emitted = new Dictionary<SqlTokenKind, HighlightingColor>();
        var byName = new Dictionary<string, HighlightingColor>(StringComparer.OrdinalIgnoreCase);

        Add(SqlTokenKind.PlainText, "PlainText", "SqlPlainTextBrush", null, emitByDefault: false);
        Add(SqlTokenKind.Keyword, "Keyword", "SqlKeywordBrush", null, emitByDefault: true);
        Add(SqlTokenKind.String, "String", "SqlStringBrush", null, emitByDefault: true);
        Add(SqlTokenKind.Comment, "Comment", "SqlCommentBrush", null, emitByDefault: true);
        Add(SqlTokenKind.Function, "Function", "SqlFunctionBrush", null, emitByDefault: true);
        Add(SqlTokenKind.SystemObject, "SystemObject", "SqlSystemObjectBrush", null, emitByDefault: true);
        Add(SqlTokenKind.StoredProcedure, "StoredProcedure", "SqlStoredProcedureBrush", null, emitByDefault: true);
        Add(SqlTokenKind.Operator, "Operator", "SqlOperatorBrush", null, emitByDefault: true);
        Add(SqlTokenKind.Number, "Number", "SqlNumberBrush", null, emitByDefault: false);
        Add(SqlTokenKind.QuotedIdentifier, "QuotedIdentifier", "SqlQuotedIdentifierBrush", null, emitByDefault: false);
        Add(SqlTokenKind.Variable, "Variable", "SqlVariableBrush", null, emitByDefault: false);
        Add(SqlTokenKind.TemplateParameter, "TemplateParameter", "SqlTemplateParameterBrush", null, emitByDefault: true);
        Add(SqlTokenKind.SqlCmdCommand, "SqlCmdCommand", "SqlCmdForegroundBrush", "SqlCmdBackgroundBrush", emitByDefault: true);

        var lineNumberDefault = ResolveBrush(host, variant, "SqlLineNumberBrush");
        var lineNumberColor = BuildColor("LineNumber", lineNumberDefault, null, GetOverride(overrides, "LineNumber"), out _);
        byName["LineNumber"] = lineNumberColor;
        var lineNumberBrush = lineNumberColor.Foreground?.GetBrush(null) ?? lineNumberDefault;

        var plainTextOverride = GetOverride(overrides, "PlainText");
        var plainTextFg = ParseOverrideBrush(plainTextOverride?.Foreground);
        var plainTextBg = ParseOverrideBrush(plainTextOverride?.Background);
        var plainTextBold = plainTextOverride?.Bold;

        var selectedTextOverride = GetOverride(overrides, "SelectedText");
        var selectedTextBg = ParseOverrideBrush(selectedTextOverride?.Background);

        return new SqlColorPalette(named, emitted, byName, lineNumberBrush,
            plainTextFg, plainTextBg, plainTextBold, selectedTextBg);

        void Add(SqlTokenKind kind, string name, string foregroundKey, string? backgroundKey, bool emitByDefault)
        {
            var fg = ResolveBrush(host, variant, foregroundKey) ?? ResolveBrush(host, variant, "TextBrush");
            var bg = backgroundKey == null ? null : ResolveBrush(host, variant, backgroundKey);
            var color = BuildColor(name, fg, bg, GetOverride(overrides, name), out var hasOverride);
            named[kind] = color;
            byName[name] = color;
            if (emitByDefault || hasOverride)
                emitted[kind] = color;
        }
    }

    private static HighlightingColor BuildColor(string name, ISolidColorBrush? defaultForeground,
        ISolidColorBrush? defaultBackground, SyntaxColorOverride? custom, out bool hasOverride)
    {
        hasOverride = false;
        var color = new HighlightingColor { Name = name };
        if (defaultForeground != null)
            color.Foreground = new SimpleHighlightingBrush(defaultForeground.Color);
        if (defaultBackground != null)
            color.Background = new SimpleHighlightingBrush(defaultBackground.Color);

        if (custom != null)
        {
            if (!string.IsNullOrWhiteSpace(custom.Foreground) && Color.TryParse(custom.Foreground, out var fg))
            {
                color.Foreground = new SimpleHighlightingBrush(fg);
                hasOverride = true;
            }
            if (!string.IsNullOrWhiteSpace(custom.Background) && Color.TryParse(custom.Background, out var bg))
            {
                color.Background = new SimpleHighlightingBrush(bg);
                hasOverride = true;
            }
            if (custom.Bold is { } bold)
            {
                color.FontWeight = bold ? FontWeight.Bold : FontWeight.Normal;
                hasOverride = true;
            }
        }

        color.Freeze();
        return color;
    }

    private static Dictionary<string, SyntaxColorOverride> LoadOverrides(SettingsStore? settings, ThemeVariant variant)
    {
        var merged = new Dictionary<string, SyntaxColorOverride>(StringComparer.OrdinalIgnoreCase);
        if (settings == null)
            return merged;

        // Apply base-theme overrides first, then active-theme overrides on top.
        List<string> chain = [];
        for (ThemeVariant? current = variant; current != null; current = current.InheritVariant)
        {
            if (current.Key?.ToString() is { Length: > 0 } key)
                chain.Add(key);
        }
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var saved = settings.Get(SettingsStore.EditorColors(chain[i]));
            foreach (var (category, style) in saved)
                merged[category] = style;
        }
        return merged;
    }

    private static SyntaxColorOverride? GetOverride(Dictionary<string, SyntaxColorOverride> overrides, string name) =>
        overrides.TryGetValue(name, out var value) ? value : null;

    private static IBrush? ParseOverrideBrush(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color)
            ? new SolidColorBrush(color).ToImmutable()
            : null;

    private static ISolidColorBrush? ResolveBrush(IResourceHost host, ThemeVariant variant, string key)
    {
        for (ThemeVariant? current = variant; current != null; current = current.InheritVariant)
        {
            if (host.TryGetResource(key, current, out var value) && value is ISolidColorBrush brush)
                return brush;
        }
        return null;
    }
}

/// <summary>Incremental AvaloniaEdit <see cref="IHighlighter"/> backed by <see cref="SqlTokenizer"/>
/// (QE-002 §7 Tokenizer 1). Caches end-of-line states lazily up to the furthest visited line and
/// re-lexes forward from an edit only until a line's end state is unchanged.</summary>
internal sealed class SqlSyntaxHighlighter : IHighlighter
{
    private const int BulkEditLineThreshold = 64;

    private readonly TextDocument _document;
    private readonly List<SqlLexState> _lineEndStates = [];
    private readonly List<SqlToken> _scratchTokens = [];
    private SqlColorPalette _palette;
    private SqlVocabulary _vocabulary;
    private string _batchSeparator;
    private bool _sqlCmdMode;
    private int _pendingStartLine;
    private int _pendingOldEndLine;
    private SqlLexState? _pendingOldEndState;
    private bool _disposed;

    public SqlSyntaxHighlighter(TextDocument document, SqlColorPalette palette, SqlVocabulary vocabulary,
        string batchSeparator = BatchSplitter.DefaultSeparator)
    {
        _document = document;
        _palette = palette;
        _vocabulary = vocabulary;
        _batchSeparator = batchSeparator;
        _document.Changing += OnDocumentChanging;
        _document.Changed += OnDocumentChanged;
    }

    public IDocument Document => _document;
    public HighlightingColor? DefaultTextColor => _palette.GetColor(SqlTokenKind.PlainText);
    public SqlVocabulary Vocabulary => _vocabulary;

    public event HighlightingStateChangedEventHandler? HighlightingStateChanged;

    public void UpdatePalette(SqlColorPalette palette)
    {
        _palette = palette;
        if (_document.LineCount > 0)
            HighlightingStateChanged?.Invoke(1, _document.LineCount);
    }

    public void UpdateVocabulary(SqlVocabulary vocabulary, string batchSeparator = BatchSplitter.DefaultSeparator)
    {
        if (ReferenceEquals(_vocabulary, vocabulary) &&
            string.Equals(_batchSeparator, batchSeparator, StringComparison.Ordinal))
            return;
        _vocabulary = vocabulary;
        _batchSeparator = batchSeparator;
        _lineEndStates.Clear();
        if (_document.LineCount > 0)
            HighlightingStateChanged?.Invoke(1, _document.LineCount);
    }

    /// <summary>Switches SQLCMD command shading on or off and re-highlights (P2-008 §4).</summary>
    public void UpdateSqlCmdMode(bool enabled)
    {
        if (_sqlCmdMode == enabled)
            return;
        _sqlCmdMode = enabled;
        _lineEndStates.Clear();
        if (_document.LineCount > 0)
            HighlightingStateChanged?.Invoke(1, _document.LineCount);
    }

    public HighlightingColor? GetNamedColor(string name) => _palette.GetNamedColor(name);

    public IEnumerable<HighlightingColor> GetColorStack(int lineNumber)
    {
        if (lineNumber < 1 || lineNumber > _document.LineCount)
            return [];
        EnsureValidThrough(lineNumber);
        var state = _lineEndStates[lineNumber - 1];
        var color = state.Mode switch
        {
            SqlLexMode.BlockComment => _palette.GetEmittedColor(SqlTokenKind.Comment),
            SqlLexMode.String => _palette.GetEmittedColor(SqlTokenKind.String),
            SqlLexMode.QuotedIdentifier or SqlLexMode.BracketIdentifier => _palette.GetEmittedColor(SqlTokenKind.QuotedIdentifier),
            _ => null
        };
        return color == null ? [] : [color];
    }

    public void UpdateHighlightingState(int lineNumber)
    {
        if (lineNumber < 1 || lineNumber > _document.LineCount)
            return;
        EnsureValidThrough(lineNumber);
    }

    public HighlightedLine HighlightLine(int lineNumber)
    {
        var line = _document.GetLineByNumber(lineNumber);
        EnsureValidThrough(lineNumber - 1);
        var startState = lineNumber == 1 ? SqlLexState.Initial : _lineEndStates[lineNumber - 2];
        var text = _document.GetText(line);
        var endState = SqlTokenizer.TokenizeLine(text, startState, _vocabulary, _scratchTokens, _batchSeparator,
            sqlCmdMode: _sqlCmdMode);
        SetLineEndState(lineNumber, endState);

        var result = new HighlightedLine(_document, line);
        var lineOffset = line.Offset;
        foreach (var token in _scratchTokens)
        {
            var color = _palette.GetEmittedColor(token.Kind);
            if (color == null || token.Length <= 0)
                continue;
            result.Sections.Add(new HighlightedSection
            {
                Offset = lineOffset + token.Start,
                Length = token.Length,
                Color = color
            });
        }
        return result;
    }

    public void BeginHighlighting() { }
    public void EndHighlighting() { }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _document.Changing -= OnDocumentChanging;
        _document.Changed -= OnDocumentChanged;
        _lineEndStates.Clear();
    }

    private void EnsureValidThrough(int lineNumber)
    {
        if (lineNumber <= _lineEndStates.Count)
            return;
        var state = _lineEndStates.Count == 0 ? SqlLexState.Initial : _lineEndStates[^1];
        for (var number = _lineEndStates.Count + 1; number <= lineNumber; number++)
        {
            var line = _document.GetLineByNumber(number);
            state = SqlTokenizer.ScanLineState(_document.GetText(line), state, _sqlCmdMode);
            _lineEndStates.Add(state);
        }
    }

    private void SetLineEndState(int lineNumber, SqlLexState state)
    {
        if (lineNumber == _lineEndStates.Count + 1)
            _lineEndStates.Add(state);
        else if (lineNumber <= _lineEndStates.Count)
            _lineEndStates[lineNumber - 1] = state;
    }

    private void OnDocumentChanging(object? sender, DocumentChangeEventArgs e)
    {
        var startOffset = Math.Min(e.Offset, _document.TextLength);
        var endOffset = Math.Min(e.Offset + e.RemovalLength, _document.TextLength);
        _pendingStartLine = _document.GetLineByOffset(startOffset).LineNumber;
        _pendingOldEndLine = _document.GetLineByOffset(endOffset).LineNumber;
        _pendingOldEndState = _pendingOldEndLine <= _lineEndStates.Count
            ? _lineEndStates[_pendingOldEndLine - 1]
            : null;
    }

    private void OnDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        var newStartLine = _pendingStartLine;
        if (newStartLine > _lineEndStates.Count)
            return;

        var endOffset = Math.Min(e.Offset + e.InsertionLength, _document.TextLength);
        var newEndLine = _document.GetLineByOffset(endOffset).LineNumber;
        var oldCount = _pendingOldEndLine - newStartLine + 1;
        var newCount = newEndLine - newStartLine + 1;

        if (newCount > BulkEditLineThreshold || _pendingOldEndLine > _lineEndStates.Count)
        {
            _lineEndStates.RemoveRange(newStartLine - 1, _lineEndStates.Count - (newStartLine - 1));
            HighlightingStateChanged?.Invoke(newStartLine, _document.LineCount);
            return;
        }

        var delta = newCount - oldCount;
        if (delta > 0)
        {
            for (var i = 0; i < delta; i++)
                _lineEndStates.Insert(newStartLine - 1, SqlLexState.Initial);
        }
        else if (delta < 0)
        {
            _lineEndStates.RemoveRange(newStartLine - 1, -delta);
        }

        var state = newStartLine == 1 ? SqlLexState.Initial : _lineEndStates[newStartLine - 2];
        for (var number = newStartLine; number <= newEndLine; number++)
        {
            var line = _document.GetLineByNumber(number);
            state = SqlTokenizer.ScanLineState(_document.GetText(line), state, _sqlCmdMode);
            _lineEndStates[number - 1] = state;
        }

        if (_pendingOldEndState is { } previous && state == previous)
            return;

        for (var number = newEndLine + 1; number <= _lineEndStates.Count; number++)
        {
            var line = _document.GetLineByNumber(number);
            state = SqlTokenizer.ScanLineState(_document.GetText(line), state, _sqlCmdMode);
            if (_lineEndStates[number - 1] == state)
            {
                HighlightingStateChanged?.Invoke(newStartLine, number);
                return;
            }
            _lineEndStates[number - 1] = state;
        }

        HighlightingStateChanged?.Invoke(newStartLine, _document.LineCount);
    }
}

/// <summary>AvaloniaEdit colorizer that hosts <see cref="SqlSyntaxHighlighter"/> and registers it
/// as the view's <see cref="IHighlighter"/> service.</summary>
internal sealed class SqlHighlightingColorizer : HighlightingColorizer
{
    private SqlColorPalette _palette;
    private SqlVocabulary _vocabulary;
    private string _batchSeparator;

    public SqlHighlightingColorizer(SqlColorPalette palette, SqlVocabulary vocabulary,
        string batchSeparator = BatchSplitter.DefaultSeparator)
    {
        _palette = palette;
        _vocabulary = vocabulary;
        _batchSeparator = batchSeparator;
    }

    public SqlSyntaxHighlighter? Highlighter { get; private set; }

    private bool _sqlCmdMode;

    public void UpdateSqlCmdMode(bool enabled)
    {
        _sqlCmdMode = enabled;
        Highlighter?.UpdateSqlCmdMode(enabled);
    }

    internal SqlColorPalette Palette => _palette;

    public void UpdatePalette(SqlColorPalette palette)
    {
        _palette = palette;
        Highlighter?.UpdatePalette(palette);
    }

    public void UpdateVocabulary(SqlVocabulary vocabulary, string batchSeparator = BatchSplitter.DefaultSeparator)
    {
        _vocabulary = vocabulary;
        _batchSeparator = batchSeparator;
        Highlighter?.UpdateVocabulary(vocabulary, batchSeparator);
    }

    protected override IHighlighter CreateHighlighter(TextView textView, TextDocument document)
    {
        Highlighter = new SqlSyntaxHighlighter(document, _palette, _vocabulary, _batchSeparator);
        Highlighter.UpdateSqlCmdMode(_sqlCmdMode);
        return Highlighter;
    }
}
