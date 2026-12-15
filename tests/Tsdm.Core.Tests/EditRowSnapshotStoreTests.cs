using System.Globalization;
using Xunit;

namespace Tsdm.Core.Tests;

[Collection(nameof(MemoryMeasurement))]
public sealed class EditRowSnapshotStoreTests
{
    [Fact]
    public void OE007_07_AllRowsSpoolOriginalsAndRetainEditableSnapshots()
    {
        using var directory = new TemporaryDirectory();
        var paths = new AppPaths(directory.Path, directory.Path, directory.Path, directory.Path);
        var metadata = new EditRowsTableMetadata("dbo", "Documents",
            [new("Id", "int", false), new("Payload", "varbinary", false), new("Amount", "decimal", false), new("Name", "nvarchar", false)],
            [0]);
        using var display = ResultRowStore.Create(paths, metadata.Columns.Count);
        using var state = new EditRowsState(metadata, paths, display);

        var amount = new EditRowsDecimalValue(36, 6, false, 1234, 5678, 9000, 20);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        for (int i = 0; i < 256; i++)
        {
            var bytes = new byte[512 * 1024];
            bytes[^1] = (byte)i;
            state.AppendRow(new EditRowSnapshot(
                [i.ToString(CultureInfo.InvariantCulture), "<Binary data>", "<Unable to read data>", "Document"],
                [i, bytes, amount, "Document"], [false, false, true, false]));
        }

        Assert.True(GC.GetTotalMemory(forceFullCollection: true) - before < 16L * 1024 * 1024);
        Assert.Equal(256, state.RowCount);
        Assert.True(state.IsCellReadOnly(230, 2));
        Assert.True(state.SetCellText(230, 3, "Edited"));
        Assert.True(state.TryBuildPendingUpdates(out var updates, out _));
        Assert.Equal("Edited", Assert.Single(updates).Value);
        var original = state.GetRow(230);
        Assert.Equal(230, Assert.IsType<byte[]>(original.OriginalValues[1])[^1]);
        Assert.Equal(amount, Assert.IsType<EditRowsDecimalValue>(original.OriginalValues[2]));
        state.ApplyCommittedRow(230, original with { DisplayValues = ["230", "<Binary data>", "<Unable to read data>", "Edited"] });
        state.RemoveRow(0);
        Assert.False(state.HasPendingRowEdit);
        Assert.Equal("Edited", state.GetCellDisplayText(229, 3));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
