#:sdk Microsoft.NET.Sdk
#:property TargetFramework=net10.0
#:property ImportDirectoryBuildProps=false
#:property ImportDirectoryPackagesProps=false
#:property PublishAot=false
#:property NuGetAudit=false
#:property RestoreIgnoreFailedSources=true
#:property Nullable=enable
#:property ImplicitUsings=enable

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: dotnet run packaging/windows/verify-portable.cs -- <zip-path> <expected-version>");
    return 2;
}

var zipPath = args[0];
var expectedVersion = args[1].Trim();
if (expectedVersion.StartsWith('v') || expectedVersion.StartsWith('V'))
{
    Console.Error.WriteLine($"Expected version '{expectedVersion}' must not include a leading 'v'.");
    return 2;
}

if (!TryParseExpectedVersion(expectedVersion, out var expectedAssemblyVersion))
{
    Console.Error.WriteLine($"Expected version '{expectedVersion}' is not a valid release version (X.Y.Z or X.Y.Z-prerelease).");
    return 2;
}

if (!File.Exists(zipPath))
{
    Console.Error.WriteLine($"Zip file not found: {zipPath}");
    return 1;
}

try
{
    VerifyZip(zipPath, expectedVersion, expectedAssemblyVersion);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Verification failed: {ex.Message}");
    return 1;
}

