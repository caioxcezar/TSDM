using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;

namespace Tsdm.Scripting;

public static class SmoScripter
{
    /// <summary>
    /// Generates batches from objects on the supplied server. Enumerate on a background thread
    /// for interactive workloads and keep the source connection available until enumeration ends.
    /// SMO may clone the connection for data reads, so initialize the server with a dedicated
    /// connection before its first open when scripting data.
    /// Script schema and role prerequisites separately when enabling dependency discovery.
    /// </summary>
    public static IEnumerable<string> ScriptBatches(Server server, Urn[] objects, ScriptingOptions options)
    {
        // The caller owns output formatting. Keep batch separators out of executable SQL.
        var scripter = new Scripter(server)
        {
            Options = new ScriptingOptions(options)
            {
                ScriptBatchTerminator = false,
                ToFileOnly = false,
                FileName = null
            }
        };
        return scripter.EnumScript(objects);
    }
}
