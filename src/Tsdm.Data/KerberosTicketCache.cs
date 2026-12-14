using System.Runtime.InteropServices;

namespace Tsdm.Data;

public sealed record KerberosTicketStatus(bool HasValidTicket, string? Principal)
{
    public static KerberosTicketStatus None { get; } = new(false, null);
}

public enum KerberosAuthenticationFailure { NoTicket, SpnLookup }

public sealed class KerberosAuthenticationException(
    KerberosAuthenticationFailure failure,
    string message,
    Exception? inner = null) : Exception(message, inner)
{
    public KerberosAuthenticationFailure Failure { get; } = failure;
}

public interface IKerberosTicketCache
{
    Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>True when integrated sign-in uses the signed-in Windows account through SSPI instead
    /// of a <c>kinit</c> ticket cache (DLG-001 §10, C-18).</summary>
    bool UsesWindowsLogon => false;
}

/// <summary>Windows: SqlClient's integrated security signs in through SSPI with the signed-in
/// account, so there is no ticket cache to check. The principal is that account (C-18).</summary>
public sealed class WindowsLogonTicketCache : IKerberosTicketCache
{
    public static IKerberosTicketCache Default { get; } = new WindowsLogonTicketCache();

    public bool UsesWindowsLogon => true;

    public Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(OperatingSystem.IsWindows() && !cancellationToken.IsCancellationRequested
            ? new KerberosTicketStatus(true, AccountName(Environment.UserDomainName, Environment.UserName))
            : KerberosTicketStatus.None);

    /// <summary>Formats the account as <c>DOMAIN\user</c>, or just the user without a domain.</summary>
    internal static string AccountName(string? domain, string user) =>
        string.IsNullOrEmpty(domain) ? user : $"{domain}\\{user}";
}

/// <summary>Chooses how integrated sign-in finds its credentials on the current platform.</summary>
public static class KerberosTicketCaches
{
    public static IKerberosTicketCache Default => Create(OperatingSystem.IsWindows());

    internal static IKerberosTicketCache Create(bool windows) =>
        windows ? WindowsLogonTicketCache.Default : GssApiKerberosTicketCache.Default;
}

public sealed class GssApiKerberosTicketCache : IKerberosTicketCache
{
    private const string GssApi = "libgssapi_krb5.so.2";
    private const uint GssSComplete = 0;
    private const int GssCInitiate = 1;

    // DER-encoded Kerberos v5 mechanism OID: 1.2.840.113554.1.2.2
    private static readonly byte[] Krb5MechanismOid =
        [0x2a, 0x86, 0x48, 0x86, 0xf7, 0x12, 0x01, 0x02, 0x02];

    private readonly string? _cacheNameOverride;

    public GssApiKerberosTicketCache() : this(null) { }

    internal GssApiKerberosTicketCache(string? cacheNameOverride) =>
        _cacheNameOverride = cacheNameOverride;

    public static IKerberosTicketCache Default { get; } = new GssApiKerberosTicketCache();

