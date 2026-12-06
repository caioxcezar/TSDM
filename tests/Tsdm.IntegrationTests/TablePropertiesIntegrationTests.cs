using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class TablePropertiesIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG006_2_3_4_GeneralAndStorageMatchCatalogAndSpSpaceUsed(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblprops_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[Orders] (
                    [OrderId] int NOT NULL CONSTRAINT [PK_Orders] PRIMARY KEY CLUSTERED,
                    [CustomerName] nvarchar(200) NOT NULL,
                    [Payload] nvarchar(max) NULL
                ) WITH (DATA_COMPRESSION = PAGE);
                CREATE NONCLUSTERED INDEX [IX_Orders_CustomerName] ON [dbo].[Orders] ([CustomerName]);
                INSERT INTO [dbo].[Orders] ([OrderId], [CustomerName], [Payload])
                SELECT n, CONCAT(N'Customer ', n), REPLICATE(N'X', 400)
                FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12),(13),(14),(15),(16),(17),(18),(19),(20)) AS v(n);
                """, _ => { }, token);

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "Orders", token);
            await using var session = taskSession.Connection;

            Assert.True(taskSession.CanAlter);

            // DLG-006 #2: General facts
            var general = await session.LoadGeneralAsync(token);
            Assert.Equal(dbName, general.Database);
            Assert.False(string.IsNullOrWhiteSpace(general.Server));
            Assert.False(string.IsNullOrWhiteSpace(general.User));
            Assert.NotNull(general.CreatedDate);
            Assert.Equal("Orders", general.Name);
            Assert.Equal("dbo", general.Schema);
            Assert.False(general.IsSystemObject);
            Assert.True(general.AnsiNulls);
            Assert.True(general.QuotedIdentifier);
            Assert.Equal("TABLE", general.LockEscalation);
            Assert.False(general.IsReplicated);

            // DLG-006 #3 & #4: Storage matches sp_spaceused, compression type, and filegroup
            var storage = await session.LoadStorageAsync(token);
            Assert.False(storage.IsPartitioned);
            Assert.Equal("Page", TablePropertiesModel.FormatCompressionType(storage.CompressionType));
            Assert.Equal("PRIMARY", storage.Filegroup);
            Assert.Equal("PRIMARY", storage.TextFilegroup);
            Assert.Equal(20L, storage.RowCount);
            Assert.True(storage.DataSpaceKb > 0);
            Assert.True(storage.IndexSpaceKb > 0);
            Assert.Null(storage.PartitionColumn);
            Assert.Null(storage.PartitionScheme);
            Assert.Null(storage.NumberOfPartitions);

            // Compare against sp_spaceused
            var (spRows, spDataKb, spIndexKb) = await QuerySpSpaceUsedAsync(port, dbName, "dbo.Orders", token);
            Assert.Equal(spRows, storage.RowCount);
            Assert.True(Math.Abs(storage.DataSpaceKb - spDataKb) <= 8, $"DataSpaceKb {storage.DataSpaceKb} vs sp_spaceused {spDataKb}");
            Assert.True(Math.Abs(storage.IndexSpaceKb - spIndexKb) <= 8, $"IndexSpaceKb {storage.IndexSpaceKb} vs sp_spaceused {spIndexKb}");

            // Edit Lock Escalation and verify round-trip
            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);
            generalModel.LockEscalation = TablePropertiesGeneralModel.LockEscalationAuto;
            await session.ApplyBatchesAsync(generalModel.BuildBatches(), token);

            var reloaded = await session.LoadGeneralAsync(token);
            Assert.Equal("AUTO", reloaded.LockEscalation);
        }
        finally
        {
            await DropDatabaseQuietlyAsync(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG006_5_PartitionedTablePopulatesPartitioningAndCompressionListsAndDroppedTableThrows(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblpart_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE PARTITION FUNCTION [pf_OrderYear] (int) AS RANGE RIGHT FOR VALUES (2024, 2025);
                CREATE PARTITION SCHEME [ps_OrderYear] AS PARTITION [pf_OrderYear] ALL TO ([PRIMARY]);
                CREATE TABLE [dbo].[PartitionedOrders] (
                    [OrderYear] int NOT NULL,
                    [OrderId] int NOT NULL,
                    CONSTRAINT [PK_PartitionedOrders] PRIMARY KEY CLUSTERED ([OrderYear], [OrderId])
                ) ON [ps_OrderYear]([OrderYear]);
                ALTER TABLE [dbo].[PartitionedOrders] REBUILD PARTITION = 1 WITH (DATA_COMPRESSION = PAGE);
                ALTER TABLE [dbo].[PartitionedOrders] REBUILD PARTITION = 2 WITH (DATA_COMPRESSION = ROW);
                INSERT INTO [dbo].[PartitionedOrders] VALUES (2023, 1), (2024, 2), (2025, 3);
                """, _ => { }, token);

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "PartitionedOrders", token);
            await using var session = taskSession.Connection;

            var storage = await session.LoadStorageAsync(token);
            Assert.True(storage.IsPartitioned);
            Assert.Null(storage.CompressionType);
            Assert.Null(storage.Filegroup);
            Assert.Equal("OrderYear", storage.PartitionColumn);
            Assert.Equal("ps_OrderYear", storage.PartitionScheme);
            Assert.Equal(3, storage.NumberOfPartitions);
            Assert.Equal([1], storage.PageCompressedPartitions);
            Assert.Equal([2], storage.RowCompressedPartitions);
            Assert.Equal([3], storage.UncompressedPartitions);
            Assert.Equal(3L, storage.RowCount);

            // DLG-006 §7.5: dropped table fails with error
            await admin.ExecuteAsync($"USE [{dbName}]; DROP TABLE [dbo].[PartitionedOrders];", _ => { }, token);
            await Assert.ThrowsAsync<InvalidOperationException>(() => session.LoadGeneralAsync(token));
        }
        finally
        {
            await DropDatabaseQuietlyAsync(admin, dbName);
        }
    }

    private static async Task<(long Rows, long DataKb, long IndexKb)> QuerySpSpaceUsedAsync(
        int port,
        string dbName,
        string qualifiedTable,
        CancellationToken cancellationToken)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD")!;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true,
            Database = dbName
        };
        await using var conn = await SqlConnections.OpenAsync(profile, password, cancellationToken, pooled: false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"EXEC sys.sp_spaceused N'{qualifiedTable}';";
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        Assert.True(await reader.ReadAsync(cancellationToken));

        var rows = long.Parse(reader.GetString(reader.GetOrdinal("rows")).Trim(), CultureInfo.InvariantCulture);
        var dataKb = ParseKb(reader.GetString(reader.GetOrdinal("data")));
        var indexKb = ParseKb(reader.GetString(reader.GetOrdinal("index_size")));
        return (rows, dataKb, indexKb);
    }

    private static long ParseKb(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.EndsWith("KB", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^2].Trim();
        return long.Parse(trimmed, CultureInfo.InvariantCulture);
    }

    private static async Task DropDatabaseQuietlyAsync(IQuerySession admin, string dbName)
    {
        try
        {
            await admin.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync($"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """, _ => { }, CancellationToken.None);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
