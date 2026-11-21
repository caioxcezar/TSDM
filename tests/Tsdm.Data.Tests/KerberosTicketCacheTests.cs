using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace Tsdm.Data.Tests;

public sealed class KerberosTicketCacheTests
{
    [Fact]
    public async Task C09_GssApiTicketCacheReadsValidPrincipalAndRejectsMissingOrExpiredTickets()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "GSSAPI ticket cache inspection targets Linux.");

        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var token = TestContext.Current.CancellationToken;

            var missingPath = Path.Combine(temp.FullName, "missing.ccache");
            var missing = await new GssApiKerberosTicketCache($"FILE:{missingPath}").ReadAsync(token);
            Assert.False(missing.HasValidTicket);
            Assert.Null(missing.Principal);

            var validPath = Path.Combine(temp.FullName, "valid.ccache");
            WriteV4TicketCache(validPath, "alice", "EXAMPLE.TEST", DateTimeOffset.UtcNow.AddHours(2));
            var validCache = new GssApiKerberosTicketCache($"FILE:{validPath}");
            var valid = await validCache.ReadAsync(token);
            Assert.True(valid.HasValidTicket);
            Assert.Equal("alice@EXAMPLE.TEST", valid.Principal);

            WriteV4TicketCache(validPath, "bob", "CORP.EXAMPLE", DateTimeOffset.UtcNow.AddHours(2));
            var refreshed = await validCache.ReadAsync(token);
            Assert.True(refreshed.HasValidTicket);
            Assert.Equal("bob@CORP.EXAMPLE", refreshed.Principal);

            var expiredPath = Path.Combine(temp.FullName, "expired.ccache");
            WriteV4TicketCache(expiredPath, "alice", "EXAMPLE.TEST", DateTimeOffset.UtcNow.AddMinutes(-5));
            var expired = await new GssApiKerberosTicketCache($"FILE:{expiredPath}").ReadAsync(token);
            Assert.False(expired.HasValidTicket);
            Assert.Null(expired.Principal);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static void WriteV4TicketCache(string path, string user, string realm, DateTimeOffset endTime)
    {
        var now = (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var end = (uint)endTime.ToUnixTimeSeconds();
        using var stream = new MemoryStream();
        WriteUInt16(stream, 0x0504);
        WriteUInt16(stream, 0);

        WritePrincipal(stream, 1, realm, user);
        WritePrincipal(stream, 1, realm, user);
        WritePrincipal(stream, 2, realm, "krbtgt", realm);

        WriteUInt16(stream, 18);
        WriteData(stream, new byte[32]);

        WriteUInt32(stream, now - 60);
        WriteUInt32(stream, now - 60);
        WriteUInt32(stream, end);
        WriteUInt32(stream, end + 3600);

        stream.WriteByte(0);
        WriteUInt32(stream, 0x40000000);
        WriteUInt32(stream, 0);
        WriteUInt32(stream, 0);

        WriteData(stream, "synthetic-tgt"u8);
        WriteData(stream, []);

        File.WriteAllBytes(path, stream.ToArray());
    }

    private static void WritePrincipal(Stream stream, uint nameType, string realm, params string[] components)
    {
        WriteUInt32(stream, nameType);
        WriteUInt32(stream, (uint)components.Length);
        WriteData(stream, Encoding.UTF8.GetBytes(realm));
        foreach (var component in components)
            WriteData(stream, Encoding.UTF8.GetBytes(component));
    }

    private static void WriteData(Stream stream, ReadOnlySpan<byte> data)
    {
        WriteUInt32(stream, (uint)data.Length);
        stream.Write(data);
    }

    private static void WriteUInt16(Stream stream, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, value);
        stream.Write(buffer);
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        stream.Write(buffer);
    }
}