    public Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() =>
        {
            if (!OperatingSystem.IsLinux() || cancellationToken.IsCancellationRequested)
                return KerberosTicketStatus.None;

            var cacheName = _cacheNameOverride ?? Environment.GetEnvironmentVariable("KRB5CCNAME");
            return Read(cacheName);
        }, cancellationToken);

    internal static KerberosTicketStatus Read(string? cacheName = null)
    {
        if (!OperatingSystem.IsLinux())
            return KerberosTicketStatus.None;

        var oidBytesHandle = GCHandle.Alloc(Krb5MechanismOid, GCHandleType.Pinned);
        GCHandle oidStructHandle = default;
        nint credential = 0;
        nint name = 0;
        var displayBuffer = new GssBufferDesc();
        try
        {
            var oid = new[]
            {
                new GssOidDesc
                {
                    Length = (uint)Krb5MechanismOid.Length,
                    Elements = oidBytesHandle.AddrOfPinnedObject()
                }
            };
            oidStructHandle = GCHandle.Alloc(oid, GCHandleType.Pinned);
            var desiredMechs = new GssOidSetDesc
            {
                Count = 1,
                Elements = oidStructHandle.AddrOfPinnedObject()
            };

            var major = AcquireCredential(ref desiredMechs, cacheName, out credential);
            if (major != GssSComplete || credential == 0)
                return KerberosTicketStatus.None;

            major = gss_inquire_cred(out _, credential, out name, out var lifetime, 0, 0);
            if (major != GssSComplete || lifetime == 0 || name == 0)
                return KerberosTicketStatus.None;

            major = gss_display_name(out _, name, out displayBuffer, 0);
            if (major != GssSComplete || displayBuffer.Value == 0 || displayBuffer.Length == 0)
                return KerberosTicketStatus.None;

            var principal = Marshal.PtrToStringUTF8(displayBuffer.Value, checked((int)displayBuffer.Length));
            return string.IsNullOrWhiteSpace(principal)
                ? KerberosTicketStatus.None
                : new KerberosTicketStatus(true, principal);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return KerberosTicketStatus.None;
        }
        finally
        {
            if (displayBuffer.Value != 0)
                _ = gss_release_buffer(out _, ref displayBuffer);
            if (name != 0)
                _ = gss_release_name(out _, ref name);
            if (credential != 0)
                _ = gss_release_cred(out _, ref credential);
            if (oidStructHandle.IsAllocated)
                oidStructHandle.Free();
            oidBytesHandle.Free();
        }
    }

    private static uint AcquireCredential(ref GssOidSetDesc desiredMechs, string? cacheName, out nint credential)
    {
        if (string.IsNullOrWhiteSpace(cacheName))
            return gss_acquire_cred(out _, 0, 0, ref desiredMechs, GssCInitiate, out credential, 0, 0);

        nint keyPointer = 0;
        nint valuePointer = 0;
        GCHandle elementHandle = default;
        try
        {
            keyPointer = Marshal.StringToCoTaskMemUTF8("ccache");
            valuePointer = Marshal.StringToCoTaskMemUTF8(cacheName);
            var elements = new[]
            {
                new GssKeyValueElementDesc { Key = keyPointer, Value = valuePointer }
            };
            elementHandle = GCHandle.Alloc(elements, GCHandleType.Pinned);
            var store = new GssKeyValueSetDesc
            {
                Count = 1,
                Elements = elementHandle.AddrOfPinnedObject()
            };
            return gss_acquire_cred_from(out _, 0, 0, ref desiredMechs, GssCInitiate, ref store, out credential, 0, 0);
        }
        catch (EntryPointNotFoundException)
        {
            return gss_acquire_cred(out _, 0, 0, ref desiredMechs, GssCInitiate, out credential, 0, 0);
        }
        finally
        {
            if (elementHandle.IsAllocated)
                elementHandle.Free();
            if (valuePointer != 0)
                Marshal.FreeCoTaskMem(valuePointer);
            if (keyPointer != 0)
                Marshal.FreeCoTaskMem(keyPointer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GssBufferDesc
    {
        public nuint Length;
        public nint Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GssOidDesc
    {
        public uint Length;
        public nint Elements;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GssOidSetDesc
    {
        public nuint Count;
        public nint Elements;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GssKeyValueElementDesc
    {
        public nint Key;
        public nint Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GssKeyValueSetDesc
    {
        public uint Count;
        public nint Elements;
    }

    [DllImport(GssApi)]
    private static extern uint gss_acquire_cred(
        out uint minorStatus,
        nint desiredName,
        uint timeReq,
        ref GssOidSetDesc desiredMechs,
        int credUsage,
        out nint outputCredHandle,
        nint actualMechs,
        nint timeRec);

    [DllImport(GssApi)]
    private static extern uint gss_acquire_cred_from(
        out uint minorStatus,
        nint desiredName,
        uint timeReq,
        ref GssOidSetDesc desiredMechs,
        int credUsage,
        ref GssKeyValueSetDesc credStore,
        out nint outputCredHandle,
        nint actualMechs,
        nint timeRec);

    [DllImport(GssApi)]
    private static extern uint gss_inquire_cred(
        out uint minorStatus,
        nint credHandle,
        out nint name,
        out uint lifetime,
        nint credUsage,
        nint mechanisms);

    [DllImport(GssApi)]
    private static extern uint gss_display_name(
        out uint minorStatus,
        nint inputName,
        out GssBufferDesc outputNameBuffer,
        nint outputNameType);

    [DllImport(GssApi)]
    private static extern uint gss_release_buffer(out uint minorStatus, ref GssBufferDesc buffer);

    [DllImport(GssApi)]
    private static extern uint gss_release_name(out uint minorStatus, ref nint inputName);

    [DllImport(GssApi)]
    private static extern uint gss_release_cred(out uint minorStatus, ref nint credHandle);
}
