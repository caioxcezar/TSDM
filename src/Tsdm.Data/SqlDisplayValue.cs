using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;
using Microsoft.SqlServer.Types;

namespace Tsdm.Data;

internal static class SqlDisplayValue
{
    internal static string TypeName(string sqlType)
    {
        int prefix = sqlType.LastIndexOf(".sys.", StringComparison.Ordinal);
        return prefix < 0 ? sqlType : sqlType[(prefix + ".sys.".Length)..];
    }

    internal static string? Read(SqlDataReader reader, int ordinal, string sqlType)
    {
        if (reader.IsDBNull(ordinal)) return null;
        var invariant = CultureInfo.InvariantCulture;
        var regional = CultureInfo.CurrentCulture;
        return sqlType switch
        {
            "decimal" or "numeric" => reader.GetSqlDecimal(ordinal).ToString(),
            "money" or "smallmoney" => reader.GetDecimal(ordinal).ToString("0.00##", regional),
            "datetime" => reader.GetDateTime(ordinal).ToString("yyyy-MM-dd HH:mm:ss.fff", invariant),
            "smalldatetime" => reader.GetDateTime(ordinal).ToString("yyyy-MM-dd HH:mm:ss", invariant),
            "datetime2" => reader.GetDateTime(ordinal).ToString("yyyy-MM-dd HH:mm:ss.fffffff", invariant),
            "datetimeoffset" => reader.GetDateTimeOffset(ordinal).ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz", invariant),
            "date" => reader.GetDateTime(ordinal).ToString("yyyy-MM-dd", invariant),
            "time" => reader.GetTimeSpan(ordinal).ToString(@"hh\:mm\:ss\.fffffff", invariant),
            "bit" => reader.GetBoolean(ordinal) ? "1" : "0",
            "uniqueidentifier" => reader.GetGuid(ordinal).ToString().ToUpperInvariant(),
            "vector" => JsonSerializer.Serialize(reader.GetFieldValue<SqlVector<float>>(ordinal).Memory),
            "hierarchyid" or "sys.hierarchyid" => ReadHierarchy(reader, ordinal),
            "geometry" or "geography" or "sys.geometry" or "sys.geography" => "0x" + Convert.ToHexString(reader.GetSqlBytes(ordinal).Value),
            _ => reader.GetValue(ordinal) switch
            {
                byte[] bytes => "0x" + Convert.ToHexString(bytes),
                double value => value.ToString("R", regional),
                float value => value.ToString("R", regional),
                var value => Convert.ToString(value, invariant)
            }
        };
    }

    private static string ReadHierarchy(SqlDataReader reader, int ordinal)
    {
        using var binary = new BinaryReader(reader.GetSqlBytes(ordinal).Stream);
        var hierarchy = new SqlHierarchyId();
        hierarchy.Read(binary);
        return hierarchy.ToString();
    }
}
