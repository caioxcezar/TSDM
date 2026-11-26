namespace Tsdm.Data;

public sealed record ResultColumn(
    string Name,
    string SqlType,
    bool? Nullable,
    int? ColumnSize = null,
    int? NumericPrecision = null,
    int? NumericScale = null);

public abstract record BatchEvent
{
    public sealed record Columns(int Set, IReadOnlyList<ResultColumn> Items) : BatchEvent;
    public sealed record Row(int Set, IReadOnlyList<string?> Cells) : BatchEvent;
    public sealed record SetEnd(int Set) : BatchEvent;
    public sealed record RowCount(int Statement, int Count) : BatchEvent;
    public sealed record Diagnostic(int Number, byte Severity, byte State, int Line,
        string? Procedure, string Text) : BatchEvent;
    /// <summary>The session's current database changed during this batch (for example via <c>USE</c>).</summary>
    public sealed record DatabaseChanged(string Database) : BatchEvent;
    public sealed record BatchEnd(bool Success) : BatchEvent;
    /// <summary>Before the first run of a <c>GO n</c> batch.</summary>
    public sealed record LoopStart(int Count) : BatchEvent;
    /// <summary>After the last run of a <c>GO n</c> batch.</summary>
    public sealed record LoopEnd(int Count) : BatchEvent;
}
