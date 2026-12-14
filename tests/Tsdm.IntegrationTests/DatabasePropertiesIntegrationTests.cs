using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class DatabasePropertiesIntegrationTests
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
    public async Task DLG004_1_And_2_LoadGeneralAndFilesReturnsDocumentedDatabaseInfo(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenDatabasePropertiesSessionAsync("master", token);
        await using var session = taskSession.Connection;

        Assert.True(taskSession.CanAlter);

        var general = await session.LoadGeneralAsync(token);
        Assert.Equal("master", general.Name);
        Assert.Equal("Normal", general.Status);
        Assert.False(general.IsOffline);
        Assert.True(general.IsSystemDatabase);
        Assert.False(string.IsNullOrWhiteSpace(general.Owner));
        Assert.NotNull(general.DateCreated);
        Assert.True(general.SizeMb > 0m);
        Assert.NotNull(general.SpaceAvailableMb);
        Assert.False(string.IsNullOrWhiteSpace(general.CollationName));

        var files = await session.LoadFilesAsync(token);
        Assert.Equal("master", files.DatabaseName);
        Assert.True(files.IsOwnerReadOnly);
        Assert.True(files.Files.Count >= 2);
        Assert.Contains(files.Files, f => f.IsPrimaryData && f.FileType == DatabaseFileType.Data && !string.IsNullOrWhiteSpace(f.Path) && !string.IsNullOrWhiteSpace(f.FileName));
        Assert.Contains(files.Files, f => f.IsPrimaryLog && f.FileType == DatabaseFileType.Log && f.Filegroup is null);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG004_3_And_9_AddDataFileCreatesFileAndOfflineDatabaseLoadsGeneralOnly(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_dbprops_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);

            // DLG-004 #3: Add a secondary data file via DatabasePropertiesFilesModel + ApplyBatchesAsync
            var taskSession = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = taskSession.Connection)
            {
                var snapshot = await session.LoadFilesAsync(token);
                var model = new DatabasePropertiesFilesModel();
                model.Load(snapshot);

                var added = model.AddFile();
                added.LogicalName = $"{dbName}_data2";
                added.SizeMb = 8;

                Assert.Null(model.Validate());
                var batches = model.BuildBatches();
                var batch = Assert.Single(batches);
                Assert.Contains("ALTER DATABASE", batch, StringComparison.Ordinal);
                Assert.Contains("ADD FILE", batch, StringComparison.Ordinal);

                await session.ApplyBatchesAsync(batches, token);

                var reloaded = await session.LoadFilesAsync(token);
                Assert.Contains(reloaded.Files, f => string.Equals(f.LogicalName, $"{dbName}_data2", StringComparison.OrdinalIgnoreCase));
            }

            // DLG-004 #9: Take database offline and verify General still loads with IsOffline = true
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"ALTER DATABASE [{dbName}] SET OFFLINE WITH ROLLBACK IMMEDIATE;",
                _ => { },
                token);

            var offlineTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var offlineSession = offlineTask.Connection)
            {
                var general = await offlineSession.LoadGeneralAsync(token);
                Assert.Equal(dbName, general.Name);
                Assert.True(general.IsOffline);
                Assert.Equal("Offline", general.Status);
                Assert.Null(general.SpaceAvailableMb);
            }
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN IF (SELECT state_desc FROM sys.databases WHERE name = N'{dbName}') = 'OFFLINE' ALTER DATABASE [{dbName}] SET ONLINE; ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG004_5_6_7_OptionsLoadApplyRecoverySimpleAndToggleEditableOptions(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_dbopts_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);

            // DLG-004 #5 & #6: Load Options, change Recovery model to Simple, apply, and reopen to verify Simple.
            var firstTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = firstTask.Connection)
            {
                var snapshot = await session.LoadOptionsAsync(token);
                Assert.Equal(dbName, snapshot.DatabaseName);
                Assert.False(string.IsNullOrWhiteSpace(snapshot.Collation));
                Assert.Contains(snapshot.Collation, snapshot.Collations, StringComparer.Ordinal);
                Assert.Contains(snapshot.CompatibilityLevel, snapshot.CompatibilityLevels);
                Assert.NotEmpty(snapshot.Languages);

                var model = new DatabasePropertiesOptionsModel(key => key);
                model.Load(snapshot);
                Assert.False(model.HasChanges);
                Assert.Empty(model.BuildBatches());

                // Ensure starting from FULL so the change to SIMPLE is always scripted.
                if (!string.Equals(model.RecoveryModel, DatabasePropertiesOptionsModel.RecoveryFull, StringComparison.Ordinal))
                {
                    model.RecoveryModel = DatabasePropertiesOptionsModel.RecoveryFull;
                    await session.ApplyBatchesAsync(model.BuildBatches(), token);
                    model.Load(await session.LoadOptionsAsync(token));
                }

                model.RecoveryModel = DatabasePropertiesOptionsModel.RecoverySimple;
                var batches = model.BuildBatches();
                var batch = Assert.Single(batches);
                Assert.Equal($"ALTER DATABASE [{dbName}] SET RECOVERY SIMPLE WITH NO_WAIT;", batch);

                await session.ApplyBatchesAsync(batches, token);
            }

            // Reopen and verify Recovery model is Simple, then toggle editable options across categories.
            var secondTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = secondTask.Connection)
            {
                var reloaded = await session.LoadOptionsAsync(token);
                Assert.Equal(DatabasePropertiesOptionsModel.RecoverySimple, reloaded.RecoveryModel);

                var model = new DatabasePropertiesOptionsModel(key => key);
                model.Load(reloaded);

                string Toggle(string id) => model.Value(id) == "True" ? "False" : "True";

                model.SetValue(DatabaseOptionIds.AutoClose, Toggle(DatabaseOptionIds.AutoClose));
                model.SetValue(DatabaseOptionIds.AutoCreateIncrementalStatistics, Toggle(DatabaseOptionIds.AutoCreateIncrementalStatistics));
                model.SetValue(DatabaseOptionIds.AutoShrink, Toggle(DatabaseOptionIds.AutoShrink));
                model.SetValue(DatabaseOptionIds.AutoUpdateStatisticsAsync, Toggle(DatabaseOptionIds.AutoUpdateStatisticsAsync));
                model.SetValue(DatabaseOptionIds.AutoUpdateStatistics, Toggle(DatabaseOptionIds.AutoUpdateStatistics));
                model.SetValue(DatabaseOptionIds.CloseCursorOnCommit, Toggle(DatabaseOptionIds.CloseCursorOnCommit));
                model.SetValue(DatabaseOptionIds.DefaultCursor, Toggle(DatabaseOptionIds.DefaultCursor));
                model.SetValue(DatabaseOptionIds.AllowSnapshotIsolation, Toggle(DatabaseOptionIds.AllowSnapshotIsolation));
                model.SetValue(DatabaseOptionIds.AnsiNullDefault, Toggle(DatabaseOptionIds.AnsiNullDefault));
                model.SetValue(DatabaseOptionIds.AnsiNullsEnabled, Toggle(DatabaseOptionIds.AnsiNullsEnabled));
                model.SetValue(DatabaseOptionIds.AnsiPaddingEnabled, Toggle(DatabaseOptionIds.AnsiPaddingEnabled));
                model.SetValue(DatabaseOptionIds.AnsiWarningsEnabled, Toggle(DatabaseOptionIds.AnsiWarningsEnabled));
                model.SetValue(DatabaseOptionIds.ArithmeticAbortEnabled, Toggle(DatabaseOptionIds.ArithmeticAbortEnabled));
                model.SetValue(DatabaseOptionIds.ConcatenateNullYieldsNull, Toggle(DatabaseOptionIds.ConcatenateNullYieldsNull));
                model.SetValue(DatabaseOptionIds.DateCorrelationOptimization, Toggle(DatabaseOptionIds.DateCorrelationOptimization));
                model.SetValue(DatabaseOptionIds.DelayedDurability, "ALLOWED");
                model.SetValue(DatabaseOptionIds.ReadCommittedSnapshot, Toggle(DatabaseOptionIds.ReadCommittedSnapshot));
                model.SetValue(DatabaseOptionIds.NumericRoundAbort, Toggle(DatabaseOptionIds.NumericRoundAbort));
                model.SetValue(DatabaseOptionIds.Parameterization, "FORCED");
                model.SetValue(DatabaseOptionIds.QuotedIdentifiers, Toggle(DatabaseOptionIds.QuotedIdentifiers));
                model.SetValue(DatabaseOptionIds.RecursiveTriggers, Toggle(DatabaseOptionIds.RecursiveTriggers));
                model.SetValue(DatabaseOptionIds.PageVerify, "TORN_PAGE_DETECTION");
                model.SetValue(DatabaseOptionIds.TargetRecoveryTime, "120");
                model.SetValue(DatabaseOptionIds.HonorBrokerPriority, Toggle(DatabaseOptionIds.HonorBrokerPriority));
                model.SetValue(DatabaseOptionIds.LegacyCardinalityEstimation, "ON");
                model.SetValue(DatabaseOptionIds.MaxDop, "2");
                model.SetValue(DatabaseOptionIds.ParameterSniffing, "OFF");
                model.SetValue(DatabaseOptionIds.QueryOptimizerFixes, "ON");

                Assert.Null(model.Validate());
                var batches = model.BuildBatches();
                Assert.NotEmpty(batches);
                await session.ApplyBatchesAsync(batches, token);

                var verified = await session.LoadOptionsAsync(token);
                Assert.Equal("ALLOWED", verified.Options[DatabaseOptionIds.DelayedDurability]);
                Assert.Equal("FORCED", verified.Options[DatabaseOptionIds.Parameterization]);
                Assert.Equal("TORN_PAGE_DETECTION", verified.Options[DatabaseOptionIds.PageVerify]);
                Assert.Equal("120", verified.Options[DatabaseOptionIds.TargetRecoveryTime]);
                Assert.Equal("ON", verified.Options[DatabaseOptionIds.LegacyCardinalityEstimation]);
                Assert.Equal("2", verified.Options[DatabaseOptionIds.MaxDop]);
                Assert.Equal("OFF", verified.Options[DatabaseOptionIds.ParameterSniffing]);
                Assert.Equal("ON", verified.Options[DatabaseOptionIds.QueryOptimizerFixes]);
            }
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG004_8_FilegroupsAndExtendedPropertiesPersistAcrossReopen(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenQuerySessionAsync(token);
        var dbName = $"tsdm_dbfgext_{Guid.NewGuid():N}";

        try
        {
            await admin.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, token);

            // 1. Add a Rows filegroup + a data file in it + mark it default & autogrow-all-files + add extended properties.
            var firstTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = firstTask.Connection)
            {
                var filesModel = new DatabasePropertiesFilesModel();
                filesModel.Load(await session.LoadFilesAsync(token));

                var fgModel = new DatabasePropertiesFilegroupsModel();
                fgModel.Load(await session.LoadFilegroupsAsync(token));
                var primary = Assert.Single(fgModel.RowsFilegroups);
                Assert.True(primary.IsPrimary);
                Assert.True(primary.IsDefault);
                Assert.Equal(1, primary.FileCount);

                var archive = fgModel.AddFilegroup("ARCHIVE");
                archive.AutogrowAllFiles = true;
                archive.IsDefault = true;

                filesModel.UpdateFilegroups(fgModel.GetRowsFilegroupNames());
                var archFile = filesModel.AddFile();
                archFile.LogicalName = $"{dbName}_arch";
                archFile.Filegroup = "ARCHIVE";
                archFile.SizeMb = 8;

                var extModel = new DatabasePropertiesExtendedPropertiesModel();
                var extSnapshot = await session.LoadExtendedPropertiesAsync(token);
                Assert.Equal(dbName, extSnapshot.DatabaseName);
                Assert.False(string.IsNullOrWhiteSpace(extSnapshot.CollationName));
                extModel.Load(extSnapshot);
                extModel.AddProperty("MS_Description", "Sales O'Brien\nLine 2");
                extModel.AddProperty("OwnerTeam", "Platform");

                Assert.Null(filesModel.Validate());
                Assert.Null(fgModel.Validate());
                Assert.Null(extModel.Validate());

                var batches = DatabasePropertiesModel.BuildAllBatches(filesModel, fgModel, null, extModel);
                await session.ApplyBatchesAsync(batches, token);
            }

            // 2. Reopen in a fresh session and verify persistence; then rename/read-only filegroup and update/rename/delete extended properties.
            var secondTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = secondTask.Connection)
            {
                var fgReloaded = await session.LoadFilegroupsAsync(token);
                Assert.Equal(2, fgReloaded.Filegroups.Count);
                var archiveSnap = Assert.Single(fgReloaded.Filegroups, fg => string.Equals(fg.Name, "ARCHIVE", StringComparison.Ordinal));
                Assert.Equal(1, archiveSnap.FileCount);
                Assert.True(archiveSnap.IsDefault);
                Assert.True(archiveSnap.AutogrowAllFiles);

                var extReloaded = await session.LoadExtendedPropertiesAsync(token);
                Assert.Contains(extReloaded.Properties, p => p.Name == "MS_Description" && p.Value == "Sales O'Brien\nLine 2");
                Assert.Contains(extReloaded.Properties, p => p.Name == "OwnerTeam" && p.Value == "Platform");

                var fgModel = new DatabasePropertiesFilegroupsModel();
                fgModel.Load(fgReloaded);
                fgModel.RowsFilegroups[0].IsDefault = true; // PRIMARY default again
                var archiveRow = fgModel.RowsFilegroups.Single(r => r.Name == "ARCHIVE");
                archiveRow.Name = "ARCHIVE_2";
                archiveRow.IsReadOnly = true;

                var extModel = new DatabasePropertiesExtendedPropertiesModel();
                extModel.Load(extReloaded);
                extModel.Properties.Single(p => p.Name == "MS_Description").Value = "Updated description";
                var ownerProp = extModel.Properties.Single(p => p.Name == "OwnerTeam");
                extModel.SelectedProperty = ownerProp;
                Assert.True(extModel.DeleteSelectedProperty());

                var batches = DatabasePropertiesModel.BuildAllBatches(null, fgModel, null, extModel);
                await session.ApplyBatchesAsync(batches, token);
            }

            // 3. Reopen to verify rename/read-only and update/delete, then switch back to READ_WRITE and remove file + filegroup together.
            var thirdTask = await explorer.OpenDatabasePropertiesSessionAsync(dbName, token);
            await using (var session = thirdTask.Connection)
            {
                var fgReloaded = await session.LoadFilegroupsAsync(token);
                var archive2 = Assert.Single(fgReloaded.Filegroups, fg => string.Equals(fg.Name, "ARCHIVE_2", StringComparison.Ordinal));
                Assert.True(archive2.IsReadOnly);
                Assert.False(archive2.IsDefault);

                var extReloaded = await session.LoadExtendedPropertiesAsync(token);
                var desc = Assert.Single(extReloaded.Properties);
                Assert.Equal("MS_Description", desc.Name);
                Assert.Equal("Updated description", desc.Value);

                var fgModel = new DatabasePropertiesFilegroupsModel();
                fgModel.Load(fgReloaded);
                fgModel.RowsFilegroups.Single(r => r.Name == "ARCHIVE_2").IsReadOnly = false;
                await session.ApplyBatchesAsync(fgModel.BuildBatches(), token);

                var filesModel = new DatabasePropertiesFilesModel();
                filesModel.Load(await session.LoadFilesAsync(token));
                filesModel.SelectedFile = filesModel.Files.Single(f => f.LogicalName == $"{dbName}_arch");
                Assert.True(filesModel.RemoveSelectedFile());

                fgModel.Load(await session.LoadFilegroupsAsync(token));
                fgModel.SelectedRow = fgModel.RowsFilegroups.Single(r => r.Name == "ARCHIVE_2");
                Assert.True(fgModel.RemoveSelectedFilegroup());

                var removeBatches = DatabasePropertiesModel.BuildAllBatches(filesModel, fgModel, null, null);
                await session.ApplyBatchesAsync(removeBatches, token);

                var finalFg = await session.LoadFilegroupsAsync(token);
                Assert.Single(finalFg.Filegroups);
            }
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await admin.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END",
                _ => { },
                CancellationToken.None);
        }
    }
}
