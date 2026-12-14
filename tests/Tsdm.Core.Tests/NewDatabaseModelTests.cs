using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class NewDatabaseModelTests
{
    private static readonly NewDatabaseDefaults SampleDefaults = new(
        PrimaryData: new NewDatabaseFileDefaults(
            InitialSizeMb: 16,
            Autogrowth: new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: null),
            DefaultPath: "/var/opt/mssql/data"),
        Log: new NewDatabaseFileDefaults(
            InitialSizeMb: 8,
            Autogrowth: new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 10, MaxSizeMb: 2048),
            DefaultPath: "/var/opt/mssql/log"),
        DefaultDataPath: "/var/opt/mssql/data",
        DefaultLogPath: "/var/opt/mssql/log",
        ModelRecoveryModel: "FULL",
        ModelCompatibilityLevel: 160,
        ModelCollation: "SQL_Latin1_General_CP1_CI_AS");

    [Fact]
    public void DLG005_2_ApplyDefaultsPopulatesPrimaryDataAndLogRows()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);

        Assert.Equal(2, model.Files.Count);

        var dataRow = model.Files[0];
        Assert.True(dataRow.IsInitialRow);
        Assert.True(dataRow.IsPrimaryDataRow);
        Assert.Equal(string.Empty, dataRow.LogicalName);
        Assert.Equal(DatabaseFileType.Data, dataRow.FileType);
        Assert.Equal("PRIMARY", dataRow.Filegroup);
        Assert.Equal(16, dataRow.InitialSizeMb);
        Assert.Equal(16, dataRow.MinInitialSizeMb);
        Assert.Equal("By 64 MB, Unlimited", dataRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/data", dataRow.Path);
        Assert.False(dataRow.CanEditFileType);

        var logRow = model.Files[1];
        Assert.True(logRow.IsInitialRow);
        Assert.True(logRow.IsInitialLogRow);
        Assert.Equal("_log", logRow.LogicalName);
        Assert.Equal(DatabaseFileType.Log, logRow.FileType);
        Assert.Null(logRow.Filegroup);
        Assert.Equal(8, logRow.InitialSizeMb);
        Assert.Equal("By 10 percent, Limited to 2048 MB", logRow.AutogrowthDisplay);
        Assert.Equal("/var/opt/mssql/log", logRow.Path);
        Assert.False(logRow.CanEditFileType);
        Assert.False(logRow.CanEditFilegroup);
    }

    [Fact]
    public void DLG005_3_TypingDatabaseNameSyncsLogicalNamesUntilManuallyEdited()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);

        model.DatabaseName = "Shop";
        Assert.Equal("Shop", model.Files[0].LogicalName);
        Assert.Equal("Shop_log", model.Files[1].LogicalName);
        Assert.Equal("Shop.mdf", model.Files[0].PlaceholderFileName);
        Assert.Equal("Shop_log.ldf", model.Files[1].PlaceholderFileName);

        // Manually editing the data row stops auto-sync for that row only.
        model.Files[0].LogicalName = "ShopPrimary";
        model.DatabaseName = "Store";
        Assert.Equal("ShopPrimary", model.Files[0].LogicalName);
        Assert.Equal("Store_log", model.Files[1].LogicalName);
    }

    [Fact]
    public void DLG005_5_ValidateChecksRequiredAndUniqueFields()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);

        Assert.Equal(NewDatabaseValidationErrorKind.EmptyDatabaseName, model.Validate()?.Kind);

        model.DatabaseName = new string('a', NewDatabaseModel.MaxDatabaseNameLength + 1);
        Assert.Equal(NewDatabaseValidationErrorKind.DatabaseNameTooLong, model.Validate()?.Kind);

        model.DatabaseName = "Shop";
        Assert.Null(model.Validate());

        model.Files[0].LogicalName = " ";
        var emptyLogical = model.Validate();
        Assert.NotNull(emptyLogical);
        Assert.Equal(NewDatabaseValidationErrorKind.EmptyLogicalName, emptyLogical.Kind);
        Assert.Equal(0, emptyLogical.RowIndex);

        model.Files[0].LogicalName = "Shop_log";
        var duplicate = model.Validate();
        Assert.NotNull(duplicate);
        Assert.Equal(NewDatabaseValidationErrorKind.DuplicateLogicalName, duplicate.Kind);
        Assert.Equal(1, duplicate.RowIndex);

        model.Files[0].LogicalName = "Shop";
        model.Files[0].InitialSizeMb = 4; // below model primary size (16)
        var sizeError = model.Validate();
        Assert.NotNull(sizeError);
        Assert.Equal(NewDatabaseValidationErrorKind.InvalidInitialSize, sizeError.Kind);
        Assert.Equal(16, sizeError.MinSizeMb);

        model.Files[0].InitialSizeMb = 16;
        model.Files[1].Path = "";
        var pathError = model.Validate();
        Assert.NotNull(pathError);
        Assert.Equal(NewDatabaseValidationErrorKind.EmptyPath, pathError.Kind);
        Assert.Equal(1, pathError.RowIndex);
    }

    [Fact]
    public void DLG005_7_AddAppendsDataRowAndRemoveDeletesOnlyUserAddedRows()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);

        Assert.False(model.CanRemoveSelectedFile);
        Assert.False(model.RemoveSelectedFile());
        Assert.Equal(2, model.Files.Count);

        var added = model.AddFile();
        Assert.Equal(3, model.Files.Count);
        Assert.Same(added, model.SelectedFile);
        Assert.Equal(DatabaseFileType.Data, added.FileType);
        Assert.Equal("PRIMARY", added.Filegroup);
        Assert.Equal(".ndf", added.DefaultExtension);
        Assert.True(added.CanEditFileType);
        Assert.True(model.CanRemoveSelectedFile);

        // Selecting an initial row disables Remove and prevents deletion.
        model.SelectedFile = model.Files[1];
        Assert.False(model.CanRemoveSelectedFile);
        Assert.False(model.RemoveSelectedFile());
        Assert.Equal(3, model.Files.Count);

        // Selecting the user-added row allows deletion.
        model.SelectedFile = added;
        Assert.True(model.RemoveSelectedFile());
        Assert.Equal(2, model.Files.Count);
        Assert.False(model.CanRemoveSelectedFile);
    }

    [Fact]
    public void DLG005_7_SwitchingUserRowTypeUpdatesFilegroupAndDefaultPath()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);

        var added = model.AddFile();
        Assert.Equal("/var/opt/mssql/data", added.Path);
        Assert.Equal("PRIMARY", added.Filegroup);

        added.FileType = DatabaseFileType.Log;
        Assert.Null(added.Filegroup);
        Assert.Equal("/var/opt/mssql/log", added.Path);
        Assert.Equal(".ldf", added.DefaultExtension);

        added.FileType = DatabaseFileType.Data;
        Assert.Equal("PRIMARY", added.Filegroup);
        Assert.Equal("/var/opt/mssql/data", added.Path);
        Assert.Equal(".ndf", added.DefaultExtension);
    }

    [Fact]
    public void DLG005_10_BuildScriptGeneratesCreateDatabaseAndOptionalOwnerAuthorization()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales]1";

        var defaultBatches = model.BuildBatches();
        Assert.Single(defaultBatches);
        Assert.Contains("CREATE DATABASE [Sales]]1]", defaultBatches[0], StringComparison.Ordinal);
        Assert.Contains("CONTAINMENT = NONE", defaultBatches[0], StringComparison.Ordinal);
        Assert.Contains("ON  PRIMARY", defaultBatches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales]1', FILENAME = N'/var/opt/mssql/data/Sales]1.mdf' , SIZE = 16384KB , MAXSIZE = UNLIMITED, FILEGROWTH = 65536KB", defaultBatches[0], StringComparison.Ordinal);
        Assert.Contains("LOG ON", defaultBatches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales]1_log', FILENAME = N'/var/opt/mssql/log/Sales]1_log.ldf' , SIZE = 8192KB , MAXSIZE = 2GB, FILEGROWTH = 10%", defaultBatches[0], StringComparison.Ordinal);

        model.Owner = "app_owner";
        var withOwnerBatches = model.BuildBatches();
        Assert.Equal(2, withOwnerBatches.Count);
        Assert.Equal("ALTER AUTHORIZATION ON DATABASE::[Sales]]1] TO [app_owner];", withOwnerBatches[1]);

        var script = model.BuildScript();
        Assert.Contains("GO", script, StringComparison.Ordinal);
        Assert.Contains("ALTER AUTHORIZATION ON DATABASE::[Sales]]1] TO [app_owner];", script, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_10_ComposeServerFilePathRespectsServerSeparator()
    {
        Assert.Equal("/var/opt/mssql/data/Shop.mdf",
            NewDatabaseModel.ComposeServerFilePath("/var/opt/mssql/data", "Shop.mdf"));
        Assert.Equal("/var/opt/mssql/data/Shop.mdf",
            NewDatabaseModel.ComposeServerFilePath("/var/opt/mssql/data/", "Shop.mdf"));
        Assert.Equal(@"C:\Program Files\MSSQL\DATA\Shop.mdf",
            NewDatabaseModel.ComposeServerFilePath(@"C:\Program Files\MSSQL\DATA", "Shop.mdf"));
        Assert.Equal(@"C:\Program Files\MSSQL\DATA\Shop.mdf",
            NewDatabaseModel.ComposeServerFilePath(@"C:\Program Files\MSSQL\DATA\", "Shop.mdf"));
    }

    [Fact]
    public void DLG005_AutogrowthFormatDisplayMatchesSpec()
    {
        Assert.Equal("By 64 MB, Unlimited",
            new DatabaseFileAutogrowth(true, false, 64, null).FormatDisplay());
        Assert.Equal("By 10 percent, Limited to 2048 MB",
            new DatabaseFileAutogrowth(true, true, 10, 2048).FormatDisplay());
        Assert.Equal("None",
            new DatabaseFileAutogrowth(false, false, 0, null).FormatDisplay());
    }

    [Fact]
    public void DLG005_8_AutogrowthChangesReflectInDisplayAndScript()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Shop";

        model.Files[0].Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 15, MaxSizeMb: 512);
        Assert.Equal("By 15 percent, Limited to 512 MB", model.Files[0].AutogrowthDisplay);

        model.Files[1].Autogrowth = new DatabaseFileAutogrowth(Enabled: false, IsPercent: false, GrowthValue: 0, MaxSizeMb: null);
        Assert.Equal("None", model.Files[1].AutogrowthDisplay);

        var script = model.BuildScript();
        Assert.Contains("MAXSIZE = 512MB, FILEGROWTH = 15%", script, StringComparison.Ordinal);
        Assert.Contains("MAXSIZE = UNLIMITED, FILEGROWTH = 0", script, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_9_OptionsDefaultsAndChangesReflectInCreateScript()
    {
        var rawModelOptions = new DatabaseOptionsSnapshot(
            DatabaseName: "model",
            Collation: "SQL_Latin1_General_CP1_CI_AS",
            RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
            CompatibilityLevel: 150,
            ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
            Collations: ["Latin1_General_100_CI_AS", "SQL_Latin1_General_CP1_CI_AS"],
            CompatibilityLevels: [140, 150, 160],
            ContainmentSupported: true,
            Options: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DatabaseOptionIds.AutoShrink] = "False",
                [DatabaseOptionIds.PageVerify] = "CHECKSUM"
            },
            Languages: [new PropertyChoice("0", "us_english")],
            FilestreamEnabled: false);

        var initial = NewDatabaseModel.CreateInitialOptionsSnapshot(rawModelOptions);
        Assert.Equal(NewDatabaseModel.DefaultCollationToken, initial.Collation);
        Assert.Equal(NewDatabaseModel.DefaultCollationToken, initial.Collations[0]);
        Assert.Equal(DatabasePropertiesOptionsModel.RecoveryFull, initial.RecoveryModel);
        Assert.Equal(160, initial.CompatibilityLevel);
        Assert.Equal(150, initial.InheritedCompatibilityLevel);
        Assert.Equal(DatabasePropertiesOptionsModel.ContainmentNone, initial.ContainmentType);

        // Normalizing an already-normalized snapshot preserves model's inherited compatibility level.
        var renormalized = NewDatabaseModel.CreateInitialOptionsSnapshot(initial);
        Assert.Equal(160, renormalized.CompatibilityLevel);
        Assert.Equal(150, renormalized.InheritedCompatibilityLevel);

        var options = new DatabasePropertiesOptionsModel(key => key);
        options.Load(renormalized);
        Assert.False(options.HasChanges);

        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        // Model is 150 while Options displays server's highest (160), so the displayed default must emit SET COMPATIBILITY_LEVEL = 160.
        var defaultBatches = model.BuildBatches(options);
        Assert.Equal(2, defaultBatches.Count);
        Assert.Contains("CONTAINMENT = NONE", defaultBatches[0], StringComparison.Ordinal);
        Assert.DoesNotContain("COLLATE ", defaultBatches[0], StringComparison.Ordinal);
        Assert.Equal("ALTER DATABASE [Sales] SET COMPATIBILITY_LEVEL = 160;", defaultBatches[1]);

        // Selecting model's inherited compatibility level (150) needs no SET COMPATIBILITY_LEVEL batch.
        options.CompatibilityLevel = 150;
        var inheritedBatches = model.BuildBatches(options);
        Assert.Single(inheritedBatches);
        Assert.DoesNotContain(inheritedBatches, b => b.Contains("SET COMPATIBILITY_LEVEL", StringComparison.Ordinal));

        // Choosing collation, recovery model, compatibility level, containment, and a grid option reflects in script.
        options.Collation = "Latin1_General_100_CI_AS";
        options.RecoveryModel = DatabasePropertiesOptionsModel.RecoverySimple;
        options.CompatibilityLevel = 140;
        options.ContainmentType = DatabasePropertiesOptionsModel.ContainmentPartial;
        options.SetValue(DatabaseOptionIds.AutoShrink, "True");

        var batches = model.BuildBatches(options);
        Assert.Contains("CONTAINMENT = PARTIAL", batches[0], StringComparison.Ordinal);
        Assert.Contains("COLLATE Latin1_General_100_CI_AS;", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches.Skip(1), b => b.Contains("COLLATE", StringComparison.Ordinal));
        Assert.DoesNotContain(batches.Skip(1), b => b.Contains("SET CONTAINMENT", StringComparison.Ordinal));
        Assert.Contains("ALTER DATABASE [Sales] SET RECOVERY SIMPLE WITH NO_WAIT;", batches);
        Assert.Contains("ALTER DATABASE [Sales] SET COMPATIBILITY_LEVEL = 140;", batches);
        Assert.Contains("ALTER DATABASE [Sales] SET AUTO_SHRINK ON WITH NO_WAIT;", batches);

        // When model already matches server's highest compatibility level (160), unchanged defaults produce a single batch.
        var matchingModelOptions = NewDatabaseModel.CreateInitialOptionsSnapshot(rawModelOptions with { CompatibilityLevel = 160 });
        var matchingOptions = new DatabasePropertiesOptionsModel(key => key);
        matchingOptions.Load(matchingModelOptions);
        var matchingBatches = model.BuildBatches(matchingOptions);
        Assert.Single(matchingBatches);
    }

    [Fact]
    public void DLG005_FilegroupsAndFileAssignmentsReflectInScript()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());

        var archive = filegroups.AddFilegroup("ARCHIVE", isReadOnly: true, isDefault: false, autogrowAllFiles: true);
        var emptyFg = filegroups.AddFilegroup("STAGING", isReadOnly: false, isDefault: false);
        model.UpdateFilegroups(filegroups.GetRowsFilegroupNames());

        var extraFile = model.AddFile();
        extraFile.LogicalName = "Sales_Archive";
        extraFile.Filegroup = archive.Name;
        filegroups.UpdateFileCounts(model.CountFilesInFilegroup);

        Assert.Equal(1, filegroups.RowsFilegroups.Single(r => r.Name == "PRIMARY").FileCount);
        Assert.Equal(1, archive.FileCount);
        Assert.Equal(0, emptyFg.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        // ARCHIVE has a file, so it is created inline in CREATE DATABASE (not duplicated with ADD FILEGROUP).
        Assert.Contains(", FILEGROUP [ARCHIVE]", batches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [ARCHIVE]", StringComparison.Ordinal));
        Assert.Contains("ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE] AUTOGROW_ALL_FILES;", batches);
        Assert.Contains("ALTER DATABASE [Sales] MODIFY FILEGROUP [ARCHIVE] READ_ONLY;", batches);
        // STAGING has no files, so it is created via ADD FILEGROUP after CREATE DATABASE.
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [STAGING];", batches);

        // Removing ARCHIVE reassigns its file back to PRIMARY.
        filegroups.SelectedRow = archive;
        Assert.True(filegroups.RemoveSelectedFilegroup());
        model.UpdateFilegroups(filegroups.GetRowsFilegroupNames());
        Assert.Equal("PRIMARY", extraFile.Filegroup);
    }

    [Fact]
    public void DLG005_InitialPrimaryDataRowStaysInPrimaryAndGeneratesValidSql()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        filegroups.AddFilegroup("ARCHIVE");
        model.UpdateFilegroups(filegroups.GetRowsFilegroupNames());

        var primaryRow = model.Files[0];
        Assert.True(primaryRow.IsPrimaryDataRow);
        Assert.True(primaryRow.HasFilegroup);
        Assert.False(primaryRow.CanEditFilegroup);

        // Attempting to move the primary data file to another filegroup keeps it in PRIMARY.
        primaryRow.Filegroup = "ARCHIVE";
        Assert.Equal("PRIMARY", primaryRow.Filegroup);
        Assert.Equal(1, model.CountFilesInFilegroup("PRIMARY"));
        Assert.Equal(0, model.CountFilesInFilegroup("ARCHIVE"));

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(" ON  PRIMARY", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain("CONTAINMENT = NONE\n, FILEGROUP", batches[0].Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [ARCHIVE];", batches);
    }

    [Fact]
    public void DLG005_RenamingFilegroupPreservesFileAssignmentAndCount()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archive = filegroups.AddFilegroup("ARCHIVE");
        var extraFile = model.AddFile();
        extraFile.LogicalName = "Sales_Archive";
        extraFile.Filegroup = "ARCHIVE";

        Assert.Equal("ARCHIVE", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);

        // Direct rename ARCHIVE -> HISTORY preserves assignment and file count.
        archive.Name = "HISTORY";
        Assert.Equal("HISTORY", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);
        Assert.Equal(1, filegroups.RowsFilegroups.Single(r => r.IsPrimary).FileCount);

        // Keystroke-style edit through empty string -> REPORTS also preserves assignment.
        archive.Name = string.Empty;
        archive.Name = "REPORTS";
        Assert.Equal("REPORTS", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(", FILEGROUP [REPORTS]", batches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [REPORTS]", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, b => b.Contains("ARCHIVE", StringComparison.Ordinal));

        // Removing the filegroup separately falls back to PRIMARY.
        filegroups.SelectedRow = archive;
        Assert.True(filegroups.RemoveSelectedFilegroup());
        Assert.Equal("PRIMARY", extraFile.Filegroup);
        Assert.Equal(2, filegroups.RowsFilegroups.Single(r => r.IsPrimary).FileCount);
    }

    [Fact]
    public void DLG005_AddingFilegroupWhileAnotherFilegroupNameIsBlankPreservesFileAssignment()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archive = filegroups.AddFilegroup("ARCHIVE");
        var extraFile = model.AddFile();
        extraFile.LogicalName = "Sales_Archive";
        extraFile.Filegroup = "ARCHIVE";

        // Clear ARCHIVE's name, add another filegroup while blank, then complete rename to HISTORY.
        archive.Name = string.Empty;
        var extraFg = filegroups.AddFilegroup("EXTRA");
        Assert.Equal("ARCHIVE", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);
        Assert.Equal(0, extraFg.FileCount);

        archive.Name = "HISTORY";
        Assert.Equal("HISTORY", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(", FILEGROUP [HISTORY]", batches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [HISTORY]", StringComparison.Ordinal));
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [EXTRA];", batches);

        // Clearing the name and then actually removing the row falls back to PRIMARY.
        archive.Name = string.Empty;
        filegroups.SelectedRow = archive;
        Assert.True(filegroups.RemoveSelectedFilegroup());
        Assert.Equal("PRIMARY", extraFile.Filegroup);
        Assert.Equal(2, filegroups.RowsFilegroups.Single(r => r.IsPrimary).FileCount);
    }

    [Fact]
    public void DLG005_ResolvingDuplicateFilegroupByRemovingConflictingRowReconcilesAssignmentAndScript()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archive = filegroups.AddFilegroup("ARCHIVE");
        var history = filegroups.AddFilegroup("HISTORY");
        var extraFile = model.AddFile();
        extraFile.LogicalName = "Sales_Archive";
        extraFile.Filegroup = "ARCHIVE";

        // Rename ARCHIVE to duplicate HISTORY, then remove the original HISTORY row.
        archive.Name = "HISTORY";
        Assert.NotNull(filegroups.Validate());
        Assert.Equal("ARCHIVE", extraFile.Filegroup);

        filegroups.SelectedRow = history;
        Assert.True(filegroups.RemoveSelectedFilegroup());

        Assert.Null(filegroups.Validate());
        Assert.Equal("HISTORY", extraFile.Filegroup);
        Assert.Equal(1, archive.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(", FILEGROUP [HISTORY]", batches[0], StringComparison.Ordinal);
        Assert.Contains("NAME = N'Sales_Archive'", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches, b => b.Contains("ARCHIVE", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [HISTORY]", StringComparison.Ordinal));
    }

    [Fact]
    public void DLG005_ResolvingDuplicateFilegroupByRenamingConflictingRowReconcilesBothAssignments()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archive = filegroups.AddFilegroup("ARCHIVE");
        var history = filegroups.AddFilegroup("HISTORY");

        var archiveFile = model.AddFile();
        archiveFile.LogicalName = "Sales_Archive";
        archiveFile.Filegroup = "ARCHIVE";

        var historyFile = model.AddFile();
        historyFile.LogicalName = "Sales_History";
        historyFile.Filegroup = "HISTORY";

        // Rename ARCHIVE to duplicate HISTORY, then rename original HISTORY through empty string to OLD_HISTORY.
        archive.Name = "HISTORY";
        Assert.Equal("ARCHIVE", archiveFile.Filegroup);
        Assert.Equal("HISTORY", historyFile.Filegroup);

        history.Name = string.Empty;
        history.Name = "OLD_HISTORY";

        Assert.Null(filegroups.Validate());
        Assert.Equal("HISTORY", archiveFile.Filegroup);
        Assert.Equal("OLD_HISTORY", historyFile.Filegroup);
        Assert.Equal(1, archive.FileCount);
        Assert.Equal(1, history.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(", FILEGROUP [HISTORY]", batches[0], StringComparison.Ordinal);
        Assert.Contains(", FILEGROUP [OLD_HISTORY]", batches[0], StringComparison.Ordinal);
        Assert.DoesNotContain(batches, b => b.Contains("ARCHIVE", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [HISTORY]", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [OLD_HISTORY]", StringComparison.Ordinal));
    }

    [Fact]
    public void DLG005_SwappingFilegroupNamesViaBlankPreservesEachFileRowAssociationAndScript()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archiveRow = filegroups.AddFilegroup("ARCHIVE");
        var historyRow = filegroups.AddFilegroup("HISTORY");

        var archiveFile = model.AddFile();
        archiveFile.LogicalName = "Sales_Archive";
        archiveFile.Filegroup = "ARCHIVE";

        var historyFile = model.AddFile();
        historyFile.LogicalName = "Sales_History";
        historyFile.Filegroup = "HISTORY";

        // Swap names through an empty intermediate state: ARCHIVE -> "", HISTORY -> ARCHIVE, "" -> HISTORY.
        archiveRow.Name = string.Empty;
        historyRow.Name = "ARCHIVE";
        archiveRow.Name = "HISTORY";

        Assert.Null(filegroups.Validate());
        Assert.Equal("HISTORY", archiveFile.Filegroup);
        Assert.Equal("ARCHIVE", historyFile.Filegroup);
        Assert.Equal(1, archiveRow.FileCount);
        Assert.Equal(1, historyRow.FileCount);

        var batches = model.BuildBatches(filegroups: filegroups);
        var createBatch = batches[0];
        var historySectionIndex = createBatch.IndexOf(", FILEGROUP [HISTORY]", StringComparison.Ordinal);
        var archiveSectionIndex = createBatch.IndexOf(", FILEGROUP [ARCHIVE]", StringComparison.Ordinal);
        var logSectionIndex = createBatch.IndexOf(" LOG ON", StringComparison.Ordinal);
        Assert.True(historySectionIndex >= 0);
        Assert.True(archiveSectionIndex >= 0);
        Assert.True(logSectionIndex > historySectionIndex && logSectionIndex > archiveSectionIndex);

        var archiveFileIndex = createBatch.IndexOf("NAME = N'Sales_Archive'", StringComparison.Ordinal);
        var historyFileIndex = createBatch.IndexOf("NAME = N'Sales_History'", StringComparison.Ordinal);
        Assert.True(archiveFileIndex > historySectionIndex && archiveFileIndex < archiveSectionIndex);
        Assert.True(historyFileIndex > archiveSectionIndex && historyFileIndex < logSectionIndex);

        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [ARCHIVE]", StringComparison.Ordinal));
        Assert.DoesNotContain(batches, b => b.Contains("ADD FILEGROUP [HISTORY]", StringComparison.Ordinal));
    }

    [Fact]
    public void DLG005_SwappingFilegroupNamesViaDuplicateAndRemovingBlankRowPreservesOwnership()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var archiveRow = filegroups.AddFilegroup("ARCHIVE");
        var historyRow = filegroups.AddFilegroup("HISTORY");

        var archiveFile = model.AddFile();
        archiveFile.LogicalName = "Sales_Archive";
        archiveFile.Filegroup = "ARCHIVE";

        var historyFile = model.AddFile();
        historyFile.LogicalName = "Sales_History";
        historyFile.Filegroup = "HISTORY";

        // Swap names via a temporary duplicate: ARCHIVE -> HISTORY, HISTORY -> ARCHIVE.
        archiveRow.Name = "HISTORY";
        historyRow.Name = "ARCHIVE";

        Assert.Null(filegroups.Validate());
        Assert.Equal("HISTORY", archiveFile.Filegroup);
        Assert.Equal("ARCHIVE", historyFile.Filegroup);
        Assert.Equal(1, archiveRow.FileCount);
        Assert.Equal(1, historyRow.FileCount);

        // Clear HISTORY (archiveRow), rename ARCHIVE (historyRow) to HISTORY, then remove the cleared row:
        // the removed row's file must fall back to PRIMARY rather than being adopted by historyRow.
        archiveRow.Name = string.Empty;
        historyRow.Name = "HISTORY";
        filegroups.SelectedRow = archiveRow;
        Assert.True(filegroups.RemoveSelectedFilegroup());

        Assert.Null(filegroups.Validate());
        Assert.Equal("PRIMARY", archiveFile.Filegroup);
        Assert.Equal("HISTORY", historyFile.Filegroup);
        Assert.Equal(2, filegroups.RowsFilegroups.Single(r => r.IsPrimary).FileCount);
        Assert.Equal(1, historyRow.FileCount);
    }

    [Fact]
    public void DLG005_OptionsWithoutScopedConfigurationsProduceCleanNameOnlyCreateScript()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "ShopRestricted";

        var modelSnapshot = new DatabaseOptionsSnapshot(
            DatabaseName: "model",
            Collation: string.Empty,
            RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
            CompatibilityLevel: 0,
            ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
            Collations: ["SQL_Latin1_General_CP1_CI_AS"],
            CompatibilityLevels: [140, 150, 160],
            ContainmentSupported: false,
            Options: new Dictionary<string, string>(StringComparer.Ordinal),
            Languages: [],
            FilestreamEnabled: false);

        var options = new DatabasePropertiesOptionsModel(key => key);
        options.Load(NewDatabaseModel.CreateInitialOptionsSnapshot(modelSnapshot));

        Assert.Null(options.Validate());
        Assert.False(options.HasChanges);
        var batches = model.BuildBatches(options);
        Assert.Single(batches);
        Assert.StartsWith("CREATE DATABASE [ShopRestricted]", batches[0], StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_ValidateRejectsFiniteMaxSizeSmallerThanInitialSize()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var primaryRow = model.Files[0];
        Assert.Equal(16, primaryRow.InitialSizeMb);

        // 10% growth with Limited to 1 MB on a 16 MB file must fail validation.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 10, MaxSizeMb: 1);
        var error = model.Validate();
        Assert.NotNull(error);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeLessThanInitialSize, error.Kind);
        Assert.Equal(0, error.RowIndex);
        Assert.Equal(16, error.MinSizeMb);

        // Raising MaxSize to match or exceed InitialSize passes validation.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 10, MaxSizeMb: 16);
        Assert.Null(model.Validate());

        // Increasing InitialSize above the previously valid MaxSize fails validation again.
        primaryRow.InitialSizeMb = 32;
        var afterRaise = model.Validate();
        Assert.NotNull(afterRaise);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeLessThanInitialSize, afterRaise.Kind);
        Assert.Equal(0, afterRaise.RowIndex);
        Assert.Equal(32, afterRaise.MinSizeMb);

        // Switching to Unlimited passes regardless of InitialSize.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 10, MaxSizeMb: null);
        Assert.Null(model.Validate());
    }

    [Fact]
    public void DLG005_ValidateRejectsFixedGrowthGreaterThanFiniteMaxSizeAndAllowsEquality()
    {
        var defaults8Mb = SampleDefaults with
        {
            PrimaryData = SampleDefaults.PrimaryData with { InitialSizeMb = 8 }
        };
        var model = new NewDatabaseModel();
        model.ApplyDefaults(defaults8Mb);
        model.DatabaseName = "Sales";

        var primaryRow = model.Files[0];
        Assert.Equal(8, primaryRow.InitialSizeMb);

        // 64 MB fixed growth with Limited to 16 MB violates SQL Server error 5169 (FILEGROWTH > MAXSIZE).
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: 16);
        var error = model.Validate();
        Assert.NotNull(error);
        Assert.Equal(NewDatabaseValidationErrorKind.GrowthExceedsMaxSize, error.Kind);
        Assert.Equal(0, error.RowIndex);
        Assert.Equal(16, error.MaxSizeMb);

        // Equality boundary (16 MB growth == 16 MB maxsize) is accepted by SQL Server and scripts cleanly.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 16, MaxSizeMb: 16);
        Assert.Null(model.Validate());
        var equalScript = model.BuildScript();
        Assert.Contains("SIZE = 8192KB , MAXSIZE = 16MB, FILEGROWTH = 16384KB", equalScript, StringComparison.Ordinal);

        // Percentage growth with finite maximum and fixed growth with Unlimited are both allowed.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 25, MaxSizeMb: 16);
        Assert.Null(model.Validate());

        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: null);
        Assert.Null(model.Validate());

        // Disabled autogrowth preserves a finite maximum in the generated script while displaying None.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: false, IsPercent: false, GrowthValue: 0, MaxSizeMb: 512);
        Assert.Null(model.Validate());
        Assert.Equal("None", primaryRow.AutogrowthDisplay);
        var disabledScript = model.BuildScript();
        Assert.Contains("SIZE = 8192KB , MAXSIZE = 512MB, FILEGROWTH = 0", disabledScript, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_ValidateRejectsEmptyFilegroupPropertyChangesUntilFileAssigned()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        // An empty filegroup with ordinary defaults is valid and scripts as ADD FILEGROUP.
        var emptyArchive = filegroups.AddFilegroup("EMPTY_ARCHIVE");
        Assert.Equal(0, emptyArchive.FileCount);
        Assert.Null(filegroups.Validate());
        Assert.Contains("ALTER DATABASE [Sales] ADD FILEGROUP [EMPTY_ARCHIVE];", model.BuildBatches(filegroups: filegroups));

        // Setting Read-Only, Default, or AutogrowAllFiles on an empty filegroup must fail validation (SQL Server error 5050).
        emptyArchive.IsReadOnly = true;
        var readOnlyError = filegroups.Validate();
        Assert.NotNull(readOnlyError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.EmptyFilegroupCannotChangeProperties, readOnlyError.Kind);
        Assert.Equal("EMPTY_ARCHIVE", readOnlyError.Detail);

        emptyArchive.IsReadOnly = false;
        emptyArchive.IsDefault = true;
        var defaultError = filegroups.Validate();
        Assert.NotNull(defaultError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.EmptyFilegroupCannotChangeProperties, defaultError.Kind);

        filegroups.RowsFilegroups[0].IsDefault = true;
        emptyArchive.AutogrowAllFiles = true;
        var autogrowError = filegroups.Validate();
        Assert.NotNull(autogrowError);
        Assert.Equal(DatabaseFilegroupsValidationErrorKind.EmptyFilegroupCannotChangeProperties, autogrowError.Kind);

        // Once a data file is assigned to the filegroup, Read-Only + AutogrowAllFiles pass validation and script cleanly.
        emptyArchive.IsReadOnly = true;
        var archiveFile = model.AddFile();
        archiveFile.LogicalName = "Sales_Archive";
        archiveFile.Filegroup = "EMPTY_ARCHIVE";

        Assert.Equal(1, emptyArchive.FileCount);
        Assert.Null(filegroups.Validate());

        var batches = model.BuildBatches(filegroups: filegroups);
        Assert.Contains(", FILEGROUP [EMPTY_ARCHIVE]", batches[0], StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [Sales] MODIFY FILEGROUP [EMPTY_ARCHIVE] AUTOGROW_ALL_FILES;", batches);
        Assert.Contains("ALTER DATABASE [Sales] MODIFY FILEGROUP [EMPTY_ARCHIVE] READ_ONLY;", batches);
    }

    [Fact]
    public void DLG005_FilestreamFileTypeIsRejectedAndCannotEmitUnsupportedSql()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var filegroups = new DatabasePropertiesFilegroupsModel();
        filegroups.Load(model.CreateInitialFilegroupsSnapshot());
        model.BindFilegroups(filegroups);

        var added = model.AddFile();
        added.LogicalName = "Sales_Fs";
        added.FileType = DatabaseFileType.FilestreamData;

        // Deferred FILESTREAM creation disables filegroup, size, and autogrowth editing and keeps PRIMARY file count accurate.
        Assert.False(added.HasFilegroup);
        Assert.False(added.CanEditFilegroup);
        Assert.False(added.CanEditInitialSize);
        Assert.False(added.CanEditAutogrowth);
        Assert.Null(added.Filegroup);
        Assert.Equal(1, filegroups.RowsFilegroups[0].FileCount);

        var error = model.Validate();
        Assert.NotNull(error);
        Assert.Equal(NewDatabaseValidationErrorKind.UnsupportedFileType, error.Kind);
        Assert.Equal(2, error.RowIndex);
        Assert.Equal("Sales_Fs", error.Detail);

        Assert.Throws<NotSupportedException>(() => model.BuildBatches(filegroups: filegroups));
        Assert.Throws<NotSupportedException>(() => model.BuildScript(filegroups: filegroups));

        // Switching back to Data restores editing capabilities and carries finite MAXSIZE/FILEGROWTH into the script.
        added.FileType = DatabaseFileType.Data;
        added.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: true, GrowthValue: 10, MaxSizeMb: 512);
        Assert.True(added.HasFilegroup);
        Assert.True(added.CanEditFilegroup);
        Assert.True(added.CanEditInitialSize);
        Assert.True(added.CanEditAutogrowth);
        Assert.Equal("PRIMARY", added.Filegroup);
        Assert.Equal(2, filegroups.RowsFilegroups[0].FileCount);
        Assert.Null(model.Validate());

        var script = model.BuildScript(filegroups: filegroups);
        Assert.Contains("NAME = N'Sales_Fs', FILENAME = N'/var/opt/mssql/data/Sales_Fs.ndf' , SIZE = 16384KB , MAXSIZE = 512MB, FILEGROWTH = 10%", script, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_9_ReadOnlyTransitionRunsAfterScopedConfigurationsAndOwnerChange()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";
        model.Owner = "app_owner";

        var modelOptions = new DatabaseOptionsSnapshot(
            DatabaseName: "model",
            Collation: "SQL_Latin1_General_CP1_CI_AS",
            RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
            CompatibilityLevel: 160,
            ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
            Collations: ["SQL_Latin1_General_CP1_CI_AS"],
            CompatibilityLevels: [140, 150, 160],
            ContainmentSupported: false,
            Options: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DatabaseOptionIds.MaxDop] = "0",
                [DatabaseOptionIds.DatabaseReadOnly] = "False"
            },
            Languages: [new PropertyChoice("0", "us_english")],
            FilestreamEnabled: false);

        var options = new DatabasePropertiesOptionsModel(key => key);
        options.Load(NewDatabaseModel.CreateInitialOptionsSnapshot(modelOptions));
        options.SetValue(DatabaseOptionIds.DatabaseReadOnly, "True");
        options.SetValue(DatabaseOptionIds.MaxDop, "4");

        var batches = model.BuildBatches(options);
        Assert.Equal(4, batches.Count);
        Assert.StartsWith("CREATE DATABASE [Sales]", batches[0], StringComparison.Ordinal);
        Assert.Equal(
            "USE [Sales];" + Environment.NewLine +
            "ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 4;",
            batches[1]);
        Assert.Equal("ALTER AUTHORIZATION ON DATABASE::[Sales] TO [app_owner];", batches[2]);
        Assert.Equal(
            "USE [master];" + Environment.NewLine +
            "ALTER DATABASE [Sales] SET READ_ONLY WITH NO_WAIT;",
            batches[3]);
    }

    [Fact]
    public void DLG005_ValidateEnforcesFileTypeSizeLimitsAtAndAboveLogLimit()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var logRow = model.Files[1];

        // Exact 2 TB (2,097,152 MB) log file limit is valid and scripts SIZE, MAXSIZE, and FILEGROWTH
        // using exact units that stay within SQL Server's 2,147,483,647 numeric limit.
        logRow.InitialSizeMb = DatabaseFileAutogrowth.MaxLogFileSizeMb;
        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: DatabaseFileAutogrowth.MaxLogFileSizeMb,
            MaxSizeMb: DatabaseFileAutogrowth.MaxLogFileSizeMb);
        Assert.Null(model.Validate());
        var logBoundaryScript = model.BuildScript();
        Assert.Contains("SIZE = 2048GB , MAXSIZE = 2048GB, FILEGROWTH = 2048GB", logBoundaryScript, StringComparison.Ordinal);
        Assert.DoesNotContain("2147483648KB", logBoundaryScript, StringComparison.Ordinal);

        // Just below 2 TB (2,097,151 MB) still fits in KB (2,147,482,624 KB <= 2,147,483,647).
        logRow.InitialSizeMb = DatabaseFileAutogrowth.MaxLogFileSizeMb - 1;
        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: DatabaseFileAutogrowth.MaxLogFileSizeMb - 1,
            MaxSizeMb: DatabaseFileAutogrowth.MaxLogFileSizeMb);
        Assert.Null(model.Validate());
        Assert.Contains("SIZE = 2147482624KB , MAXSIZE = 2048GB, FILEGROWTH = 2147482624KB", model.BuildScript(), StringComparison.Ordinal);

        logRow.InitialSizeMb = 8;
        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: 64,
            MaxSizeMb: DatabaseFileAutogrowth.MaxLogFileSizeMb);
        Assert.Null(model.Validate());
        Assert.Contains("MAXSIZE = 2048GB, FILEGROWTH = 65536KB", model.BuildScript(), StringComparison.Ordinal);

        // 1 MB above 2 TB and 3 TB (3,145,728 MB) log maximums must fail validation.
        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: 64,
            MaxSizeMb: DatabaseFileAutogrowth.MaxLogFileSizeMb + 1);
        var justAboveError = model.Validate();
        Assert.NotNull(justAboveError);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit, justAboveError.Kind);
        Assert.Equal(1, justAboveError.RowIndex);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, justAboveError.MaxSizeMb);

        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: 64,
            MaxSizeMb: 3_145_728);
        var threeTbError = model.Validate();
        Assert.NotNull(threeTbError);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit, threeTbError.Kind);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, threeTbError.MaxSizeMb);

        // Fixed MB growth above 2 TB on an Unlimited log file must also fail validation.
        logRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: DatabaseFileAutogrowth.MaxLogFileSizeMb + 1,
            MaxSizeMb: null);
        var growthAboveError = model.Validate();
        Assert.NotNull(growthAboveError);
        Assert.Equal(NewDatabaseValidationErrorKind.GrowthExceedsFileTypeLimit, growthAboveError.Kind);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, growthAboveError.MaxSizeMb);

        // Initial size above 2 TB on a log file must fail validation.
        logRow.Autogrowth = DatabaseFileAutogrowth.DefaultLog;
        logRow.InitialSizeMb = DatabaseFileAutogrowth.MaxLogFileSizeMb + 1;
        var initialAboveError = model.Validate();
        Assert.NotNull(initialAboveError);
        Assert.Equal(NewDatabaseValidationErrorKind.InitialSizeExceedsFileTypeLimit, initialAboveError.Kind);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, initialAboveError.MaxSizeMb);

        logRow.InitialSizeMb = 8;

        // Data files allow 3 TB (up to 16 TB), and non-GB multiples above 2,097,151 MB use exact MB units.
        var added = model.AddFile();
        added.LogicalName = "Sales_Extra";
        added.InitialSizeMb = DatabaseFileAutogrowth.MaxLogFileSizeMb + 1;
        added.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: DatabaseFileAutogrowth.MaxLogFileSizeMb + 1,
            MaxSizeMb: 3_145_728);
        Assert.Null(model.Validate());
        var dataAboveKbLimitScript = model.BuildScript();
        Assert.Contains("SIZE = 2097153MB , MAXSIZE = 3072GB, FILEGROWTH = 2097153MB", dataAboveKbLimitScript, StringComparison.Ordinal);

        // Largest valid data file size (16,777,215 MB = 2,147,483,520 8 KB pages <= 2,147,483,647)
        // uses exact MB units; 16,777,216 MB (2,147,483,648 pages, SQL Server error 1842) is rejected below.
        added.InitialSizeMb = DatabaseFileAutogrowth.MaxDataFileSizeMb;
        added.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: DatabaseFileAutogrowth.MaxDataFileSizeMb,
            MaxSizeMb: DatabaseFileAutogrowth.MaxDataFileSizeMb);
        Assert.Null(model.Validate());
        Assert.Contains("SIZE = 16777215MB , MAXSIZE = 16777215MB, FILEGROWTH = 16777215MB", model.BuildScript(), StringComparison.Ordinal);

        added.InitialSizeMb = 8;
        added.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: 3_145_728);
        Assert.Null(model.Validate());
        Assert.Contains("MAXSIZE = 3072GB", model.BuildScript(), StringComparison.Ordinal);

        added.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: false,
            GrowthValue: 64,
            MaxSizeMb: DatabaseFileAutogrowth.MaxDataFileSizeMb + 1);
        var dataAboveError = model.Validate();
        Assert.NotNull(dataAboveError);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit, dataAboveError.Kind);
        Assert.Equal(DatabaseFileAutogrowth.MaxDataFileSizeMb, dataAboveError.MaxSizeMb);

        added.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 64, MaxSizeMb: 3_145_728);
        added.FileType = DatabaseFileType.Log;
        var switchedToLogError = model.Validate();
        Assert.NotNull(switchedToLogError);
        Assert.Equal(NewDatabaseValidationErrorKind.MaxSizeExceedsFileTypeLimit, switchedToLogError.Kind);
        Assert.Equal(2, switchedToLogError.RowIndex);
        Assert.Equal(DatabaseFileAutogrowth.MaxLogFileSizeMb, switchedToLogError.MaxSizeMb);
    }

    [Fact]
    public void DLG005_ValidateEnforcesAutogrowthPercentRangeAndPositiveMbGrowth()
    {
        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        var primaryRow = model.Files[0];

        // Boundaries 1% and 1000% are accepted and scripted.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: true,
            GrowthValue: DatabaseFileAutogrowth.MinGrowthPercent,
            MaxSizeMb: null);
        Assert.Null(model.Validate());
        Assert.Contains("FILEGROWTH = 1%", model.BuildScript(), StringComparison.Ordinal);

        primaryRow.Autogrowth = new DatabaseFileAutogrowth(
            Enabled: true,
            IsPercent: true,
            GrowthValue: DatabaseFileAutogrowth.MaxGrowthPercent,
            MaxSizeMb: null);
        Assert.Null(model.Validate());
        Assert.Contains("FILEGROWTH = 1000%", model.BuildScript(), StringComparison.Ordinal);

        // Above 1000% and below 1% fail both shared autogrowth validation and NewDatabaseModel.Validate.
        foreach (var invalidPercent in new[] { 0, -5, DatabaseFileAutogrowth.MaxGrowthPercent + 1, 5000 })
        {
            primaryRow.Autogrowth = new DatabaseFileAutogrowth(
                Enabled: true,
                IsPercent: true,
                GrowthValue: invalidPercent,
                MaxSizeMb: null);
            var agError = primaryRow.Autogrowth.Validate(DatabaseFileType.Data, primaryRow.InitialSizeMb);
            Assert.NotNull(agError);
            Assert.Equal(DatabaseFileAutogrowthValidationErrorKind.GrowthPercentOutOfRange, agError.Kind);
            Assert.Equal(DatabaseFileAutogrowth.MaxGrowthPercent, agError.Limit);

            var modelError = model.Validate();
            Assert.NotNull(modelError);
            Assert.Equal(NewDatabaseValidationErrorKind.GrowthPercentOutOfRange, modelError.Kind);
            Assert.Equal(0, modelError.RowIndex);
            Assert.Equal(DatabaseFileAutogrowth.MinGrowthPercent, modelError.MinSizeMb);
            Assert.Equal(DatabaseFileAutogrowth.MaxGrowthPercent, modelError.MaxSizeMb);
        }

        // Fixed MB growth <= 0 when enabled fails validation; disabled autogrowth with GrowthValue = 0 passes.
        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: true, IsPercent: false, GrowthValue: 0, MaxSizeMb: null);
        var zeroMbError = model.Validate();
        Assert.NotNull(zeroMbError);
        Assert.Equal(NewDatabaseValidationErrorKind.GrowthLessThanMinimum, zeroMbError.Kind);

        primaryRow.Autogrowth = new DatabaseFileAutogrowth(Enabled: false, IsPercent: true, GrowthValue: 0, MaxSizeMb: null);
        Assert.Null(model.Validate());
    }

    [Fact]
    public void DLG005_9_ServiceBrokerDefaultsToTrueAndEmitsDisableBrokerWhenSetFalse()
    {
        var modelOptions = new DatabaseOptionsSnapshot(
            DatabaseName: "model",
            Collation: "SQL_Latin1_General_CP1_CI_AS",
            RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
            CompatibilityLevel: 160,
            ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
            Collations: ["SQL_Latin1_General_CP1_CI_AS"],
            CompatibilityLevels: [140, 150, 160],
            ContainmentSupported: false,
            Options: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DatabaseOptionIds.BrokerEnabled] = "False",
                [DatabaseOptionIds.PageVerify] = "CHECKSUM"
            },
            Languages: [new PropertyChoice("0", "us_english")],
            FilestreamEnabled: false);

        var initial = NewDatabaseModel.CreateInitialOptionsSnapshot(modelOptions);
        Assert.Equal("True", initial.Options[DatabaseOptionIds.BrokerEnabled]);

        // Re-normalizing remains idempotent and does not mutate the input model dictionary.
        Assert.Equal("False", modelOptions.Options[DatabaseOptionIds.BrokerEnabled]);
        var renormalized = NewDatabaseModel.CreateInitialOptionsSnapshot(initial);
        Assert.Equal("True", renormalized.Options[DatabaseOptionIds.BrokerEnabled]);

        var options = new DatabasePropertiesOptionsModel(key => key);
        options.Load(renormalized);
        Assert.Equal("True", options.Value(DatabaseOptionIds.BrokerEnabled));
        Assert.False(options.HasChanges);

        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";

        // Leaving Broker Enabled at its new-database default (True) emits no broker ALTER DATABASE batch.
        var defaultBatches = model.BuildBatches(options);
        Assert.Single(defaultBatches);
        Assert.DoesNotContain(defaultBatches, b => b.Contains("BROKER", StringComparison.Ordinal));

        // Selecting False emits SET DISABLE_BROKER.
        options.SetValue(DatabaseOptionIds.BrokerEnabled, "False");
        Assert.True(options.HasChanges);
        var disableBatches = model.BuildBatches(options);
        Assert.Contains("ALTER DATABASE [Sales] SET DISABLE_BROKER WITH NO_WAIT;", disableBatches);
        Assert.Contains("ALTER DATABASE [Sales] SET DISABLE_BROKER WITH NO_WAIT;", model.BuildScript(options), StringComparison.Ordinal);
    }

    [Fact]
    public void DLG005_5_EncryptionEnabledIsReadOnlyInNewDatabaseAndNeverEmitsSetEncryption()
    {
        var modelOptions = new DatabaseOptionsSnapshot(
            DatabaseName: "model",
            Collation: "SQL_Latin1_General_CP1_CI_AS",
            RecoveryModel: DatabasePropertiesOptionsModel.RecoveryFull,
            CompatibilityLevel: 160,
            ContainmentType: DatabasePropertiesOptionsModel.ContainmentNone,
            Collations: ["SQL_Latin1_General_CP1_CI_AS"],
            CompatibilityLevels: [140, 150, 160],
            ContainmentSupported: false,
            Options: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DatabaseOptionIds.EncryptionEnabled] = "False",
                [DatabaseOptionIds.PageVerify] = "CHECKSUM"
            },
            Languages: [new PropertyChoice("0", "us_english")],
            FilestreamEnabled: false);

        // Existing database (Database Properties) keeps Encryption Enabled editable.
        var existingOptions = new DatabasePropertiesOptionsModel(key => key);
        existingOptions.Load(modelOptions);
        var existingEntry = existingOptions.Entries.Single(entry => entry.Id == DatabaseOptionIds.EncryptionEnabled);
        Assert.Equal(PropertyEditorKind.Boolean, existingEntry.Editor);

        // New Database marks Encryption Enabled as read-only and never scripts SET ENCRYPTION ON.
        var initial = NewDatabaseModel.CreateInitialOptionsSnapshot(modelOptions);
        Assert.True(initial.IsNewDatabase);
        Assert.Equal("False", initial.Options[DatabaseOptionIds.EncryptionEnabled]);

        var newDbOptions = new DatabasePropertiesOptionsModel(key => key);
        newDbOptions.Load(initial);
        var newDbEntry = newDbOptions.Entries.Single(entry => entry.Id == DatabaseOptionIds.EncryptionEnabled);
        Assert.Equal(PropertyEditorKind.ReadOnly, newDbEntry.Editor);

        newDbOptions.SetValue(DatabaseOptionIds.EncryptionEnabled, "True");
        Assert.False(newDbOptions.HasChanges);

        var model = new NewDatabaseModel();
        model.ApplyDefaults(SampleDefaults);
        model.DatabaseName = "Sales";
        var batches = model.BuildBatches(newDbOptions);
        Assert.Single(batches);
        Assert.DoesNotContain(batches, b => b.Contains("ENCRYPTION", StringComparison.OrdinalIgnoreCase));
    }
}