static void VerifyZip(string zipPath, string expectedVersion, Version expectedAssemblyVersion)
{
    using var archive = ZipFile.OpenRead(zipPath);
    ZipArchiveEntry? exeEntry = null;
    var paletteCount = 0;
    var editorPaletteCount = 0;

    foreach (var entry in archive.Entries)
    {
        var normalized = entry.FullName.Replace('\\', '/');
        if (!normalized.StartsWith("TSDM/", StringComparison.Ordinal))
            throw new InvalidOperationException($"Unexpected entry outside TSDM/: '{entry.FullName}'.");
        if (normalized.EndsWith('/'))
            continue;
        if (normalized.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Zip must not contain debug symbols: '{entry.FullName}'.");

        if (string.Equals(normalized, "TSDM/TSDM.exe", StringComparison.Ordinal))
        {
            exeEntry = entry;
        }
        else if (normalized.StartsWith("TSDM/Themes/Palettes/", StringComparison.Ordinal) &&
                 normalized.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            paletteCount++;
        }
        else if (normalized.StartsWith("TSDM/Themes/EditorPalettes/", StringComparison.Ordinal) &&
                 normalized.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            editorPaletteCount++;
        }
        else
        {
            throw new InvalidOperationException($"Unexpected file in portable zip: '{entry.FullName}'.");
        }
    }

    if (exeEntry is null)
        throw new InvalidOperationException("Zip is missing TSDM/TSDM.exe.");
    if (paletteCount == 0)
        throw new InvalidOperationException("Zip is missing TSDM/Themes/Palettes/*.json files.");
    if (editorPaletteCount == 0)
        throw new InvalidOperationException("Zip is missing TSDM/Themes/EditorPalettes/*.json files.");

    byte[] exeBytes;
    using (var stream = exeEntry.Open())
    using (var buffer = new MemoryStream())
    {
        stream.CopyTo(buffer);
        exeBytes = buffer.ToArray();
    }

    if (exeBytes.Length < 64 || exeBytes[0] != (byte)'M' || exeBytes[1] != (byte)'Z')
        throw new InvalidOperationException("TSDM/TSDM.exe is not a valid Windows PE executable.");

    var bundledAssemblies = ReadSingleFileBundle(exeBytes);
    string[] requiredAssemblies = ["Tsdm.App.dll", "Tsdm.Core.dll", "Tsdm.Data.dll", "Tsdm.Scripting.dll"];
    foreach (var name in requiredAssemblies)
    {
        if (!bundledAssemblies.TryGetValue(name, out var assemblyBytes))
            throw new InvalidOperationException($"Single-file bundle is missing {name}.");

        VerifyAssemblyMetadata(
            name,
            assemblyBytes,
            expectedVersion,
            expectedAssemblyVersion,
            requirePortableMarker: string.Equals(name, "Tsdm.App.dll", StringComparison.Ordinal));
    }

    // ADR-0002: a single-file publish bundles the satellite assemblies under their culture folder.
    string[] requiredSatellites = ["pt-BR/Tsdm.App.resources.dll", "pt-BR/Tsdm.Core.resources.dll"];
    foreach (var path in requiredSatellites)
    {
        if (!bundledAssemblies.ContainsKey(path))
            throw new InvalidOperationException($"Single-file bundle is missing {path}.");
    }

    Console.WriteLine(
        $"Verified {Path.GetFileName(zipPath)}: version={expectedVersion}, " +
        $"TsdmPackage=WindowsPortable, assemblies={requiredAssemblies.Length}, satellites={requiredSatellites.Length}, " +
        $"palettes={paletteCount}, editorPalettes={editorPaletteCount}.");
}

static Dictionary<string, byte[]> ReadSingleFileBundle(byte[] exeBytes)
{
    // Exact 32-byte signature from Microsoft.NET.HostModel.Bundle (BundleHeader).
    var signature = Convert.FromHexString("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae");
    var signatureOffset = exeBytes.AsSpan().IndexOf(signature);
    if (signatureOffset < 8)
        throw new InvalidOperationException("TSDM/TSDM.exe does not contain a .NET single-file bundle header.");

    var headerOffset = BinaryPrimitives.ReadInt64LittleEndian(exeBytes.AsSpan(signatureOffset - 8, 8));
    if (headerOffset <= 0 || headerOffset >= exeBytes.Length - 12)
        throw new InvalidOperationException($"Invalid single-file bundle header offset: {headerOffset}.");

    var pos = (int)headerOffset;
    var majorVersion = BinaryPrimitives.ReadUInt32LittleEndian(exeBytes.AsSpan(pos, 4));
    pos += 4;
    var minorVersion = BinaryPrimitives.ReadUInt32LittleEndian(exeBytes.AsSpan(pos, 4));
    pos += 4;
    var fileCount = BinaryPrimitives.ReadInt32LittleEndian(exeBytes.AsSpan(pos, 4));
    pos += 4;
    if (fileCount <= 0)
        throw new InvalidOperationException($"Invalid single-file bundle file count: {fileCount}.");

    _ = Read7BitString(exeBytes, ref pos); // bundleId
    if (majorVersion >= 2)
    {
        // depsJson (offset, size), runtimeConfig (offset, size), flags
        pos += 8 * 2 + 8 * 2 + 8;
    }

    var results = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < fileCount; i++)
    {
        var fileOffset = BinaryPrimitives.ReadInt64LittleEndian(exeBytes.AsSpan(pos, 8));
        pos += 8;
        var fileSize = BinaryPrimitives.ReadInt64LittleEndian(exeBytes.AsSpan(pos, 8));
        pos += 8;
        long compressedSize = 0;
        if (majorVersion >= 6)
        {
            compressedSize = BinaryPrimitives.ReadInt64LittleEndian(exeBytes.AsSpan(pos, 8));
            pos += 8;
        }

        _ = exeBytes[pos++]; // fileType
        var relativePath = Read7BitString(exeBytes, ref pos);
        relativePath = relativePath.Replace('\\', '/');
        if (!Path.GetFileName(relativePath).StartsWith("Tsdm.", StringComparison.OrdinalIgnoreCase) ||
            !relativePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        if (fileOffset < 0 || fileSize < 0 || compressedSize < 0)
            throw new InvalidOperationException($"Invalid bundle entry bounds for {relativePath}.");

        byte[] content;
        if (compressedSize == 0)
        {
            if (fileOffset + fileSize > exeBytes.Length)
                throw new InvalidOperationException($"Bundle entry {relativePath} exceeds executable length.");
            content = exeBytes.AsSpan((int)fileOffset, (int)fileSize).ToArray();
        }
        else
        {
            if (fileOffset + compressedSize > exeBytes.Length)
                throw new InvalidOperationException($"Compressed bundle entry {relativePath} exceeds executable length.");
            using var compressed = new MemoryStream(exeBytes, (int)fileOffset, (int)compressedSize, writable: false);
            using var deflate = new DeflateStream(compressed, CompressionMode.Decompress);
            using var output = new MemoryStream((int)fileSize);
            deflate.CopyTo(output);
            content = output.ToArray();
            if (content.Length != fileSize)
                throw new InvalidOperationException($"Decompressed size mismatch for {relativePath}: got {content.Length}, expected {fileSize}.");
        }

        results[relativePath] = content;
    }

    return results;
}

static string Read7BitString(byte[] data, ref int pos)
{
    var length = 0;
    var shift = 0;
    while (true)
    {
        var b = data[pos++];
        length |= (b & 0x7F) << shift;
        if ((b & 0x80) == 0)
            break;
        shift += 7;
    }

    var text = Encoding.UTF8.GetString(data, pos, length);
    pos += length;
    return text;
}

static void VerifyAssemblyMetadata(
    string assemblyName,
    byte[] assemblyBytes,
    string expectedVersion,
    Version expectedAssemblyVersion,
    bool requirePortableMarker)
{
    using var stream = new MemoryStream(assemblyBytes, writable: false);
    using var peReader = new PEReader(stream);
    if (!peReader.HasMetadata)
        throw new InvalidOperationException($"{assemblyName} does not contain .NET metadata.");

    var metadata = peReader.GetMetadataReader();
    var assemblyDef = metadata.GetAssemblyDefinition();
    if (assemblyDef.Version != expectedAssemblyVersion)
    {
        throw new InvalidOperationException(
            $"{assemblyName} AssemblyVersion is '{assemblyDef.Version}', expected '{expectedAssemblyVersion}'.");
    }

    string? informationalVersion = null;
    var packageMarkers = new List<string>();

    foreach (var handle in assemblyDef.GetCustomAttributes())
    {
        var attribute = metadata.GetCustomAttribute(handle);
        var fullName = GetAttributeTypeFullName(metadata, attribute);
        if (string.Equals(fullName, "System.Reflection.AssemblyInformationalVersionAttribute", StringComparison.Ordinal))
        {
            var values = ReadStringFixedArguments(metadata, attribute.Value, 1);
            informationalVersion = values[0];
        }
        else if (string.Equals(fullName, "System.Reflection.AssemblyMetadataAttribute", StringComparison.Ordinal))
        {
            var values = ReadStringFixedArguments(metadata, attribute.Value, 2);
            if (string.Equals(values[0], "TsdmPackage", StringComparison.Ordinal) && values[1] is not null)
                packageMarkers.Add(values[1]!);
        }
    }

    if (string.IsNullOrWhiteSpace(informationalVersion))
        throw new InvalidOperationException($"{assemblyName} is missing AssemblyInformationalVersionAttribute.");

    var productVersion = informationalVersion.Split('+')[0];
    if (!string.Equals(productVersion, expectedVersion, StringComparison.Ordinal))
    {
        throw new InvalidOperationException(
            $"{assemblyName} version is '{productVersion}' (full '{informationalVersion}'), expected '{expectedVersion}'.");
    }

    if (requirePortableMarker)
    {
        if (packageMarkers.Count != 1 || !string.Equals(packageMarkers[0], "WindowsPortable", StringComparison.Ordinal))
        {
            var found = packageMarkers.Count == 0 ? "<missing>" : string.Join(", ", packageMarkers);
            throw new InvalidOperationException(
                $"{assemblyName} AssemblyMetadata(\"TsdmPackage\") is {found}, expected 'WindowsPortable'.");
        }
    }
}

static string? GetAttributeTypeFullName(MetadataReader metadata, CustomAttribute attribute)
{
    EntityHandle typeHandle;
    if (attribute.Constructor.Kind == HandleKind.MemberReference)
    {
        typeHandle = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
    }
    else if (attribute.Constructor.Kind == HandleKind.MethodDefinition)
    {
        typeHandle = metadata.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
    }
    else
    {
        return null;
    }

    if (typeHandle.Kind == HandleKind.TypeReference)
    {
        var typeRef = metadata.GetTypeReference((TypeReferenceHandle)typeHandle);
        var ns = metadata.GetString(typeRef.Namespace);
        var name = metadata.GetString(typeRef.Name);
        return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
    }

    if (typeHandle.Kind == HandleKind.TypeDefinition)
    {
        var typeDef = metadata.GetTypeDefinition((TypeDefinitionHandle)typeHandle);
        var ns = metadata.GetString(typeDef.Namespace);
        var name = metadata.GetString(typeDef.Name);
        return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
    }

    return null;
}

static string?[] ReadStringFixedArguments(MetadataReader metadata, BlobHandle valueHandle, int count)
{
    var reader = metadata.GetBlobReader(valueHandle);
    var prolog = reader.ReadUInt16();
    if (prolog != 0x0001)
        throw new InvalidOperationException($"Invalid custom attribute blob prolog: 0x{prolog:X4}.");

    var result = new string?[count];
    for (var i = 0; i < count; i++)
        result[i] = reader.ReadSerializedString();
    return result;
}

static bool TryParseExpectedVersion(string text, out Version assemblyVersion)
{
    assemblyVersion = null!;
    if (text.Contains('+', StringComparison.Ordinal))
        return false;

    var dash = text.IndexOf('-', StringComparison.Ordinal);
    var core = dash >= 0 ? text[..dash] : text;
    var preRelease = dash >= 0 ? text[(dash + 1)..] : string.Empty;
    if (dash >= 0)
    {
        var identifiers = preRelease.Split('.');
        if (identifiers.Any(id => id.Length == 0 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
            return false;
    }

    var parts = core.Split('.');
    if (parts.Length != 3)
        return false;

    var numbers = new int[3];
    for (var i = 0; i < 3; i++)
    {
        if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit) ||
            !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
        {
            return false;
        }
    }

    // Reject MinVer's untagged fallback version (0.0.0-dev.0 or 0.0.0-dev.0.N).
    if (numbers[0] == 0 && numbers[1] == 0 && numbers[2] == 0 &&
        preRelease.StartsWith("dev.0", StringComparison.Ordinal))
    {
        return false;
    }

    assemblyVersion = new Version(numbers[0], numbers[1], numbers[2], 0);
    return true;
}
