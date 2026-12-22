using System.Text;

namespace Tsdm.Core;

/// <summary>One file to write for the Generate Scripts file target (DLG-009 §5, §7 rule 10).</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="Text">Script text with LF line endings outside literals and quoted names.</param>
public sealed record GenerateScriptsFile(string Path, string Text);

/// <summary>Builds and writes the Generate Scripts "Save as script file" output: one script file,
/// or one file per object named <c>&lt;schema&gt;.&lt;object&gt;.&lt;Type&gt;.sql</c> (DLG-009 §5,
/// §7 rule 10, §10).</summary>
public static class GenerateScriptsFileTarget
{
    /// <summary>Line endings of generated files: CR LF † for compatibility with the engine's own
    /// tooling (DLG-009 §10).</summary>
    public const LineEndingStyle DefaultLineEnding = LineEndingStyle.CrLf;

    /// <summary>File extension of generated script files (DLG-009 §5).</summary>
    public const string FileExtension = ".sql";

    /// <summary>Lists the files the target writes for <paramref name="result"/>. Failed units are
    /// left out (DLG-009 §7 rule 8). In one-file-per-object mode every file starts with the
    /// <c>USE</c> statement that precedes its object, so each file runs on its own, and the DROP
    /// and CREATE passes of one object share its file.</summary>
    public static IReadOnlyList<GenerateScriptsFile> BuildFiles(
        GenerateScriptsGenerationResult result,
        GenerateScriptsOptionsSnapshot options,
        string batchSeparator = "GO")
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.OutputPath);

        if (options.FileMode == GenerateScriptsFileMode.SingleFile)
            return [new GenerateScriptsFile(options.OutputPath, result.ToScript(batchSeparator))];

        var files = new List<(string Name, List<GenerateScriptsUnit> Units)>();
        var byName = new Dictionary<string, List<GenerateScriptsUnit>>(StringComparer.Ordinal);
        GenerateScriptsUnit? context = null;
        foreach (var unit in result.OutputUnits)
        {
            if (unit.Kind == GenerateScriptsUnitKind.DatabaseContext)
            {
                context = unit;
                continue;
            }
            if (unit.Failed || unit.Batches.Count == 0)
                continue;

            string name = GetFileName(unit);
            if (!byName.TryGetValue(name, out var units))
            {
                units = [];
                if (context is not null)
                    units.Add(context);
                byName[name] = units;
                files.Add((name, units));
            }
            units.Add(unit);
        }

        return files
            .Select(file => new GenerateScriptsFile(
                Path.Combine(options.OutputPath, file.Name),
                new GenerateScriptsGenerationResult(result.DatabaseName, file.Units).ToScript(batchSeparator)))
            .ToArray();
    }

    /// <summary>File name for one unit in one-file-per-object mode: <c>&lt;schema&gt;.&lt;object&gt;.&lt;Type&gt;.sql</c>,
    /// or <c>&lt;object&gt;.&lt;Type&gt;.sql</c> for objects without a schema (DLG-009 §5). Characters
    /// that cannot appear in a file name are replaced with <c>_</c>.</summary>
    public static string GetFileName(GenerateScriptsUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return GetFileName(unit.SchemaName, unit.ObjectName, unit.TypeName);
    }

    /// <summary>File name for one streamed unit header in one-file-per-object mode.</summary>
    public static string GetFileName(GenerateScriptsUnitHeader unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return GetFileName(unit.SchemaName, unit.ObjectName, unit.TypeName);
    }

    private static string GetFileName(string? schemaName, string objectName, string typeName)
    {
        var name = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(schemaName))
            name.Append(Sanitize(schemaName)).Append('.');
        name.Append(Sanitize(objectName)).Append('.').Append(Sanitize(typeName)).Append(FileExtension);
        return name.ToString();
    }

    /// <summary>Writes <paramref name="files"/> with the chosen encoding and CR LF line endings.
    /// Append to File adds to existing files; otherwise an existing file is replaced only when
    /// Overwrite existing file is on (DLG-009 §5, §7 rule 10). One-file-per-object creates the
    /// directory when it is missing. Cancellation is checked between files, so files already
    /// written remain (DLG-009 §7 rule 9).</summary>
    /// <exception cref="GenerateScriptsFileExistsException">A file exists and neither Overwrite
    /// existing file nor Append to File is on. Nothing is written in that case.</exception>
    public static async Task WriteAsync(
        IReadOnlyList<GenerateScriptsFile> files,
        GenerateScriptsOptionsSnapshot options,
        LineEndingStyle lineEnding = DefaultLineEnding,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(options);

        bool append = options.Advanced.AppendToFile;
        if (!append && !options.OverwriteExistingFile)
        {
            var existing = files.FirstOrDefault(file => File.Exists(file.Path));
            if (existing is not null)
                throw new GenerateScriptsFileExistsException(existing.Path);
        }

        if (options.FileMode == GenerateScriptsFileMode.OneFilePerObject)
            Directory.CreateDirectory(options.OutputPath);

        var format = new TextFileFormat(options.GetTextFileEncoding(), lineEnding);
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await WriteFileAsync(file, format, append, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task WriteFileAsync(
        GenerateScriptsFile file,
        TextFileFormat format,
        bool append,
        CancellationToken cancellationToken)
    {
        bool appending = append && File.Exists(file.Path) && new FileInfo(file.Path).Length > 0;
        string text = GenerateScriptsGenerationResult.NormalizeLineEndings(file.Text, format.NewLine);
        byte[] bytes = TextFileCodec.Encode(text, format, preserveExistingLineEndings: true);
        int skip = 0;
        if (appending)
        {
            // The byte order mark belongs only at the start of the file.
            skip = format.Encoding.CreateEncoding().GetPreamble().Length;
        }

        await using var stream = new FileStream(
            file.Path,
            appending ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.None);
        await stream.WriteAsync(bytes.AsMemory(skip), cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Sanitize(string value)
    {
        var chars = value.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] is '/' or '\\' or '\0' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(chars[i]))
                chars[i] = '_';
        }
        return new string(chars);
    }
}

/// <summary>Raised when a Generate Scripts output file already exists and Overwrite existing file
/// is off (DLG-009 §5).</summary>
public sealed class GenerateScriptsFileExistsException : IOException
{
    public GenerateScriptsFileExistsException(string path)
        : base(Localizer.CoreText("GenerateScriptsFileExists", path))
    {
        Path = path;
    }

    public GenerateScriptsFileExistsException()
        : base()
    {
        Path = string.Empty;
    }

    public GenerateScriptsFileExistsException(string message, Exception innerException)
        : base(message, innerException)
    {
        Path = string.Empty;
    }

    /// <summary>The existing file.</summary>
    public string Path { get; }
}
