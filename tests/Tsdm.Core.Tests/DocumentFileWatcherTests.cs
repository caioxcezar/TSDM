using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DocumentFileWatcherTests
{
    [Fact]
    public void HasExternalChange_DetectsExternalEditAndClearsAfterAcknowledge()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-watch-");
        var filePath = Path.Combine(tempDir.FullName, "query.sql");
        try
        {
            File.WriteAllText(filePath, "SELECT 1;\n");
            using var watcher = new DocumentFileWatcher();
            watcher.Watch(filePath);

            Assert.False(watcher.HasExternalChange());

            File.WriteAllText(filePath, "SELECT 2;\n");
            Assert.True(watcher.HasExternalChange());

            watcher.AcknowledgeCurrentDiskState();
            Assert.False(watcher.HasExternalChange());
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void HasExternalChange_IgnoresSelfWrites()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-watch-self-");
        var filePath = Path.Combine(tempDir.FullName, "query.sql");
        try
        {
            File.WriteAllText(filePath, "SELECT 1;\n");
            using var watcher = new DocumentFileWatcher();
            watcher.Watch(filePath);

            watcher.BeginSelfWrite();
            File.WriteAllText(filePath, "SELECT 99;\n");
            watcher.EndSelfWrite(filePath);

            Assert.False(watcher.HasExternalChange());
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void HasExternalChange_DetectsAtomicRenameReplacement()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-watch-rename-");
        var filePath = Path.Combine(tempDir.FullName, "query.sql");
        var tmpPath = Path.Combine(tempDir.FullName, "query.sql.tmp");
        try
        {
            File.WriteAllText(filePath, "SELECT 1;\n");
            using var watcher = new DocumentFileWatcher();
            watcher.Watch(filePath);

            File.WriteAllText(tmpPath, "SELECT 123;\n");
            File.Move(tmpPath, filePath, overwrite: true);

            Assert.True(watcher.HasExternalChange());
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public void HasExternalChange_ReturnsFalseWhenFileIsDeleted()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-watch-del-");
        var filePath = Path.Combine(tempDir.FullName, "query.sql");
        try
        {
            File.WriteAllText(filePath, "SELECT 1;\n");
            using var watcher = new DocumentFileWatcher();
            watcher.Watch(filePath);

            File.Delete(filePath);
            Assert.False(watcher.HasExternalChange());
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }
}
