using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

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
    private const uint LinuxOwnership = 0x0018; // STATX_UID | STATX_GID
    private const int LinuxNoData = 61; // ENODATA
    private const int LinuxNotSupported = 95; // EOPNOTSUPP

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
        bool overwrite = OperatingSystem.IsLinux()
            ? CheckLinuxDestination(destination.FullName) != null
            : destination.Exists;
        if (overwrite && !OperatingSystem.IsLinux())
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
            {
                using (var writer = new StreamWriter(stream, encoding.CreateEncoding(), leaveOpen: true))
                {
                    writer.NewLine = isText ? "\n" : "\r\n";
                    if (options.IncludeHeaders)
                        WriteRow(writer, columns);
                    int count = rows.Count;
                    for (int i = 0; i < count; i++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        WriteRow(writer, rows.Read(i));
                    }
                }

                if (overwrite && !OperatingSystem.IsWindows())
                {
                    if (OperatingSystem.IsLinux())
                        PreserveLinuxAccess(destination.FullName, stream.SafeFileHandle);
                    else
                        File.SetUnixFileMode(stream.SafeFileHandle, File.GetUnixFileMode(destination.FullName));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination.FullName, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }

        void WriteRow(StreamWriter writer, IReadOnlyList<string?> fields)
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

    private static LinuxFileStatus? CheckLinuxDestination(string path)
    {
        const int currentDirectory = -100; // AT_FDCWD
        const int noFollow = 0x100; // AT_SYMLINK_NOFOLLOW
        const uint metadata = LinuxOwnership | 0x0003; // STATX_UID | STATX_GID | STATX_TYPE | STATX_MODE
        const int fileTypeMask = 0xf000;
        const int regularFile = 0x8000;
        const int writeAccess = 2; // W_OK
        const int effectiveIds = 0x200; // AT_EACCESS
        const int noSuchFile = 2; // ENOENT

        // Save already resolved any selected symlink. Inspect metadata and permissions without
        // opening the destination for write. A FIFO could otherwise block waiting for a reader.
        if (Statx(currentDirectory, path, noFollow, metadata, out var status) != 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error == noSuchFile)
                return null;
            throw DestinationAccessError(path, error);
        }

        if ((status.Mask & metadata) != metadata || (status.Mode & fileTypeMask) != regularFile)
            throw new IOException(Localizer.CoreText("GridExportRegularFileRequired", path));

        if (FAccessAt(currentDirectory, path, writeAccess, effectiveIds) != 0)
            throw DestinationAccessError(path, Marshal.GetLastPInvokeError());

        return status;
    }

    [SupportedOSPlatform("linux")]
    private static void PreserveLinuxAccess(string path, SafeFileHandle stagedFile)
    {
        const string accessAcl = "system.posix_acl_access";
        const int emptyPath = 0x1000; // AT_EMPTY_PATH
        const int permissionMask = 0x0fff;
        var destination = CheckLinuxDestination(path) ?? throw new FileNotFoundException(null, path);
        var mode = (UnixFileMode)(destination.Mode & permissionMask);

        nint aclSize = LGetXattr(path, accessAcl, null, 0);
        byte[]? acl = null;
        if (aclSize < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error is not (LinuxNoData or LinuxNotSupported))
                throw DestinationAccessError(path, error);
        }
        else
        {
            acl = new byte[(int)aclSize];
            nint bytesRead = LGetXattr(path, accessAcl, acl, (nuint)acl.Length);
            if (bytesRead < 0)
                throw DestinationAccessError(path, Marshal.GetLastPInvokeError());
            if (bytesRead != aclSize)
                throw PreservePermissionsError(path);
        }

        if (StatxHandle(stagedFile, "", emptyPath, LinuxOwnership, out var staged) != 0)
            throw DestinationAccessError(path, Marshal.GetLastPInvokeError());
        if ((staged.Mask & LinuxOwnership) != LinuxOwnership)
            throw PreservePermissionsError(path);

        if (staged.UserId != destination.UserId || staged.GroupId != destination.GroupId)
        {
            // Keep the staged data private while assigning it to a different owner or group.
            File.SetUnixFileMode(stagedFile, UnixFileMode.None);
            if (FChown(stagedFile, destination.UserId, destination.GroupId) != 0)
                throw DestinationAccessError(path, Marshal.GetLastPInvokeError());
        }

        // Install the destination ACL before applying mode bits, which include its group
        // mask. If the destination has no ACL, remove any inherited from the folder.
        if (acl != null)
        {
            if (FSetXattr(stagedFile, accessAcl, acl, (nuint)acl.Length, 0) != 0)
                throw DestinationAccessError(path, Marshal.GetLastPInvokeError());
        }
        else if (FRemoveXattr(stagedFile, accessAcl) != 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error is not (LinuxNoData or LinuxNotSupported))
                throw DestinationAccessError(path, error);
        }

        File.SetUnixFileMode(stagedFile, mode);
        if (File.GetUnixFileMode(stagedFile) != mode)
            throw PreservePermissionsError(path);
    }

    private static IOException DestinationAccessError(string path, int error) =>
        new(Localizer.CoreText("GridExportDestinationAccessFailed", path, Marshal.GetPInvokeErrorMessage(error)));

    private static IOException PreservePermissionsError(string path) =>
        new(Localizer.CoreText("GridExportPreservePermissionsFailed", path));

    // The Linux statx ABI has the same size and field offsets on all architectures.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxFileStatus
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(20)] public uint UserId;
        [FieldOffset(24)] public uint GroupId;
        [FieldOffset(28)] public ushort Mode;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxFileStatus status);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int StatxHandle(SafeFileHandle file, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxFileStatus status);

    [DllImport("libc", EntryPoint = "faccessat", SetLastError = true)]
    private static extern int FAccessAt(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int mode, int flags);

    [DllImport("libc", EntryPoint = "fchown", SetLastError = true)]
    private static extern int FChown(SafeFileHandle file, uint userId, uint groupId);

    [DllImport("libc", EntryPoint = "lgetxattr", SetLastError = true)]
    private static extern nint LGetXattr([MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [Out] byte[]? value, nuint size);

    [DllImport("libc", EntryPoint = "fsetxattr", SetLastError = true)]
    private static extern int FSetXattr(SafeFileHandle file, [MarshalAs(UnmanagedType.LPUTF8Str)] string name,
        byte[] value, nuint size, int flags);

    [DllImport("libc", EntryPoint = "fremovexattr", SetLastError = true)]
    private static extern int FRemoveXattr(SafeFileHandle file, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
}
