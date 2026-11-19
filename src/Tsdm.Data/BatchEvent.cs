namespace Tsdm.Data;

public sealed record ResultColumn(string Name, string SqlType, bool? Nullable);

public abstract record BatchEvent
{
    public sealed record Columns(int Set, IReadOnlyList<ResultColumn> Items) : BatchEvent;
    public sealed record Row(int Set, IReadOnlyList<string?> Cells) : BatchEvent;
    public sealed record SetEnd(int Set) : BatchEvent;
    public sealed record RowCount(int Statement, int Count) : BatchEvent;
    public sealed record Diagnostic(int Number, byte Severity, byte State, int Line,
        string? Procedure, string Text) : BatchEvent;
    public sealed record BatchEnd(bool Success) : BatchEvent;
}
