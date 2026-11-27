using System.Globalization;

namespace Tsdm.Core;

public enum GridResultFileType
{
    Csv,
    Text,
    Json,
    Xml,
    Excel,
    Markdown,
    AllFiles
}

public sealed record GridResultSaveLocation(GridResultFileType FileType = GridResultFileType.Csv, string? Directory = null);

public enum GridResultEncoding
{
    Utf8,
    Utf8Bom,
    Unicode,
    Ansi
}

public sealed record GridResultSaveOptions(GridResultFileType FileType, bool IncludeHeaders, GridResultEncoding Encoding);

/// <summary>Streams a completed result set to a delimited file (RS-002 §5 and §7).</summary>
public static class GridResultExport
{
    public static bool CanWrite(GridResultFileType type) =>
        type is GridResultFileType.Csv or GridResultFileType.Text or GridResultFileType.AllFiles;

    internal static char CsvSeparator(CultureInfo culture)
    {
        var separator = culture.TextInfo.ListSeparator;
        return separator.Length == 1 && separator[0] != '"' &&
            !char.IsWhiteSpace(separator[0]) && !char.IsControl(separator[0]) ? separator[0] : ',';
    }

    /// <summary>Publishes the file only after the entire result has been written and flushed.
    /// A canceled or failed export leaves any existing destination intact.</summary>
    public static void Save(string path, ResultRowStore rows, IReadOnlyList<string> columns,
        GridResultSaveOptions options, CultureInfo culture, bool quoteCsv, bool retainLineBreaks,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanWrite(options.FileType))
            throw new ArgumentOutOfRangeException(nameof(options));

        var isText = options.FileType == GridResultFileType.Text;
        var separator = isText ? '\t' : CsvSeparator(culture);
        var encoding = options.Encoding switch
        {
            GridResultEncoding.Utf8Bom => TextFileEncoding.Utf8Bom,
            GridResultEncoding.Unicode => TextFileEncoding.Utf16Le,
            GridResultEncoding.Ansi when culture.TextInfo.ANSICodePage > 0 =>
                new TextFileEncoding(culture.TextInfo.ANSICodePage, HasBom: false),
            _ => TextFileEncoding.Utf8
        };

        var destination = new FileInfo(path);
        if (destination.LinkTarget != null && destination.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target)
            destination = target;
        bool overwrite = destination.Exists;
        if (overwrite)
        {
            // Replacing a directory entry needs directory access only. Check that the
            // existing file itself can be written, too, without truncating it.
            using var handle = File.OpenHandle(destination.FullName, FileMode.Open, FileAccess.Write);
        }
        var temporary = Path.Combine(destination.DirectoryName!, $".tsdm-{Guid.NewGuid():N}.tmp");
        var streamOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        var stream = new FileStream(temporary, streamOptions);
        try
        {
            using (stream)
            using (var writer = new StreamWriter(stream, encoding.CreateEncoding()))
            {
                writer.NewLine = isText ? "\n" : "\r\n";
                if (options.IncludeHeaders)
                    WriteRow(columns);
                int count = rows.Count;
                for (int i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    WriteRow(rows.Read(i));
                }

                void WriteRow(IReadOnlyList<string?> fields)
                {
                    for (int i = 0; i < fields.Count; i++)
                    {
                        if (i > 0)
                            writer.Write(separator);
                        string field = fields[i] ?? "NULL";
                        if (!retainLineBreaks && field.AsSpan().IndexOfAny('\r', '\n', '\t') >= 0)
                            field = field.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
                        if (!isText && quoteCsv &&
                            (field.Contains(separator, StringComparison.Ordinal) || field.AsSpan().IndexOfAny('"', '\r', '\n') >= 0))
                        {
                            writer.Write('"');
                            writer.Write(field.Replace("\"", "\"\"", StringComparison.Ordinal));
                            writer.Write('"');
                        }
                        else
                            writer.Write(field);
                    }
                    writer.WriteLine();
                }
            }

            if (overwrite && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(destination.FullName));
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination.FullName, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
