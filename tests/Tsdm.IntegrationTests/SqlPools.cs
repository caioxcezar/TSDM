using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.IntegrationTests;

/// <summary>Keeps <c>WITH ROLLBACK IMMEDIATE</c> from handing killed connections to parallel tests.</summary>
/// <remarks>Object Explorer metadata reads run <c>USE [db]</c> on pooled <c>sa</c> connections, which go
/// back to the shared pool still in that database. A <c>ROLLBACK IMMEDIATE</c> on the database kills
/// them while they sit idle, and a parallel test can draw one from the pool before the kill finishes
/// and fail with "the session is in the kill state" (error 596). Clearing the fixtures' Object Explorer
/// pools first closes those idle connections, so the kill only reaches connections the calling test
/// owns. Clearing afterwards is too late: the connection can be handed out while the ALTER is still
/// running. Only these pools are cleared, so tests that assert pool reuse on their own pools keep
/// working.</remarks>
internal static class SqlPools
{
    private static readonly int[] FixturePorts = [15417, 15422, 15425];

    public static void ClearBeforeRollbackImmediate()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        if (string.IsNullOrEmpty(password))
            return;
        foreach (int port in FixturePorts)
        {
            var profile = new ConnectionProfile(string.Create(CultureInfo.InvariantCulture, $"127.0.0.1,{port}"), "sa")
            {
                TrustServerCertificate = true
            };
            using var poolKey = new SqlConnection(SqlConnections.BuildOptions(profile, password, pooled: true).ConnectionString);
            SqlConnection.ClearPool(poolKey);
        }
    }
}
