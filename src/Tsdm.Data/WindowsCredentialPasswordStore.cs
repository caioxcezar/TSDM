using System.ComponentModel;
using System.Runtime.InteropServices;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Remembered connection passwords in the Windows Credential Manager (DLG-001 §10, C-17).
/// Each password is a generic credential of the current user, keyed like the libsecret store by
/// server + authentication + login. Windows protects the stored blob; it is never written in plain text.</summary>
public sealed class WindowsCredentialPasswordStore : IConnectionPasswordStore
{
    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    /// <summary>CRED_MAX_CREDENTIAL_BLOB_SIZE: 5 × 512 bytes.</summary>
    internal const int MaxBlobBytes = 5 * 512;

    /// <summary>Credential Manager target name for <paramref name="key"/>. Each part is URI-escaped so
    /// a server or login containing <c>/</c> cannot collide with another identity.</summary>
    public static string TargetName(ConnectionPasswordKey key) =>
        string.Join('/', "TSDM", "ConnectionPassword", key.Authentication.ToString(),
            Uri.EscapeDataString(key.Server), Uri.EscapeDataString(key.Login));

    public Task<bool> IsAvailableAsync() => Task.FromResult(OperatingSystem.IsWindows());

    public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
        Run<string?>(null, cancellationToken, () =>
        {
            if (!CredReadW(TargetName(key), CredTypeGeneric, 0, out var pointer))
                return null;
            try
            {
                var credential = Marshal.PtrToStructure<Credential>(pointer);
                if (credential.CredentialBlob == 0 || credential.CredentialBlobSize == 0)
                    return string.Empty;
                return Marshal.PtrToStringUni(credential.CredentialBlob, (int)credential.CredentialBlobSize / 2);
            }
            finally
            {
                CredFree(pointer);
            }
        });

    public Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
        CancellationToken cancellationToken = default) =>
        Run(false, cancellationToken, () =>
        {
            var target = TargetName(key);
            if (password is null)
                return CredDeleteW(target, CredTypeGeneric, 0) || Marshal.GetLastPInvokeError() == ErrorNotFound;

            var bytes = password.Length * 2;
            if (bytes > MaxBlobBytes)
                return false;

            var blob = Marshal.StringToCoTaskMemUni(password);
            try
            {
                var credential = new Credential
                {
                    Type = CredTypeGeneric,
                    TargetName = target,
                    Comment = label,
                    CredentialBlobSize = (uint)bytes,
                    CredentialBlob = blob,
                    Persist = CredPersistLocalMachine,
                    UserName = key.Login
                };
                return CredWriteW(ref credential, 0);
            }
            finally
            {
                // Clear the plain-text copy before releasing it.
                for (var offset = 0; offset < bytes; offset++)
                    Marshal.WriteByte(blob, offset, 0);
                Marshal.FreeCoTaskMem(blob);
            }
        });

    private static Task<T> Run<T>(T fallback, CancellationToken token, Func<T> operation) => Task.Run(() =>
    {
        if (!OperatingSystem.IsWindows() || token.IsCancellationRequested)
            return fallback;
        try
        {
            return operation();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or Win32Exception)
        {
            return fallback;
        }
    });

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public nint CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredWriteW(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(nint buffer);
}

/// <summary>Chooses the remembered-password store for the current platform (DLG-001 §10).</summary>
public static class ConnectionPasswordStores
{
    public static IConnectionPasswordStore CreateDefault() => Create(OperatingSystem.IsWindows());

    internal static IConnectionPasswordStore Create(bool windows) =>
        windows ? new WindowsCredentialPasswordStore() : new SecretServicePasswordStore();
}
