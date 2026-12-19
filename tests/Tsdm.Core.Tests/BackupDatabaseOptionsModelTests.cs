using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class BackupDatabaseModelTests
{
    private static string With(BackupDatabaseModel model) =>
        model.BuildScript().ReplaceLineEndings("\n").Split('\n')[1];

    [Fact]
    public void P2011_5_OverwriteAllExistingBackupSetsAddsInit()
    {
        var model = Loaded();
        Assert.StartsWith("WITH NOFORMAT, NOINIT,", With(model), StringComparison.Ordinal);

        model.MediaMode = BackupMediaMode.OverwriteExisting;
        Assert.Equal("WITH NOFORMAT, INIT, NAME = N'Sales-Full Database Backup', SKIP, STATS = 10;", With(model));

        // A new media set formats the media and overwrites it too.
        model.MediaMode = BackupMediaMode.NewMediaSet;
        model.NewMediaSetName = "Nightly";
        model.NewMediaSetDescription = "Rotation 'A'";
        Assert.Equal(
            "WITH FORMAT, INIT, MEDIADESCRIPTION = N'Rotation ''A''', MEDIANAME = N'Nightly', " +
            "NAME = N'Sales-Full Database Backup', SKIP, STATS = 10;",
            With(model));
    }

    [Theory]
    [InlineData(BackupCompression.ServerDefault, null)]
    [InlineData(BackupCompression.Compress, "COMPRESSION")]
    [InlineData(BackupCompression.DoNotCompress, "NO_COMPRESSION")]
    public void P2011_6_CompressionChoiceAddsCompressionOrNoCompression(BackupCompression compression, string? keyword)
    {
        var model = Loaded();
        model.Compression = compression;
        var options = With(model).TrimEnd(';')["WITH ".Length..].Split(", ");

        Assert.Equal(keyword is not null, options.Contains(keyword ?? "COMPRESSION"));
        Assert.Equal(compression == BackupCompression.DoNotCompress, options.Contains("NO_COMPRESSION"));
        Assert.Equal(compression == BackupCompression.Compress, options.Contains("COMPRESSION"));
    }

    [Fact]
    public void P2011_7_VerifyBackupWhenFinishedBuildsARestoreVerifyOnlyOfTheNewestSet()
    {
        var model = new BackupDatabaseModel(verifyNotFound: name => $"No 100% backup of {name}.");
        model.Load(Defaults, "Sales");
        model.AddDestination(new BackupDestination(BackupDestinationKind.Device, "Nightly]Disk"));
        Assert.Null(model.BuildVerifyScript());
        Assert.Equal(model.BuildScript(), model.BuildFullScript());

        model.VerifyWhenFinished = true;
        model.PerformChecksum = true;
        var verify = model.BuildVerifyScript()!.ReplaceLineEndings("\n");
        Assert.Equal(
            "DECLARE @backupSetId int;\n" +
            "SELECT @backupSetId = position FROM msdb.dbo.backupset WHERE database_name = N'Sales' AND backup_set_id = " +
            "(SELECT MAX(backup_set_id) FROM msdb.dbo.backupset WHERE database_name = N'Sales');\n" +
            "IF @backupSetId IS NULL\n" +
            "    RAISERROR(N'No 100%% backup of Sales.', 16, 1);\n" +
            "ELSE\n" +
            "    RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/Sales.bak', [Nightly]]Disk] WITH FILE = @backupSetId, CHECKSUM;",
            verify);
        Assert.Equal(model.BuildScript() + Environment.NewLine + "GO" + Environment.NewLine + model.BuildVerifyScript(),
            model.BuildFullScript());
    }

    [Fact]
    public void P2011_MediaChecksReliabilityAndExpirationOptionsReachTheStatement()
    {
        var model = Loaded();
        model.CheckMediaSet = true;
        model.MediaSetName = "Nightly";
        model.PerformChecksum = true;
        model.ContinueOnError = true;
        model.Description = "Before upgrade";
        model.RetainDays = 7;
        Assert.Equal(
            "WITH NOFORMAT, NOINIT, MEDIANAME = N'Nightly', NAME = N'Sales-Full Database Backup', " +
            "DESCRIPTION = N'Before upgrade', RETAINDAYS = 7, NOSKIP, CHECKSUM, CONTINUE_AFTER_ERROR, STATS = 10;",
            With(model));

        model.Expiration = BackupExpiration.OnDate;
        Assert.Equal("BackupValidationExpireDate", model.ValidateBackupOptions());
        model.ExpireDate = new DateTime(2027, 1, 31, 15, 30, 0);
        Assert.Null(model.ValidateBackupOptions());
        Assert.Contains("EXPIREDATE = N'2027-01-31T00:00:00', NOSKIP", With(model), StringComparison.Ordinal);
        Assert.DoesNotContain("RETAINDAYS", With(model), StringComparison.Ordinal);

        // Check media set applies to the existing media set only.
        model.MediaMode = BackupMediaMode.NewMediaSet;
        Assert.False(model.CanCheckMediaSet);
        Assert.Contains("SKIP", With(model), StringComparison.Ordinal);
        Assert.DoesNotContain("NOSKIP", With(model), StringComparison.Ordinal);
        Assert.DoesNotContain("MEDIANAME = N'Nightly'", With(model), StringComparison.Ordinal);
        model.RetainDays = 1_000_000;
        Assert.Equal(BackupDatabaseModel.MaxRetainDays, model.RetainDays);
    }

    [Fact]
    public void P2011_TailLogAndEncryptionFollowTheirPrerequisites()
    {
        var model = Loaded();
        model.BackUpTailLog = true;
        Assert.False(model.LeavesDatabaseRestoring);
        Assert.DoesNotContain("NORECOVERY", With(model), StringComparison.Ordinal);
        model.BackupType = BackupType.TransactionLog;
        Assert.True(model.LeavesDatabaseRestoring);
        Assert.EndsWith("NORECOVERY, STATS = 10;", With(model), StringComparison.Ordinal);

        // Encryption requires a new media set and a certificate or key.
        model.Encrypt = true;
        Assert.False(model.Encrypt);
        model.MediaMode = BackupMediaMode.NewMediaSet;
        model.Encrypt = true;
        Assert.Equal("BackupValidationEncryptor", model.ValidateBackupOptions());
        model.LoadEncryptors([new(BackupEncryptorKind.Certificate, "Backup]Cert"), new(BackupEncryptorKind.AsymmetricKey, "Key")]);
        Assert.Equal("Backup]Cert", model.Encryptor?.Name);
        model.Algorithm = BackupEncryptionAlgorithm.TripleDes;
        Assert.Null(model.ValidateBackupOptions());
        Assert.Contains("ENCRYPTION(ALGORITHM = TRIPLE_DES_3KEY, SERVER CERTIFICATE = [Backup]]Cert])", With(model), StringComparison.Ordinal);
        model.MediaMode = BackupMediaMode.AppendToExisting;
        Assert.False(model.Encrypt);
        Assert.DoesNotContain("ENCRYPTION", With(model), StringComparison.Ordinal);
    }

    [Fact]
    public void P2011_BackupSetNameFollowsTheDefaultUntilEdited()
    {
        var model = Loaded();
        model.BackupSetName = "Weekly";
        model.BackupType = BackupType.Differential;
        Assert.Equal("Weekly", model.BackupSetName);
        Assert.Contains("NAME = N'Weekly'", With(model), StringComparison.Ordinal);
        model.BackupSetName = "";
        Assert.Equal("Sales-Differential Database Backup", model.BackupSetName);
    }
}
