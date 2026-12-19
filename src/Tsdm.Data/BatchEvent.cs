using System.Globalization;
using Tsdm.Core;

namespace Tsdm.Data;

public sealed record ResultColumn(
    string Name,
    string SqlType,
    bool? Nullable,
    int? ColumnSize = null,
    int? NumericPrecision = null,
    int? NumericScale = null,
    bool IsLong = false)
{
    /// <summary>The type as a SQL declaration, including any size, precision or scale.</summary>
    public string TypeDeclaration => SqlType switch
    {
        "varchar" or "nvarchar" or "varbinary" when IsLong => SqlType + "(max)",
        "char" or "nchar" or "varchar" or "nvarchar" or "binary" or "varbinary" when ColumnSize is > 0 =>
            string.Create(CultureInfo.InvariantCulture, $"{SqlType}({ColumnSize})"),
        "decimal" or "numeric" when NumericPrecision is >= 1 and <= 38 && NumericScale >= 0 && NumericScale <= NumericPrecision =>
            string.Create(CultureInfo.InvariantCulture, $"{SqlType}({NumericPrecision},{NumericScale})"),
        "time" or "datetime2" or "datetimeoffset" when NumericScale is >= 0 and <= 7 =>
            string.Create(CultureInfo.InvariantCulture, $"{SqlType}({NumericScale})"),
        _ => SqlDisplayValue.TypeName(SqlType)
    };
}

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
    /// <summary>The batch changed the session's database, but the connection closed before the new
    /// database could be read, so the session's current database is not known.</summary>
    public sealed record DatabaseUnknown : BatchEvent;
    public sealed record BatchEnd(bool Success) : BatchEvent;
    /// <summary>One showplan XML document the server returned because TSDM asked for an estimated
    /// or actual execution plan (P2-001 §7, §9).</summary>
    public sealed record Plan(string Xml) : BatchEvent;
    /// <summary>Before the first run of a <c>GO n</c> batch.</summary>
    public sealed record LoopStart(int Count) : BatchEvent;
    /// <summary>After the last run of a <c>GO n</c> batch.</summary>
    public sealed record LoopEnd(int Count) : BatchEvent;
    /// <summary>A SQLCMD-mode issue reported before its batch (P2-008 §7). <see cref="Line"/> is an
    /// editor line.</summary>
    public sealed record ScriptIssue(SqlCmdIssueKind Kind, string Argument, int Line) : BatchEvent;
}
