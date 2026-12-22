using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class WindowsPortablePackagingTests : IDisposable
{
    private static readonly byte[] BundleSignature =
        Convert.FromHexString("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae");

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("tsdm-win-pkg-");

    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    public void S38_WindowsPortableScriptsPassPortableMarkerAndVerifyArchive()
    {
        var repoRoot = FindRepoRoot();
        var sh = File.ReadAllText(Path.Combine(repoRoot, "packaging", "windows", "build-portable.sh"));
        var ps1 = File.ReadAllText(Path.Combine(repoRoot, "packaging", "windows", "build-portable.ps1"));

        foreach (var script in new[] { sh, ps1 })
        {
            Assert.Contains("-r win-x64", script, StringComparison.Ordinal);
            Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
            Assert.Contains("-p:TsdmWindowsPortable=true", script, StringComparison.Ordinal);
            Assert.Contains("-p:PublishReadyToRun=true", script, StringComparison.Ordinal);
            Assert.Contains("-p:PublishSingleFile=true", script, StringComparison.Ordinal);
            Assert.Contains("-p:IncludeNativeLibrariesForSelfExtract=true", script, StringComparison.Ordinal);
            Assert.Contains("-p:EnableCompressionInSingleFile=true", script, StringComparison.Ordinal);
            Assert.Contains("-p:DebugType=none", script, StringComparison.Ordinal);
            Assert.Contains("-p:DebugSymbols=false", script, StringComparison.Ordinal);
            Assert.Contains("-warnaserror", script, StringComparison.Ordinal);
            Assert.Contains("TSDM.exe", script, StringComparison.Ordinal);
            Assert.Contains("verify-portable.cs", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void S38_WindowsPortableScriptRejectsUntaggedCheckout()
    {
        if (!OperatingSystem.IsLinux())
            return;

        var repo = CreateTempGitRepoWithBuildScript("untagged");
        var result = RunProcess("bash", [Path.Combine(repo, "packaging", "windows", "build-portable.sh")], repo);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("vX.Y.Z release tag", result.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public void S38_WindowsPortableScriptRejectsMultipleReleaseTagsOnHead()
    {
        if (!OperatingSystem.IsLinux())
            return;

        var repo = CreateTempGitRepoWithBuildScript("multi-tag");
        Assert.Equal(0, RunProcess("git", ["tag", "v1.4.0"], repo).ExitCode);
        Assert.Equal(0, RunProcess("git", ["tag", "v1.4.1"], repo).ExitCode);

        var result = RunProcess("bash", [Path.Combine(repo, "packaging", "windows", "build-portable.sh")], repo);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("multiple release tags", result.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public void S38_WindowsPortableVerifierChecksTaggedVersionAndPortableMarker()
    {
        var repoRoot = FindRepoRoot();
        var verifier = Path.Combine(repoRoot, "packaging", "windows", "verify-portable.cs");

        var validZip = CreatePortableZip("valid.zip", "1.4.0+abcdef1", new Version(1, 4, 0, 0), "WindowsPortable",
            compressBundleEntries: true);
        var ok = RunVerifier(verifier, validZip, "1.4.0");
        Assert.True(ok.ExitCode == 0, $"Expected success, got {ok.ExitCode}: {ok.StdErr}");
        Assert.Contains("version=1.4.0", ok.StdOut, StringComparison.Ordinal);
        Assert.Contains("TsdmPackage=WindowsPortable", ok.StdOut, StringComparison.Ordinal);

        // Wrong expected version fails.
        var wrongVersion = RunVerifier(verifier, validZip, "1.4.1");
        Assert.NotEqual(0, wrongVersion.ExitCode);
        Assert.Contains("AssemblyVersion", wrongVersion.StdErr, StringComparison.Ordinal);

        // Fallback MinVer version is rejected.
        var fallback = RunVerifier(verifier, validZip, "0.0.0-dev.0");
        Assert.NotEqual(0, fallback.ExitCode);

        // Missing portable marker fails.
        var missingMarkerZip = CreatePortableZip("no-marker.zip", "1.4.0", new Version(1, 4, 0, 0), packageMarker: null,
            compressBundleEntries: false);
        var missingMarker = RunVerifier(verifier, missingMarkerZip, "1.4.0");
        Assert.NotEqual(0, missingMarker.ExitCode);
        Assert.Contains("TsdmPackage", missingMarker.StdErr, StringComparison.Ordinal);

        // Wrong package marker (AppImage instead of WindowsPortable) fails.
        var wrongMarkerZip = CreatePortableZip("wrong-marker.zip", "1.4.0", new Version(1, 4, 0, 0), "AppImage",
            compressBundleEntries: false);
        var wrongMarker = RunVerifier(verifier, wrongMarkerZip, "1.4.0");
        Assert.NotEqual(0, wrongMarker.ExitCode);
        Assert.Contains("WindowsPortable", wrongMarker.StdErr, StringComparison.Ordinal);

        // Stray PDB file in the archive fails.
        var pdbZip = CreatePortableZip("with-pdb.zip", "1.4.0", new Version(1, 4, 0, 0), "WindowsPortable",
            compressBundleEntries: false, includeStrayPdb: true);
        var withPdb = RunVerifier(verifier, pdbZip, "1.4.0");
        Assert.NotEqual(0, withPdb.ExitCode);
        Assert.Contains("debug symbols", withPdb.StdErr, StringComparison.Ordinal);

        // Missing theme palettes fails.
        var noThemesZip = CreatePortableZip("no-themes.zip", "1.4.0", new Version(1, 4, 0, 0), "WindowsPortable",
            compressBundleEntries: false, includeThemes: false);
        var noThemes = RunVerifier(verifier, noThemesZip, "1.4.0");
        Assert.NotEqual(0, noThemes.ExitCode);
        Assert.Contains("TSDM/Themes/Palettes/", noThemes.StdErr, StringComparison.Ordinal);

        // A missing translation satellite fails (ADR-0002).
        var noSatellitesZip = CreatePortableZip("no-satellites.zip", "1.4.0", new Version(1, 4, 0, 0), "WindowsPortable",
            compressBundleEntries: false, includeSatellites: false);
        var noSatellites = RunVerifier(verifier, noSatellitesZip, "1.4.0");
        Assert.NotEqual(0, noSatellites.ExitCode);
        Assert.Contains("pt-BR/Tsdm.App.resources.dll", noSatellites.StdErr, StringComparison.Ordinal);
    }

    private string CreateTempGitRepoWithBuildScript(string name)
    {
        var repoRoot = FindRepoRoot();
        var repo = Path.Combine(_temp.FullName, name);
        var windowsDir = Path.Combine(repo, "packaging", "windows");
        Directory.CreateDirectory(windowsDir);
        File.Copy(
            Path.Combine(repoRoot, "packaging", "windows", "build-portable.sh"),
            Path.Combine(windowsDir, "build-portable.sh"));

        Assert.Equal(0, RunProcess("git", ["init"], repo).ExitCode);
        Assert.Equal(0, RunProcess("git", ["config", "user.email", "test@example.com"], repo).ExitCode);
        Assert.Equal(0, RunProcess("git", ["config", "user.name", "Test"], repo).ExitCode);
        Assert.Equal(0, RunProcess("git", ["add", "."], repo).ExitCode);
        Assert.Equal(0, RunProcess("git", ["commit", "-m", "init"], repo).ExitCode);
        return repo;
    }

    private string CreatePortableZip(
        string fileName,
        string informationalVersion,
        Version assemblyVersion,
        string? packageMarker,
        bool compressBundleEntries,
        bool includeStrayPdb = false,
        bool includeThemes = true,
        bool includeSatellites = true)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["Tsdm.App.dll"] = BuildSyntheticAssembly("Tsdm.App", assemblyVersion, informationalVersion, packageMarker),
            ["Tsdm.Core.dll"] = BuildSyntheticAssembly("Tsdm.Core", assemblyVersion, informationalVersion, null),
            ["Tsdm.Data.dll"] = BuildSyntheticAssembly("Tsdm.Data", assemblyVersion, informationalVersion, null),
            ["Tsdm.Scripting.dll"] = BuildSyntheticAssembly("Tsdm.Scripting", assemblyVersion, informationalVersion, null)
        };
        if (includeSatellites)
        {
            foreach (var name in new[] { "Tsdm.App.resources", "Tsdm.Core.resources" })
                entries[$"pt-BR/{name}.dll"] = BuildSyntheticAssembly(name, assemblyVersion, informationalVersion, null);
        }
        var exeBytes = BuildSingleFileBundleExe(entries, compressBundleEntries);

        var zipPath = Path.Combine(_temp.FullName, fileName);
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        WriteZipEntry(archive, "TSDM/TSDM.exe", exeBytes);
        if (includeThemes)
        {
            WriteZipEntry(archive, "TSDM/Themes/Palettes/Light.json", "{}"u8.ToArray());
            WriteZipEntry(archive, "TSDM/Themes/EditorPalettes/LightExtraContrast.json", "{}"u8.ToArray());
        }

        if (includeStrayPdb)
            WriteZipEntry(archive, "TSDM/libSkiaSharp.pdb", "pdb"u8.ToArray());

        return zipPath;
    }

    private static void WriteZipEntry(ZipArchive archive, string name, byte[] data)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(data);
    }

    private static byte[] BuildSyntheticAssembly(
        string simpleName,
        Version assemblyVersion,
        string informationalVersion,
        string? packageMarker)
    {
        var assemblyName = new AssemblyName(simpleName) { Version = assemblyVersion };
        var builder = new PersistedAssemblyBuilder(assemblyName, typeof(object).Assembly);
        builder.DefineDynamicModule(simpleName + ".dll");

        var infoCtor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!;
        builder.SetCustomAttribute(new CustomAttributeBuilder(infoCtor, [informationalVersion]));

        if (packageMarker is not null)
        {
            var metaCtor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
            builder.SetCustomAttribute(new CustomAttributeBuilder(metaCtor, ["TsdmPackage", packageMarker]));
        }

        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }

    private static byte[] BuildSingleFileBundleExe(
        IReadOnlyDictionary<string, byte[]> files,
        bool compressEntries)
    {
        using var stream = new MemoryStream();
        // Minimal MZ PE header prefix (64 bytes) so the verifier sees a Windows PE executable.
        var stub = new byte[64];
        stub[0] = (byte)'M';
        stub[1] = (byte)'Z';
        stream.Write(stub);

        var manifestEntries = new List<(string Name, long Offset, long Size, long CompressedSize)>();
        foreach (var (name, raw) in files)
        {
            var offset = stream.Position;
            if (compressEntries)
            {
                using var compressed = new MemoryStream();
                using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                    deflate.Write(raw);
                var payload = compressed.ToArray();
                stream.Write(payload);
                manifestEntries.Add((name, offset, raw.Length, payload.Length));
            }
            else
            {
                stream.Write(raw);
                manifestEntries.Add((name, offset, raw.Length, 0));
            }
        }

        var headerOffset = stream.Position;
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(6u); // majorVersion (v6 bundle format)
        writer.Write(0u); // minorVersion
        writer.Write(manifestEntries.Count);
        writer.Write("tsdm-test-bundle"); // 7-bit length-prefixed UTF-8 string
        // depsJson (offset, size), runtimeConfig (offset, size), flags
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(0UL);

        foreach (var (name, offset, size, compressedSize) in manifestEntries)
        {
            writer.Write(offset);
            writer.Write(size);
            writer.Write(compressedSize);
            writer.Write((byte)1); // FileType.Assembly
            writer.Write(name);
        }

        writer.Flush();

        // Apphost locator: 8-byte header offset followed immediately by the 32-byte bundle signature.
        Span<byte> offsetBytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(offsetBytes, headerOffset);
        stream.Write(offsetBytes);
        stream.Write(BundleSignature);

        return stream.ToArray();
    }

    private (int ExitCode, string StdOut, string StdErr) RunVerifier(string verifierPath, string zipPath, string expectedVersion)
    {
        var env = new Dictionary<string, string?>();
        // When running in a read-only HOME sandbox, give dotnet run a writable temp home while
        // keeping the existing NuGet package cache reachable.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && !CanWriteDirectory(home))
        {
            var tempHome = Path.Combine(_temp.FullName, "dotnet-home");
            Directory.CreateDirectory(tempHome);
            env["HOME"] = tempHome;
            env["DOTNET_CLI_HOME"] = tempHome;
            env["NUGET_PACKAGES"] = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                ?? Path.Combine(home, ".nuget", "packages");
        }

        return RunProcess("dotnet", ["run", verifierPath, "--", zipPath, expectedVersion], _temp.FullName, env);
    }

    private static bool CanWriteDirectory(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, ".tsdm-write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (int ExitCode, string StdOut, string StdErr) RunProcess(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var arg in arguments)
            startInfo.ArgumentList.Add(arg);
        if (environment is not null)
        {
            foreach (var (key, value) in environment)
                startInfo.Environment[key] = value;
        }

        using var process = Process.Start(startInfo)!;
        var stdOut = process.StandardOutput.ReadToEnd();
        var stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdOut, stdErr);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "packaging", "windows", "build-portable.sh")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing packaging/windows/build-portable.sh.");
    }
}
