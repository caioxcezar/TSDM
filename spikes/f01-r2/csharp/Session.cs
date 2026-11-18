using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

interface IDriver : IAsyncDisposable {
    Task ConnectAsync();
    Task<bool> BatchAsync(string sql, string mode, bool summary);
    void Cancel();
}

sealed class Session : IDriver {
    readonly SqlConnection connection;
    readonly Action<object> output;
    SqlCommand? active;
    public Session(SqlConnectionStringBuilder options, string? token, Action<object> output) {
        this.output=output;
        connection=new SqlConnection(options.ConnectionString);
        if(token!=null)connection.AccessToken=token;
        connection.InfoMessage+=(_,e)=>{foreach(SqlError item in e.Errors)Diagnostic(item);};
    }
    static string HierarchyPath(SqlBytes value) {
        using var stream=new BinaryReader(value.Stream);
        var hierarchy=new Microsoft.SqlServer.Types.SqlHierarchyId();
        hierarchy.Read(stream);
        return hierarchy.ToString();
    }
    public Task ConnectAsync()=>connection.OpenAsync();
    public void Cancel()=>active?.Cancel();
    public ValueTask DisposeAsync()=>connection.DisposeAsync();
readonly Stopwatch watch = Stopwatch.StartNew();
List<object>? readEvents = null;
void Emit(object ev) {
    if (readEvents != null) readEvents.Add(ev);
    else output(ev);
}
bool ok = true;
public void Diagnostic(SqlError item) {
    ok &= item.Class < 11;
    Emit(new { ev = item.Class >= 11 ? "error" : "message", number = item.Number,
        severity = item.Class, state = item.State, line = item.LineNumber,
        proc = string.IsNullOrEmpty(item.Procedure) ? null : item.Procedure, text = item.Message });
    Console.Error.WriteLine($"diagnostic at {watch.Elapsed.TotalMilliseconds:F3} ms");
}
    public async Task<bool> BatchAsync(string sql,string mode,bool summary) {
        await using var command = new SqlCommand(sql, connection);
        active = command;
        command.CommandTimeout = mode == "timeout" ? 1 : 120;
        int statement = 0, set = 0, rows = 0;
        command.StatementCompleted += (_, e) => Emit(new { ev = "row_count", stmt = statement++, count = e.RecordCount });
        using var stop = new CancellationTokenSource();
        var cancellation = mode == "cancel-delay" ? Task.Run(async () => {
            await Task.Delay(500, stop.Token);
            Cancel();
        }) : Task.CompletedTask;
        ok = true;
        watch.Restart();
        try {
            using var reader = command.ExecuteReader(CommandBehavior.SequentialAccess);
            do {
                if (reader.FieldCount == 0) continue;
                var schema = reader.GetColumnSchema();
                Emit(new { ev = "columns", set, cols = schema.Select(c => new {
                    name = c.ColumnName, type = c.DataTypeName, nullable = c.AllowDBNull }) });
                while (true) {
                    // Read() can consume DONE tokens for subsequent DML while discovering EOF.
                    var buffered = new List<object>();
                    readEvents = buffered;
                    bool hasRow;
                    try { hasRow = reader.Read(); }
                    finally { readEvents = null; }
                    if (!hasRow) Emit(new { ev = "set_end", set });
                    foreach (var observed in buffered) Emit(observed);
                    if (!hasRow) break;
                    var cells = new string?[reader.FieldCount];
                    for (int col = 0; col < cells.Length; col++) {
                        if (reader.IsDBNull(col)) continue;
                        cells[col] = reader.GetDataTypeName(col).Split('.')[^1] switch {
                            "decimal" or "numeric" => reader.GetSqlDecimal(col).ToString(),
                            "hierarchyid" => HierarchyPath(reader.GetSqlBytes(col)),
                            "datetime" => reader.GetDateTime(col).ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture),
                            "smalldatetime" => reader.GetDateTime(col).ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture),
                            "geometry" or "geography" => "0x" + Convert.ToHexString(reader.GetSqlBytes(col).Value),
                            "money" or "smallmoney" => reader.GetDecimal(col).ToString("0.00##", CultureInfo.CurrentCulture),
                            "vector" => JsonSerializer.Serialize(reader.GetFieldValue<Microsoft.Data.SqlTypes.SqlVector<float>>(col).Memory.ToArray()),
                            "bit" => reader.GetBoolean(col) ? "1" : "0",
                            "uniqueidentifier" => reader.GetGuid(col).ToString().ToUpperInvariant(),
                            "date" => reader.GetDateTime(col).ToString("yyyy-MM-dd"),
                            _ => reader.GetValue(col) switch {
                                byte[] bytes => "0x" + Convert.ToHexString(bytes),
                                DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz"),
                                DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss.fffffff"),
                                var value => Convert.ToString(value, CultureInfo.CurrentCulture)
                            }
                        };
                    }
                    rows++;
                    if (rows == 1 || rows % 100000 == 0)
                        Console.Error.WriteLine($"rows={rows} elapsed_ms={watch.Elapsed.TotalMilliseconds:F3} {File.ReadLines("/proc/self/status").First(l => l.StartsWith("VmRSS:"))}");
                    if (!summary || rows == 1) Emit(new { ev = "row", set, cells });
                    if (mode == "cancel-stream" && rows == 10000) Cancel();
                }
                set++;
            } while (reader.NextResult());
        } catch (SqlException e) {
            foreach (SqlError item in e.Errors) Diagnostic(item);
            ok = false;
        } finally {
            stop.Cancel();
            try { await cancellation; } catch (OperationCanceledException) {}
            active = null;
        }
        Emit(new { ev = "batch_end", ok });
        return ok;
    }
}
