using System.Buffers.Binary;
using System.Reflection.PortableExecutable;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>F-29: the Windows executable carries the TSDM icon, built from the same images as the window icon.</summary>
public class WindowsExecutableIconTests
{
    private const int IconResource = 3;
    private const int GroupIconResource = 14;
    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    [Fact]
    public void F29_IconFileHoldsSixteenTwentyFourThirtyTwoFortyEightSixtyFourAnd256Pixels()
    {
        var frames = ReadIcoFrames(File.ReadAllBytes(AppIconFile("tsdm.ico")));

        Assert.Equal([16, 24, 32, 48, 64, 256], frames.Select(frame => frame.Size));
        Assert.Equal(AppIcon.ExecutableIconSizes, frames.Select(frame => frame.Size));
        foreach (var (size, data) in frames)
        {
            Assert.True(data.AsSpan().StartsWith(PngSignature), $"{size} px frame is not a PNG");
            Assert.Equal(size, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)));
            Assert.Equal(size, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)));
        }
    }

    [AvaloniaFact]
    public void F29_ExecutableIconFramesAreTheWindowAndTitleBarIconImages()
    {
        var frames = ReadIcoFrames(File.ReadAllBytes(AppIconFile("tsdm.ico")));

        foreach (var (size, data) in frames)
            Assert.Equal(ReadAsset(size), data);
        // The window icon and the custom title bar mark use renditions the .ico also holds.
        Assert.Contains(AppIcon.Sizes[^1], AppIcon.ExecutableIconSizes);
        Assert.Contains(32, AppIcon.ExecutableIconSizes);
    }

    [AvaloniaFact]
    public void F29_BuiltAssemblyCarriesTheIconAsAWin32ResourceForTheAppHost()
    {
        // The SDK copies these resources from Tsdm.App.dll into Tsdm.App.exe for win-x64.
        var resources = ReadWin32Resources(typeof(MainWindow).Assembly.Location);

        var group = Assert.Single(resources, resource => resource.Key.Type == GroupIconResource).Value;
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(2)));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4));
        Assert.Equal(AppIcon.ExecutableIconSizes.Length, count);
        for (var index = 0; index < count; index++)
        {
            var entry = group.AsSpan(6 + 14 * index, 14);
            var size = entry[0] == 0 ? 256 : entry[0];
            var id = BinaryPrimitives.ReadUInt16LittleEndian(entry[12..]);
            Assert.Equal(AppIcon.ExecutableIconSizes[index], size);
            Assert.Equal(ReadAsset(size), resources[(IconResource, id)]);
        }
    }

    private static byte[] ReadAsset(int size)
    {
        using var stream = AssetLoader.Open(AppIcon.UriFor(size));
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static List<(int Size, byte[] Data)> ReadIcoFrames(byte[] ico)
    {
        var span = ico.AsSpan();
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(span));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(span[2..]));
        var frames = new List<(int, byte[])>();
        for (var index = 0; index < BinaryPrimitives.ReadUInt16LittleEndian(span[4..]); index++)
        {
            var entry = span.Slice(6 + 16 * index, 16);
            Assert.Equal(entry[0], entry[1]);
            var length = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
            var offset = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
            frames.Add((entry[0] == 0 ? 256 : entry[0], span.Slice(offset, length).ToArray()));
        }
        return frames;
    }

    /// <summary>Reads the PE resource tree (type, then numeric id, then the first language).</summary>
    private static Dictionary<(int Type, int Id), byte[]> ReadWin32Resources(string path)
    {
        using var reader = new PEReader(File.OpenRead(path));
        var directory = reader.PEHeaders.PEHeader!.ResourceTableDirectory;
        Assert.True(directory.Size > 0, "Tsdm.App.dll has no Win32 resources");
        var section = reader.GetSectionData(directory.RelativeVirtualAddress).GetContent().ToArray();
        var resources = new Dictionary<(int, int), byte[]>();
        foreach (var (type, typeDirectory) in Entries(section, 0))
        {
            foreach (var (id, idDirectory) in Entries(section, typeDirectory))
            {
                var (_, dataEntry) = Entries(section, idDirectory)[0];
                var rva = BinaryPrimitives.ReadInt32LittleEndian(section.AsSpan(dataEntry));
                var size = BinaryPrimitives.ReadInt32LittleEndian(section.AsSpan(dataEntry + 4));
                resources[(type, id)] = reader.GetSectionData(rva).GetContent(0, size).ToArray();
            }
        }
        return resources;
    }

    private static List<(int Id, int Offset)> Entries(byte[] section, int offset)
    {
        var span = section.AsSpan();
        var count = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 12)..]) + BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 14)..]);
        var entries = new List<(int, int)>();
        for (var index = 0; index < count; index++)
        {
            var entry = span.Slice(offset + 16 + 8 * index, 8);
            entries.Add((BinaryPrimitives.ReadInt32LittleEndian(entry), BinaryPrimitives.ReadInt32LittleEndian(entry[4..]) & 0x7FFFFFFF));
        }
        return entries;
    }

    private static string AppIconFile(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
                return Path.Combine(directory.FullName, "src", "Tsdm.App", "Assets", "AppIcon", name);
        }
        throw new DirectoryNotFoundException("Repository root not found.");
    }
}
