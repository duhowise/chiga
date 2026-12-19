using System.Globalization;

namespace Chiga.Core;

/// <summary>
/// The QC spec a product's runs are released against. One spec per product with
/// ordered gate and culture tests; a correction replaces the whole test set and
/// records why it moved, while a signed QA decision keeps its own snapshot.
/// </summary>
public sealed class QcSpecStore
{
    public const int CodeMaxLength = 64;
    public const int NameMaxLength = 200;
    public const int NoteMaxLength = 500;
    public const int TestCodeMaxLength = 64;
    public const int TestNameMaxLength = 200;
    public const int TestMethodMaxLength = 200;
    public const int TestLimitMaxLength = 200;

    private readonly ITenantSqlDatabase _db;
    private readonly Func<DateTimeOffset> _clock;

    public QcSpecStore(ITenantSqlDatabase db, Func<DateTimeOffset>? clock = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public QcSpecListResponse List(string? productSku = null)
    {
        EnsureReady();
        var items = new List<QcSpecResponse>();
        var rows = string.IsNullOrWhiteSpace(productSku)
            ? _db.Exec(
                "SELECT id, product_sku, product_name, code, name, correction_note, " +
                "corrected_at, created_by, created_at FROM production_qc_specs ORDER BY id").Rows
            : _db.Exec(
                "SELECT id, product_sku, product_name, code, name, correction_note, " +
                "corrected_at, created_by, created_at FROM production_qc_specs " +
                "WHERE product_sku = ? COLLATE NOCASE ORDER BY id",
                productSku.Trim()).Rows;
        foreach (var row in rows)
        {
            items.Add(ReadSpec(row));
        }
        return new QcSpecListResponse(items, items.Count);
    }

    public QcSpecResponse? Get(long id)
    {
        EnsureReady();
        var rows = _db.Exec(
            "SELECT id, product_sku, product_name, code, name, correction_note, " +
            "corrected_at, created_by, created_at FROM production_qc_specs WHERE id = ?",
            id).Rows;
        return rows.Count == 0 ? null : ReadSpec(rows[0]);
    }

    public QcSpecResponse? FindByProduct(string? productSku)
    {
        EnsureReady();
        var trimmed = (productSku ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return null;
        }
        var rows = _db.Exec(
            "SELECT id, product_sku, product_name, code, name, correction_note, " +
            "corrected_at, created_by, created_at FROM production_qc_specs " +
            "WHERE product_sku = ? COLLATE NOCASE LIMIT 1",
            trimmed).Rows;
        return rows.Count == 0 ? null : ReadSpec(rows[0]);
    }

    public QcSpecResponse Create(QcSpecCreateRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "QC spec · unreadable");
        }
        var productSku = ValidateText(request.ProductSku, "QC spec · product required",
            ProductStore.SkuMaxLength, "QC spec · product too long");
        var productRows = _db.Exec(
            "SELECT sku, name FROM configuration_products WHERE sku = ? COLLATE NOCASE",
            productSku).Rows;
        if (productRows.Count == 0)
        {
            throw new ConfigurationRefusalException(404, "QC spec · product not found");
        }
        var productName = productRows[0].GetString("name");
        var canonicalSku = productRows[0].GetString("sku");
        var code = ValidateText(request.Code, "QC spec · code required",
            CodeMaxLength, "QC spec · code too long");
        var name = ValidateText(request.Name, "QC spec · name required",
            NameMaxLength, "QC spec · name too long");
        var tests = ValidateTests(request.Tests);
        if (FindByProduct(canonicalSku) is not null)
        {
            throw new ConfigurationRefusalException(409, "QC spec · exists");
        }

