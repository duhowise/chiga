using System.Text.Json;
using Chiga.Core;
using SharpFlare.Bindings;

namespace Chiga.Worker;

/// <summary>
/// Adapts SharpFlare's Durable Object SQLite storage to the host-agnostic
/// tenant SQL surface used by Chiga.Core.
/// </summary>
internal sealed class SharpFlareTenantDatabase : ITenantSqlDatabase
{
    private readonly CfDurableObjectSqlStorage _sql;

    public SharpFlareTenantDatabase(CfDurableObjectSqlStorage sql)
    {
        _sql = sql;
    }

    public long DatabaseSizeBytes => _sql.DatabaseSize;

    public TenantSqlResult Exec(string sql, params object?[] bindings)
    {
        var result = _sql.Exec(sql, bindings);
        var rows = new List<TenantSqlRow>(result.Rows.Count);
        foreach (var row in result.Rows)
        {
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var property in row.EnumerateObject())
            {
                values[property.Name] = ToClrValue(property.Value);
            }
            rows.Add(new TenantSqlRow(values));
        }

        return new TenantSqlResult(rows, result.RowsWritten);
    }

    private static object? ToClrValue(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                return null;
            case JsonValueKind.String:
                return value.GetString() ?? string.Empty;
            case JsonValueKind.Number:
                return value.TryGetInt64(out var integer) ? integer : value.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return value.GetRawText();
        }
    }
}
