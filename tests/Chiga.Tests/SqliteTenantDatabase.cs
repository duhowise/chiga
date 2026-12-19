using System.Text;
using Chiga.Core;
using Microsoft.Data.Sqlite;

namespace Chiga.Tests;

/// <summary>
/// Desktop SQLite adapter for the tenant store. Each instance owns its own
/// in-memory database, which makes tenant isolation a real database boundary
/// in tests rather than a mocked one.
/// </summary>
public sealed class SqliteTenantDatabase : ITenantSqlDatabase, IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteTenantDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
    }

    public long DatabaseSizeBytes
    {
        get
        {
            var pages = Scalar("PRAGMA page_count");
            var pageSize = Scalar("PRAGMA page_size");
            return pages * pageSize;
        }
    }

    public TenantSqlResult Exec(string sql, params object?[] bindings)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = RewritePlaceholders(sql, bindings.Length);
        for (var i = 0; i < bindings.Length; i++)
        {
            command.Parameters.AddWithValue($"@p{i}", bindings[i] ?? DBNull.Value);
        }

        var trimmed = sql.TrimStart();
        var returnsRows = trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);

        if (!returnsRows)
        {
            var written = command.ExecuteNonQuery();
            return new TenantSqlResult(Array.Empty<TenantSqlRow>(), written);
        }

        var rows = new List<TenantSqlRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                values[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(new TenantSqlRow(values));
        }
        return new TenantSqlResult(rows, 0);
    }

    public void Dispose() => _connection.Dispose();

    private long Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static string RewritePlaceholders(string sql, int count)
    {
        if (count == 0)
        {
            return sql;
        }

        var builder = new StringBuilder(sql.Length + count * 3);
        var index = 0;
        foreach (var ch in sql)
        {
            if (ch == '?')
            {
                builder.Append("@p").Append(index++);
            }
            else
            {
                builder.Append(ch);
            }
        }
        return builder.ToString();
    }
}
