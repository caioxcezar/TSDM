using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DatabasePropertiesFilegroupsAndExtendedTests
{
    private static DatabaseFilegroupsSnapshot SampleFilegroups(
        bool includeFilestream = false,
        bool includeMemoryOptimized = false)
    {
        var list = new List<DatabaseFilegroupSnapshot>
        {
            new(1, "PRIMARY", DatabaseFilegroupKind.Rows, 1, false, true, false, true),
            new(2, "ARCHIVE", DatabaseFilegroupKind.Rows, 1, false, false, false, false)
        };
        if (includeFilestream)
            list.Add(new(3, "FS_GROUP", DatabaseFilegroupKind.Filestream, 1, false, false, false, false));
        if (includeMemoryOptimized)
            list.Add(new(4, "MOD_GROUP", DatabaseFilegroupKind.MemoryOptimized, 1, false, false, false, false));
        return new DatabaseFilegroupsSnapshot("Sales", list);
    }

    [Fact]
    public void DLG004_4_FilegroupsPrimaryCannotBeRenamedRemovedOrSetReadOnly()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(SampleFilegroups());

        var primary = model.RowsFilegroups[0];
        Assert.True(primary.IsPrimary);
        Assert.False(primary.CanEditName);
        Assert.False(primary.CanEditReadOnly);
        Assert.False(primary.CanRemove);
        Assert.True(primary.CanEditDefault);
        Assert.True(primary.CanEditAutogrowAllFiles);

        primary.Name = "RENAMED";
        primary.IsReadOnly = true;
        Assert.Equal("PRIMARY", primary.Name);
        Assert.False(primary.IsReadOnly);

        model.SelectedRow = primary;
        Assert.False(model.CanRemoveSelectedRow);
        Assert.False(model.RemoveSelectedFilegroup());
        Assert.False(model.HasChanges);
    }

    [Fact]
    public void DLG004_4_FilegroupsAddModifyRenameDefaultAutogrowReadOnlyAndRemoveScriptsInOrder()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(SampleFilegroups());

        var archive = model.RowsFilegroups[1];
        archive.Name = "ARCHIVE_2026";
        archive.AutogrowAllFiles = true;
        archive.IsDefault = true;

        var added = model.AddFilegroup("REPORTS");
        added.AutogrowAllFiles = true;

        Assert.Null(model.Validate());
        Assert.Equal(
        [
            "ALTER DATABASE [Sales] ADD FILEGROUP [REPORTS];"
        ], model.BuildAddBatches());

        Assert.Equal(
        [
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE] NAME = [ARCHIVE_2026];",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE_2026] AUTOGROW_ALL_FILES;",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE_2026] DEFAULT;",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [REPORTS] AUTOGROW_ALL_FILES;"
        ], model.BuildModifyBatches());

        // Removing an existing filegroup produces REMOVE FILEGROUP and restores PRIMARY as default.
        model.SelectedRow = archive;
        Assert.True(model.RemoveSelectedFilegroup());
        Assert.True(model.RowsFilegroups[0].IsDefault);
        Assert.Equal(
        [
            "ALTER DATABASE [Sales] REMOVE FILEGROUP [ARCHIVE];"
        ], model.BuildRemoveBatches());
    }

    [Fact]
    public void DLG004_4_FilegroupsReadWriteRunsBeforeRenameAndReadOnlyRunsAfterDefault()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(new DatabaseFilegroupsSnapshot("Sales",
        [
            new(1, "PRIMARY", DatabaseFilegroupKind.Rows, 1, false, true, false, true),
            new(2, "OLD_RO", DatabaseFilegroupKind.Rows, 1, true, false, false, false),
            new(3, "HISTORY", DatabaseFilegroupKind.Rows, 1, false, false, false, false)
        ]));

        var oldRo = model.RowsFilegroups[1];
        oldRo.IsReadOnly = false;
        oldRo.Name = "ACTIVE_RW";

        var history = model.RowsFilegroups[2];
        history.AutogrowAllFiles = true;
        history.IsReadOnly = true;

        Assert.Equal(
        [
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [OLD_RO] READ_WRITE;",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [OLD_RO] NAME = [ACTIVE_RW];",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [HISTORY] AUTOGROW_ALL_FILES;",
            "ALTER DATABASE [Sales] MODIFY FILEGROUP [HISTORY] READ_ONLY;"
        ], model.BuildModifyBatches());
    }

    [Fact]
    public void DLG004_4_FilegroupsValidationRejectsEmptyAndDuplicateNamesAcrossAllKinds()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(SampleFilegroups(includeFilestream: true, includeMemoryOptimized: true));

        Assert.True(model.HasFilestreamFilegroups);
        Assert.True(model.HasMemoryOptimizedFilegroups);
        Assert.Single(model.FilestreamFilegroups);
        Assert.Single(model.MemoryOptimizedFilegroups);

        var added = model.AddFilegroup();
        var emptyError = model.Validate();
        Assert.NotNull(emptyError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.EmptyName, emptyError.Kind);
        Assert.Equal(2, emptyError.RowIndex);

        added.Name = "fs_group";
        var dupError = model.Validate();
        Assert.NotNull(dupError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.DuplicateName, dupError.Kind);
        Assert.Equal("fs_group", dupError.Detail);

        added.Name = "MOD_GROUP";
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.DuplicateName, model.Validate()!.Kind);

        added.Name = "DATA_2";
        Assert.Null(model.Validate());
    }

    [Fact]
    public void DLG004_4_FilegroupsValidationEnforcesTrimmedIdentifierLengthLimit()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(SampleFilegroups());

        var added = model.AddFilegroup();
        var maxName = new string('A', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength);
        var overMaxName = new string('A', DatabasePropertiesFilegroupsModel.MaxFilegroupNameLength + 1);

        added.Name = maxName;
        Assert.Null(model.Validate());

        added.Name = $"  {maxName}  ";
        Assert.Null(model.Validate());

        added.Name = overMaxName;
        var tooLongError = model.Validate();
        Assert.NotNull(tooLongError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.NameTooLong, tooLongError.Kind);
        Assert.Equal(2, tooLongError.RowIndex);
        Assert.Equal(overMaxName, tooLongError.Detail);

        added.Name = $"  {overMaxName}  ";
        var paddedTooLongError = model.Validate();
        Assert.NotNull(paddedTooLongError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.NameTooLong, paddedTooLongError.Kind);
        Assert.Equal(2, paddedTooLongError.RowIndex);
        Assert.Equal(overMaxName, paddedTooLongError.Detail);

        // Existing filegroup renamed above 128 characters is also rejected.
        added.Name = "DATA_2";
        model.RowsFilegroups[1].Name = overMaxName;
        var existingTooLongError = model.Validate();
        Assert.NotNull(existingTooLongError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.NameTooLong, existingTooLongError.Kind);
        Assert.Equal(1, existingTooLongError.RowIndex);
        Assert.Equal(overMaxName, existingTooLongError.Detail);
    }

    [Fact]
    public void DLG004_4_FilegroupsValidationRejectsReservedDefaultName()
    {
        var model = new DatabasePropertiesFilegroupsModel();
        model.Load(SampleFilegroups());

        var added = model.AddFilegroup();

        foreach (var candidate in new[] { "DEFAULT", "default", "  DeFaUlT  " })
        {
            added.Name = candidate;
            var error = model.Validate();
            Assert.NotNull(error);
            Assert.Equal(DatabaseFilegroupsValidationErrorKind.ReservedName, error.Kind);
            Assert.Equal(2, error.RowIndex);
            Assert.Equal(candidate.Trim(), error.Detail);
        }

        // PRIMARY_LOG is valid for ALTER DATABASE (Database Properties), including unchanged existing rows,
        // and is only rejected when CREATE DATABASE rules are enabled (New Database).
        added.Name = "PRIMARY_LOG";
        Assert.Null(model.Validate());

        model.RejectCreateDatabaseReservedNames = true;
        foreach (var candidate in new[] { "PRIMARY_LOG", "primary_log", "  Primary_Log  " })
        {
            added.Name = candidate;
            var error = model.Validate();
            Assert.NotNull(error);
            Assert.Equal(DatabaseFilegroupsValidationErrorKind.ReservedName, error.Kind);
            Assert.Equal(2, error.RowIndex);
            Assert.Equal(candidate.Trim(), error.Detail);
        }

        model.RejectCreateDatabaseReservedNames = false;
        added.Name = "DEFAULT_FG";
        Assert.Null(model.Validate());

        // Renaming an existing filegroup to DEFAULT is rejected in Database Properties.
        model.RowsFilegroups[1].Name = "DEFAULT";
        var renameError = model.Validate();
        Assert.NotNull(renameError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.ReservedName, renameError.Kind);
        Assert.Equal(1, renameError.RowIndex);
        Assert.Equal("DEFAULT", renameError.Detail);

        // An unchanged existing PRIMARY_LOG filegroup does not block Database Properties validation.
        var existingPrimaryLogModel = new DatabasePropertiesFilegroupsModel();
        existingPrimaryLogModel.Load(new DatabaseFilegroupsSnapshot(
            DatabaseName: "Sales",
            Filegroups:
            [
                new(1, "PRIMARY", DatabaseFilegroupKind.Rows, 1, false, true, false, true),
                new(2, "PRIMARY_LOG", DatabaseFilegroupKind.Rows, 1, false, false, false, false)
            ]));
        Assert.Null(existingPrimaryLogModel.Validate());
        Assert.False(existingPrimaryLogModel.HasChanges);
    }

    [Fact]
    public void DLG004_7_2_BuildAllBatchesFollowsDocumentedCrossPageOrder()
    {
        var files = new DatabasePropertiesFilesModel();
        files.Load(new DatabaseFilesSnapshot(
            DatabaseName: "Sales",
            Owner: "sa",
            Files:
            [
                new(1, "Sales", DatabaseFileType.Data, "PRIMARY", 16, DatabaseFileAutogrowth.DefaultData, "/var/opt/mssql/data", "Sales.mdf", true, false),
                new(2, "Sales_log", DatabaseFileType.Log, null, 8, DatabaseFileAutogrowth.DefaultLog, "/var/opt/mssql/data", "Sales_log.ldf", false, true),
                new(3, "OldArchiveFile", DatabaseFileType.Data, "OLD_FG", 8, DatabaseFileAutogrowth.DefaultData, "/var/opt/mssql/data", "OldArchiveFile.ndf", false, false)
            ],
            Filegroups: ["PRIMARY", "OLD_FG"],
            DefaultDataPath: "/var/opt/mssql/data",
            DefaultLogPath: "/var/opt/mssql/data",
            DefaultNewDataSizeMb: 8,
            DefaultNewDataAutogrowth: DatabaseFileAutogrowth.DefaultData,
            DefaultNewLogSizeMb: 8,
            DefaultNewLogAutogrowth: DatabaseFileAutogrowth.DefaultLog));

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(new DatabaseFilegroupsSnapshot("Sales",
        [
            new(1, "PRIMARY", DatabaseFilegroupKind.Rows, 1, false, true, false, true),
            new(2, "OLD_FG", DatabaseFilegroupKind.Rows, 1, false, false, false, false)
        ]));

        // Add new filegroup NEW_FG, sync to Files, add a file into NEW_FG, mark NEW_FG default,
        // remove OldArchiveFile + OLD_FG, change owner, and add an extended property.
        var newFg = filegroups.AddFilegroup("NEW_FG");
        newFg.IsDefault = true;
        filegroups.SelectedRow = filegroups.RowsFilegroups[1];
        Assert.True(filegroups.RemoveSelectedFilegroup());

        files.UpdateFilegroups(filegroups.GetRowsFilegroupNames());
        Assert.Contains("NEW_FG", files.Filegroups);
        Assert.DoesNotContain("OLD_FG", files.Filegroups);

        files.Owner = "app_owner";
        files.SelectedFile = files.Files[2];
        Assert.True(files.RemoveSelectedFile());
        var newFile = files.AddFile();
        newFile.LogicalName = "Sales_new";
        newFile.Filegroup = "NEW_FG";

        var extended = new DatabasePropertiesExtendedPropertiesModel();
        extended.Load(new DatabaseExtendedPropertiesSnapshot("Sales", "SQL_Latin1_General_CP1_CI_AS", []));
        extended.AddProperty("MS_Description", "Sales OLTP");

        var batches = DatabasePropertiesModel.BuildAllBatches(files, filegroups, null, extended);

        Assert.Equal(7, batches.Count);
        Assert.StartsWith("ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];", batches[0], StringComparison.Ordinal);
        Assert.Equal("ALTER DATABASE [Sales] ADD FILEGROUP [NEW_FG];", batches[1]);
        Assert.Contains("ADD FILE ( NAME = N'Sales_new'", batches[2], StringComparison.Ordinal);
        Assert.Contains("TO FILEGROUP [NEW_FG];", batches[2], StringComparison.Ordinal);
        Assert.Equal("ALTER DATABASE [Sales] MODIFY FILEGROUP [NEW_FG] DEFAULT;", batches[3]);
        Assert.Equal("ALTER DATABASE [Sales] REMOVE FILE [OldArchiveFile];", batches[4]);
        Assert.Equal("ALTER DATABASE [Sales] REMOVE FILEGROUP [OLD_FG];", batches[5]);
        Assert.Equal("USE [Sales]; EXEC sys.sp_addextendedproperty @name = N'MS_Description', @value = N'Sales OLTP';", batches[6]);
    }

    [Fact]
    public void DLG004_8_ExtendedPropertiesTrailingPlaceholderAddUpdateRenameDeleteAndSwapScripts()
    {
        var model = new DatabasePropertiesExtendedPropertiesModel();
        model.Load(new DatabaseExtendedPropertiesSnapshot(
            "Sales",
            "SQL_Latin1_General_CP1_CI_AS",
            [
                new("MS_Description", "Old text"),
                new("Owner", "Team A"),
                new("LegacyTag", "Remove me")
            ]));

        // 3 existing rows + 1 empty trailing placeholder row
        Assert.Equal(4, model.Properties.Count);
        Assert.True(model.IsTrailingPlaceholder(model.Properties[^1]));
        Assert.False(model.HasChanges);

        // Selecting trailing placeholder disables Delete
        model.SelectedProperty = model.Properties[^1];
        Assert.False(model.CanDeleteSelectedProperty);
        Assert.False(model.DeleteSelectedProperty());

        // Update existing value
        model.Properties[0].Value = "Sales O'Brien";
        // Rename existing property
        model.Properties[1].Name = "OwnerTeam";
        // Delete existing property
        model.SelectedProperty = model.Properties[2];
        Assert.True(model.CanDeleteSelectedProperty);
        Assert.True(model.DeleteSelectedProperty());
        // Typing into trailing placeholder spawns a fresh placeholder
        var added = model.AddProperty("Environment", "Production");
        Assert.Equal("Environment", added.Name);
        Assert.True(model.IsTrailingPlaceholder(model.Properties[^1]));
        Assert.Null(model.Validate());

        Assert.Equal(
        [
            "USE [Sales]; EXEC sys.sp_dropextendedproperty @name = N'LegacyTag';",
            "USE [Sales]; EXEC sys.sp_dropextendedproperty @name = N'Owner';",
            "USE [Sales]; EXEC sys.sp_updateextendedproperty @name = N'MS_Description', @value = N'Sales O''Brien';",
            "USE [Sales]; EXEC sys.sp_addextendedproperty @name = N'OwnerTeam', @value = N'Team A';",
            "USE [Sales]; EXEC sys.sp_addextendedproperty @name = N'Environment', @value = N'Production';"
        ], model.BuildBatches());
    }

    [Fact]
    public void DLG004_8_ExtendedPropertiesValidationRejectsEmptyAndDuplicateNames()
    {
        var model = new DatabasePropertiesExtendedPropertiesModel();
        model.Load(new DatabaseExtendedPropertiesSnapshot(
            "Sales",
            "SQL_Latin1_General_CP1_CI_AS",
            [new("MS_Description", "Sales DB")]));

        // Typing a value without a name turns the placeholder into an active invalid row
        model.Properties[^1].Value = "Orphan value";
        Assert.Equal(3, model.Properties.Count);
        var emptyError = model.Validate();
        Assert.NotNull(emptyError);
        Assert.Equal(DatabaseExtendedPropertiesValidationErrorKind.EmptyName, emptyError.Kind);
        Assert.Equal(1, emptyError.RowIndex);

        model.Properties[1].Name = "ms_description";
        var dupError = model.Validate();
        Assert.NotNull(dupError);
        Assert.Equal(DatabaseExtendedPropertiesValidationErrorKind.DuplicateName, dupError.Kind);
        Assert.Equal("ms_description", dupError.Detail);

        model.Properties[1].Name = "MS_Owner";
        Assert.Null(model.Validate());
    }
}
