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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG006_6_ExtendedPropertiesAddUpdateDropAndNoOpRoundTrip(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblext_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[Customers] (
                    [CustomerId] int NOT NULL CONSTRAINT [PK_Customers] PRIMARY KEY CLUSTERED,
                    [Name] nvarchar(100) NOT NULL
                );
                """, _ => { }, token);

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "Customers", token);
            await using var session = taskSession.Connection;

            var general = await session.LoadGeneralAsync(token);
            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);

            var extData = await session.LoadExtendedPropertiesAsync(token);
            Assert.Equal(dbName, extData.Database);
            Assert.Equal("dbo", extData.Schema);
            Assert.Equal("Customers", extData.TableName);
            Assert.Empty(extData.Properties);

            // DLG-006 #8: no changes -> empty batches
            var extModel = new TablePropertiesExtendedPropertiesModel();
            extModel.Load(extData);
            Assert.Empty(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel));

            // DLG-006 #6: add extended property -> Script shows sp_addextendedproperty and OK stores it
            var firstNewRow = extModel.Rows[^1];
            firstNewRow.Name = "MS_Description";
            firstNewRow.Value = "Customer's primary records";
            var addBatches = TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel);
            var addScript = TablePropertiesModel.FormatScript(addBatches);
            Assert.NotNull(addScript);
            Assert.Contains("sp_addextendedproperty", addScript, StringComparison.Ordinal);

            await session.ApplyBatchesAsync(addBatches, token);

            var afterAdd = await session.LoadExtendedPropertiesAsync(token);
            var addedProp = Assert.Single(afterAdd.Properties);
            Assert.Equal("MS_Description", addedProp.Name);
            Assert.Equal("Customer's primary records", addedProp.Value);

            // Update existing + add second property
            extModel.Load(afterAdd);
            extModel.Rows[0].Value = "Updated customer records";
            var secondNewRow = extModel.Rows[^1];
            secondNewRow.Name = "Owner";
            secondNewRow.Value = "SalesOps";
            await session.ApplyBatchesAsync(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel), token);

            var afterUpdate = await session.LoadExtendedPropertiesAsync(token);
            Assert.Equal(2, afterUpdate.Properties.Count);
            Assert.Contains(afterUpdate.Properties, p => p.Name == "MS_Description" && p.Value == "Updated customer records");
            Assert.Contains(afterUpdate.Properties, p => p.Name == "Owner" && p.Value == "SalesOps");

            // Delete one property
            extModel.Load(afterUpdate);
            extModel.SelectedRow = extModel.Rows.Single(r => r.Name == "Owner");
            Assert.True(extModel.DeleteSelected());
            await session.ApplyBatchesAsync(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel), token);

            var afterDrop = await session.LoadExtendedPropertiesAsync(token);
            var remaining = Assert.Single(afterDrop.Properties);
            Assert.Equal("MS_Description", remaining.Name);

            // Pre-existing 4,000-byte ASCII varchar(4000) extended property loads cleanly,
            // passes zero-edit validation, and allows unrelated edits.
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                DECLARE @v varchar(4000) = REPLICATE('A', 4000);
                EXEC sys.sp_addextendedproperty
                    @name = N'LongAscii',
                    @value = @v,
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'Customers';
                """, _ => { }, token);

            var withLongAscii = await session.LoadExtendedPropertiesAsync(token);
            extModel.Load(withLongAscii);
            Assert.Contains(withLongAscii.Properties, p => p.Name == "LongAscii" && p.Value.Length == 4000);
            Assert.Null(extModel.Validate(k => k));
            Assert.Empty(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel));

            // Unrelated Lock Escalation edit succeeds without touching LongAscii
            generalModel.LockEscalation = TablePropertiesGeneralModel.LockEscalationAuto;
            Assert.Null(extModel.Validate(k => k));
            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: extModel, cancellationToken: token);
            Assert.False(generalModel.HasChanges);
            Assert.Equal("AUTO", (await session.LoadGeneralAsync(token)).LockEscalation);

            // Saved single-space extended property loads cleanly, passes zero-edit validation,
            // is preserved during unrelated edits, and updates its value while keeping the space name.
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                EXEC sys.sp_addextendedproperty
                    @name = N' ',
                    @value = N'SpaceInitial',
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'Customers';
                """, _ => { }, token);

            var withSpaceProp = await session.LoadExtendedPropertiesAsync(token);
            extModel.Load(withSpaceProp);
            Assert.Contains(withSpaceProp.Properties, p => p.Name == " " && p.Value == "SpaceInitial");
            Assert.False(extModel.HasChanges);
            Assert.Null(extModel.Validate(k => k));
            Assert.Empty(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel));

            var spaceRow = extModel.Rows.Single(r => r.Name == " ");
            spaceRow.Value = "SpaceUpdated";
            Assert.Null(extModel.Validate(k => k));
            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: extModel, cancellationToken: token);

            var afterSpaceUpdate = await session.LoadExtendedPropertiesAsync(token);
            Assert.Contains(afterSpaceUpdate.Properties, p => p.Name == " " && p.Value == "SpaceUpdated");
        }
        finally
        {
            await DropDatabaseQuietlyAsync(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417, "Latin1_General_100_CS_AS", "Status", "status", true)]
    [InlineData(15422, "Latin1_General_100_CS_AS", "Status", "status", true)]
    [InlineData(15425, "Latin1_General_100_CS_AS", "Status", "status", true)]
    [InlineData(15417, "Turkish_100_CI_AS", "I", "i", false)]
    [InlineData(15422, "Turkish_100_CI_AS", "I", "i", false)]
    [InlineData(15425, "Turkish_100_CI_AS", "I", "i", false)]
    public async Task DLG006_ExtendedPropertiesCollationDistinctNamesAllowAddReopenAndIndependentUpdates(
        int port,
        string collation,
        string firstName,
        string secondName,
        bool expectedCaseSensitive)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblextcol_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}] COLLATE {collation};", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[Items] (
                    [ItemId] int NOT NULL CONSTRAINT [PK_Items] PRIMARY KEY CLUSTERED
                );
                EXEC sys.sp_addextendedproperty
                    @name = N'{firstName}',
                    @value = N'FirstInitial',
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'Items';
                """, _ => { }, token);

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "Items", token);
            await using var session = taskSession.Connection;

            var general = await session.LoadGeneralAsync(token);
            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);

            var extData = await session.LoadExtendedPropertiesAsync(token);
            Assert.Equal(expectedCaseSensitive, extData.IsCaseSensitive);
            Assert.Equal(collation, extData.CollationName, ignoreCase: true);
            var initialProp = Assert.Single(extData.Properties);
            Assert.Equal(firstName, initialProp.Name);

            // Adding the second distinct name under this catalog collation succeeds in both Script and OK
            var extModel = new TablePropertiesExtendedPropertiesModel();
            extModel.Load(extData);
            var newRow = extModel.Rows[^1];
            newRow.Name = secondName;
            newRow.Value = "SecondInitial";
            Assert.Null(extModel.Validate(k => k));

            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: extModel, cancellationToken: token);

            // Reopening with both properties present loads cleanly with no changes (DLG-006 #8)
            var reloaded = await session.LoadExtendedPropertiesAsync(token);
            Assert.Equal(2, reloaded.Properties.Count);
            Assert.Contains(reloaded.Properties, p => p.Name == firstName && p.Value == "FirstInitial");
            Assert.Contains(reloaded.Properties, p => p.Name == secondName && p.Value == "SecondInitial");

            var reopenedModel = new TablePropertiesExtendedPropertiesModel();
            reopenedModel.Load(reloaded);
            Assert.False(reopenedModel.HasChanges);
            Assert.Null(reopenedModel.Validate(k => k));
            Assert.Empty(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: reopenedModel));

            // Update first property independently
            reopenedModel.Rows.Single(r => r.Name == firstName).Value = "FirstUpdated";
            Assert.Null(reopenedModel.Validate(k => k));
            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: reopenedModel, cancellationToken: token);

            var afterFirstUpdate = await session.LoadExtendedPropertiesAsync(token);
            Assert.Contains(afterFirstUpdate.Properties, p => p.Name == firstName && p.Value == "FirstUpdated");
            Assert.Contains(afterFirstUpdate.Properties, p => p.Name == secondName && p.Value == "SecondInitial");

            // Update second property independently
            reopenedModel.Load(afterFirstUpdate);
            reopenedModel.Rows.Single(r => r.Name == secondName).Value = "SecondUpdated";
            Assert.Null(reopenedModel.Validate(k => k));
            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: reopenedModel, cancellationToken: token);

            var afterSecondUpdate = await session.LoadExtendedPropertiesAsync(token);
            Assert.Contains(afterSecondUpdate.Properties, p => p.Name == firstName && p.Value == "FirstUpdated");
            Assert.Contains(afterSecondUpdate.Properties, p => p.Name == secondName && p.Value == "SecondUpdated");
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
    public async Task DLG006_ExtendedPropertiesDuplicateValidationMatchesServerForBin2TrailingSpaceAndContainedCatalogCollation(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var binDbName = $"tsdm_tblextbin2_{Guid.NewGuid():N}";
        var containedDbName = $"tsdm_tblextcont_{Guid.NewGuid():N}";

        try
        {
            // 1. Latin1_General_100_BIN2 database: 'Owner' and 'Owner ' collide in SQL Server (error 15233).
            await admin.ExecuteAsync($"CREATE DATABASE [{binDbName}] COLLATE Latin1_General_100_BIN2;", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{binDbName}];
                CREATE TABLE [dbo].[Items] (
                    [ItemId] int NOT NULL CONSTRAINT [PK_Items] PRIMARY KEY CLUSTERED
                );
                EXEC sys.sp_addextendedproperty
                    @name = N'Owner',
                    @value = N'Initial',
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'Items';
                """, _ => { }, token);

            var binTaskSession = await explorer.OpenTablePropertiesSessionAsync(binDbName, "dbo", "Items", token);
            await using (var binSession = binTaskSession.Connection)
            {
                var binExt = await binSession.LoadExtendedPropertiesAsync(token);
                Assert.True(binExt.IsCaseSensitive);
                Assert.Equal("Latin1_General_100_BIN2", binExt.CollationName, ignoreCase: true);

                var binModel = new TablePropertiesExtendedPropertiesModel();
                binModel.Load(binExt);
                var dupTrailingSpace = binModel.Rows[^1];
                dupTrailingSpace.Name = "Owner ";
                dupTrailingSpace.Value = "ShouldBeRejected";
                Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", binModel.Validate(k => k)?.Message);
                Assert.Equal(
                    "TablePropertiesExtendedPropertyDuplicateName",
                    (await binModel.ValidateDuplicatesOnServerAsync(binSession, k => k, token))?.Message);

                // Confirm SQL Server itself rejects 'Owner ' with error 15233.
                var sqlError = await Assert.ThrowsAsync<SqlException>(() => binSession.ApplyBatchesAsync(
                [
                    $"USE [{binDbName}];",
                    "EXEC sys.sp_addextendedproperty @name=N'Owner ', @value=N'ShouldBeRejected', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Items';"
                ], token));
                Assert.Equal(15233, sqlError.Number);
            }

            // 2. Partially contained database with Turkish_100_CI_AS data collation:
            //    sys.extended_properties.name uses Latin1_General_100_CI_AS_KS_WS_SC, so 'I' and 'i' collide (error 15233).
            await admin.ExecuteAsync("""
                EXEC sp_configure 'contained database authentication', 1;
                RECONFIGURE;
                """, _ => { }, token);
            await admin.ExecuteAsync(
                $"CREATE DATABASE [{containedDbName}] CONTAINMENT = PARTIAL COLLATE Turkish_100_CI_AS;",
                _ => { },
                token);
            await admin.ExecuteAsync($"""
                USE [{containedDbName}];
                CREATE TABLE [dbo].[Items] (
                    [ItemId] int NOT NULL CONSTRAINT [PK_Items] PRIMARY KEY CLUSTERED
                );
                EXEC sys.sp_addextendedproperty
                    @name = N'I',
                    @value = N'Upper',
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'Items';
                """, _ => { }, token);

            var containedTaskSession = await explorer.OpenTablePropertiesSessionAsync(containedDbName, "dbo", "Items", token);
            await using (var containedSession = containedTaskSession.Connection)
            {
                var containedExt = await containedSession.LoadExtendedPropertiesAsync(token);
                Assert.False(containedExt.IsCaseSensitive);
                Assert.Equal("Latin1_General_100_CI_AS_KS_WS_SC", containedExt.CollationName, ignoreCase: true);

                var containedModel = new TablePropertiesExtendedPropertiesModel();
                containedModel.Load(containedExt);
                var dupLowerI = containedModel.Rows[^1];
                dupLowerI.Name = "i";
                dupLowerI.Value = "ShouldBeRejected";
                Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", containedModel.Validate(k => k)?.Message);
                Assert.Equal(
                    "TablePropertiesExtendedPropertyDuplicateName",
                    (await containedModel.ValidateDuplicatesOnServerAsync(containedSession, k => k, token))?.Message);

                // Confirm SQL Server itself rejects 'i' with error 15233.
                var sqlError = await Assert.ThrowsAsync<SqlException>(() => containedSession.ApplyBatchesAsync(
                [
                    $"USE [{containedDbName}];",
                    "EXEC sys.sp_addextendedproperty @name=N'i', @value=N'ShouldBeRejected', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Items';"
                ], token));
                Assert.Equal(15233, sqlError.Number);
            }
        }
        finally
        {
            await DropDatabaseQuietlyAsync(admin, binDbName);
            await DropDatabaseQuietlyAsync(admin, containedDbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG006_6_ExtendedPropertiesCatalogDuplicateValidationBothDirectionsAndSingleSpaceNameRoundTrip(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblextcat_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync(
                $"CREATE DATABASE [{dbName}] COLLATE SQL_Latin1_General_CP1_CI_AS;",
                _ => { },
                token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[Items] (
                    [ItemId] int NOT NULL CONSTRAINT [PK_Items] PRIMARY KEY CLUSTERED
                );
                """, _ => { }, token);

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "Items", token);
            await using var session = taskSession.Connection;

            var general = await session.LoadGeneralAsync(token);
            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);

            var extData = await session.LoadExtendedPropertiesAsync(token);
            var extModel = new TablePropertiesExtendedPropertiesModel();
            extModel.Load(extData);

            // 1. Add U+2010, U+2011 (equated by Linux ICU, distinct in SQL_Latin1_General_CP1_CI_AS),
            //    'XY', and single-space ' '.
            var hyphenRow = extModel.Rows[^1];
            hyphenRow.Name = "X\u2010Y";
            hyphenRow.Value = "Hyphen";

            var nonBreakingHyphenRow = extModel.Rows[^1];
            nonBreakingHyphenRow.Name = "X\u2011Y";
            nonBreakingHyphenRow.Value = "NonBreakingHyphen";

            var baseRow = extModel.Rows[^1];
            baseRow.Name = "XY";
            baseRow.Value = "Base";

            var spaceRow = extModel.Rows[^1];
            spaceRow.Name = " ";
            spaceRow.Value = "SpaceInitial";

            Assert.Null(extModel.Validate(k => k, checkDuplicates: false));
            Assert.Null(await extModel.ValidateDuplicatesOnServerAsync(session, k => k, token));

            var script = TablePropertiesModel.FormatScript(
                TablePropertiesModel.BuildBatches(generalModel, extendedProperties: extModel));
            Assert.NotNull(script);
            Assert.Contains("sp_addextendedproperty @name=N'X\u2010Y'", script, StringComparison.Ordinal);
            Assert.Contains("sp_addextendedproperty @name=N'X\u2011Y'", script, StringComparison.Ordinal);
            Assert.Contains("sp_addextendedproperty @name=N' ', @value=N'SpaceInitial'", script, StringComparison.Ordinal);

            await TablePropertiesModel.ApplyAsync(session, generalModel, extendedProperties: extModel, cancellationToken: token);

            // Reopen and verify all four properties persisted cleanly with zero changes.
            var reloaded = await session.LoadExtendedPropertiesAsync(token);
            Assert.Equal(4, reloaded.Properties.Count);
            Assert.Contains(reloaded.Properties, p => p.Name == "X\u2010Y" && p.Value == "Hyphen");
            Assert.Contains(reloaded.Properties, p => p.Name == "X\u2011Y" && p.Value == "NonBreakingHyphen");
            Assert.Contains(reloaded.Properties, p => p.Name == "XY" && p.Value == "Base");
            Assert.Contains(reloaded.Properties, p => p.Name == " " && p.Value == "SpaceInitial");

            var reopenedModel = new TablePropertiesExtendedPropertiesModel();
            reopenedModel.Load(reloaded);
            Assert.False(reopenedModel.HasChanges);
            Assert.Null(reopenedModel.Validate(k => k, checkDuplicates: false));
            Assert.Null(await reopenedModel.ValidateDuplicatesOnServerAsync(session, k => k, token));
            Assert.Empty(TablePropertiesModel.BuildBatches(generalModel, extendedProperties: reopenedModel));

            // 2. Reverse direction: U+1E9E (XẞY) collides with XY in SQL_Latin1_General_CP1_CI_AS
            //    even though Linux ICU treats them as distinct.
            var sharpSRow = reopenedModel.Rows[^1];
            sharpSRow.Name = "X\u1E9EY";
            sharpSRow.Value = "ShouldBeRejected";

            Assert.Null(reopenedModel.Validate(k => k, checkDuplicates: false));
            var sharpSError = await reopenedModel.ValidateDuplicatesOnServerAsync(session, k => k, token);
            Assert.NotNull(sharpSError);
            Assert.Same(sharpSRow, sharpSError.Row);
            Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", sharpSError.Message);

            var sharpSSqlError = await Assert.ThrowsAsync<SqlException>(() => session.ApplyBatchesAsync(
            [
                $"USE [{dbName}];",
                "EXEC sys.sp_addextendedproperty @name=N'X\u1E9EY', @value=N'ShouldBeRejected', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Items';"
            ], token));
            Assert.Equal(15233, sharpSSqlError.Number);

            // 3. Two spaces '  ' collides with saved single-space ' ' on SQL Server.
            sharpSRow.Name = "  ";
            var twoSpaceError = await reopenedModel.ValidateDuplicatesOnServerAsync(session, k => k, token);
            Assert.NotNull(twoSpaceError);
            Assert.Same(sharpSRow, twoSpaceError.Row);
            Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", twoSpaceError.Message);

            var twoSpaceSqlError = await Assert.ThrowsAsync<SqlException>(() => session.ApplyBatchesAsync(
            [
                $"USE [{dbName}];",
                "EXEC sys.sp_addextendedproperty @name=N'  ', @value=N'ShouldBeRejected', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'Items';"
            ], token));
            Assert.Equal(15233, twoSpaceSqlError.Number);

            // 4. Concurrent addition after the dialog opened:
            //    Open a fresh empty table, add 'Owner' from a second session after loading the page,
            //    and confirm preflight catches both a single new 'Owner' row and multi-row ('Unrelated', 'Owner'),
            //    while still allowing a queued delete + differently-cased re-add of a previously loaded property.
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[ConcurrentItems] ([Id] int NOT NULL PRIMARY KEY);
                """, _ => { }, token);

            var concurrentTaskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "ConcurrentItems", token);
            await using var concurrentSession = concurrentTaskSession.Connection;

            var concurrentInitial = await concurrentSession.LoadExtendedPropertiesAsync(token);
            Assert.Empty(concurrentInitial.Properties);
            var concurrentModel = new TablePropertiesExtendedPropertiesModel();
            concurrentModel.Load(concurrentInitial);

            // Second session adds 'Owner' after the dialog already loaded the empty table.
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                EXEC sys.sp_addextendedproperty
                    @name = N'Owner',
                    @value = N'AddedBySecondSession',
                    @level0type = N'SCHEMA', @level0name = N'dbo',
                    @level1type = N'TABLE', @level1name = N'ConcurrentItems';
                """, _ => { }, token);

            // Single new row 'Owner' must be caught by server preflight (not skipped when names.Length == 1).
            var singleConcurrentRow = concurrentModel.Rows[^1];
            singleConcurrentRow.Name = "Owner";
            singleConcurrentRow.Value = "FirstSession";
            var singleConcurrentError = await concurrentModel.ValidateDuplicatesOnServerAsync(concurrentSession, k => k, token);
            Assert.NotNull(singleConcurrentError);
            Assert.Same(singleConcurrentRow, singleConcurrentError.Row);
            Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", singleConcurrentError.Message);

            // Multi-row ('Unrelated', 'Owner') must flag the 'Owner' row against the live table catalog.
            singleConcurrentRow.Name = "Unrelated";
            singleConcurrentRow.Value = "Safe";
            var secondConcurrentRow = concurrentModel.Rows[^1];
            secondConcurrentRow.Name = "Owner";
            secondConcurrentRow.Value = "CollidesWithCatalog";
            var multiConcurrentError = await concurrentModel.ValidateDuplicatesOnServerAsync(concurrentSession, k => k, token);
            Assert.NotNull(multiConcurrentError);
            Assert.Same(secondConcurrentRow, multiConcurrentError.Row);
            Assert.Equal("TablePropertiesExtendedPropertyDuplicateName", multiConcurrentError.Message);

            // Reloading so 'Owner' is loaded, deleting 'Owner', and re-adding 'owner' (different case)
            // must pass preflight because 'Owner' is queued for deletion before 'owner' is added.
            concurrentModel.Load(await concurrentSession.LoadExtendedPropertiesAsync(token));
            concurrentModel.SelectedRow = concurrentModel.Rows[0];
            Assert.True(concurrentModel.DeleteSelected());
            var renamedRow = concurrentModel.Rows[^1];
            renamedRow.Name = "owner";
            renamedRow.Value = "ReplacedCase";
            Assert.Null(await concurrentModel.ValidateDuplicatesOnServerAsync(concurrentSession, k => k, token));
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
    public async Task DLG006_MemoryOptimizedTableReportsReadOnlyChangeTrackingAndExtendedProperties(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblmem_{Guid.NewGuid():N}";

        try
        {
            List<BatchEvent> setupEvents = [];
            var setup1 = await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", setupEvents.Add, token);
            Assert.True(setup1.Outcome == BatchOutcome.Succeeded, string.Join(" | ", setupEvents));

            setupEvents.Clear();
            var setup2 = await admin.ExecuteAsync($"""
                DECLARE @dataPath nvarchar(512) = CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath'));
                IF RIGHT(@dataPath, 1) NOT IN (N'/', N'\')
                    SET @dataPath = @dataPath + N'/';
                DECLARE @memFile nvarchar(1024) = @dataPath + N'{dbName}_mem';
                DECLARE @addFileSql nvarchar(max) = N'ALTER DATABASE [{dbName}] ADD FILE (NAME = N''{dbName}_mem'', FILENAME = N''' + REPLACE(@memFile, N'''', N'''''') + N''') TO FILEGROUP [mem_fg];';
                ALTER DATABASE [{dbName}] ADD FILEGROUP [mem_fg] CONTAINS MEMORY_OPTIMIZED_DATA;
                EXEC(@addFileSql);
                ALTER DATABASE [{dbName}] SET CHANGE_TRACKING = ON (CHANGE_RETENTION = 2 DAYS, AUTO_CLEANUP = ON);
                """, setupEvents.Add, token);
            Assert.True(setup2.Outcome == BatchOutcome.Succeeded, string.Join(" | ", setupEvents));

            setupEvents.Clear();
            var setup3 = await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[MemItems] (
                    [ItemId] int NOT NULL PRIMARY KEY NONCLUSTERED
                ) WITH (MEMORY_OPTIMIZED = ON, DURABILITY = SCHEMA_AND_DATA);
                """, setupEvents.Add, token);
            Assert.True(setup3.Outcome == BatchOutcome.Succeeded, string.Join(" | ", setupEvents));

            var taskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "MemItems", token);
            await using var session = taskSession.Connection;

            var ct = await session.LoadChangeTrackingAsync(token);
            Assert.True(ct.IsDatabaseEnabled);
            Assert.True(ct.HasPrimaryKey);
            Assert.False(ct.IsEnabled);
            Assert.True(ct.IsMemoryOptimized);

            var ctModel = new TablePropertiesChangeTrackingModel();
            ctModel.Load(ct);
            Assert.False(ctModel.CanEdit);
            Assert.All(
                TablePropertiesModel.BuildChangeTrackingEntries(ctModel, k => k),
                e => Assert.Equal(PropertyEditorKind.ReadOnly, e.Editor));

            var ext = await session.LoadExtendedPropertiesAsync(token);
            Assert.True(ext.IsMemoryOptimized);
            Assert.Empty(ext.Properties);

            var extModel = new TablePropertiesExtendedPropertiesModel();
            extModel.Load(ext);
            Assert.True(extModel.IsReadOnly);
            Assert.Empty(extModel.Rows);
            Assert.False(extModel.CanDeleteSelected);
            Assert.False(extModel.HasChanges);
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
    public async Task DLG006_ChangeTrackingAvailabilityAndRoundTrip(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_tblct_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[WithPk] (
                    [Id] int NOT NULL CONSTRAINT [PK_WithPk] PRIMARY KEY CLUSTERED,
                    [Label] nvarchar(50) NOT NULL
                );
                CREATE TABLE [dbo].[NoPk] (
                    [Id] int NOT NULL,
                    [Label] nvarchar(50) NOT NULL
                );
                """, _ => { }, token);

            // DB change tracking disabled -> table change tracking unavailable
            var pkTaskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "WithPk", token);
            await using var pkSession = pkTaskSession.Connection;

            var ctBeforeDb = await pkSession.LoadChangeTrackingAsync(token);
            Assert.False(ctBeforeDb.IsDatabaseEnabled);
            Assert.True(ctBeforeDb.HasPrimaryKey);
            Assert.False(ctBeforeDb.IsEnabled);

            // Enable change tracking on database
            await admin.ExecuteAsync(
                $"ALTER DATABASE [{dbName}] SET CHANGE_TRACKING = ON (CHANGE_RETENTION = 2 DAYS, AUTO_CLEANUP = ON);",
                _ => { },
                token);

            // Table without PK cannot enable change tracking
            var noPkTaskSession = await explorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "NoPk", token);
            await using var noPkSession = noPkTaskSession.Connection;
            var noPkCt = await noPkSession.LoadChangeTrackingAsync(token);
            Assert.True(noPkCt.IsDatabaseEnabled);
            Assert.False(noPkCt.HasPrimaryKey);
            Assert.False(noPkCt.IsEnabled);

            // Table with PK can enable, toggle TrackColumnsUpdated, and disable
            var general = await pkSession.LoadGeneralAsync(token);
            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);

            var ctReady = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctReady.IsDatabaseEnabled);
            Assert.True(ctReady.HasPrimaryKey);
            Assert.False(ctReady.IsEnabled);

            var ctModel = new TablePropertiesChangeTrackingModel();
            ctModel.Load(ctReady);
            ctModel.IsEnabled = true;
            await pkSession.ApplyBatchesAsync(TablePropertiesModel.BuildBatches(generalModel, changeTracking: ctModel), token);

            var ctEnabled = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctEnabled.IsEnabled);
            Assert.False(ctEnabled.TrackColumnsUpdated);

            // Toggle TrackColumnsUpdated -> ON while ENABLE CHANGE_TRACKING is blocked by a DDL trigger:
            // 1. Standalone failure rolls back DISABLE + ENABLE atomically and restores XACT_ABORT OFF.
            // 2. Running the generated reset script inside an existing outer transaction rolls back only
            //    to the savepoint, leaving the outer transaction open, committable, and XACT_ABORT unchanged.
            await admin.ExecuteAsync($"""
                USE [{dbName}];
                CREATE TABLE [dbo].[OuterTxWork] ([Id] int NOT NULL PRIMARY KEY);
                EXEC(N'CREATE TRIGGER [tr_BlockEnableChangeTracking]
                ON DATABASE
                FOR ALTER_TABLE
                AS
                BEGIN
                    IF EVENTDATA().value(''(/EVENT_INSTANCE/TSQLCommand/CommandText)[1]'', ''nvarchar(max)'') LIKE N''%ENABLE CHANGE_TRACKING%''
                    BEGIN
                        RAISERROR(N''Simulated ENABLE CHANGE_TRACKING failure.'', 16, 1);
                    END
                END;');
                """, _ => { }, token);

            ctModel.Load(ctEnabled);
            ctModel.TrackColumnsUpdated = true;

            await Assert.ThrowsAsync<SqlException>(() =>
                TablePropertiesModel.ApplyAsync(pkSession, generalModel, changeTracking: ctModel, cancellationToken: token));

            // Change Tracking stayed enabled with TrackColumnsUpdated = false on SQL Server
            var ctAfterFailedReset = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctAfterFailedReset.IsEnabled);
            Assert.False(ctAfterFailedReset.TrackColumnsUpdated);
            Assert.True(ctModel.Initial!.IsEnabled);
            Assert.False(ctModel.Initial.TrackColumnsUpdated);
            Assert.True(ctModel.HasChanges);

            // Verify generated reset batch preserves an existing outer transaction and does not leak XACT_ABORT
            var resetBatch = Assert.Single(ctModel.BuildStatements("dbo", "WithPk"));
            List<BatchEvent> outerTxEvents = [];
            var outerTxOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT OFF;
                BEGIN TRANSACTION;
                INSERT INTO [dbo].[OuterTxWork] ([Id]) VALUES (1);
                BEGIN TRY
                    {resetBatch}
                END TRY
                BEGIN CATCH
                    -- Expected failure from tr_BlockEnableChangeTracking; outer transaction must remain intact.
                END CATCH;
                DECLARE @tc int = @@TRANCOUNT;
                DECLARE @xs int = XACT_STATE();
                DECLARE @xa int = CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
                IF @tc > 0 AND @xs = 1
                    COMMIT TRANSACTION;
                SELECT @tc, @xs, @xa, COUNT(*) FROM [dbo].[OuterTxWork];
                """, outerTxEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, outerTxOutcome.Outcome);

            var observed = Assert.Single(outerTxEvents.OfType<BatchEvent.Row>());
            Assert.Equal(["1", "1", "0", "1"], observed.Cells);

            // Change Tracking remained enabled with TrackColumnsUpdated = false after savepoint rollback
            var ctAfterOuterTxFailure = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctAfterOuterTxFailure.IsEnabled);
            Assert.False(ctAfterOuterTxFailure.TrackColumnsUpdated);

            // Verify generated reset batch ALSO preserves an existing outer transaction when XACT_ABORT is ON:
            // savepoint rolls back only the failed reset, XACT_STATE() stays 1 (committable), XACT_ABORT stays ON,
            // and the unrelated insert commits cleanly.
            List<BatchEvent> outerTxAbortOnEvents = [];
            var outerTxAbortOnOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                INSERT INTO [dbo].[OuterTxWork] ([Id]) VALUES (2);
                BEGIN TRY
                    {resetBatch}
                END TRY
                BEGIN CATCH
                    -- Expected failure from tr_BlockEnableChangeTracking; outer transaction must remain intact.
                END CATCH;
                DECLARE @tc int = @@TRANCOUNT;
                DECLARE @xs int = XACT_STATE();
                DECLARE @xa int = CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
                IF @tc > 0 AND @xs = 1
                    COMMIT TRANSACTION;
                SET XACT_ABORT OFF;
                SELECT @tc, @xs, @xa, COUNT(*) FROM [dbo].[OuterTxWork];
                """, outerTxAbortOnEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, outerTxAbortOnOutcome.Outcome);

            var observedAbortOn = Assert.Single(outerTxAbortOnEvents.OfType<BatchEvent.Row>());
            Assert.Equal(["1", "1", "1", "2"], observedAbortOn.Cells);

            var ctAfterOuterTxAbortOnFailure = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctAfterOuterTxAbortOnFailure.IsEnabled);
            Assert.False(ctAfterOuterTxAbortOnFailure.TrackColumnsUpdated);

            // Standalone failure also restores XACT_ABORT OFF (no leaked connection option)
            List<BatchEvent> standaloneFailEvents = [];
            var standaloneFailOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT OFF;
                BEGIN TRY
                    {resetBatch}
                END TRY
                BEGIN CATCH
                    -- Expected failure from tr_BlockEnableChangeTracking.
                END CATCH;
                SELECT @@TRANCOUNT, CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
                """, standaloneFailEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, standaloneFailOutcome.Outcome);
            Assert.Equal(["0", "0"], Assert.Single(standaloneFailEvents.OfType<BatchEvent.Row>()).Cells);

            // Standalone failure with IMPLICIT_TRANSACTIONS ON also rolls back cleanly and preserves both options
            List<BatchEvent> implicitFailEvents = [];
            var implicitFailOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT OFF;
                SET IMPLICIT_TRANSACTIONS ON;
                BEGIN TRY
                    {resetBatch}
                END TRY
                BEGIN CATCH
                    -- Expected failure from tr_BlockEnableChangeTracking.
                END CATCH;
                DECLARE @tc int = @@TRANCOUNT;
                DECLARE @xa int = CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
                DECLARE @it int = CASE WHEN (@@OPTIONS & 2) = 2 THEN 1 ELSE 0 END;
                SET IMPLICIT_TRANSACTIONS OFF;
                SELECT @tc, @xa, @it;
                """, implicitFailEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, implicitFailOutcome.Outcome);
            Assert.Equal(["0", "0", "1"], Assert.Single(implicitFailEvents.OfType<BatchEvent.Row>()).Cells);

            // Drop the trigger and verify standalone reset commits cleanly under IMPLICIT_TRANSACTIONS ON
            // (@@TRANCOUNT = 0, no uncommitted open transaction, original IMPLICIT_TRANSACTIONS and XACT_ABORT preserved)
            await admin.ExecuteAsync($"USE [{dbName}]; DROP TRIGGER [tr_BlockEnableChangeTracking] ON DATABASE;", _ => { }, token);
            List<BatchEvent> implicitOkEvents = [];
            var implicitOkOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT OFF;
                SET IMPLICIT_TRANSACTIONS ON;
                {resetBatch}
                DECLARE @tc int = @@TRANCOUNT;
                DECLARE @xa int = CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END;
                DECLARE @it int = CASE WHEN (@@OPTIONS & 2) = 2 THEN 1 ELSE 0 END;
                SET IMPLICIT_TRANSACTIONS OFF;
                SELECT @tc, @xa, @it;
                """, implicitOkEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, implicitOkOutcome.Outcome);
            Assert.Equal(["0", "0", "1"], Assert.Single(implicitOkEvents.OfType<BatchEvent.Row>()).Cells);

            var ctTrackOn = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctTrackOn.IsEnabled);
            Assert.True(ctTrackOn.TrackColumnsUpdated);

            // Also verify standalone reset with default IMPLICIT_TRANSACTIONS OFF preserves XACT_ABORT OFF
            ctModel.Load(ctTrackOn);
            ctModel.TrackColumnsUpdated = false;
            var resetOffBatch = Assert.Single(ctModel.BuildStatements("dbo", "WithPk"));
            List<BatchEvent> standaloneOkEvents = [];
            var standaloneOkOutcome = await admin.ExecuteAsync($"""
                USE [{dbName}];
                SET XACT_ABORT OFF;
                SET IMPLICIT_TRANSACTIONS OFF;
                {resetOffBatch}
                SELECT @@TRANCOUNT, CASE WHEN (@@OPTIONS & 16384) = 16384 THEN 1 ELSE 0 END, CASE WHEN (@@OPTIONS & 2) = 2 THEN 1 ELSE 0 END;
                """, standaloneOkEvents.Add, token);
            Assert.Equal(BatchOutcome.Succeeded, standaloneOkOutcome.Outcome);
            Assert.Equal(["0", "0", "0"], Assert.Single(standaloneOkEvents.OfType<BatchEvent.Row>()).Cells);

            var ctTrackOffAfterStandalone = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctTrackOffAfterStandalone.IsEnabled);
            Assert.False(ctTrackOffAfterStandalone.TrackColumnsUpdated);

            // Toggle back to TrackColumnsUpdated = true via ApplyAsync so ApplyAsync success path is also verified
            ctModel.Load(ctTrackOffAfterStandalone);
            ctModel.TrackColumnsUpdated = true;
            await TablePropertiesModel.ApplyAsync(pkSession, generalModel, changeTracking: ctModel, cancellationToken: token);

            var ctTrackOnViaApply = await pkSession.LoadChangeTrackingAsync(token);
            Assert.True(ctTrackOnViaApply.IsEnabled);
            Assert.True(ctTrackOnViaApply.TrackColumnsUpdated);
            Assert.False(ctModel.HasChanges);

            // Disable change tracking
            ctModel.Load(ctTrackOnViaApply);
            ctModel.IsEnabled = false;
            await pkSession.ApplyBatchesAsync(TablePropertiesModel.BuildBatches(generalModel, changeTracking: ctModel), token);

            var ctDisabled = await pkSession.LoadChangeTrackingAsync(token);
            Assert.False(ctDisabled.IsEnabled);
            Assert.False(ctDisabled.TrackColumnsUpdated);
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
    public async Task DLG006_TableAlterOnlyLoginCanScriptAndSaveExtendedPropertyWithoutStoragePermissions(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var dbName = $"tsdm_tblalter_{suffix}";
        var loginName = $"tsdm_alter_user_{suffix}";
        var loginPassword = $"Tsdm!Alt9{suffix}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);
            await admin.ExecuteAsync($"""
                USE [master];
                CREATE LOGIN [{loginName}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = OFF;
                USE [{dbName}];
                CREATE TABLE [dbo].[Customers] (
                    [CustomerId] int NOT NULL CONSTRAINT [PK_Customers] PRIMARY KEY CLUSTERED,
                    [Name] nvarchar(100) NOT NULL
                );
                CREATE USER [{loginName}] FOR LOGIN [{loginName}];
                GRANT ALTER ON OBJECT::[dbo].[Customers] TO [{loginName}];
                """, _ => { }, token);

            var restrictedProfile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), loginName)
            {
                TrustServerCertificate = true,
                Database = dbName
            };
            await using var restrictedExplorer = await ObjectExplorerSession.OpenAsync(
                restrictedProfile,
                ct => SqlConnections.OpenAsync(restrictedProfile, loginPassword, ct, pooled: false),
                ct => SqlConnections.OpenAsync(restrictedProfile, loginPassword, ct, pooled: false),
                token);

            var taskSession = await restrictedExplorer.OpenTablePropertiesSessionAsync(dbName, "dbo", "Customers", token);
            await using var session = taskSession.Connection;

            Assert.True(taskSession.CanAlter);

            // General, Change Tracking, and Extended Properties all load with table-level ALTER alone,
            // while Storage requires database-level VIEW DATABASE STATE and remains lazy.
            var general = await session.LoadGeneralAsync(token);
            var ct = await session.LoadChangeTrackingAsync(token);
            var extData = await session.LoadExtendedPropertiesAsync(token);
            await Assert.ThrowsAsync<SqlException>(() => session.LoadStorageAsync(token));

            var generalModel = new TablePropertiesGeneralModel();
            generalModel.Load(general);
            var ctModel = new TablePropertiesChangeTrackingModel();
            ctModel.Load(ct);
            var extModel = new TablePropertiesExtendedPropertiesModel();
            extModel.Load(extData);

            var newRow = extModel.Rows[^1];
            newRow.Name = "MS_Description";
            newRow.Value = "Saved by table-level ALTER login";

            // Script succeeds without Storage
            var script = TablePropertiesModel.FormatScript(
                TablePropertiesModel.BuildBatches(generalModel, ctModel, extModel));
            Assert.NotNull(script);
            Assert.Contains("sp_addextendedproperty @name=N'MS_Description'", script, StringComparison.Ordinal);

            // OK (ApplyAsync) succeeds without Storage
            await TablePropertiesModel.ApplyAsync(session, generalModel, ctModel, extModel, cancellationToken: token);

            var reloaded = await session.LoadExtendedPropertiesAsync(token);
            var saved = Assert.Single(reloaded.Properties);
            Assert.Equal("MS_Description", saved.Name);
            Assert.Equal("Saved by table-level ALTER login", saved.Value);
        }
        finally
        {
            await DropDatabaseQuietlyAsync(admin, dbName);
            try
            {
                await admin.ExecuteAsync($"""
                    USE [master];
                    IF SUSER_ID(N'{loginName}') IS NOT NULL
                        DROP LOGIN [{loginName}];
                    """, _ => { }, token);
            }
            catch
            {
                // Best-effort cleanup.
            }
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
                USE [master];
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
