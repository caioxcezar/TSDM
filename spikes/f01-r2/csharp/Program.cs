using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

if (args.Length != 2 || args[0] is not ("sql2017" or "sql2022" or "sql2025" or "sql2022.f01.test"))
    throw new ArgumentException("Supply a local fixture hostname and SQL file");
if (Environment.GetEnvironmentVariable("TSDM_CULTURE") is {} locale) CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale);
string mode = Environment.GetEnvironmentVariable("MODE") ?? "";
bool summary = Environment.GetEnvironmentVariable("SUMMARY") != null;
var options = new SqlConnectionStringBuilder {
    DataSource = args[0], Pooling = false, ConnectTimeout = 5, ConnectRetryCount = 0,
    Encrypt = SqlConnectionEncryptOption.Parse(Environment.GetEnvironmentVariable("TLS") ?? "Mandatory"),
    TrustServerCertificate = Environment.GetEnvironmentVariable("TRUST") == "1",
    IntegratedSecurity = args[0].EndsWith(".test")
};
if (!options.IntegratedSecurity) {
    options.UserID = "sa";
    options.Password = Console.ReadLine();
}
var watch = Stopwatch.StartNew();
List<object>? readEvents = null;
void Emit(object ev) {
    if (readEvents != null) readEvents.Add(ev);
    else Console.WriteLine(JsonSerializer.Serialize(ev));
}
await using var connection = new SqlConnection(options.ConnectionString);
bool ok = true;
void Diagnostic(SqlError item) {
    ok &= item.Class < 11;
    Emit(new { ev = item.Class >= 11 ? "error" : "message", number = item.Number,
        severity = item.Class, state = item.State, line = item.LineNumber,
        proc = string.IsNullOrEmpty(item.Procedure) ? null : item.Procedure, text = item.Message });
    Console.Error.WriteLine($"diagnostic at {watch.Elapsed.TotalMilliseconds:F3} ms");
}
connection.InfoMessage += (_, e) => { foreach (SqlError item in e.Errors) Diagnostic(item); };
try {
    await connection.OpenAsync();
    var queries = new List<string> { args[1] == "-" ? await Console.In.ReadToEndAsync() : await File.ReadAllTextAsync(args[1]) };
    bool cancel = mode.StartsWith("cancel-");
    if (mode == "estimated") queries.Insert(0, "SET SHOWPLAN_XML ON");
    if (cancel) { queries.Insert(0, "SELECT @@SPID"); queries.Add("SELECT @@SPID"); }
    for (int i = 0; i < queries.Count; i++) {
        await using var command = new SqlCommand(queries[i], connection);
        command.CommandTimeout = mode == "timeout" ? 1 : 120;
        int statement = 0, set = 0, rows = 0;
        command.StatementCompleted += (_, e) => Emit(new { ev = "row_count", stmt = statement++, count = e.RecordCount });
        using var stop = new CancellationTokenSource();
        var cancellation = mode == "cancel-delay" && i == 1 ? Task.Run(async () => {
            await Task.Delay(500, stop.Token);
            command.Cancel();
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
                            "hierarchyid" or "geometry" or "geography" => "0x" + Convert.ToHexString(reader.GetSqlBytes(col).Value),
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
                    if (mode == "cancel-stream" && i == 1 && rows == 10000) command.Cancel();
                }
                set++;
            } while (reader.NextResult());
        } catch (SqlException e) {
            foreach (SqlError item in e.Errors) Diagnostic(item);
            ok = false;
        } finally {
            stop.Cancel();
            try { await cancellation; } catch (OperationCanceledException) {}
        }
        Emit(new { ev = "batch_end", ok });
        Console.Error.WriteLine($"batch {i} {watch.Elapsed.TotalMilliseconds:F3} ms");
        if (!ok && !(cancel && i == 1)) return 1;
    }
    return 0;
} catch (SqlException e) {
    foreach (SqlError item in e.Errors) Diagnostic(item);
    Emit(new { ev = "batch_end", ok = false });
    return 1;
}