        var now = Now();
        var createdBy = Actor(actor);
        _db.Exec(
            "INSERT INTO production_qc_specs(" +
            "product_sku, product_name, code, name, created_by, created_at) " +
            "VALUES (?, ?, ?, ?, ?, ?)",
            canonicalSku,
            productName,
            code,
            name,
            createdBy,
            now);
        var id = _db.Exec("SELECT last_insert_rowid() AS id").Rows[0].GetInt64("id");
        InsertTests(id, tests);
        return Get(id)!;
    }

    public QcSpecResponse Correct(long id, QcSpecCorrectionRequest? request, string? actor)
    {
        EnsureReady();
        if (request is null)
        {
            throw new ConfigurationRefusalException(400, "QC spec · unreadable");
        }
        var existing = Get(id)
            ?? throw new ConfigurationRefusalException(404, "QC spec · not found");
        var note = ValidateText(request.Note, "QC spec · correction note required",
            NoteMaxLength, "QC spec · correction note too long");
        var tests = ValidateTests(request.Tests);
        var now = Now();
        var updatedBy = Actor(actor);
        _db.Exec(
            "UPDATE production_qc_specs SET correction_note = ?, corrected_at = ?, " +
            "updated_by = ?, updated_at = ? WHERE id = ?",
            note,
            now,
            updatedBy,
            now,
            existing.Id);
        _db.Exec("DELETE FROM production_qc_spec_tests WHERE spec_id = ?", existing.Id);
        InsertTests(existing.Id, tests);
        return Get(existing.Id)!;
    }

    private void InsertTests(long specId, List<ValidatedTest> tests)
    {
        for (var index = 0; index < tests.Count; index++)
        {
            var test = tests[index];
            _db.Exec(
                "INSERT INTO production_qc_spec_tests(" +
                "spec_id, seq, code, name, method, limit_text, block, incubation_hours) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                specId,
                index + 1,
                test.Code,
                test.Name,
                test.Method,
                test.Limit,
                test.Block,
                test.IncubationHours);
        }
    }

    private List<ValidatedTest> ValidateTests(List<QcSpecTestRequest>? tests)
    {
        if (tests is null || tests.Count == 0)
        {
            throw new ConfigurationRefusalException(422, "QC spec · tests required");
        }
        var validated = new List<ValidatedTest>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in tests)
        {
            if (input is null)
            {
                throw new ConfigurationRefusalException(422, "QC spec · test required");
            }
            var code = ValidateText(input.Code, "QC spec · test code required",
                TestCodeMaxLength, "QC spec · test code too long");
            if (!seen.Add(code))
            {
                throw new ConfigurationRefusalException(422, "QC spec · test duplicate");
            }
            var name = ValidateText(input.Name, "QC spec · test name required",
                TestNameMaxLength, "QC spec · test name too long");
            var method = ValidateText(input.Method, "QC spec · test method required",
                TestMethodMaxLength, "QC spec · test method too long");
            var limit = ValidateText(input.Limit, "QC spec · test limit required",
                TestLimitMaxLength, "QC spec · test limit too long");
            var block = NormalizeBlock(input.Block);
            int? incubation = null;
            if (string.Equals(block, "micro", StringComparison.Ordinal))
            {
                if (input.IncubationHours is null || input.IncubationHours <= 0)
                {
                    throw new ConfigurationRefusalException(
                        422, "QC spec · test incubation required");
                }
                incubation = input.IncubationHours.Value;
            }
            else if (input.IncubationHours is not null)
            {
                throw new ConfigurationRefusalException(
                    422, "QC spec · test incubation not allowed");
            }
            validated.Add(new ValidatedTest(code, name, method, limit, block, incubation));
        }
        if (!validated.Any(test => test.Block == "gate"))
        {
            throw new ConfigurationRefusalException(422, "QC spec · gate required");
        }
        return validated;
    }

    private QcSpecResponse ReadSpec(TenantSqlRow row)
    {
        var id = row.GetInt64("id");
        var tests = new List<QcSpecTestResponse>();
        foreach (var testRow in _db.Exec(
                     "SELECT seq, code, name, method, limit_text, block, incubation_hours " +
                     "FROM production_qc_spec_tests WHERE spec_id = ? ORDER BY seq",
                     id).Rows)
        {
            tests.Add(new QcSpecTestResponse(
                (int)testRow.GetInt64("seq"),
                testRow.GetString("code"),
                testRow.GetString("name"),
                testRow.GetString("method"),
                testRow.GetString("limit_text"),
                testRow.GetString("block"),
                string.IsNullOrWhiteSpace(testRow.GetNullableString("incubation_hours"))
                    ? null
                    : (int)testRow.GetInt64("incubation_hours")));
        }
        return new QcSpecResponse(
            id,
            row.GetString("product_sku"),
            row.GetString("product_name"),
            row.GetString("code"),
            row.GetString("name"),
            tests,
            NullIfBlank(row.GetNullableString("correction_note")),
            NullIfBlank(row.GetNullableString("corrected_at")),
            row.GetString("created_by"),
            row.GetString("created_at"));
    }

    private static string NormalizeBlock(string? value)
    {
        var key = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (key is not ("gate" or "micro"))
        {
            throw new ConfigurationRefusalException(422, "QC spec · test block invalid");
        }
        return key;
    }

    private static string ValidateText(
        string? value,
        string requiredRefusal,
        int maxLength,
        string tooLongRefusal)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationRefusalException(422, requiredRefusal);
        }
        if (trimmed.Length > maxLength)
        {
            throw new ConfigurationRefusalException(422, tooLongRefusal);
        }
        return trimmed;
    }

    private static string Actor(string? actor)
        => string.IsNullOrWhiteSpace(actor) ? "Owner" : actor.Trim();

    private void EnsureReady() => TenantMigrations.ApplyPending(_db, _clock);

    private string Now() => _clock().ToString("O");

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ValidatedTest(
        string Code,
        string Name,
        string Method,
        string Limit,
        string Block,
        int? IncubationHours);
}
