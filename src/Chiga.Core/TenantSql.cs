using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// A materialized row from a tenant SQLite query. The adapter for the host
/// (SharpFlare Durable Object SQLite or desktop Microsoft.Data.Sqlite) maps
/// column values to CLR primitives so the store logic stays host-agnostic.
/// </summary>
public sealed class TenantSqlRow
{
    private readonly IReadOnlyDictionary<string, object?> _values;

    public TenantSqlRow(IReadOnlyDictionary<string, object?> values)
    {
        _values = values;
    }

    public object? Get(string name)
        => _values.TryGetValue(name, out var value) ? value : null;

    public string GetString(string name)
        => Get(name)?.ToString() ?? string.Empty;

    public string? GetNullableString(string name)
        => Get(name)?.ToString();

    public long GetInt64(string name)
    {
        var value = Get(name);
        return value switch
        {
            long l => l,
            int i => i,
            short s => s,
            byte b => b,
            double d => (long)d,
            bool flag => flag ? 1 : 0,
            string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => throw new InvalidOperationException($"Column '{name}' is not an integer."),
        };
    }

    public double GetDouble(string name)
    {
        var value = Get(name);
        return value switch
        {
            double d => d,
            float f => f,
            long l => l,
            int i => i,
            string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => throw new InvalidOperationException($"Column '{name}' is not a number."),
        };
    }

    public bool GetBool(string name) => GetInt64(name) != 0;
}

public sealed record TenantSqlResult(IReadOnlyList<TenantSqlRow> Rows, long RowsWritten);

/// <summary>
/// The SQL surface a tenant Durable Object uses. SharpFlare's embedded SQLite
/// and the desktop test harness both implement this interface.
/// </summary>
public interface ITenantSqlDatabase
{
    TenantSqlResult Exec(string sql, params object?[] bindings);
    long DatabaseSizeBytes { get; }
}

public sealed class TenantIsolationException : Exception
{
    public TenantIsolationException(string message) : base(message)
    {
    }
}
