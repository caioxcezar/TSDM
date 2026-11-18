using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

if (args.Length != 2 || args[0] is not ("sql2017" or "sql2022" or "sql2025" or "sql2022.f01.test" or "entra"))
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
string? token=null;
if(args[0]=="entra"){
    foreach(var key in new[]{"SERVER","DATABASE","TENANT","CLIENT_ID"})
        if(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TSDM_ENTRA_"+key)))throw new ArgumentException("Incomplete Entra configuration");
    options.DataSource=Environment.GetEnvironmentVariable("TSDM_ENTRA_SERVER");
    options.InitialCatalog=Environment.GetEnvironmentVariable("TSDM_ENTRA_DATABASE");
    options.Encrypt=SqlConnectionEncryptOption.Mandatory;options.TrustServerCertificate=false;
    token=Console.ReadLine();
}else if (!options.IntegratedSecurity) {
    options.UserID = "sa";
    options.Password = Console.ReadLine();
}
void Emit(object ev)=>Console.WriteLine(JsonSerializer.Serialize(ev));
await using var session=new Session(options,token,Emit);
try {
    await session.ConnectAsync();
    var queries = new List<string> { args[1] == "-" ? await Console.In.ReadToEndAsync() : await File.ReadAllTextAsync(args[1]) };
    bool cancel = mode.StartsWith("cancel-");
    if (mode == "estimated") queries.Insert(0, "SET SHOWPLAN_XML ON");
    if (cancel) { queries.Insert(0, "SELECT @@SPID"); queries.Add("SELECT @@SPID"); }
    for (int i = 0; i < queries.Count; i++) {
        var watch=Stopwatch.StartNew();
        bool ok=await session.BatchAsync(queries[i],cancel && i!=1 ? "" : mode,summary);
        Console.Error.WriteLine($"batch {i} {watch.Elapsed.TotalMilliseconds:F3} ms");
        if (!ok && !(cancel && i == 1)) return 1;
    }
    return 0;
} catch (SqlException e) {
    foreach (SqlError item in e.Errors) session.Diagnostic(item);
    Emit(new { ev = "batch_end", ok = false });
    return 1;
}
